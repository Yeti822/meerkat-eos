using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using Canon70DWebcam.App.Services;
using Canon70DWebcam.App.ViewModels;
using Canon70DWebcam.Core.VirtualCamera;
using Microsoft.Win32;

namespace Canon70DWebcam.App;

public partial class DiagnosticsWindow : Window
{
    private readonly MainViewModel _viewModel;
    private bool _busy;
    private DiagnosticsResult? _result;

    public DiagnosticsWindow(MainViewModel viewModel)
    {
        InitializeComponent();
        _viewModel = viewModel;
    }

    private async void Window_Loaded(object sender, RoutedEventArgs e)
    {
        await RefreshAsync();
    }

    private void Window_SourceInitialized(object? sender, EventArgs e)
    {
        ApplyDarkTitleBar(new WindowInteropHelper(this).Handle);
    }

    private async void RunDiagnosticsButton_Click(object sender, RoutedEventArgs e)
    {
        if (_busy)
        {
            return;
        }

        await RefreshAsync();
    }

    private async Task RefreshAsync()
    {
        SetBusy(true, "Running diagnostics…");
        try
        {
            DiagnosticsResult result = await DiagnosticsService.BuildReportAsync();
            _result = result;
            ReportBox.Text = result.Report;
            ReportBox.ScrollToHome();
            PrivilegeText.Text = result.IsElevated ? "Running as administrator" : "Standard user";
            SaveBundleButton.IsEnabled = true;
            CopyReportButton.IsEnabled = true;

            int broken = result.CurrentUserOrphanCount + result.LocalMachineOrphanCount;
            StatusText.Text = broken > 0
                ? $"Diagnostics complete — {broken} broken video-device registration(s) found."
                : "Diagnostics complete — no broken video-device registrations found.";
        }
        catch (Exception ex)
        {
            AppLog.WriteException("Diagnostics", ex);
            ReportBox.Text =
                "The diagnostic report could not be built." + Environment.NewLine +
                Environment.NewLine +
                ex;
            StatusText.Text = "Diagnostics failed. See the report for details.";
            SaveBundleButton.IsEnabled = false;
            CopyReportButton.IsEnabled = true;
        }
        finally
        {
            SetBusy(false, null);
        }
    }

