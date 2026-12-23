using System.Threading;
using System.Windows;
using System.Windows.Threading;
using Canon70DWebcam.App.Services;

namespace Canon70DWebcam.App;

public partial class App : Application
{
    private Mutex? _instanceMutex;
    private bool _ownsInstanceMutex;

    public App()
    {
        DispatcherUnhandledException += OnDispatcherUnhandledException;
        AppDomain.CurrentDomain.UnhandledException += OnUnhandledException;
        TaskScheduler.UnobservedTaskException += OnUnobservedTaskException;
    }

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        // The updater runs from an extracted new version and performs the file swap before
        // the normal single-instance check/window startup.
        if (AppUpdateInstaller.TryHandleApplyUpdate(e.Args))
        {
            Shutdown();
            return;
        }

        if (AppSetupMode.TryRun(e.Args, out int setupExitCode))
        {
            Shutdown(setupExitCode);
            return;
        }

        AppUpdateInstaller.ScheduleCleanupFromCommandLine(e.Args);

        _instanceMutex = new Mutex(true, "MeerkatEOS.SingleInstance", out bool createdNew);
        _ownsInstanceMutex = createdNew;

        if (!createdNew)
        {
            MessageBox.Show(
                "Meerkat EOS is already running.\n\nOnly one instance can control the camera and its virtual camera at a time.",
                "Meerkat EOS",
                MessageBoxButton.OK,
                MessageBoxImage.Information);
            Shutdown();
            return;
        }

        var window = new MainWindow();
        MainWindow = window;
        window.Show();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        if (_ownsInstanceMutex && _instanceMutex is not null)
        {
            try
            {
                _instanceMutex.ReleaseMutex();
            }
            catch
            {
                // The process is exiting anyway.
            }

            _instanceMutex.Dispose();
            _instanceMutex = null;
        }

        base.OnExit(e);
    }

    private void OnDispatcherUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        AppLog.WriteException("Unhandled UI exception", e.Exception);

        try
        {
            MessageBox.Show(
                $"An unexpected error occurred:\n\n{e.Exception.Message}\n\n" +
                $"Details were written to:\n{AppLog.LogFile}",
                "Meerkat EOS",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
        }
        catch
        {
            // Ignore failures while reporting an error.
        }

        e.Handled = true;
    }

    private static void OnUnhandledException(object sender, UnhandledExceptionEventArgs e)
    {
        if (e.ExceptionObject is Exception exception)
        {
            AppLog.WriteException("Unhandled exception", exception);
        }
    }

    private static void OnUnobservedTaskException(object? sender, UnobservedTaskExceptionEventArgs e)
    {
        AppLog.WriteException("Unobserved task exception", e.Exception);
        e.SetObserved();
    }
}
