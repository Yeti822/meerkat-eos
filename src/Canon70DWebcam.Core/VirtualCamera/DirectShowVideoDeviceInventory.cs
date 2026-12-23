using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using Microsoft.Win32;

namespace Canon70DWebcam.Core.VirtualCamera;

public sealed record DirectShowVideoDevice(string FriendlyName, string? DevicePath, string? FilterClsid = null);

public sealed record DirectShowDeviceRegistration(
    string Hive,
    string InstanceKey,
    string? FriendlyName,
    string? FilterClsid,
    string? ServerPath,
    bool ServerExists)
{
    public bool IsOrphan => string.IsNullOrWhiteSpace(FilterClsid) || !ServerExists;

    public bool IsMeerkat => string.Equals(
        FilterClsid,
        VirtualCameraInstallation.FilterClsid64,
        StringComparison.OrdinalIgnoreCase);
}

public sealed record DirectShowVideoInventory(
    IReadOnlyList<DirectShowVideoDevice> WindowsDevices,
    IReadOnlyList<DirectShowDeviceRegistration> Registrations,
    string? EnumerationError);

public sealed record DirectShowCleanupResult(
    int RemovedCurrentUser,
    int RemovedLocalMachine,
    IReadOnlyList<string> Failures,
    IReadOnlyList<string> RequiresAdministrator)
{
    public int RemovedTotal => RemovedCurrentUser + RemovedLocalMachine;
}

/// <summary>
/// Reads the Windows DirectShow "Video Input Device" category. OBS uses this same
/// category as its Video Capture Device source. The inventory also identifies broken
/// category entries whose filter DLL no longer exists, which can interfere with device
/// enumeration.
/// </summary>
public static class DirectShowVideoDeviceInventory
{
    private static readonly Guid VideoInputCategory = new(VirtualCameraInstallation.VideoInputDeviceCategory);
    private static readonly Guid SystemDeviceEnumClass = new("62BE5D10-60EB-11D0-BD3B-00A0C911CE86");
    private const string ClassesPath = @"SOFTWARE\Classes";
    private const string CategoryPath = @"CLSID\" + VirtualCameraInstallation.VideoInputDeviceCategory + @"\Instance";

    public static DirectShowVideoInventory GetInventory()
    {
        List<DirectShowVideoDevice> windowsDevices;
        string? enumerationError = null;

        try
        {
            windowsDevices = EnumerateWindowsDevices();
        }
        catch (Exception ex)
        {
            windowsDevices = new List<DirectShowVideoDevice>();
            enumerationError = $"{ex.GetType().Name}: {ex.Message}";
        }

        List<DirectShowDeviceRegistration> registrations = EnumerateRegistrations();
        windowsDevices = windowsDevices
            .Select(device => ResolveFriendlyName(device, registrations))
            .ToList();

        return new DirectShowVideoInventory(
            windowsDevices,
            registrations,
            enumerationError);
    }

    private static DirectShowVideoDevice ResolveFriendlyName(
        DirectShowVideoDevice device,
        IReadOnlyList<DirectShowDeviceRegistration> registrations)
    {
        if (!string.IsNullOrWhiteSpace(device.FriendlyName) &&
            !device.FriendlyName.StartsWith("@device:", StringComparison.OrdinalIgnoreCase))
        {
            return device;
        }

        string? clsid = device.FilterClsid ?? TryExtractClsid(device.FriendlyName);
        if (string.IsNullOrWhiteSpace(clsid))
        {
            return device;
        }

        DirectShowDeviceRegistration? registration = registrations.FirstOrDefault(
            r => string.Equals(r.FilterClsid, clsid, StringComparison.OrdinalIgnoreCase) &&
                 !string.IsNullOrWhiteSpace(r.FriendlyName));
        return registration?.FriendlyName is string friendly && !string.IsNullOrWhiteSpace(friendly)
            ? device with { FriendlyName = friendly, FilterClsid = clsid }
            : device with { FilterClsid = clsid };
    }

    private static string? TryExtractClsid(string? monikerDisplayName)
    {
        if (string.IsNullOrWhiteSpace(monikerDisplayName))
        {
            return null;
        }

        int start = monikerDisplayName.LastIndexOf('{');
        int end = start >= 0 ? monikerDisplayName.IndexOf('}', start) : -1;
        if (start < 0 || end < 0 || end <= start)
        {
            return null;
        }

        return monikerDisplayName.Substring(start, end - start + 1);
    }