    private async void RepairButton_Click(object sender, RoutedEventArgs e)
    {
        if (_busy)
        {
            return;
        }

        MessageBoxResult confirmation = MessageBox.Show(
            this,
            "Repair will:\n\n" +
            "• Re-register Meerkat EOS Virtual Camera for this Windows user.\n" +
            "• Remove broken DirectShow video-device registrations whose filter DLL is missing.\n\n" +
            "It will not remove normal cameras or your settings. System-wide broken entries may require a UAC prompt. OBS should be fully restarted afterward.\n\n" +
            "Continue?",
            "Repair Meerkat EOS",
            MessageBoxButton.YesNo,
            MessageBoxImage.Question);
        if (confirmation != MessageBoxResult.Yes)
        {
            return;
        }

        SetBusy(true, "Repairing…");
        bool uacCanceled = false;
        bool uacFailed = false;
        string? registrationError = null;

        try
        {
            int brokenBefore = _result?.CurrentUserOrphanCount + _result?.LocalMachineOrphanCount ?? 0;

            VirtualCameraInstallResult install = await _viewModel.InstallVirtualCameraAsync();
            registrationError = install.Error;

            DirectShowVideoInventory before = await Task.Run(
                () => DirectShowVideoDeviceInventory.GetInventory());
            bool hasMachineWideOrphans = before.Registrations.Any(
                r => r.IsOrphan && !r.IsMeerkat && r.Hive == "HKLM");
            bool elevated = WindowsProcessProbe.IsCurrentProcessElevated();

            if (hasMachineWideOrphans && !elevated)
            {
                await Task.Run(
                    () => DirectShowVideoDeviceInventory.RemoveOrphaned(
                        includeSystemWide: false,
                        isElevated: false));

                MessageBoxResult elevationAnswer = MessageBox.Show(
                    this,
                    "The broken video-device entries include system-wide entries under HKLM.\n\n" +
                    "Repair can remove them now with one administrator prompt. If you cancel, the per-user broken entries will still be removed, but the system-wide entries will remain.\n\n" +
                    "Continue with the administrator prompt?",
                    "Remove system-wide broken video devices",
                    MessageBoxButton.YesNo,
                    MessageBoxImage.Question);

                if (elevationAnswer == MessageBoxResult.Yes)
                {
                    int helperExitCode = await Task.Run(LaunchElevatedCleanupHelper);
                    if (helperExitCode == -1223)
                    {
                        uacCanceled = true;
                    }
                    else if (helperExitCode != 0)
                    {
                        uacFailed = true;
                    }
                }
                else
                {
                    uacCanceled = true;
                }
            }
            else
            {
                await Task.Run(
                    () => DirectShowVideoDeviceInventory.RemoveOrphaned(
                        includeSystemWide: true,
                        isElevated: elevated));
            }

            DiagnosticsResult result = await DiagnosticsService.BuildReportAsync();
            _result = result;
            ReportBox.Text = result.Report;
            ReportBox.ScrollToHome();
            PrivilegeText.Text = result.IsElevated ? "Running as administrator" : "Standard user";
            SaveBundleButton.IsEnabled = true;
            CopyReportButton.IsEnabled = true;

            int brokenAfter = result.CurrentUserOrphanCount + result.LocalMachineOrphanCount;
            StatusText.Text = $"Repair complete — {brokenAfter} broken video-device registration(s) remain.";

            var summary = new System.Text.StringBuilder();
            summary.AppendLine("Repair finished.");
            summary.AppendLine();
            summary.AppendLine(registrationError is null
                ? "The virtual camera is re-registered for this Windows user."
                : "The virtual camera registration reported an error: " + registrationError);
            summary.AppendLine($"Broken video-device registrations: {brokenBefore} before, {brokenAfter} after.");

            if (uacCanceled)
            {
                summary.AppendLine();
                summary.AppendLine("The administrator step was canceled, so any system-wide broken entries were not removed.");
            }
            else if (uacFailed)
            {
                summary.AppendLine();
                summary.AppendLine("The elevated cleanup helper did not finish successfully. Run Meerkat EOS as administrator and try again.");
            }

            summary.AppendLine();
            summary.AppendLine("Fully close and reopen OBS, then check the Video Capture Device list.");
            MessageBox.Show(
                this,
                summary.ToString(),
                "Meerkat EOS repair",
                MessageBoxButton.OK,
                brokenAfter > 0 ? MessageBoxImage.Warning : MessageBoxImage.Information);
        }
        catch (Exception ex)
        {
            AppLog.WriteException("Diagnostics repair", ex);
            MessageBox.Show(
                this,
                "The repair could not be completed:\n\n" + ex.Message,
                "Meerkat EOS repair",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
        }
        finally
        {
            SetBusy(false, null);
        }
    }

    private static int LaunchElevatedCleanupHelper()
    {
        string? executable = Environment.ProcessPath;
        if (string.IsNullOrWhiteSpace(executable))
        {
            try
            {
                executable = Process.GetCurrentProcess().MainModule?.FileName;
            }
            catch
            {
                executable = null;
            }
        }

        if (string.IsNullOrWhiteSpace(executable))
        {
            return -2;
        }

        try
        {
            var startInfo = new ProcessStartInfo
            {
                FileName = executable,
                Arguments = "--clean-orphaned-video-devices",
                WorkingDirectory = AppContext.BaseDirectory,
                UseShellExecute = true,
                Verb = "runas",
                WindowStyle = ProcessWindowStyle.Hidden,
            };

            using Process? helper = Process.Start(startInfo);
            if (helper is null)
            {
                return -3;
            }

            if (!helper.WaitForExit(120000))
            {
                try
                {
                    helper.Kill(entireProcessTree: true);
                }
                catch
                {
                    // Best effort.
                }

                return -4;
            }

            return helper.ExitCode;
        }
        catch (Win32Exception ex) when (ex.NativeErrorCode == 1223)
        {
            return -1223;
        }
        catch (Exception ex)
        {
            AppLog.WriteException("Diagnostics elevated cleanup", ex);
            return -5;
        }
    }

    private void CopyReportButton_Click(object sender, RoutedEventArgs e)
    {
        if (string.IsNullOrWhiteSpace(ReportBox.Text))
        {
            return;
        }

        try
        {
            Clipboard.SetText(ReportBox.Text);
            StatusText.Text = "Diagnostic report copied to the clipboard.";
        }
        catch (Exception ex)
        {
            StatusText.Text = "Could not copy the report: " + ex.Message;
        }
    }

    private async void SaveBundleButton_Click(object sender, RoutedEventArgs e)
    {
        if (_busy || _result is null)
        {
            return;
        }

        try
        {
            Directory.CreateDirectory(AppPaths.DiagnosticsDirectory);
        }
        catch
        {
            // SaveFileDialog can still choose another directory.
        }

        var dialog = new SaveFileDialog
        {
            Title = "Save Meerkat EOS support bundle",
            Filter = "ZIP archive (*.zip)|*.zip",
            FileName = DiagnosticsService.DefaultBundleName(),
            DefaultExt = ".zip",
            AddExtension = true,
            OverwritePrompt = true,
            InitialDirectory = AppPaths.DiagnosticsDirectory,
        };

        if (dialog.ShowDialog(this) != true)
        {
            return;
        }

        SetBusy(true, "Saving support bundle…");
        try
        {
            await DiagnosticsService.SaveSupportBundleAsync(_result, dialog.FileName);
            StatusText.Text = "Support bundle saved.";
            MessageBox.Show(
                this,
                "Support bundle saved to:\n\n" + Path.GetFullPath(dialog.FileName) +
                "\n\nThe ZIP contains the diagnostics report, app log, settings, and recent OBS logs. Send it for support.",
                "Meerkat EOS support bundle",
                MessageBoxButton.OK,
                MessageBoxImage.Information);
        }
        catch (Exception ex)
        {
            AppLog.WriteException("Diagnostics support bundle", ex);
            MessageBox.Show(
                this,
                "The support bundle could not be saved:\n\n" + ex.Message,
                "Meerkat EOS support bundle",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
        }
        finally
        {
            SetBusy(false, null);
        }
    }

    private void CloseButton_Click(object sender, RoutedEventArgs e)
    {
        Close();
    }

    private void SetBusy(bool busy, string? status)
    {
        _busy = busy;
        RunDiagnosticsButton.IsEnabled = !busy;
        RepairButton.IsEnabled = !busy;
        CopyReportButton.IsEnabled = !busy && !string.IsNullOrWhiteSpace(ReportBox.Text);
        SaveBundleButton.IsEnabled = !busy && _result is not null;
        CloseButton.IsEnabled = !busy;
        if (status is not null)
        {
            StatusText.Text = status;
        }

        Mouse.OverrideCursor = busy ? Cursors.Wait : null;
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
            // Cosmetic only.
        }
    }

    private static int ToColorRef(byte red, byte green, byte blue) =>
        red | (green << 8) | (blue << 16);

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr windowHandle, int attribute, ref int value, int valueSize);
}
