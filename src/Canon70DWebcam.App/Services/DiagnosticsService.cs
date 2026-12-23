using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Runtime.InteropServices;
using System.Text;
using Canon70DWebcam.Core.Updates;
using Canon70DWebcam.Core.VirtualCamera;
using Microsoft.Win32;

namespace Canon70DWebcam.App.Services;

internal sealed record DiagnosticsResult(
    string Report,
    DirectShowVideoInventory Inventory,
    bool IsElevated,
    int CurrentUserOrphanCount,
    int LocalMachineOrphanCount,
    IReadOnlyList<WindowsProcessInfo> ObsProcesses,
    IReadOnlyList<string> ObsLogPaths,
    bool MeerkatVisibleToWindows);

/// <summary>
/// Collects the same information needed to diagnose the app/virtual-camera/OBS path
/// without asking a user to run multiple commands. All checks are read-only; repair
/// actions are executed only when the user explicitly presses the repair button.
/// </summary>
internal static class DiagnosticsService
{
    private const string CategoryInstancePath =
        @"SOFTWARE\Classes\CLSID\{860BB310-5D01-11D0-BD3B-00A0C911CE86}\Instance";

    private static readonly string[] ObsLogKeywords =
    {
        "dshow",
        "video capture",
        "video device",
        "video input",
        "capture device",
        "failed to enumerate",
        "failed to load",
        "blocked loading",
        "win-dshow",
        "obs-websocket",
    };

    public static Task<DiagnosticsResult> BuildReportAsync()
    {
        return Task.Run(BuildReport);
    }

    public static string DefaultBundleName()
    {
        return $"MeerkatEOS-diagnostics-{DateTime.Now:yyyyMMdd-HHmmss}.zip";
    }

    public static string DefaultReportName()
    {
        return $"MeerkatEOS-diagnostics-{DateTime.Now:yyyyMMdd-HHmmss}.txt";
    }

    public static async Task SaveSupportBundleAsync(DiagnosticsResult result, string zipPath)
    {
        string? directory = Path.GetDirectoryName(zipPath);
        if (!string.IsNullOrWhiteSpace(directory))
        {
            Directory.CreateDirectory(directory);
        }

        string tempRoot = Path.Combine(
            Path.GetTempPath(),
            "MeerkatEOS-support-" + Guid.NewGuid().ToString("N"));

        try
        {
            Directory.CreateDirectory(tempRoot);
            await File.WriteAllTextAsync(
                    Path.Combine(tempRoot, "report.txt"),
                    result.Report,
                    new UTF8Encoding(encoderShouldEmitUTF8Identifier: false))
                .ConfigureAwait(false);

            CopyIfExists(AppLog.LogFile, Path.Combine(tempRoot, "app.log"));
            CopyIfExists(
                Path.Combine(AppPaths.LogsDirectory, "app.old.log"),
                Path.Combine(tempRoot, "app.old.log"));
            CopyIfExists(AppPaths.SettingsFile, Path.Combine(tempRoot, "settings.json"));

            if (result.ObsLogPaths.Count > 0)
            {
                string obsDirectory = Path.Combine(tempRoot, "obs-logs");
                Directory.CreateDirectory(obsDirectory);
                foreach (string obsLog in result.ObsLogPaths)
                {
                    CopyIfExists(obsLog, Path.Combine(obsDirectory, Path.GetFileName(obsLog)));
                }
            }

            if (File.Exists(zipPath))
            {
                File.Delete(zipPath);
            }

            ZipFile.CreateFromDirectory(
                tempRoot,
                zipPath,
                CompressionLevel.Optimal,
                includeBaseDirectory: false);
        }
        finally
        {
            try
            {
                if (Directory.Exists(tempRoot))
                {
                    Directory.Delete(tempRoot, recursive: true);
                }
            }
            catch
            {
                // The bundle is already written; temp cleanup is best effort.
            }
        }
    }

