using Microsoft.Win32;

namespace Canon70DWebcam.Core.VirtualCamera;

public sealed record VirtualCameraStatus(
    bool IsInstalled,
    bool Is64Bit,
    bool Is32Bit,
    string? FriendlyName,
    string? InstalledDllPath);

/// <summary>Reads the UnityCapture DirectShow filter registration from the registry.</summary>
public static class VirtualCameraInstallation
{
    public const string RecommendedFriendlyName = "Meerkat EOS Virtual Camera";

    // UnityCapture uses one CLSID for 64-bit and a different one for 32-bit.
    private const string FilterClsid64 = "{5C2CD55C-92AD-4999-8666-912BD3E70010}";
    private const string FilterClsid32 = "{5C2CD55C-92AD-4999-8666-912BD3E70020}";
    private const string VideoInputDeviceCategory = "{860BB310-5D01-11D0-BD3B-00A0C911CE86}";

    public static VirtualCameraStatus GetStatus()
    {
        (bool has64, string? dll64) = GetComRegistration(FilterClsid64, RegistryView.Registry64);
        (bool has32, string? dll32) = GetComRegistration(FilterClsid32, RegistryView.Registry32);
        string? name64 = FindFriendlyName(FilterClsid64, RegistryView.Registry64);

        bool file64Exists = !string.IsNullOrWhiteSpace(dll64) && File.Exists(dll64);
        bool file32Exists = !string.IsNullOrWhiteSpace(dll32) && File.Exists(dll32);

        bool is64 = has64 && file64Exists && name64 is not null;
        bool is32 = has32 && file32Exists;

        return new VirtualCameraStatus(
            IsInstalled: is64,
            Is64Bit: is64,
            Is32Bit: is32,
            FriendlyName: name64,
            InstalledDllPath: dll64);
    }

    /// <summary>
    /// True when the registered 64-bit device points at this exact app copy and uses the
    /// expected friendly name. A registration left behind by a moved/deleted app copy is
    /// deliberately treated as stale so the app can repair it on startup.
    /// </summary>
    public static bool IsRegisteredForCurrentInstall(
        string filterDllPath,
        string friendlyName = RecommendedFriendlyName)
    {
        if (string.IsNullOrWhiteSpace(filterDllPath))
        {
            return false;
        }

        VirtualCameraStatus status = GetStatus();
        if (!status.IsInstalled ||
            string.IsNullOrWhiteSpace(status.InstalledDllPath) ||
            string.IsNullOrWhiteSpace(status.FriendlyName))
        {
            return false;
        }

        try
        {
            return string.Equals(
                       Path.GetFullPath(status.InstalledDllPath),
                       Path.GetFullPath(filterDllPath),
                       StringComparison.OrdinalIgnoreCase) &&
                   string.Equals(status.FriendlyName, friendlyName, StringComparison.Ordinal);
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or IOException)
        {
            return false;
        }
    }

