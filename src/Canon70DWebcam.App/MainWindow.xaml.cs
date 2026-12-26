using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Canon70DWebcam.App.Services;
using Canon70DWebcam.App.ViewModels;
using Canon70DWebcam.Core.Models;
using Canon70DWebcam.Core.Updates;
using Microsoft.Win32;

namespace Canon70DWebcam.App;

public partial class MainWindow : Window
{
    private const string EdsdkPortalUrl = "https://developers.canon-europe.com/developers";

    private readonly MainViewModel _viewModel;
    private WriteableBitmap? _previewBitmap;
    private bool _closingHandled;
    private bool _cleanupComplete;
    private bool _updateInProgress;

    public MainWindow()
    {
        InitializeComponent();

        // Keep the window inside the working area on smaller displays.
        Rect workArea = SystemParameters.WorkArea;
        Width = Math.Min(Width, Math.Max(MinWidth, workArea.Width - 32));
        Height = Math.Min(Height, Math.Max(MinHeight, workArea.Height - 32));

        _viewModel = new MainViewModel();
        DataContext = _viewModel;

        _viewModel.PreviewUpdated += OnPreviewUpdated;
        _viewModel.PreviewCleared += OnPreviewCleared;
        _viewModel.FatalError += OnFatalError;
    }

    private void MainWindow_SourceInitialized(object? sender, EventArgs e)
    {
        IntPtr handle = new WindowInteropHelper(this).Handle;
        ApplyDarkTitleBar(handle);
    }

    private async void MainWindow_Loaded(object? sender, RoutedEventArgs e)
    {
        string[] args = Environment.GetCommandLineArgs();
        bool demo = args.Any(a => a.Equals("--demo", StringComparison.OrdinalIgnoreCase));
        bool connect = args.Any(a => a.Equals("--connect", StringComparison.OrdinalIgnoreCase));
        bool diagnostics = args.Any(a => a.Equals("--diagnostics", StringComparison.OrdinalIgnoreCase));
        string? snapshotPath = GetArgumentValue(args, "--snapshot");
        string? tabText = GetArgumentValue(args, "--tab");

        if (demo)
        {
            _viewModel.SelectSource(CameraSourceKind.TestPattern);
        }

        if (int.TryParse(tabText, out int tabIndex))
        {
            ControlTabs.SelectedIndex = Math.Clamp(tabIndex, 0, ControlTabs.Items.Count - 1);
        }

        // Zero-setup registration: repair a missing/stale per-user registration before the
        // user reaches OBS. An explicit "Remove user registration" suppresses this.
        await _viewModel.EnsureVirtualCameraRegisteredAsync();

        if (connect)
        {
            string? error = await _viewModel.ToggleConnectionAsync();
            if (!string.IsNullOrWhiteSpace(error))
            {
                ShowError("Camera connection", error);
            }
        }

        if (!string.IsNullOrWhiteSpace(snapshotPath))
        {
            // Developer diagnostic: render the WPF visual tree itself rather than relying
            // on desktop capture, which can be blank in remote/virtual display sessions.
            await Task.Delay(2500);
            RenderSnapshot(snapshotPath);
            Close();
        }
        else if (diagnostics)
        {
            await Task.Delay(300);
            OpenDiagnostics();
        }
    }

    private static string? GetArgumentValue(string[] args, string name)
    {
        for (int i = 0; i < args.Length - 1; i++)
        {
            if (args[i].Equals(name, StringComparison.OrdinalIgnoreCase))
            {
                return args[i + 1];
            }
        }

        return null;
    }

