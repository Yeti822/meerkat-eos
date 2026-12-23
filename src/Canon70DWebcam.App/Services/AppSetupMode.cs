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