    /// <summary>
    /// Removes only video-input category entries whose filter DLL is missing. It never
    /// removes the Meerkat filter. System-wide entries require an elevated process.
    /// </summary>
    public static DirectShowCleanupResult RemoveOrphaned(bool includeSystemWide, bool isElevated)
    {
        var failures = new List<string>();
        var requiresAdministrator = new List<string>();
        int removedCurrentUser = 0;
        int removedLocalMachine = 0;

        foreach (DirectShowDeviceRegistration registration in EnumerateRegistrations())
        {
            if (!registration.IsOrphan || registration.IsMeerkat)
            {
                continue;
            }

            bool machineWide = string.Equals(registration.Hive, "HKLM", StringComparison.OrdinalIgnoreCase);
            if (machineWide && !includeSystemWide)
            {
                continue;
            }

            if (machineWide && !isElevated)
            {
                requiresAdministrator.Add(registration.FriendlyName ?? registration.InstanceKey);
                continue;
            }

            try
            {
                RegistryHive hive = machineWide ? RegistryHive.LocalMachine : RegistryHive.CurrentUser;
                using RegistryKey baseKey = RegistryKey.OpenBaseKey(hive, RegistryView.Registry64);
                using RegistryKey? classes = baseKey.OpenSubKey(ClassesPath, writable: true);
                if (classes is null)
                {
                    failures.Add($"Could not open {registration.Hive}\\{ClassesPath}.");
                    continue;
                }

                classes.DeleteSubKeyTree(registration.InstanceKey, throwOnMissingSubKey: false);
                if (machineWide)
                {
                    removedLocalMachine++;
                }
                else
                {
                    removedCurrentUser++;
                }
            }
            catch (Exception ex) when (ex is UnauthorizedAccessException or IOException or System.Security.SecurityException)
            {
                failures.Add($"{registration.Hive}: {registration.FriendlyName ?? registration.InstanceKey} ({ex.Message})");
            }
        }

        return new DirectShowCleanupResult(
            removedCurrentUser,
            removedLocalMachine,
            failures,
            requiresAdministrator);
    }

    private static List<DirectShowVideoDevice> EnumerateWindowsDevices()
    {
        var result = new List<DirectShowVideoDevice>();
        object? enumeratorObject = null;

        try
        {
            Type? enumeratorType = Type.GetTypeFromCLSID(SystemDeviceEnumClass);
            if (enumeratorType is null)
            {
                throw new InvalidOperationException("The DirectShow system device enumerator is not available.");
            }

            enumeratorObject = Activator.CreateInstance(enumeratorType);
            if (enumeratorObject is not ICreateDevEnum deviceEnumerator)
            {
                throw new InvalidOperationException("Could not create the DirectShow system device enumerator.");
            }

            Guid category = VideoInputCategory;
            int hr = deviceEnumerator.CreateClassEnumerator(ref category, out IEnumMoniker? enumMoniker, 0);
            if (hr != 0 || enumMoniker is null)
            {
                return result;
            }

            try
            {
                var monikers = new IMoniker[1];
                while (enumMoniker.Next(1, monikers, IntPtr.Zero) == 0)
                {
                    IMoniker moniker = monikers[0];
                    try
                    {
                        string? friendlyName = null;
                        string? devicePath = null;

                        try
                        {
                            Guid propertyBagIid = typeof(IPropertyBag).GUID;
                            moniker.BindToObject(null!, null!, ref propertyBagIid, out object propertyBagObject);
                            try
                            {
                                if (propertyBagObject is IPropertyBag propertyBag)
                                {
                                    if (propertyBag.Read("FriendlyName", out object nameValue, IntPtr.Zero) == 0)
                                    {
                                        friendlyName = nameValue as string;
                                    }

                                    if (propertyBag.Read("DevicePath", out object pathValue, IntPtr.Zero) == 0)
                                    {
                                        devicePath = pathValue as string;
                                    }
                                }
                            }
                            finally
                            {
                                if (Marshal.IsComObject(propertyBagObject))
                                {
                                    Marshal.ReleaseComObject(propertyBagObject);
                                }
                            }
                        }
                        catch
                        {
                            // Some third-party filters do not implement IPropertyBag.
                        }

                        string? monikerDisplayName = null;
                        try
                        {
                            moniker.GetDisplayName(null!, null!, out string displayName);
                            monikerDisplayName = displayName;
                        }
                        catch
                        {
                            // Some monikers do not support a display name.
                        }

                        string display = friendlyName ?? monikerDisplayName ?? "(unnamed video device)";
                        result.Add(new DirectShowVideoDevice(
                            display,
                            devicePath,
                            TryExtractClsid(monikerDisplayName)));
                    }
                    finally
                    {
                        if (Marshal.IsComObject(moniker))
                        {
                            Marshal.ReleaseComObject(moniker);
                        }
                    }
                }
            }
            finally
            {
                if (Marshal.IsComObject(enumMoniker))
                {
                    Marshal.ReleaseComObject(enumMoniker);
                }
            }
        }
        finally
        {
            if (enumeratorObject is not null && Marshal.IsComObject(enumeratorObject))
            {
                Marshal.ReleaseComObject(enumeratorObject);
            }
        }

        return result;
    }