    private void RenderSnapshot(string path)
    {
        UpdateLayout();

        if (Content is not FrameworkElement content)
        {
            return;
        }

        int width = Math.Max(1, (int)Math.Ceiling(content.ActualWidth));
        int height = Math.Max(1, (int)Math.Ceiling(content.ActualHeight));
        var bitmap = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(content);

        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));

        string? directory = System.IO.Path.GetDirectoryName(path);
        if (!string.IsNullOrWhiteSpace(directory))
        {
            System.IO.Directory.CreateDirectory(directory);
        }

        using FileStream stream = File.Create(path);
        encoder.Save(stream);
    }

    private async void ConnectButton_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            string? error = await _viewModel.ToggleConnectionAsync();
            if (!string.IsNullOrWhiteSpace(error))
            {
                ShowError("Camera connection", error);
            }
        }
        catch (Exception ex)
        {
            AppLog.WriteException("Connect button", ex);
            ShowError("Camera connection", ex.Message);
        }
    }

    private async void InstallVirtualCameraButton_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            VirtualCameraInstallResult result = await _viewModel.InstallVirtualCameraAsync();
            if (result.Error is not null)
            {
                ShowError("Virtual camera", result.Error);
                return;
            }

            if (result.Installed)
            {
                MessageBox.Show(
                    this,
                    $"The virtual camera is registered for this Windows user as “{_viewModel.VirtualCameraDeviceName}”.\n\n" +
                    $"In OBS, add a Video Capture Device and select that device. Set Resolution/FPS Type to Device Default for 960×720, or Custom with {_viewModel.ObsResolution} for the selected output; use FPS 30 and set the source transform to Fit to Screen. OBS scales it to your canvas.\n\n" +
                    "If OBS was already running when you installed it, restart OBS so the new device appears.",
                    "Virtual camera installed",
                    MessageBoxButton.OK,
                    MessageBoxImage.Information);
            }
        }
        catch (Exception ex)
        {
            AppLog.WriteException("Install virtual camera button", ex);
            ShowError("Virtual camera", ex.Message);
        }
    }

    private void UninstallVirtualCameraButton_Click(object sender, RoutedEventArgs e)
    {
        MessageBoxResult confirmation = MessageBox.Show(
            this,
            $"Remove the virtual-camera registration for this Windows user?\n\nOBS will no longer see “{_viewModel.VirtualCameraDeviceName}” after it restarts.",
            "Remove virtual camera",
            MessageBoxButton.YesNo,
            MessageBoxImage.Question);

        if (confirmation != MessageBoxResult.Yes)
        {
            return;
        }

        string? message = _viewModel.UninstallVirtualCamera();
        if (!string.IsNullOrWhiteSpace(message))
        {
            ShowError("Virtual camera", message);
        }
    }

    private void GetEdsdkButton_Click(object sender, RoutedEventArgs e)
    {
        OpenUrl(EdsdkPortalUrl);
    }

    private void OpenEdsdkFolderButton_Click(object sender, RoutedEventArgs e)
    {
        string folder = Path.Combine(AppContext.BaseDirectory, "EDSDK");
        try
        {
            Directory.CreateDirectory(folder);
            OpenFolder(folder);
        }
        catch (Exception ex)
        {
            AppLog.WriteException("Open EDSDK folder", ex);
            ShowError("EDSDK folder", $"Could not open {folder}: {ex.Message}");
        }
    }

    private void LocateEdsdkButton_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFolderDialog
        {
            Title = "Select the folder that contains EDSDK.dll",
            Multiselect = false,
        };

        if (dialog.ShowDialog(this) != true)
        {
            return;
        }

        string? error = _viewModel.SetEdsdkDirectory(dialog.FolderName);
        if (!string.IsNullOrWhiteSpace(error))
        {
            ShowError("EDSDK folder", error);
        }
    }

    private async void AfOnButton_Click(object sender, RoutedEventArgs e)
    {
        await _viewModel.AutoFocusAsync();
    }

    private async void FocusButton_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: string tag } || !Enum.TryParse(tag, out FocusStep step))
        {
            return;
        }

        await _viewModel.FocusAsync(step);
    }

    private async void CheckForUpdatesButton_Click(object sender, RoutedEventArgs e)
    {
        if (_updateInProgress)
        {
            return;
        }

        _updateInProgress = true;
        bool launched = false;
        CheckForUpdatesButton.IsEnabled = false;

        try
        {
            CheckForUpdatesButton.Content = "Checking…";
            _viewModel.SetStatusMessage("Checking GitHub for updates…");

            UpdateCheckResult check = await AppUpdateService.CheckAsync();
            if (!check.IsUpdateAvailable)
            {
                CheckForUpdatesButton.Content = "Check for updates";
                string current = ReleaseVersion.Format(check.CurrentVersion);
                _viewModel.SetStatusMessage($"Meerkat EOS is up to date ({current}).", StatusSeverity.Success);
                MessageBox.Show(
                    this,
                    $"You are running the latest version of Meerkat EOS ({current}).",
                    "Meerkat EOS updates",
                    MessageBoxButton.OK,
                    MessageBoxImage.Information);
                return;
            }

            AppReleaseInfo release = check.Release!;
            string latest = ReleaseVersion.Format(release.Version);
            string installed = ReleaseVersion.Format(check.CurrentVersion);
            MessageBoxResult answer = MessageBox.Show(
                this,
                $"Meerkat EOS {latest} is available (you have {installed}).\n\n" +
                "Download and install it now? Meerkat EOS will close and restart.",
                "Update available",
                MessageBoxButton.YesNo,
                MessageBoxImage.Question);

            if (answer != MessageBoxResult.Yes)
            {
                _viewModel.SetStatusMessage($"Update to Meerkat EOS {latest} was postponed.");
                return;
            }

            CheckForUpdatesButton.Content = "Downloading…";
            _viewModel.SetStatusMessage($"Downloading Meerkat EOS {latest}…");
            var progress = new Progress<double?>(
                percent =>
                {
                    if (percent is double value)
                    {
                        int wholePercent = (int)Math.Clamp(value, 0, 100);
                        CheckForUpdatesButton.Content = $"Updating {wholePercent}%";
                        _viewModel.SetStatusMessage($"Downloading Meerkat EOS {latest}… {wholePercent}%");
                    }
                });

            PreparedUpdate prepared = await AppUpdateService.PrepareAsync(release, progress);
            CheckForUpdatesButton.Content = "Restarting…";
            _viewModel.SetStatusMessage($"Update {latest} is ready. Restarting Meerkat EOS…", StatusSeverity.Success);
            AppUpdateService.LaunchUpdate(prepared);
            launched = true;
            Application.Current.Shutdown();
        }
        catch (Exception ex)
        {
            AppLog.WriteException("Check for updates", ex);
            _viewModel.SetStatusMessage("Update failed. See the details in the dialog.", StatusSeverity.Error);
            MessageBox.Show(
                this,
                $"The update could not be completed:\n\n{ex.Message}\n\n" +
                $"You can also download the latest release from:\n{AppUpdateService.ReleasesPageUrl}",
                "Meerkat EOS update",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
        }
        finally
        {
            _updateInProgress = false;
            if (!launched)
            {
                CheckForUpdatesButton.Content = "Check for updates";
                CheckForUpdatesButton.IsEnabled = true;
            }
        }
    }

    private void OpenLogsButton_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            Directory.CreateDirectory(AppPaths.LogsDirectory);
            OpenFolder(AppPaths.LogsDirectory);
        }
        catch (Exception ex)
        {
            ShowError("Logs", $"Could not open the log folder: {ex.Message}");
        }
    }

    private void CopyObsResolutionButton_Click(object sender, RoutedEventArgs e)
    {
        string resolution = _viewModel.ObsResolution;
        if (string.IsNullOrWhiteSpace(resolution))
        {
            return;
        }

        try
        {
            Clipboard.SetText(resolution);
            _viewModel.SetStatusMessage(
                $"Copied {resolution} for OBS's Custom resolution field.",
                StatusSeverity.Success);
        }
        catch (Exception ex)
        {
            AppLog.WriteException("Copy OBS resolution", ex);
            ShowError("Copy OBS resolution", $"Could not copy the OBS resolution: {ex.Message}");
        }
    }

    private void DiagnosticsButton_Click(object sender, RoutedEventArgs e)
    {
        AppLog.Write("Diagnostics", "Diagnostics button clicked.");
        OpenDiagnostics();
    }

    private void OpenDiagnostics()
    {
        try
        {
            AppLog.Write("Diagnostics", "Opening diagnostics window.");
            var diagnostics = new DiagnosticsWindow(_viewModel)
            {
                Owner = this,
            };
            diagnostics.ShowDialog();
            AppLog.Write("Diagnostics", "Diagnostics window closed.");
            _viewModel.RefreshVirtualCameraStatus();
        }
        catch (Exception ex)
        {
            AppLog.WriteException("Open diagnostics", ex);
            ShowError("Diagnostics", $"Could not open diagnostics: {ex.Message}");
        }
    }

    private void OnPreviewUpdated(object? sender, PreviewFrameEventArgs e)
    {
        if (_cleanupComplete)
        {
            return;
        }

        if (_previewBitmap is null ||
            _previewBitmap.PixelWidth != e.Width ||
            _previewBitmap.PixelHeight != e.Height)
        {
            _previewBitmap = new WriteableBitmap(e.Width, e.Height, 96, 96, PixelFormats.Bgra32, null);
            PreviewImage.Source = _previewBitmap;
        }

        _previewBitmap.WritePixels(
            new Int32Rect(0, 0, e.Width, e.Height),
            e.Pixels,
            e.Width * 4,
            0);
    }

    private void OnPreviewCleared(object? sender, EventArgs e)
    {
        if (_cleanupComplete)
        {
            return;
        }

        PreviewImage.Source = null;
        _previewBitmap = null;
    }

    private void OnFatalError(object? sender, string message)
    {
        if (_cleanupComplete)
        {
            return;
        }

        Dispatcher.BeginInvoke(new Action(() =>
        {
            if (_cleanupComplete || _closingHandled)
            {
                return;
            }

            ShowError(
                "Live view stopped",
                $"{message}\n\nThe preview has been stopped. Check the camera's mode dial/Live View state and close EOS Utility, then reconnect.");
        }));
    }

    private async void MainWindow_Closing(object? sender, CancelEventArgs e)
    {
        if (_cleanupComplete)
        {
            return;
        }

        e.Cancel = true;
        if (_closingHandled)
        {
            return;
        }

        _closingHandled = true;

        _viewModel.PreviewUpdated -= OnPreviewUpdated;
        _viewModel.PreviewCleared -= OnPreviewCleared;
        _viewModel.FatalError -= OnFatalError;

        try
        {
            await _viewModel.DisposeAsync();
        }
        catch (Exception ex)
        {
            AppLog.WriteException("Shutdown", ex);
        }
        finally
        {
            _cleanupComplete = true;

            // Let the original Closing event return before issuing the final Close.
            // DisposeAsync can complete synchronously, and calling Close re-entrantly
            // while the window is still in its closing event throws InvalidOperationException.
            await Task.Yield();
            Close();
        }
    }

    private void ShowError(string title, string message)
    {
        if (_cleanupComplete)
        {
            return;
        }

        MessageBox.Show(this, message, title, MessageBoxButton.OK, MessageBoxImage.Warning);
    }

    private static void OpenFolder(string folder)
    {
        Process.Start(new ProcessStartInfo
        {
            FileName = folder,
            UseShellExecute = true,
        });
    }

    private static void OpenUrl(string url)
    {
        try
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = url,
                UseShellExecute = true,
            });
        }
        catch (Exception ex)
        {
            AppLog.WriteException("Open URL", ex);
        }
    }

    private static void ApplyDarkTitleBar(IntPtr handle)
    {
        const int DwmwaUseImmersiveDarkMode = 20;
        const int DwmwaBorderColor = 34;
        const int DwmwaCaptionColor = 35;
        const int DwmwaTextColor = 36;

        try
        {
            int enabled = 1;
            _ = DwmSetWindowAttribute(handle, DwmwaUseImmersiveDarkMode, ref enabled, sizeof(int));

            int caption = ToColorRef(0x0E, 0x12, 0x17);
            int border = ToColorRef(0x2A, 0x36, 0x45);
            int text = ToColorRef(0xE9, 0xED, 0xF2);

            _ = DwmSetWindowAttribute(handle, DwmwaCaptionColor, ref caption, sizeof(int));
            _ = DwmSetWindowAttribute(handle, DwmwaBorderColor, ref border, sizeof(int));
            _ = DwmSetWindowAttribute(handle, DwmwaTextColor, ref text, sizeof(int));
        }
        catch
        {
            // Custom title-bar colours are cosmetic and require Windows 11.
        }
    }

    private static int ToColorRef(byte red, byte green, byte blue) =>
        red | (green << 8) | (blue << 16);

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr windowHandle, int attribute, ref int value, int valueSize);
}