    private static DiagnosticsResult BuildReport()
    {
        bool elevated = WindowsProcessProbe.IsCurrentProcessElevated();
        string currentUser = WindowsProcessProbe.CurrentUserName;
        string appDirectory = AppContext.BaseDirectory.TrimEnd(
            Path.DirectorySeparatorChar,
            Path.AltDirectorySeparatorChar);
        string expectedFilter = Path.Combine(
            appDirectory,
            "VirtualCamera",
            "UnityCaptureFilter64.dll");

        VirtualCameraStatus status = VirtualCameraInstallation.GetStatus();
        bool filterExists = File.Exists(expectedFilter);
        bool registeredForCurrentInstall = VirtualCameraInstallation.IsRegisteredForCurrentInstall(
            expectedFilter);

        DirectShowVideoInventory inventory = DirectShowVideoDeviceInventory.GetInventory();
        int currentUserOrphans = inventory.Registrations.Count(
            r => r.IsOrphan && !r.IsMeerkat && r.Hive == "HKCU");
        int localMachineOrphans = inventory.Registrations.Count(
            r => r.IsOrphan && !r.IsMeerkat && r.Hive == "HKLM");
        bool meerkatVisible = inventory.WindowsDevices.Any(
            d => d.FriendlyName.Contains(
                     VirtualCameraInstallation.RecommendedFriendlyName,
                     StringComparison.OrdinalIgnoreCase) ||
                 string.Equals(
                     d.FilterClsid,
                     VirtualCameraInstallation.FilterClsid64,
                     StringComparison.OrdinalIgnoreCase));

        IReadOnlyList<WindowsProcessInfo> obsProcesses = WindowsProcessProbe.GetObsProcesses();
        string? obsExecutable = obsProcesses
            .Select(p => p.Path)
            .FirstOrDefault(p => !string.IsNullOrWhiteSpace(p));
        if (string.IsNullOrWhiteSpace(obsExecutable))
        {
            obsExecutable = WindowsProcessProbe.FindObsExecutable();
        }

        string? obsVersion = obsProcesses
            .Select(p => p.FileVersion)
            .FirstOrDefault(v => !string.IsNullOrWhiteSpace(v));
        if (string.IsNullOrWhiteSpace(obsVersion) && !string.IsNullOrWhiteSpace(obsExecutable))
        {
            try
            {
                obsVersion = FileVersionInfo.GetVersionInfo(obsExecutable).FileVersion;
            }
            catch
            {
                // OBS may not be present.
            }
        }

        string? obsOwner = obsProcesses
            .Select(p => p.Owner)
            .FirstOrDefault(o => !string.IsNullOrWhiteSpace(o));
        bool? obsSameUser = null;
        if (obsProcesses.Count > 0)
        {
            if (obsProcesses.Any(p => p.OwnerIsCurrentUser == false))
            {
                obsSameUser = false;
            }
            else if (obsProcesses.All(p => p.OwnerIsCurrentUser == true))
            {
                obsSameUser = true;
            }
        }

        bool? obsIs64Bit = null;
        if (obsProcesses.Count > 0)
        {
            if (obsProcesses.Any(p => p.Is64Bit == false))
            {
                obsIs64Bit = false;
            }
            else if (obsProcesses.Any(p => p.Is64Bit == true))
            {
                obsIs64Bit = true;
            }
        }

        bool? obsElevated = obsProcesses.Count > 0
            ? obsProcesses.Any(p => p.IsElevated == true)
            : null;

        List<string> obsLogs = FindObsLogPaths();
        List<(string Path, string[] RelevantLines)> obsLogExcerpts = ReadObsLogExcerpts(obsLogs);
        bool obsBlocked = obsLogExcerpts.Any(
            e => e.RelevantLines.Any(
                l => l.Contains("Blocked loading", StringComparison.OrdinalIgnoreCase)));
        bool obsEnumerationError = obsLogExcerpts.Any(
            e => e.RelevantLines.Any(
                l => l.Contains("Failed to enumerate", StringComparison.OrdinalIgnoreCase)));
        bool obsDshowFailure = obsLogExcerpts.Any(
            e => e.RelevantLines.Any(
                l => l.Contains("dshow", StringComparison.OrdinalIgnoreCase) &&
                     l.Contains("failed", StringComparison.OrdinalIgnoreCase)));
        bool obsReportedDeviceError = obsLogExcerpts.Any(
            e => e.RelevantLines.Any(
                l => l.Contains("video capture", StringComparison.OrdinalIgnoreCase) &&
                     l.Contains("failed", StringComparison.OrdinalIgnoreCase)));

        string? privacyAll = ReadCameraConsentValue(string.Empty);
        string? privacyDesktop = ReadCameraConsentValue("NonPackaged");
        bool oneDrivePath = ContainsOneDriveSegment(appDirectory);
        string appVersion = ReleaseVersion.Format(AppUpdateService.CurrentVersion);

        var findings = new List<string>();
        if (oneDrivePath)
        {
            findings.Add(
                "[WARN] The app is running from an OneDrive folder. The installer/local Programs folder is recommended so OBS can load the DirectShow filter.");
        }

        if (!filterExists)
        {
            findings.Add($"[FAIL] The virtual-camera filter is missing: {expectedFilter}");
        }

        if (!status.IsInstalled)
        {
            findings.Add(
                "[FAIL] Windows does not have an installed Meerkat EOS Virtual Camera registration in this user's HKCU.");
        }
        else if (!registeredForCurrentInstall)
        {
            findings.Add(
                $"[WARN] The virtual camera is registered to a different DLL or name. Current registration: {status.InstalledDllPath}");
        }
        else
        {
            findings.Add("[PASS] The app's per-user virtual-camera registration points at this installed app.");
        }

        if (!meerkatVisible)
        {
            findings.Add(
                "[FAIL] Windows DirectShow enumeration does not list Meerkat EOS Virtual Camera. The filter registration is present but Windows is not exposing it.");
        }
        else
        {
            findings.Add("[PASS] Windows DirectShow enumeration lists Meerkat EOS Virtual Camera.");
        }

        if (currentUserOrphans + localMachineOrphans > 0)
        {
            findings.Add(
                $"[WARN] {currentUserOrphans + localMachineOrphans} broken DirectShow video-device registration(s) have a missing filter DLL. Use Repair to remove them.");
        }

        if (obsProcesses.Count == 0)
        {
            findings.Add(
                "[INFO] OBS is not running, so its account/architecture/device list cannot be checked. Start OBS, open the Video Capture Device properties, then run diagnostics again.");
        }
        else
        {
            if (obsIs64Bit == false)
            {
                findings.Add("[FAIL] OBS is running as a 32-bit process. Use 64-bit OBS Studio.");
            }
            else if (obsIs64Bit == true)
            {
                findings.Add("[PASS] OBS is running 64-bit.");
            }

            if (obsSameUser == false)
            {
                findings.Add(
                    $"[FAIL] OBS is running as {obsOwner ?? "a different account"}, while Meerkat EOS is running as {currentUser}. The virtual camera is registered per Windows user and will not be visible in the other account's OBS.");
            }
            else if (obsSameUser == true)
            {
                findings.Add("[PASS] OBS and Meerkat EOS are running under the same Windows user.");
            }
            else
            {
                findings.Add("[WARN] The Windows account running OBS could not be verified.");
            }

            if (obsElevated == true)
            {
                findings.Add(
                    "[INFO] OBS is elevated. This is fine when it is the same Windows user as Meerkat EOS; a different administrator account is not.");
            }

            if (obsBlocked)
            {
                findings.Add("[FAIL] The OBS log contains a Blocked loading entry. OBS may be refusing to load the virtual-camera DLL.");
            }

            if (obsEnumerationError)
            {
                findings.Add("[FAIL] The OBS log reports that video-device enumeration failed.");
            }
            else if (obsDshowFailure || obsReportedDeviceError)
            {
                findings.Add(
                    "[WARN] The OBS log contains a DirectShow/video-capture failure. Review the log excerpt below; some DShow errors are non-fatal.");
            }
        }

        if (meerkatVisible && obsSameUser == true && obsIs64Bit == true && !obsBlocked)
        {
            findings.Add(
                "[INFO] Windows exposes the camera to OBS's account and architecture. If OBS still shows an empty Device list, the remaining issue is inside OBS; include the OBS log in a support bundle.");
        }

        var report = new StringBuilder();
        report.AppendLine("Meerkat EOS diagnostics");
        report.AppendLine($"Generated: {DateTimeOffset.Now:yyyy-MM-dd HH:mm:ss zzz}");
        report.AppendLine();
        report.AppendLine("KEY FINDINGS");
        report.AppendLine("------------");
        foreach (string finding in findings)
        {
            report.AppendLine(finding);
        }

        report.AppendLine();
        report.AppendLine("APPLICATION");
        report.AppendLine("-----------");
        report.AppendLine($"Version: {appVersion}");
        report.AppendLine($"Running from: {appDirectory}");
        report.AppendLine($"Current Windows user: {currentUser}");
        report.AppendLine($"Current process elevated: {YesNo(elevated)}");
        report.AppendLine($"Windows: {Environment.OSVersion.VersionString} ({RuntimeInformation.OSArchitecture})");
        report.AppendLine($"OneDrive path detected: {YesNo(oneDrivePath)}");
        report.AppendLine($"EDSDK directory: {Path.Combine(appDirectory, "EDSDK")}");

        report.AppendLine();
        report.AppendLine("VIRTUAL CAMERA");
        report.AppendLine("--------------");
        report.AppendLine($"Expected filter DLL: {expectedFilter}");
        report.AppendLine($"Expected filter exists: {YesNo(filterExists)}");
        report.AppendLine($"Registration status: installed={status.IsInstalled}; 64-bit={status.Is64Bit}; 32-bit={status.Is32Bit}");
        report.AppendLine($"Friendly name: {status.FriendlyName ?? "(none)"}");
        report.AppendLine($"Registered DLL: {status.InstalledDllPath ?? "(none)"}");
        report.AppendLine($"Registered DLL exists: {YesNo(status.InstalledDllPath is not null && File.Exists(status.InstalledDllPath))}");
        report.AppendLine($"Registration points at this install: {YesNo(registeredForCurrentInstall)}");
        report.AppendLine($"Windows DirectShow device count: {inventory.WindowsDevices.Count}");
        if (!string.IsNullOrWhiteSpace(inventory.EnumerationError))
        {
            report.AppendLine($"DirectShow enumeration error: {inventory.EnumerationError}");
        }

        report.AppendLine();
        report.AppendLine("DirectShow video devices (Windows enumeration)");
        if (inventory.WindowsDevices.Count == 0)
        {
            report.AppendLine("  (none)");
        }
        else
        {
            for (int index = 0; index < inventory.WindowsDevices.Count; index++)
            {
                DirectShowVideoDevice device = inventory.WindowsDevices[index];
                report.AppendLine($"  {index + 1}. {device.FriendlyName}");
                if (!string.IsNullOrWhiteSpace(device.FilterClsid))
                {
                    report.AppendLine($"     CLSID: {device.FilterClsid}");
                }

                if (!string.IsNullOrWhiteSpace(device.DevicePath))
                {
                    report.AppendLine($"     {device.DevicePath}");
                }
            }
        }

        report.AppendLine();
        report.AppendLine("DirectShow video-device registrations (raw category entries)");
        if (inventory.Registrations.Count == 0)
        {
            report.AppendLine("  (none)");
        }
        else
        {
            foreach (DirectShowDeviceRegistration registration in inventory.Registrations)
            {
                string marker = registration.IsOrphan ? "BROKEN" : "ok";
                report.AppendLine(
                    $"  [{registration.Hive}] {registration.FriendlyName ?? "(unnamed)"} | {marker} | CLSID={registration.FilterClsid ?? "(none)"} | server={registration.ServerPath ?? "(none)"}");
            }
        }

        report.AppendLine();
        report.AppendLine($"Broken entries: HKCU={currentUserOrphans}; HKLM={localMachineOrphans}");

        report.AppendLine();
        report.AppendLine("OBS");
        report.AppendLine("---");
        report.AppendLine($"OBS running: {YesNo(obsProcesses.Count > 0)}");
        report.AppendLine($"OBS executable: {obsExecutable ?? "(not found)"}");
        report.AppendLine($"OBS version: {obsVersion ?? "(unknown)"}");
        report.AppendLine($"OBS process count: {obsProcesses.Count}");
        report.AppendLine($"OBS 64-bit: {YesNoNullable(obsIs64Bit)}");
        report.AppendLine($"OBS Windows user: {obsOwner ?? "(unknown)"}");
        report.AppendLine($"OBS same Windows user as Meerkat EOS: {YesNoNullable(obsSameUser)}");
        report.AppendLine($"OBS elevated: {YesNoNullable(obsElevated)}");
        foreach (WindowsProcessInfo process in obsProcesses)
        {
            report.AppendLine(
                $"  {process.Name} pid={process.Id} version={process.FileVersion ?? "(unknown)"} 64bit={YesNoNullable(process.Is64Bit)} user={process.Owner ?? "(unknown)"} elevated={YesNoNullable(process.IsElevated)} path={process.Path ?? "(unknown)"}");
            if (!string.IsNullOrWhiteSpace(process.Error))
            {
                report.AppendLine($"    probe note: {process.Error}");
            }
        }

        report.AppendLine();
        report.AppendLine("OBS LOGS");
        report.AppendLine("--------");
        if (obsLogs.Count == 0)
        {
            report.AppendLine($"  No OBS logs found under {Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "obs-studio", "logs")}.");
        }
        else
        {
            foreach (string path in obsLogs)
            {
                report.AppendLine($"  {path}");
            }

            report.AppendLine();
            foreach ((string path, string[] lines) in obsLogExcerpts)
            {
                report.AppendLine($"Relevant lines from {Path.GetFileName(path)}:");
                if (lines.Length == 0)
                {
                    report.AppendLine("  (no DShow/video-device errors matched)");
                }
                else
                {
                    foreach (string line in lines)
                    {
                        report.AppendLine("  " + line);
                    }
                }
                report.AppendLine();
            }
        }

        report.AppendLine("CAMERA PRIVACY");
        report.AppendLine("--------------");
        report.AppendLine($"All apps camera access: {privacyAll ?? "(not set)"}");
        report.AppendLine($"Desktop apps camera access: {privacyDesktop ?? "(not set)"}");

        report.AppendLine();
        report.AppendLine("REPAIR NOTES");
        report.AppendLine("------------");
        report.AppendLine("- Repair re-registers the Meerkat filter and removes only broken DirectShow video-device category entries whose filter DLL is missing.");
        report.AppendLine("- Broken HKCU entries are repaired immediately. Broken HKLM entries trigger a UAC prompt for the elevated cleanup helper.");
        report.AppendLine("- Repair does not remove normal capture devices or the Meerkat registration.");
        report.AppendLine("- After repair, fully close and reopen OBS before checking the Device list.");
        report.AppendLine($"- System-wide entries require administrator rights: {YesNo(elevated)}");

        return new DiagnosticsResult(
            report.ToString(),
            inventory,
            elevated,
            currentUserOrphans,
            localMachineOrphans,
            obsProcesses,
            obsLogs,
            meerkatVisible);
    }