    private static List<DirectShowDeviceRegistration> EnumerateRegistrations()
    {
        var result = new List<DirectShowDeviceRegistration>();

        foreach ((RegistryHive hive, string hiveName) in new[]
                 {
                     (RegistryHive.CurrentUser, "HKCU"),
                     (RegistryHive.LocalMachine, "HKLM"),
                 })
        {
            try
            {
                using RegistryKey baseKey = RegistryKey.OpenBaseKey(hive, RegistryView.Registry64);
                using RegistryKey? category = baseKey.OpenSubKey($@"{ClassesPath}\{CategoryPath}");
                if (category is null)
                {
                    continue;
                }

                foreach (string instanceName in category.GetSubKeyNames())
                {
                    try
                    {
                        using RegistryKey? instance = category.OpenSubKey(instanceName);
                        if (instance is null)
                        {
                            continue;
                        }

                        string? friendlyName = instance.GetValue("FriendlyName") as string;
                        string? clsid = instance.GetValue("CLSID") as string;
                        string? serverPath = ResolveServerPath(clsid);
                        bool serverExists = !string.IsNullOrWhiteSpace(serverPath) && File.Exists(serverPath);

                        result.Add(new DirectShowDeviceRegistration(
                            hiveName,
                            $@"CLSID\{VirtualCameraInstallation.VideoInputDeviceCategory}\Instance\{instanceName}",
                            friendlyName,
                            clsid,
                            serverPath,
                            serverExists));
                    }
                    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.SecurityException)
                    {
                        // Keep probing the remaining entries; one unreadable entry should not
                        // prevent the report from being useful.
                    }
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.SecurityException)
            {
                // If HKLM is unavailable, HKCU entries can still be reported.
            }
        }

        return result;
    }

    private static string? ResolveServerPath(string? clsid)
    {
        if (string.IsNullOrWhiteSpace(clsid))
        {
            return null;
        }

        string normalized = clsid.StartsWith('{') ? clsid : "{" + clsid + "}";
        foreach (RegistryHive hive in new[] { RegistryHive.CurrentUser, RegistryHive.LocalMachine })
        {
            foreach (RegistryView view in new[] { RegistryView.Registry64, RegistryView.Registry32 })
            {
                try
                {
                    using RegistryKey baseKey = RegistryKey.OpenBaseKey(hive, view);
                    using RegistryKey? inproc = baseKey.OpenSubKey(
                        $@"{ClassesPath}\CLSID\{normalized}\InprocServer32");
                    if (inproc?.GetValue(null) is string path && !string.IsNullOrWhiteSpace(path))
                    {
                        string expanded = Environment.ExpandEnvironmentVariables(path.Trim().Trim('"'));
                        return expanded;
                    }
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.SecurityException)
                {
                    // Try the next hive/view.
                }
            }
        }

        return null;
    }

    [ComImport]
    [Guid("29840822-5B84-11D0-BD3B-00A0C911CE86")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface ICreateDevEnum
    {
        [PreserveSig]
        int CreateClassEnumerator(
            [In] ref Guid category,
            [MarshalAs(UnmanagedType.Interface)] out IEnumMoniker? enumMoniker,
            [In] int flags);
    }

    [ComImport]
    [Guid("55272A00-42CB-11CE-8135-00AA004BB851")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IPropertyBag
    {
        [PreserveSig]
        int Read(
            [MarshalAs(UnmanagedType.LPWStr)] string propertyName,
            [MarshalAs(UnmanagedType.Struct)] out object value,
            [In] IntPtr errorLog);

        [PreserveSig]
        int Write(
            [MarshalAs(UnmanagedType.LPWStr)] string propertyName,
            [MarshalAs(UnmanagedType.Struct)] ref object value);
    }
}