    /// <summary>
    /// Registers the 64-bit DirectShow filter for the current Windows user (HKCU), which
    /// requires no administrator rights and is what the app's Install button uses.
    /// Returns an error message, or null on success.
    /// </summary>
    public static string? InstallForCurrentUser(
        string filterDllPath,
        string friendlyName = RecommendedFriendlyName)
    {
        if (string.IsNullOrWhiteSpace(filterDllPath) || !File.Exists(filterDllPath))
        {
            return $"The virtual-camera filter DLL was not found at {filterDllPath}. Re-extract the app package.";
        }

        if (string.IsNullOrWhiteSpace(friendlyName))
        {
            friendlyName = RecommendedFriendlyName;
        }

        try
        {
            string dllPath = Path.GetFullPath(filterDllPath);
            using RegistryKey baseKey = RegistryKey.OpenBaseKey(RegistryHive.CurrentUser, RegistryView.Registry64);
            using RegistryKey classes = baseKey.CreateSubKey(@"SOFTWARE\Classes");

            using (RegistryKey classKey = classes.CreateSubKey($@"CLSID\{FilterClsid64}"))
            {
                classKey.SetValue(null, friendlyName, RegistryValueKind.String);
            }

            using (RegistryKey inprocKey = classes.CreateSubKey($@"CLSID\{FilterClsid64}\InprocServer32"))
            {
                inprocKey.SetValue(null, dllPath, RegistryValueKind.String);
                inprocKey.SetValue("ThreadingModel", "Both", RegistryValueKind.String);
            }

            using (RegistryKey sourceInstance = classes.CreateSubKey($@"CLSID\{FilterClsid64}\Instance\{FilterClsid64}"))
            {
                // UnityCapture's own installer adds this so apps such as Teams/Skype accept
                // the filter as a capture device. It is harmless for OBS and FFmpeg.
                sourceInstance.SetValue("DevicePath", "foo:bar", RegistryValueKind.String);
            }

            using (RegistryKey categoryInstance = classes.CreateSubKey(
                       $@"CLSID\{VideoInputDeviceCategory}\Instance\{FilterClsid64}"))
            {
                categoryInstance.SetValue("CLSID", FilterClsid64, RegistryValueKind.String);
                categoryInstance.SetValue("FriendlyName", friendlyName, RegistryValueKind.String);
            }

            return null;
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or IOException or System.Security.SecurityException)
        {
            return $"Could not write the per-user virtual-camera registration: {ex.Message}";
        }
    }

    /// <summary>Removes the current user's per-user virtual-camera registration.</summary>
    public static void UninstallForCurrentUser()
    {
        try
        {
            using RegistryKey baseKey = RegistryKey.OpenBaseKey(RegistryHive.CurrentUser, RegistryView.Registry64);
            using RegistryKey? classes = baseKey.OpenSubKey(@"SOFTWARE\Classes", writable: true);
            if (classes is null)
            {
                return;
            }

            classes.DeleteSubKeyTree($@"CLSID\{FilterClsid64}", throwOnMissingSubKey: false);
            classes.DeleteSubKeyTree(
                $@"CLSID\{VideoInputDeviceCategory}\Instance\{FilterClsid64}",
                throwOnMissingSubKey: false);
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or IOException or System.Security.SecurityException)
        {
            // Best effort; the status check will show that it is still registered.
        }
    }

    private static (bool HasClass, string? DllPath) GetComRegistration(string clsid, RegistryView view)
    {
        foreach (RegistryHive hive in new[] { RegistryHive.CurrentUser, RegistryHive.LocalMachine })
        {
            try
            {
                using RegistryKey baseKey = RegistryKey.OpenBaseKey(hive, view);
                using RegistryKey? key = baseKey.OpenSubKey($@"SOFTWARE\Classes\CLSID\{clsid}\InprocServer32");
                if (key is null)
                {
                    continue;
                }

                return (true, key.GetValue(null) as string);
            }
            catch (Exception ex) when (ex is System.Security.SecurityException or UnauthorizedAccessException or IOException)
            {
                // Try the next hive.
            }
        }

        return (false, null);
    }

    private static string? FindFriendlyName(string clsid, RegistryView view)
    {
        foreach (RegistryHive hive in new[] { RegistryHive.CurrentUser, RegistryHive.LocalMachine })
        {
            try
            {
                using RegistryKey baseKey = RegistryKey.OpenBaseKey(hive, view);
                using RegistryKey? key = baseKey.OpenSubKey(
                    $@"SOFTWARE\Classes\CLSID\{VideoInputDeviceCategory}\Instance\{clsid}");
                if (key?.GetValue("FriendlyName") is string friendlyName && !string.IsNullOrWhiteSpace(friendlyName))
                {
                    return friendlyName;
                }
            }
            catch (Exception ex) when (ex is System.Security.SecurityException or UnauthorizedAccessException or IOException)
            {
                // Try the next hive.
            }
        }

        return null;
    }
}