    private static List<string> FindObsLogPaths()
    {
        try
        {
            string directory = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                "obs-studio",
                "logs");
            if (!Directory.Exists(directory))
            {
                return new List<string>();
            }

            return Directory.EnumerateFiles(directory, "*.txt")
                .OrderByDescending(File.GetLastWriteTimeUtc)
                .Take(2)
                .ToList();
        }
        catch
        {
            return new List<string>();
        }
    }

    private static List<(string Path, string[] RelevantLines)> ReadObsLogExcerpts(IReadOnlyList<string> paths)
    {
        var result = new List<(string Path, string[] RelevantLines)>();
        foreach (string path in paths)
        {
            try
            {
                string[] allLines = ReadAllLinesShared(path);
                string[] relevant = allLines
                    .Where(line => ObsLogKeywords.Any(
                        keyword => line.Contains(keyword, StringComparison.OrdinalIgnoreCase)))
                    .TakeLast(80)
                    .ToArray();
                result.Add((path, relevant));
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                result.Add((path, new[] { $"(could not read OBS log: {ex.Message})" }));
            }
        }

        return result;
    }

    private static string[] ReadAllLinesShared(string path)
    {
        using var stream = new FileStream(
            path,
            FileMode.Open,
            FileAccess.Read,
            FileShare.ReadWrite | FileShare.Delete);
        using var reader = new StreamReader(stream, Encoding.UTF8, detectEncodingFromByteOrderMarks: true);
        var lines = new List<string>();
        string? line;
        while ((line = reader.ReadLine()) is not null)
        {
            lines.Add(line);
        }

        return lines.ToArray();
    }

    private static string? ReadCameraConsentValue(string suffix)
    {
        try
        {
            string path =
                @"Software\Microsoft\Windows\CurrentVersion\CapabilityAccessManager\ConsentStore\webcam";
            if (!string.IsNullOrWhiteSpace(suffix))
            {
                path += "\\" + suffix;
            }

            using RegistryKey? key = Registry.CurrentUser.OpenSubKey(path);
            return key?.GetValue("Value") as string;
        }
        catch
        {
            return null;
        }
    }

    private static bool ContainsOneDriveSegment(string path)
    {
        string normalized = "\\" + path.Trim('\\') + "\\";
        return normalized.Contains("\\OneDrive\\", StringComparison.OrdinalIgnoreCase) ||
               normalized.Contains("\\OneDrive - ", StringComparison.OrdinalIgnoreCase);
    }

    private static void CopyIfExists(string source, string destination)
    {
        if (!File.Exists(source))
        {
            return;
        }

        try
        {
            using var input = new FileStream(
                source,
                FileMode.Open,
                FileAccess.Read,
                FileShare.ReadWrite | FileShare.Delete);
            using var output = new FileStream(destination, FileMode.Create, FileAccess.Write, FileShare.None);
            input.CopyTo(output);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // A missing/in-use file should not prevent the rest of the bundle from being created.
        }
    }

    private static string YesNo(bool value) => value ? "yes" : "no";

    private static string YesNoNullable(bool? value) => value switch
    {
        true => "yes",
        false => "no",
        null => "unknown",
    };
}
