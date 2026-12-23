using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Principal;
using Microsoft.Win32;

namespace Canon70DWebcam.App.Services;

internal sealed record WindowsProcessInfo(
    string Name,
    int Id,
    string? Path,
    string? FileVersion,
    bool? Is64Bit,
    string? Owner,
    bool? OwnerIsCurrentUser,
    bool? IsElevated,
    string? Error);

internal static class WindowsProcessProbe
{
    private const uint ProcessQueryLimitedInformation = 0x1000;
    private const uint TokenQuery = 0x0008;
    private const int TokenElevationClass = 20;

    public static string CurrentUserName
    {
        get
        {
            try
            {
                using WindowsIdentity identity = WindowsIdentity.GetCurrent();
                return identity.Name;
            }
            catch
            {
                return Environment.UserName;
            }
        }
    }

    public static bool IsCurrentProcessElevated()
    {
        try
        {
            using WindowsIdentity identity = WindowsIdentity.GetCurrent();
            return new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator);
        }
        catch
        {
            return false;
        }
    }

    public static IReadOnlyList<WindowsProcessInfo> GetObsProcesses()
    {
        var result = new List<WindowsProcessInfo>();
        foreach (string name in new[] { "obs64", "obs32" })
        {
            foreach (Process process in Process.GetProcessesByName(name))
            {
                using (process)
                {
                    result.Add(Describe(process));
                }
            }
        }

        return result;
    }

    public static WindowsProcessInfo Describe(Process process)
    {
        string? path = null;
        string? version = null;
        bool? is64Bit = null;
        string? owner = null;
        bool? ownerIsCurrentUser = null;
        bool? isElevated = null;
        string? error = null;

        try
        {
            path = process.MainModule?.FileName;
        }
        catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception or NotSupportedException)
        {
            error = "Could not read the process path.";
        }

        if (!string.IsNullOrWhiteSpace(path))
        {
            try
            {
                version = FileVersionInfo.GetVersionInfo(path).FileVersion;
            }
            catch
            {
                // Version is optional.
            }

            is64Bit = Is64BitImage(path);
        }

        if (TryGetTokenInfo(
                process.Id,
                out string? tokenOwner,
                out string? tokenOwnerSid,
                out bool? tokenElevated,
                out string? tokenError))
        {
            owner = tokenOwner;
            isElevated = tokenElevated;

            try
            {
                using WindowsIdentity current = WindowsIdentity.GetCurrent();
                ownerIsCurrentUser = !string.IsNullOrWhiteSpace(tokenOwnerSid) &&
                                     string.Equals(
                                         current.User?.Value,
                                         tokenOwnerSid,
                                         StringComparison.OrdinalIgnoreCase);
            }
            catch
            {
                ownerIsCurrentUser = null;
            }
        }
        else if (!string.IsNullOrWhiteSpace(tokenError))
        {
            error = string.IsNullOrWhiteSpace(error) ? tokenError : error + " " + tokenError;
        }

        return new WindowsProcessInfo(
            process.ProcessName,
            process.Id,
            path,
            version,
            is64Bit,
            owner,
            ownerIsCurrentUser,
            isElevated,
            error);
    }

    public static bool Is64BitImage(string? path)
    {
        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
        {
            return false;
        }

        try
        {
            using FileStream stream = File.OpenRead(path);
            using var reader = new BinaryReader(stream);
            if (stream.Length < 0x40 || reader.ReadUInt16() != 0x5A4D)
            {
                return false;
            }

            stream.Position = 0x3C;
            int peOffset = reader.ReadInt32();
            if (peOffset <= 0 || peOffset + 6 > stream.Length)
            {
                return false;
            }

            stream.Position = peOffset;
            if (reader.ReadUInt32() != 0x00004550)
            {
                return false;
            }

            ushort machine = reader.ReadUInt16();
            return machine is 0x8664 or 0xAA64;
        }
        catch
        {
            return false;
        }
    }

    public static string? FindObsExecutable()
    {
        string? appPath = ReadAppPath("obs64.exe");
        if (!string.IsNullOrWhiteSpace(appPath) && File.Exists(appPath))
        {
            return appPath;
        }

        string? appPath32 = ReadAppPath("obs32.exe");
        if (!string.IsNullOrWhiteSpace(appPath32) && File.Exists(appPath32))
        {
            return appPath32;
        }

        string[] candidates =
        {
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "obs-studio", "bin", "64bit", "obs64.exe"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), "obs-studio", "bin", "64bit", "obs64.exe"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "OBS Studio", "bin", "64bit", "obs64.exe"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "obs-studio", "bin", "64bit", "obs64.exe"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "obs-studio", "bin", "32bit", "obs32.exe"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "obs-studio", "bin", "32bit", "obs32.exe"),
        };

        return candidates.FirstOrDefault(File.Exists);
    }

    private static string? ReadAppPath(string executable)
    {
        foreach ((RegistryHive hive, RegistryView view) in new[]
                 {
                     (RegistryHive.LocalMachine, RegistryView.Registry64),
                     (RegistryHive.CurrentUser, RegistryView.Registry64),
                     (RegistryHive.LocalMachine, RegistryView.Registry32),
                 })
        {
            try
            {
                using RegistryKey baseKey = RegistryKey.OpenBaseKey(hive, view);
                using RegistryKey? key = baseKey.OpenSubKey(
                    $@"SOFTWARE\Microsoft\Windows\CurrentVersion\App Paths\{executable}");
                if (key?.GetValue(null) is string path && !string.IsNullOrWhiteSpace(path))
                {
                    return Environment.ExpandEnvironmentVariables(path.Trim().Trim('"'));
                }
            }
            catch
            {
                // Try the next registry location.
            }
        }

        return null;
    }

    private static bool TryGetTokenInfo(
        int processId,
        out string? owner,
        out string? ownerSid,
        out bool? elevated,
        out string? error)
    {
        owner = null;
        ownerSid = null;
        elevated = null;
        error = null;

        IntPtr processHandle = OpenProcess(ProcessQueryLimitedInformation, false, processId);
        if (processHandle == IntPtr.Zero)
        {
            error = "Could not open the process to read its Windows account.";
            return false;
        }

        IntPtr tokenHandle = IntPtr.Zero;
        try
        {
            if (!OpenProcessToken(processHandle, TokenQuery, out tokenHandle))
            {
                error = "Could not open the process token.";
                return false;
            }

            try
            {
                using var identity = new WindowsIdentity(tokenHandle);
                owner = identity.Name;
                ownerSid = identity.User?.Value;
            }
            catch
            {
                // The process may be a protected process.
            }

            elevated = ReadTokenElevation(tokenHandle);
            return !string.IsNullOrWhiteSpace(owner) || elevated is not null;
        }
        finally
        {
            if (tokenHandle != IntPtr.Zero)
            {
                CloseHandle(tokenHandle);
            }

            CloseHandle(processHandle);
        }
    }

    private static bool? ReadTokenElevation(IntPtr tokenHandle)
    {
        int size = sizeof(int);
        IntPtr buffer = Marshal.AllocHGlobal(size);
        try
        {
            if (!GetTokenInformation(tokenHandle, TokenElevationClass, buffer, size, out _))
            {
                return null;
            }

            return Marshal.ReadInt32(buffer) != 0;
        }
        catch
        {
            return null;
        }
        finally
        {
            Marshal.FreeHGlobal(buffer);
        }
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr OpenProcess(uint access, bool inheritHandle, int processId);

    [DllImport("advapi32.dll", SetLastError = true)]
    private static extern bool OpenProcessToken(IntPtr processHandle, uint access, out IntPtr tokenHandle);

    [DllImport("advapi32.dll", SetLastError = true)]
    private static extern bool GetTokenInformation(
        IntPtr tokenHandle,
        int tokenInformationClass,
        IntPtr tokenInformation,
        int tokenInformationLength,
        out int returnLength);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool CloseHandle(IntPtr handle);
}
