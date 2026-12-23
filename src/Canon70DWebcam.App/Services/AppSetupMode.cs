using System.IO;
using Canon70DWebcam.Core.VirtualCamera;

namespace Canon70DWebcam.App.Services;

/// <summary>
/// Non-interactive modes used by the Windows installer to register or remove the
/// per-user DirectShow virtual camera while placing the app in a stable local folder.
/// </summary>
internal static class AppSetupMode
{
    public static bool TryRun(string[] args, out int exitCode)
    {
        if (HasArgument(args, "--register-virtual-camera"))
        {
            exitCode = RegisterVirtualCamera();
            return true;
        }

        if (HasArgument(args, "--unregister-virtual-camera"))
        {
            exitCode = UnregisterVirtualCamera();
            return true;
        }

        if (HasArgument(args, "--clean-orphaned-video-devices"))
        {
            exitCode = CleanOrphanedVideoDevices();
            return true;
        }

        if (HasArgument(args, "--diagnostics-report"))
        {
            exitCode = WriteDiagnosticsReport(GetArgumentValue(args, "--diagnostics-report"));
            return true;
        }

        if (HasArgument(args, "--diagnostics-bundle"))
        {
            exitCode = WriteDiagnosticsBundle(GetArgumentValue(args, "--diagnostics-bundle"));
            return true;
        }

        exitCode = 0;
        return false;
    }

    private static int RegisterVirtualCamera()
    {
        try
        {
            string filterDll = Path.Combine(
                AppContext.BaseDirectory,
                "VirtualCamera",
                "UnityCaptureFilter64.dll");

            string? error = VirtualCameraInstallation.InstallForCurrentUser(filterDll);
            if (error is not null)
            {
                AppLog.Write("VirtualCamera", $"Setup registration failed: {error}");
                return 1;
            }

            AppSettings settings = AppSettings.Load();
            if (settings.VirtualCameraAutoRegistrationDisabled)
            {
                // Installing the app explicitly re-enables startup auto-registration.
                settings.VirtualCameraAutoRegistrationDisabled = false;
                settings.Save();
            }

            AppLog.Write(
                "VirtualCamera",
                $"Registered virtual camera from installer. Device={VirtualCameraInstallation.RecommendedFriendlyName}; DLL={filterDll}.");
            return 0;
        }
        catch (Exception ex)
        {
            AppLog.WriteException("Setup register virtual camera", ex);
            return 1;
        }
    }

    private static int UnregisterVirtualCamera()
    {
        try
        {
            VirtualCameraInstallation.UninstallForCurrentUser();
            AppLog.Write("VirtualCamera", "Removed per-user virtual-camera registration during uninstall.");
            return 0;
        }
        catch (Exception ex)
        {
            AppLog.WriteException("Setup unregister virtual camera", ex);
            return 1;
        }
    }

    private static int CleanOrphanedVideoDevices()
    {
        try
        {
            bool elevated = WindowsProcessProbe.IsCurrentProcessElevated();
            DirectShowCleanupResult result = DirectShowVideoDeviceInventory.RemoveOrphaned(
                includeSystemWide: elevated,
                isElevated: elevated);

            AppLog.Write(
                "DirectShow repair",
                $"Removed broken video-device entries: HKCU={result.RemovedCurrentUser}; HKLM={result.RemovedLocalMachine}; requires-admin={result.RequiresAdministrator.Count}; failures={result.Failures.Count}.");

            if (result.Failures.Count > 0)
            {
                foreach (string failure in result.Failures)
                {
                    AppLog.Write("DirectShow repair", "Failure: " + failure);
                }
            }

            if (result.RequiresAdministrator.Count > 0 && !elevated)
            {
                foreach (string entry in result.RequiresAdministrator)
                {
                    AppLog.Write("DirectShow repair", "Requires administrator: " + entry);
                }
            }

            return result.Failures.Count == 0 &&
                   (elevated || result.RequiresAdministrator.Count == 0)
                ? 0
                : 1;
        }
        catch (Exception ex)
        {
            AppLog.WriteException("DirectShow repair", ex);
            return 1;
        }
    }

    private static int WriteDiagnosticsReport(string? requestedPath)
    {
        try
        {
            string path = string.IsNullOrWhiteSpace(requestedPath)
                ? Path.Combine(
                    AppPaths.DiagnosticsDirectory,
                    DiagnosticsService.DefaultReportName())
                : requestedPath;

            string? directory = Path.GetDirectoryName(path);
            if (!string.IsNullOrWhiteSpace(directory))
            {
                Directory.CreateDirectory(directory);
            }

            DiagnosticsResult result = DiagnosticsService.BuildReportAsync().GetAwaiter().GetResult();
            File.WriteAllText(path, result.Report);
            AppLog.Write("Diagnostics", $"Wrote diagnostics report to {Path.GetFullPath(path)}.");
            return 0;
        }
        catch (Exception ex)
        {
            AppLog.WriteException("Diagnostics", ex);
            return 1;
        }
    }

    private static int WriteDiagnosticsBundle(string? requestedPath)
    {
        try
        {
            string path = string.IsNullOrWhiteSpace(requestedPath)
                ? Path.Combine(AppPaths.DiagnosticsDirectory, DiagnosticsService.DefaultBundleName())
                : requestedPath;

            // Run the whole bundle write off the UI thread. Awaiting from this WPF
            // startup handler and blocking with GetResult() would otherwise deadlock
            // when the async file write tries to resume on the dispatcher thread.
            Task.Run(
                    async () =>
                    {
                        DiagnosticsResult result = await DiagnosticsService.BuildReportAsync();
                        await DiagnosticsService.SaveSupportBundleAsync(result, path);
                    })
                .GetAwaiter()
                .GetResult();

            AppLog.Write("Diagnostics", $"Wrote support bundle to {Path.GetFullPath(path)}.");
            return 0;
        }
        catch (Exception ex)
        {
            AppLog.WriteException("Diagnostics bundle", ex);
            return 1;
        }
    }

    private static string? GetArgumentValue(string[] args, string name)
    {
        for (int i = 0; i < args.Length - 1; i++)
        {
            if (string.Equals(args[i], name, StringComparison.OrdinalIgnoreCase))
            {
                return args[i + 1];
            }
        }

        return null;
    }

    private static bool HasArgument(string[] args, string name)
    {
        foreach (string arg in args)
        {
            if (string.Equals(arg, name, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }
}
