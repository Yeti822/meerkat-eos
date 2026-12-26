using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;
using Canon70DWebcam.App.Services;
using Canon70DWebcam.Core.Camera;
using Canon70DWebcam.Core.Imaging;
using Canon70DWebcam.Core.Interop;
using Canon70DWebcam.Core.Models;
using Canon70DWebcam.Core.VirtualCamera;

namespace Canon70DWebcam.App.ViewModels;

public sealed class MainViewModel : ObservableObject, IAsyncDisposable
{
    private static readonly Brush MutedBrush = MakeBrush(0x78, 0x86, 0x97);
    private static readonly Brush InfoBrush = MakeBrush(0xAE, 0xBA, 0xC9);
    private static readonly Brush AccentBrush = MakeBrush(0xFF, 0xB0, 0x00);
    private static readonly Brush SuccessBrush = MakeBrush(0x45, 0xD4, 0x83);
    private static readonly Brush WarningBrush = MakeBrush(0xF6, 0xC4, 0x53);
    private static readonly Brush ErrorBrush = MakeBrush(0xFF, 0x6B, 0x6B);

    private readonly AppSettings _settings;
    private readonly Dispatcher _dispatcher;
    private readonly DispatcherTimer _uiTimer;
    private readonly DispatcherTimer _pollTimer;
    private readonly SemaphoreSlim _lifecycleGate = new(1, 1);
    private readonly SemaphoreSlim _cameraOperations = new(1, 1);

    private ICameraSession? _session;
    private FrameEngine? _engine;
    private bool _isConnecting;
    private bool _isDisconnecting;
    private bool _isConnected;
    private bool _isInstallingVirtualCamera;
    private volatile bool _disposed;
    private bool _suppressSettings;
    private bool _pollInFlight;
    private bool _loggedPreviewResolution;
    private long _previewVersion = -1;
    private long _lastStatsTicks;
    private long _nextVirtualCameraProbe;
    private byte[] _previewBuffer = Array.Empty<byte>();
    private bool _hasPreview;

    private SourceOption _selectedSource;
    private OutputResolutionOption _selectedOutputResolution;
    private OutputScalingModeOption _selectedScalingMode;
    private long _nextPreviewUpdate;

    private EdsdkStatus _sdkStatus;
    private VirtualCameraStatus _virtualCameraStatus;

    private string _statusMessage = string.Empty;
    private Brush _statusBrush = InfoBrush;
    private readonly bool _logStats = Environment.GetCommandLineArgs().Any(
        a => string.Equals(a, "--stats", StringComparison.OrdinalIgnoreCase));
    private long _lastStatsLogTimestamp;

    private string _cameraHeaderText = "Not connected";
    private string _cameraDetailText = "Connect the EOS 70D over USB.";
    private string _aeModeName = "—";
    private Visibility _unsupportedCameraWarningVisibility = Visibility.Collapsed;
    private string _unsupportedCameraWarningText = string.Empty;

    private string _placeholderTitle = "Camera preview";
    private string _placeholderSubtitle = string.Empty;

    private string _liveSourceChipText = "No frames";
    private string _liveOutputChipText = "OUT 960×720";
    private string _liveFpsChipText = "0.0 fps";
    private string _outputInfoText = string.Empty;
    private Brush _captureDotBrush = MutedBrush;

    private string _virtualCameraStatusText = "Virtual camera not installed";
    private string _virtualCameraButtonText = "Install virtual camera";
    private Brush _virtualCameraDotBrush = MutedBrush;

    private IReadOnlyList<CameraOption> _apertureOptions = Array.Empty<CameraOption>();
    private IReadOnlyList<CameraOption> _shutterSpeedOptions = Array.Empty<CameraOption>();
    private IReadOnlyList<CameraOption> _isoOptions = Array.Empty<CameraOption>();
    private IReadOnlyList<CameraOption> _exposureCompensationOptions = Array.Empty<CameraOption>();
    private IReadOnlyList<CameraOption> _meteringModeOptions = Array.Empty<CameraOption>();
    private IReadOnlyList<CameraOption> _whiteBalanceOptions = Array.Empty<CameraOption>();
    private IReadOnlyList<CameraOption> _colorTemperatureOptions = Array.Empty<CameraOption>();
    private IReadOnlyList<CameraOption> _pictureStyleOptions = Array.Empty<CameraOption>();
    private IReadOnlyList<CameraOption> _afModeOptions = Array.Empty<CameraOption>();
    private IReadOnlyList<CameraOption> _liveViewAfModeOptions = Array.Empty<CameraOption>();

    private CameraOption? _selectedAperture;
    private CameraOption? _selectedShutterSpeed;
    private CameraOption? _selectedIso;
    private CameraOption? _selectedExposureCompensation;
    private CameraOption? _selectedMeteringMode;
    private CameraOption? _selectedWhiteBalance;
    private CameraOption? _selectedColorTemperature;
    private CameraOption? _selectedPictureStyle;
    private CameraOption? _selectedAfMode;
    private CameraOption? _selectedLiveViewAfMode;

    public MainViewModel()
    {
        _settings = AppSettings.Load();
        _dispatcher = Dispatcher.CurrentDispatcher;
        EdsdkRuntime.Configure(_settings.EdsdkDirectory);

        SourceOptions =
        [
            new SourceOption(CameraSourceKind.Canon70D, "Canon EOS 70D (USB)"),
            new SourceOption(CameraSourceKind.TestPattern, "Test pattern (demo)"),
        ];
        _selectedSource = SourceOptions[0];

        OutputResolutionOptions =
        [
            new OutputResolutionOption(960, 720, "960×720 (4:3 — OBS Device Default)"),
            new OutputResolutionOption(960, 540, "960×540 (16:9)"),
            new OutputResolutionOption(1280, 720, "1280×720 (16:9)"),
            new OutputResolutionOption(1920, 1080, "1920×1080 (16:9)"),
            new OutputResolutionOption(2560, 1440, "2560×1440 (16:9)"),
            new OutputResolutionOption(3840, 2160, "3840×2160 (16:9)"),
            new OutputResolutionOption(640, 360, "640×360 (16:9)"),
            new OutputResolutionOption(480, 270, "480×270 (16:9)"),
            new OutputResolutionOption(256, 144, "256×144 (16:9)"),
            new OutputResolutionOption(1440, 1080, "1440×1080 (4:3)"),
            new OutputResolutionOption(1920, 1440, "1920×1440 (4:3)"),
            new OutputResolutionOption(2880, 2160, "2880×2160 (4:3)"),
            new OutputResolutionOption(640, 480, "640×480 (4:3)"),
            new OutputResolutionOption(480, 360, "480×360 (4:3)"),
            new OutputResolutionOption(320, 240, "320×240 (4:3)"),
            new OutputResolutionOption(192, 144, "192×144 (4:3)"),
            new OutputResolutionOption(1280, 800, "1280×800 (16:10)"),
            new OutputResolutionOption(1680, 1050, "1680×1050 (16:10)"),
            new OutputResolutionOption(1920, 1200, "1920×1200 (16:10)"),
            new OutputResolutionOption(2560, 1600, "2560×1600 (16:10)"),
            new OutputResolutionOption(2880, 1800, "2880×1800 (16:10)"),
            new OutputResolutionOption(1440, 900, "1440×900 (16:10)"),
        ];
        _selectedOutputResolution = OutputResolutionOptions.FirstOrDefault(
            o => o.Width == _settings.ObsOutputWidth && o.Height == _settings.ObsOutputHeight)
            ?? OutputResolutionOptions[0];

        ScalingModeOptions =
        [
            new OutputScalingModeOption(OutputScalingMode.Fit, "Fit (letterbox / pillarbox)"),
            new OutputScalingModeOption(OutputScalingMode.Stretch, "Stretch (fill; changes aspect)"),
            new OutputScalingModeOption(OutputScalingMode.Crop, "Crop (fill; crops edges)"),
        ];
        _selectedScalingMode = ScalingModeOptions.FirstOrDefault(o => o.Mode == _settings.ObsOutputScaling)
            ?? ScalingModeOptions[0];

        _liveOutputChipText = $"OUT {_selectedOutputResolution.Width}×{_selectedOutputResolution.Height}";
        _sdkStatus = EdsdkRuntime.GetStatus();
        _virtualCameraStatus = VirtualCameraInstallation.GetStatus();

        _uiTimer = new DispatcherTimer(DispatcherPriority.Render, _dispatcher)
        {
            Interval = TimeSpan.FromMilliseconds(33),
        };
        _uiTimer.Tick += OnUiTimerTick;

        _pollTimer = new DispatcherTimer(DispatcherPriority.Background, _dispatcher)
        {
            Interval = TimeSpan.FromSeconds(2),
        };
        _pollTimer.Tick += OnPollTimerTick;

        _statusMessage = "Ready. Connect the Canon EOS 70D over USB.";
        _statusBrush = InfoBrush;

        UpdatePlaceholder();
        UpdateCameraUiForDisconnected();
        UpdateSettingAvailability();
        UpdateVirtualCameraStatusUi();
        _uiTimer.Start();

        AppLog.Write(
            "App",
            $"Started. EDSDK available={_sdkStatus.IsAvailable}; directory={_sdkStatus.Directory ?? "none"}; " +
            $"virtual camera installed={_virtualCameraStatus.IsInstalled}; device={_virtualCameraStatus.FriendlyName ?? "none"}.");
    }

    public IReadOnlyList<SourceOption> SourceOptions { get; }

    public SourceOption SelectedSource
    {
        get => _selectedSource;
        set
        {
            if (value is null)
            {
                return;
            }

            if (SetField(ref _selectedSource, value))
            {
                OnPropertyChanged(nameof(ConnectButtonText));
                OnPropertyChanged(nameof(CanConnect));
                UpdatePlaceholder();
            }
        }
    }

    public IReadOnlyList<OutputResolutionOption> OutputResolutionOptions { get; }

    public OutputResolutionOption SelectedOutputResolution
    {
        get => _selectedOutputResolution;
        set
        {
            if (value is null || !SetField(ref _selectedOutputResolution, value))
            {
                return;
            }

            OnPropertyChanged(nameof(ObsResolutionLabel));
            OnPropertyChanged(nameof(ObsResolution));
            OnPropertyChanged(nameof(VirtualCameraObsHint));
            ResetPreview();
            ApplyOutputSettings(save: true);
        }
    }

    public IReadOnlyList<OutputScalingModeOption> ScalingModeOptions { get; }

    public OutputScalingModeOption SelectedScalingMode
    {
        get => _selectedScalingMode;
        set
        {
            if (value is null || !SetField(ref _selectedScalingMode, value))
            {
                return;
            }

            ApplyOutputSettings(save: true);
        }
    }

    public bool IsConnected => _isConnected;

    public bool IsConnecting => _isConnecting;

    public bool IsDisconnecting => _isDisconnecting;

    public bool CanConnect => !_disposed && !_isConnecting && !_isDisconnecting;

    public bool CanRunLifecycleCommand => CanConnect;

    public bool SourceSelectionEnabled => !_isConnected && !_isConnecting && !_isDisconnecting;

    public bool CanControlCamera => _isConnected && !_isConnecting && !_isDisconnecting;

    public string ConnectButtonText
    {
        get
        {
            if (_isConnecting)
            {
                return "Connecting…";
            }

            if (_isDisconnecting)
            {
                return "Disconnecting…";
            }

            if (_isConnected)
            {
                return "Disconnect";
            }

            return _selectedSource.Kind == CameraSourceKind.TestPattern
                ? "Start test pattern"
                : "Connect camera";
        }
    }

    public Visibility SdkNoticeVisibility => _sdkStatus.IsAvailable ? Visibility.Collapsed : Visibility.Visible;

    public string SdkNoticeText =>
        "The bundled Canon EDSDK could not be loaded. Reinstall Meerkat EOS, or use Locate folder to choose a folder containing the Windows 64-bit EDSDK DLLs.";

    public string SdkNoticeTooltip => _sdkStatus.Error ?? "The bundled EDSDK.dll was not found next to the app or in its EDSDK folder.";

    public string SdkStatusLabel => _sdkStatus.IsAvailable ? "EDSDK: ready" : "EDSDK: missing";

    public string SdkPathDisplay => _sdkStatus.Directory ?? "Not found";

    public bool IsSdkAvailable => _sdkStatus.IsAvailable;

    public string CameraHeaderText => _cameraHeaderText;

    public string CameraDetailText => _cameraDetailText;

    public string AeModeName => _aeModeName;

    public Visibility UnsupportedCameraWarningVisibility => _unsupportedCameraWarningVisibility;

    public string UnsupportedCameraWarningText => _unsupportedCameraWarningText;

    public string StatusMessage => _statusMessage;

    public Brush StatusBrush => _statusBrush;

    public Visibility PreviewVisibility => _hasPreview ? Visibility.Visible : Visibility.Collapsed;

    public Visibility PreviewPlaceholderVisibility => _hasPreview ? Visibility.Collapsed : Visibility.Visible;

    public bool HasPreview => _hasPreview;

    public string PreviewPlaceholderTitle => _placeholderTitle;

    public string PreviewPlaceholderSubtitle => _placeholderSubtitle;

    public string LiveSourceChipText => _liveSourceChipText;

    public string LiveOutputChipText => _liveOutputChipText;

    public string LiveFpsChipText => _liveFpsChipText;

    public string OutputInfoText => _outputInfoText;

    public string ObsResolutionLabel =>
        $"{_selectedOutputResolution.Width}×{_selectedOutputResolution.Height}";

    public string ObsResolution =>
        $"{_selectedOutputResolution.Width}x{_selectedOutputResolution.Height}";

    public Brush CaptureDotBrush => _captureDotBrush;

    public string VirtualCameraStatusText => _virtualCameraStatusText;

    public string VirtualCameraButtonText => _virtualCameraButtonText;

    public Brush VirtualCameraDotBrush => _virtualCameraDotBrush;

    public string VirtualCameraDeviceName =>
        _virtualCameraStatus.FriendlyName ?? VirtualCameraInstallation.RecommendedFriendlyName;

    public string VirtualCameraObsHint
    {
        get
        {
            bool isObsDefault = _selectedOutputResolution.Width == OutputSettings.DefaultWidth &&
                                _selectedOutputResolution.Height == OutputSettings.DefaultHeight;
            string resolutionStep = isObsDefault
                ? "use Resolution/FPS Type “Device Default” (the filter defaults to 960×720) or Custom 960x720"
                : $"set Resolution/FPS Type to Custom and Resolution to {ObsResolution} (the filter default is only 960×720)";

            return $"In OBS: add a Video Capture Device and select “{VirtualCameraDeviceName}”; {resolutionStep}. Use FPS 30 and set the source transform to Fit to Screen. Changing the output here does not change OBS; match the source resolution.";
        }
    }

    public bool IsVirtualCameraInstalled => _virtualCameraStatus.IsInstalled;

    public bool CanInstallVirtualCamera => !_isInstallingVirtualCamera;

    public bool CanUninstallVirtualCamera =>
        _virtualCameraStatus.IsInstalled && !_isInstallingVirtualCamera;

    public Visibility VirtualCameraInstallButtonVisibility =>
        _virtualCameraStatus.IsInstalled ? Visibility.Collapsed : Visibility.Visible;

    public IReadOnlyList<CameraOption> ApertureOptions => _apertureOptions;

    public IReadOnlyList<CameraOption> ShutterSpeedOptions => _shutterSpeedOptions;

    public IReadOnlyList<CameraOption> IsoOptions => _isoOptions;

    public IReadOnlyList<CameraOption> ExposureCompensationOptions => _exposureCompensationOptions;

    public IReadOnlyList<CameraOption> MeteringModeOptions => _meteringModeOptions;

    public IReadOnlyList<CameraOption> WhiteBalanceOptions => _whiteBalanceOptions;

    public IReadOnlyList<CameraOption> ColorTemperatureOptions => _colorTemperatureOptions;

    public IReadOnlyList<CameraOption> PictureStyleOptions => _pictureStyleOptions;

    public IReadOnlyList<CameraOption> AfModeOptions => _afModeOptions;

    public IReadOnlyList<CameraOption> LiveViewAfModeOptions => _liveViewAfModeOptions;

    public CameraOption? SelectedAperture
    {
        get => _selectedAperture;
        set
        {
            if (SetField(ref _selectedAperture, value))
            {
                ApplySetting(CameraSetting.Aperture, value);
            }
        }
    }

    public CameraOption? SelectedShutterSpeed
    {
        get => _selectedShutterSpeed;
        set
        {
            if (SetField(ref _selectedShutterSpeed, value))
            {
                ApplySetting(CameraSetting.ShutterSpeed, value);
            }
        }
    }

    public CameraOption? SelectedIso
    {
        get => _selectedIso;
        set
        {
            if (SetField(ref _selectedIso, value))
            {
                ApplySetting(CameraSetting.Iso, value);
            }
        }
    }

    public CameraOption? SelectedExposureCompensation
    {
        get => _selectedExposureCompensation;
        set
        {
            if (SetField(ref _selectedExposureCompensation, value))
            {
                ApplySetting(CameraSetting.ExposureCompensation, value);
            }
        }
    }

    public CameraOption? SelectedMeteringMode
    {
        get => _selectedMeteringMode;
        set
        {
            if (SetField(ref _selectedMeteringMode, value))
            {
                ApplySetting(CameraSetting.MeteringMode, value);
            }
        }
    }

    public CameraOption? SelectedWhiteBalance
    {
        get => _selectedWhiteBalance;
        set
        {
            if (SetField(ref _selectedWhiteBalance, value))
            {
                ApplySetting(CameraSetting.WhiteBalance, value);
            }
        }
    }

    public CameraOption? SelectedColorTemperature
    {
        get => _selectedColorTemperature;
        set
        {
            if (SetField(ref _selectedColorTemperature, value))
            {
                ApplySetting(CameraSetting.ColorTemperature, value);
            }
        }
    }

    public CameraOption? SelectedPictureStyle
    {
        get => _selectedPictureStyle;
        set
        {
            if (SetField(ref _selectedPictureStyle, value))
            {
                ApplySetting(CameraSetting.PictureStyle, value);
            }
        }
    }

    public CameraOption? SelectedAfMode
    {
        get => _selectedAfMode;
        set
        {
            // kEdsPropID_AFMode is read-only in Canon's EDSDK. Keep this value for
            // display, but never attempt to write it to the camera.
            SetField(ref _selectedAfMode, value);
        }
    }

    public CameraOption? SelectedLiveViewAfMode
    {
        get => _selectedLiveViewAfMode;
        set
        {
            if (SetField(ref _selectedLiveViewAfMode, value))
            {
                ApplySetting(CameraSetting.LiveViewAfMode, value);
            }
        }
    }

    public bool CanSetAperture => CanSet(_selectedAperture, _apertureOptions);

    public bool CanSetShutterSpeed => CanSet(_selectedShutterSpeed, _shutterSpeedOptions);

    public bool CanSetIso => CanSet(_selectedIso, _isoOptions);

    public bool CanSetExposureCompensation => CanSet(_selectedExposureCompensation, _exposureCompensationOptions);

    public bool CanSetMeteringMode => CanSet(_selectedMeteringMode, _meteringModeOptions);

    public bool CanSetWhiteBalance => CanSet(_selectedWhiteBalance, _whiteBalanceOptions);

    public bool CanSetColorTemperature => CanSet(_selectedColorTemperature, _colorTemperatureOptions);

    public bool CanSetPictureStyle => CanSet(_selectedPictureStyle, _pictureStyleOptions);

    // Canon exposes kEdsPropID_AFMode as a read-only property. The 70D's AF operation
    // must be changed on the camera itself.
    public bool CanSetAfMode => false;

    public bool CanSetLiveViewAfMode => CanSet(_selectedLiveViewAfMode, _liveViewAfModeOptions);

    public event EventHandler<PreviewFrameEventArgs>? PreviewUpdated;

    public event EventHandler? PreviewCleared;

    public event EventHandler<string>? FatalError;

    public void SelectSource(CameraSourceKind kind)
    {
        SourceOption? option = SourceOptions.FirstOrDefault(o => o.Kind == kind);
        if (option is not null)
        {
            SelectedSource = option;
        }
    }

    public async Task<string?> ToggleConnectionAsync()
    {
        if (_disposed)
        {
            return null;
        }

        if (!await _lifecycleGate.WaitAsync(0))
        {
            return null;
        }

        try
        {
            if (_isConnected)
            {
                await DisconnectInternalAsync("Disconnected.", StatusSeverity.Info);
                return null;
            }

            return await ConnectInternalAsync();
        }
        finally
        {
            _lifecycleGate.Release();
        }
    }

    /// <summary>
    /// Registers the per-user virtual camera when it is missing or still points at an old
    /// copy of the app. Respects an explicit Remove user registration action.
    /// </summary>
    public async Task EnsureVirtualCameraRegisteredAsync()
    {
        if (_disposed || _isInstallingVirtualCamera)
        {
            return;
        }

        string dllPath = Path.Combine(
            AppContext.BaseDirectory,
            "VirtualCamera",
            "UnityCaptureFilter64.dll");

        if (VirtualCameraInstallation.IsRegisteredForCurrentInstall(dllPath))
        {
            return;
        }

        if (_settings.VirtualCameraAutoRegistrationDisabled)
        {
            AppLog.Write(
                "VirtualCamera",
                "Automatic registration skipped because the user removed the per-user virtual camera.");
            return;
        }

        AppLog.Write(
            "VirtualCamera",
            $"No current per-user virtual-camera registration found for {dllPath}; registering automatically.");
        await InstallVirtualCameraAsync();
    }

    public Task<VirtualCameraInstallResult> InstallVirtualCameraAsync()
    {
        if (_disposed || _isInstallingVirtualCamera)
        {
            return Task.FromResult(new VirtualCameraInstallResult(
                Installed: false,
                Error: "A virtual-camera installation is already in progress."));
        }

        string dllPath = Path.Combine(
            AppContext.BaseDirectory,
            "VirtualCamera",
            "UnityCaptureFilter64.dll");

        _isInstallingVirtualCamera = true;
        UpdateInstallButtonState();
        SetStatus("Registering the virtual camera for this Windows user…", StatusSeverity.Info);

        try
        {
            string? error = VirtualCameraInstallation.InstallForCurrentUser(dllPath);
            RefreshVirtualCameraStatus();

            if (error is null && _virtualCameraStatus.IsInstalled)
            {
                if (_settings.VirtualCameraAutoRegistrationDisabled)
                {
                    _settings.VirtualCameraAutoRegistrationDisabled = false;
                    _settings.Save();
                }

                AppLog.Write("VirtualCamera", $"Registered virtual camera for current user. Device={_virtualCameraStatus.FriendlyName}; DLL={dllPath}.");
                SetStatus(
                    "Virtual camera installed for this user. Restart OBS if it was already open, then select it as a Video Capture Device.",
                    StatusSeverity.Success);
                return Task.FromResult(new VirtualCameraInstallResult(true, null));
            }

            string message = error ??
                "The virtual-camera registration was written, but the device could not be found. Make sure VirtualCamera\\UnityCaptureFilter64.dll exists next to the app.";
            SetStatus("Virtual-camera installation failed. See the details in the dialog.", StatusSeverity.Error);
            AppLog.Write("VirtualCamera", message);
            return Task.FromResult(new VirtualCameraInstallResult(false, message));
        }
        catch (Exception ex)
        {
            AppLog.WriteException("Install virtual camera", ex);
            string message = $"Could not install the virtual camera: {ex.Message}";
            SetStatus(message, StatusSeverity.Error);
            return Task.FromResult(new VirtualCameraInstallResult(false, message));
        }
        finally
        {
            _isInstallingVirtualCamera = false;
            UpdateInstallButtonState();
            RefreshVirtualCameraStatus();
        }
    }

    public string? UninstallVirtualCamera()
    {
        if (_disposed)
        {
            return null;
        }

        if (_isInstallingVirtualCamera)
        {
            return "Virtual-camera registration is busy. Try again in a moment.";
        }

        VirtualCameraInstallation.UninstallForCurrentUser();

        // A deliberate removal should not be undone by the next startup's auto-registration.
        if (!_settings.VirtualCameraAutoRegistrationDisabled)
        {
            _settings.VirtualCameraAutoRegistrationDisabled = true;
            _settings.Save();
        }

        RefreshVirtualCameraStatus();

        if (!_virtualCameraStatus.IsInstalled)
        {
            AppLog.Write("VirtualCamera", "Removed per-user registration.");
            SetStatus("Virtual-camera registration removed for this user. Restart OBS to refresh its device list.", StatusSeverity.Success);
            return null;
        }

        UpdateInstallButtonState();
        return "The per-user registration was removed, but another (likely machine-wide) virtual-camera registration is still present.";
    }

    public string? SetEdsdkDirectory(string chosenDirectory)
    {
        if (string.IsNullOrWhiteSpace(chosenDirectory))
        {
            return "No folder was selected.";
        }

        string directory;
        try
        {
            directory = Path.GetFullPath(chosenDirectory);
        }
        catch (Exception ex)
        {
            return $"That folder path is not valid: {ex.Message}";
        }

        if (!File.Exists(Path.Combine(directory, "EDSDK.dll")))
        {
            return "EDSDK.dll was not found in that folder. Select the folder that contains EDSDK.dll (the Windows 64-bit EDSDK files).";
        }

        bool alreadyLoaded = _sdkStatus.IsAvailable;
        bool restartRequired = alreadyLoaded &&
                               !string.Equals(_sdkStatus.Directory, directory, StringComparison.OrdinalIgnoreCase);

        _settings.EdsdkDirectory = directory;
        _settings.Save();
        EdsdkRuntime.Configure(directory);

        if (restartRequired)
        {
            return "The folder was saved, but this app has already loaded another EDSDK. Restart the app to use the newly selected folder.";
        }

        RefreshSdkStatus();
        if (_sdkStatus.IsAvailable)
        {
            SetStatus("Canon EDSDK loaded.", StatusSeverity.Success);
            return null;
        }

        SetStatus("The EDSDK could not be loaded from that folder.", StatusSeverity.Error);
        return _sdkStatus.Error ?? "The EDSDK could not be loaded from that folder.";
    }

    public void RefreshSdkStatus()
    {
        EdsdkStatus previous = _sdkStatus;
        _sdkStatus = EdsdkRuntime.GetStatus();

        if (previous != _sdkStatus)
        {
            OnPropertyChanged(nameof(SdkNoticeVisibility));
            OnPropertyChanged(nameof(SdkNoticeTooltip));
            OnPropertyChanged(nameof(SdkStatusLabel));
            OnPropertyChanged(nameof(SdkPathDisplay));
            OnPropertyChanged(nameof(IsSdkAvailable));
            UpdatePlaceholder();
        }

        UpdateCameraUiForDisconnectedIfNeeded();
    }

    public void RefreshVirtualCameraStatus()
    {
        VirtualCameraStatus previous = _virtualCameraStatus;
        _virtualCameraStatus = VirtualCameraInstallation.GetStatus();
        if (previous != _virtualCameraStatus)
        {
            OnPropertyChanged(nameof(VirtualCameraDeviceName));
            OnPropertyChanged(nameof(VirtualCameraObsHint));
            OnPropertyChanged(nameof(IsVirtualCameraInstalled));
            OnPropertyChanged(nameof(VirtualCameraInstallButtonVisibility));
            OnPropertyChanged(nameof(CanInstallVirtualCamera));
            OnPropertyChanged(nameof(CanUninstallVirtualCamera));
            UpdateVirtualCameraStatusUi();
        }
    }

    public async Task AutoFocusAsync()
    {
        if (_session is null || !_session.IsConnected)
        {
            return;
        }

        try
        {
            SetStatus("Focusing…", StatusSeverity.Info);
            await _session.AutoFocusAsync();
            SetStatus("Autofocus triggered.", StatusSeverity.Info);
        }
        catch (Exception ex)
        {
            AppLog.WriteException("Autofocus", ex);
            SetStatus($"Autofocus failed: {ex.Message}", StatusSeverity.Error);
        }
    }

    public async Task FocusAsync(FocusStep step)
    {
        if (_session is null || !_session.IsConnected)
        {
            return;
        }

        try
        {
            await _session.FocusAsync(step);
            string direction = step is FocusStep.Near1 or FocusStep.Near2 or FocusStep.Near3 ? "Near" : "Far";
            SetStatus($"Manual focus: {direction} step {step.ToString()[^1]}.", StatusSeverity.Info);
        }
        catch (Exception ex)
        {
            AppLog.WriteException("Manual focus", ex);
            SetStatus($"Manual focus failed: {ex.Message}", StatusSeverity.Error);
        }
    }

    private async Task<string?> ConnectInternalAsync()
    {
        _isConnecting = true;
        NotifyConnectionStateChanged();
        UpdatePlaceholder();

        bool useTestPattern = _selectedSource.Kind == CameraSourceKind.TestPattern;
        SetStatus(useTestPattern ? "Starting the test pattern…" : "Opening the Canon EOS 70D…", StatusSeverity.Info);

        if (!useTestPattern)
        {
            RefreshSdkStatus();
            if (!_sdkStatus.IsAvailable)
            {
                string message = _sdkStatus.Error ?? "Canon EDSDK is not installed.";
                SetStatus("Canon EDSDK was not found. Add it using the setup panel.", StatusSeverity.Error);
                _isConnecting = false;
                NotifyConnectionStateChanged();
                return message;
            }
        }

        ICameraSession? session = null;
        FrameEngine? engine = null;

        try
        {
            session = useTestPattern ? new MockCameraSession() : new CanonCameraSession();
            session.Faulted += OnSessionFaulted;
            _session = session;

            CameraInfo info = await session.ConnectAsync();
            UpdateCameraUi(info);

            engine = new FrameEngine(session);
            engine.ErrorOccurred += OnFrameEngineError;
            engine.SetOutputSettings(GetOutputSettings());
            _engine = engine;
            engine.Start();

            await session.StartLiveViewAsync();

            _isConnected = true;
            NotifyConnectionStateChanged();

            try
            {
                CameraSnapshot snapshot = await session.ReadSnapshotAsync(includeOptions: true);
                ApplySnapshot(snapshot, includeOptions: true);
                UpdateCameraUi(snapshot.Info);
            }
            catch (Exception ex)
            {
                AppLog.WriteException("Read initial camera settings", ex);
                SetStatus($"Connected, but settings could not be read: {ex.Message}", StatusSeverity.Warning);
            }

            _pollTimer.Start();
            SetHasPreview(false);
            _nextPreviewUpdate = 0;
            _loggedPreviewResolution = false;
            AppLog.Write(
                "Camera",
                $"Connected: {info.DisplayName}; mock={info.IsMock}; firmware={info.FirmwareVersion}; lens={info.LensName}; port={info.PortName}.");
            SetStatus(
                useTestPattern
                    ? "Test pattern running. Add the virtual camera in OBS."
                    : $"Live view started on {info.DisplayName}. Add the virtual camera in OBS.",
                StatusSeverity.Success);
            return null;
        }
        catch (Exception ex)
        {
            AppLog.WriteException("Connect", ex);
            string message = ex is CameraException
                ? ex.Message
                : $"Could not connect: {ex.Message}";

            SetStatus(message, StatusSeverity.Error);

            if (engine is not null)
            {
                engine.ErrorOccurred -= OnFrameEngineError;
                try
                {
                    await engine.DisposeAsync();
                }
                catch
                {
                    // Best effort.
                }
            }

            if (session is not null)
            {
                session.Faulted -= OnSessionFaulted;
                try
                {
                    await session.DisposeAsync();
                }
                catch
                {
                    // Best effort.
                }
            }

            _engine = null;
            _session = null;
            _isConnected = false;
            ClearCameraUi();
            ClearSettingsUi();
            UpdateCameraUiForDisconnected();
            UpdatePlaceholder();

            if (!useTestPattern)
            {
                RefreshSdkStatus();
            }

            return message;
        }
        finally
        {
            _isConnecting = false;
            NotifyConnectionStateChanged();
        }
    }

    private async Task DisconnectInternalAsync(string? statusMessage, StatusSeverity severity)
    {
        if (_isDisconnecting)
        {
            return;
        }

        _isDisconnecting = true;
        NotifyConnectionStateChanged();
        _pollTimer.Stop();
        _isConnected = false;

        ICameraSession? session = _session;
        FrameEngine? engine = _engine;
        _session = null;
        _engine = null;

        if (engine is not null)
        {
            engine.ErrorOccurred -= OnFrameEngineError;
            try
            {
                await engine.DisposeAsync();
            }
            catch (Exception ex)
            {
                AppLog.WriteException("Dispose frame engine", ex);
            }
        }

        if (session is not null)
        {
            session.Faulted -= OnSessionFaulted;
            try
            {
                await session.DisposeAsync();
            }
            catch (Exception ex)
            {
                AppLog.WriteException("Dispose camera session", ex);
            }
        }

        SetHasPreview(false);
        _previewVersion = -1;
        _previewBuffer = Array.Empty<byte>();
        _nextPreviewUpdate = 0;
        ClearSettingsUi();
        ClearCameraUi();
        UpdateCameraUiForDisconnected();
        UpdatePlaceholder();

        _isDisconnecting = false;
        NotifyConnectionStateChanged();
        AppLog.Write("Camera", "Disconnected.");

        if (statusMessage is not null)
        {
            SetStatus(statusMessage, severity);
        }
    }

    private async void OnPollTimerTick(object? sender, EventArgs e)
    {
        if (_disposed || _pollInFlight || !_isConnected || _session is null)
        {
            return;
        }

        _pollInFlight = true;
        try
        {
            await _cameraOperations.WaitAsync();
            try
            {
                if (_session is not { IsConnected: true })
                {
                    return;
                }

                CameraSnapshot snapshot = await _session.ReadSnapshotAsync(includeOptions: false);
                bool needsFullRefresh = ApplySnapshot(snapshot, includeOptions: false);
                if (needsFullRefresh)
                {
                    snapshot = await _session.ReadSnapshotAsync(includeOptions: true);
                    ApplySnapshot(snapshot, includeOptions: true);
                }
            }
            finally
            {
                _cameraOperations.Release();
            }
        }
        catch (Exception ex)
        {
            AppLog.WriteException("Poll camera settings", ex);
            SetStatus($"Could not read camera settings: {ex.Message}", StatusSeverity.Warning);
        }
        finally
        {
            _pollInFlight = false;
        }
    }

    private async void ApplySetting(CameraSetting setting, CameraOption? option)
    {
        if (setting == CameraSetting.AfMode)
        {
            // kEdsPropID_AFMode is read-only in the EDSDK. This is a last-resort guard for
            // any code path that tries to write the camera's AF operation.
            return;
        }

        if (_suppressSettings || option is null || _session is not { IsConnected: true } || _disposed)
        {
            return;
        }

        await _cameraOperations.WaitAsync();
        try
        {
            if (_disposed || _session is not { IsConnected: true })
            {
                return;
            }

            await _session.SetValueAsync(setting, option.Value);
            SetStatus($"{SettingDisplayName(setting)} set to {option.Label}.", StatusSeverity.Success);

            CameraSnapshot snapshot = await _session.ReadSnapshotAsync(includeOptions: true);
            ApplySnapshot(snapshot, includeOptions: true);
        }
        catch (Exception ex)
        {
            AppLog.WriteException($"Set {setting}", ex);
            SetStatus($"{SettingDisplayName(setting)} failed: {ex.Message}", StatusSeverity.Error);

            if (_session is { IsConnected: true })
            {
                try
                {
                    CameraSnapshot snapshot = await _session.ReadSnapshotAsync(includeOptions: true);
                    ApplySnapshot(snapshot, includeOptions: true);
                }
                catch
                {
                    // The live-view fault handler will report if the camera went away.
                }
            }
        }
        finally
        {
            _cameraOperations.Release();
        }
    }

    private bool ApplySnapshot(CameraSnapshot snapshot, bool includeOptions)
    {
        bool needsFullRefresh = false;
        _suppressSettings = true;
        try
        {
            if (includeOptions)
            {
                SetOptionsIfChanged(ref _apertureOptions, snapshot.ApertureOptions, nameof(ApertureOptions));
                SetOptionsIfChanged(ref _shutterSpeedOptions, snapshot.ShutterSpeedOptions, nameof(ShutterSpeedOptions));
                SetOptionsIfChanged(ref _isoOptions, snapshot.IsoOptions, nameof(IsoOptions));
                SetOptionsIfChanged(
                    ref _exposureCompensationOptions,
                    snapshot.ExposureCompensationOptions,
                    nameof(ExposureCompensationOptions));
                SetOptionsIfChanged(ref _meteringModeOptions, snapshot.MeteringModeOptions, nameof(MeteringModeOptions));
                SetOptionsIfChanged(ref _whiteBalanceOptions, snapshot.WhiteBalanceOptions, nameof(WhiteBalanceOptions));
                SetOptionsIfChanged(
                    ref _colorTemperatureOptions,
                    snapshot.ColorTemperatureOptions,
                    nameof(ColorTemperatureOptions));
                SetOptionsIfChanged(ref _pictureStyleOptions, snapshot.PictureStyleOptions, nameof(PictureStyleOptions));
                SetOptionsIfChanged(ref _afModeOptions, snapshot.AfModeOptions, nameof(AfModeOptions));
                SetOptionsIfChanged(
                    ref _liveViewAfModeOptions,
                    snapshot.LiveViewAfModeOptions,
                    nameof(LiveViewAfModeOptions));
            }

            SelectedAperture = FindOption(_apertureOptions, snapshot.Aperture, !includeOptions, ref needsFullRefresh);
            SelectedShutterSpeed = FindOption(_shutterSpeedOptions, snapshot.ShutterSpeed, !includeOptions, ref needsFullRefresh);
            SelectedIso = FindOption(_isoOptions, snapshot.Iso, !includeOptions, ref needsFullRefresh);
            SelectedExposureCompensation = FindOption(
                _exposureCompensationOptions,
                snapshot.ExposureCompensation,
                !includeOptions,
                ref needsFullRefresh);
            SelectedMeteringMode = FindOption(
                _meteringModeOptions,
                snapshot.MeteringMode,
                !includeOptions,
                ref needsFullRefresh);
            SelectedWhiteBalance = FindOption(
                _whiteBalanceOptions,
                snapshot.WhiteBalance,
                !includeOptions,
                ref needsFullRefresh);
            SelectedColorTemperature = FindOption(
                _colorTemperatureOptions,
                snapshot.ColorTemperature,
                !includeOptions,
                ref needsFullRefresh);
            SelectedPictureStyle = FindOption(
                _pictureStyleOptions,
                snapshot.PictureStyle,
                !includeOptions,
                ref needsFullRefresh);
            SelectedAfMode = FindOption(_afModeOptions, snapshot.AfMode, !includeOptions, ref needsFullRefresh);
            SelectedLiveViewAfMode = FindOption(
                _liveViewAfModeOptions,
                snapshot.LiveViewAfMode,
                !includeOptions,
                ref needsFullRefresh);

            string modeName = CameraValueCatalog.AeModeLabel(snapshot.AeMode);
            if (!string.Equals(_aeModeName, modeName, StringComparison.Ordinal))
            {
                _aeModeName = modeName;
                OnPropertyChanged(nameof(AeModeName));
            }

            UpdateSettingAvailability();
        }
        finally
        {
            _suppressSettings = false;
        }

        return needsFullRefresh;
    }

    private void SetOptionsIfChanged(
        ref IReadOnlyList<CameraOption> field,
        IReadOnlyList<CameraOption> value,
        string propertyName)
    {
        if (field.Count == value.Count && field.SequenceEqual(value))
        {
            return;
        }

        field = value;
        OnPropertyChanged(propertyName);
    }

    private static CameraOption? FindOption(
        IReadOnlyList<CameraOption> options,
        uint? value,
        bool markMissing,
        ref bool needsFullRefresh)
    {
        if (value is null || value == 0xFFFFFFFF)
        {
            return null;
        }

        CameraOption? match = options.FirstOrDefault(o => o.Value == value.Value);
        if (match is null && markMissing)
        {
            needsFullRefresh = true;
        }

        return match;
    }

    private void ClearSettingsUi()
    {
        _suppressSettings = true;
        try
        {
            _apertureOptions = Array.Empty<CameraOption>();
            _shutterSpeedOptions = Array.Empty<CameraOption>();
            _isoOptions = Array.Empty<CameraOption>();
            _exposureCompensationOptions = Array.Empty<CameraOption>();
            _meteringModeOptions = Array.Empty<CameraOption>();
            _whiteBalanceOptions = Array.Empty<CameraOption>();
            _colorTemperatureOptions = Array.Empty<CameraOption>();
            _pictureStyleOptions = Array.Empty<CameraOption>();
            _afModeOptions = Array.Empty<CameraOption>();
            _liveViewAfModeOptions = Array.Empty<CameraOption>();

            OnPropertyChanged(nameof(ApertureOptions));
            OnPropertyChanged(nameof(ShutterSpeedOptions));
            OnPropertyChanged(nameof(IsoOptions));
            OnPropertyChanged(nameof(ExposureCompensationOptions));
            OnPropertyChanged(nameof(MeteringModeOptions));
            OnPropertyChanged(nameof(WhiteBalanceOptions));
            OnPropertyChanged(nameof(ColorTemperatureOptions));
            OnPropertyChanged(nameof(PictureStyleOptions));
            OnPropertyChanged(nameof(AfModeOptions));
            OnPropertyChanged(nameof(LiveViewAfModeOptions));

            SelectedAperture = null;
            SelectedShutterSpeed = null;
            SelectedIso = null;
            SelectedExposureCompensation = null;
            SelectedMeteringMode = null;
            SelectedWhiteBalance = null;
            SelectedColorTemperature = null;
            SelectedPictureStyle = null;
            SelectedAfMode = null;
            SelectedLiveViewAfMode = null;

            _aeModeName = "—";
            OnPropertyChanged(nameof(AeModeName));
            UpdateSettingAvailability();
        }
        finally
        {
            _suppressSettings = false;
        }
    }

    private void UpdateSettingAvailability()
    {
        OnPropertyChanged(nameof(CanSetAperture));
        OnPropertyChanged(nameof(CanSetShutterSpeed));
        OnPropertyChanged(nameof(CanSetIso));
        OnPropertyChanged(nameof(CanSetExposureCompensation));
        OnPropertyChanged(nameof(CanSetMeteringMode));
        OnPropertyChanged(nameof(CanSetWhiteBalance));
        OnPropertyChanged(nameof(CanSetColorTemperature));
        OnPropertyChanged(nameof(CanSetPictureStyle));
        OnPropertyChanged(nameof(CanSetAfMode));
        OnPropertyChanged(nameof(CanSetLiveViewAfMode));
    }

    private bool CanSet(CameraOption? selected, IReadOnlyList<CameraOption> options)
    {
        return _isConnected && selected is not null && options.Count > 1;
    }

    private void UpdateCameraUi(CameraInfo info)
    {
        string header = info.DisplayName;
        string detail = info.IsMock
            ? "Test pattern — no Canon hardware connected"
            : $"Firmware {info.FirmwareVersion} · {info.LensName}";

        SetField(ref _cameraHeaderText, header, nameof(CameraHeaderText));
        SetField(ref _cameraDetailText, detail, nameof(CameraDetailText));

        bool unsupported = !info.IsMock && !info.IsEos70D;
        if (unsupported)
        {
            _unsupportedCameraWarningText =
                $"This app is tuned for the Canon EOS 70D. It is connected to a “{info.ProductName}”; controls may be limited or behave differently.";
            _unsupportedCameraWarningVisibility = Visibility.Visible;
        }
        else
        {
            _unsupportedCameraWarningText = string.Empty;
            _unsupportedCameraWarningVisibility = Visibility.Collapsed;
        }

        OnPropertyChanged(nameof(UnsupportedCameraWarningVisibility));
        OnPropertyChanged(nameof(UnsupportedCameraWarningText));
    }

    private void ClearCameraUi()
    {
        _aeModeName = "—";
        OnPropertyChanged(nameof(AeModeName));
        UpdateCameraUiForDisconnected();
    }

    private void UpdateCameraUiForDisconnected()
    {
        SetField(ref _cameraHeaderText, "Not connected", nameof(CameraHeaderText));
        SetField(ref _cameraDetailText, "Connect the EOS 70D over USB.", nameof(CameraDetailText));
        _aeModeName = "—";
        _unsupportedCameraWarningText = string.Empty;
        _unsupportedCameraWarningVisibility = Visibility.Collapsed;
        OnPropertyChanged(nameof(AeModeName));
        OnPropertyChanged(nameof(UnsupportedCameraWarningVisibility));
        OnPropertyChanged(nameof(UnsupportedCameraWarningText));
    }

    private void UpdateCameraUiForDisconnectedIfNeeded()
    {
        if (!_isConnected)
        {
            UpdateCameraUiForDisconnected();
        }
    }

    private void UpdatePlaceholder()
    {
        string title;
        string subtitle;

        if (_isConnected)
        {
            if (_hasPreview)
            {
                title = string.Empty;
                subtitle = string.Empty;
            }
            else if (_selectedSource.Kind == CameraSourceKind.TestPattern)
            {
                title = "Starting test pattern…";
                subtitle = "The first frame will appear in a moment.";
            }
            else
            {
                title = "Waiting for live view";
                subtitle = "Set the camera's mode dial to Movie (or enable Live View), close EOS Utility, and keep the camera awake.";
            }
        }
        else if (_selectedSource.Kind == CameraSourceKind.TestPattern)
        {
            title = "Test pattern";
            subtitle = "No Canon camera is needed. Start the test pattern to check the virtual camera and OBS.";
        }
        else if (!_sdkStatus.IsAvailable)
        {
            title = "Canon EDSDK could not be loaded";
            subtitle = "The bundled EDSDK is missing. Reinstall the app or use Locate folder. Or switch the source to Test pattern.";
        }
        else
        {
            title = "Camera preview";
            subtitle = "Close EOS Utility, connect the EOS 70D over USB, and click Connect camera.";
        }

        SetField(ref _placeholderTitle, title, nameof(PreviewPlaceholderTitle));
        SetField(ref _placeholderSubtitle, subtitle, nameof(PreviewPlaceholderSubtitle));
    }

    private void SetHasPreview(bool value)
    {
        if (SetField(ref _hasPreview, value, nameof(HasPreview)))
        {
            OnPropertyChanged(nameof(PreviewVisibility));
            OnPropertyChanged(nameof(PreviewPlaceholderVisibility));
            UpdatePlaceholder();
            UpdateCaptureDotBrush();

            if (!value)
            {
                PreviewCleared?.Invoke(this, EventArgs.Empty);
            }
        }
    }

    private void UpdateCaptureDotBrush()
    {
        Brush brush = _hasPreview ? SuccessBrush : _isConnected ? AccentBrush : MutedBrush;
        if (ReferenceEquals(_captureDotBrush, brush))
        {
            return;
        }

        _captureDotBrush = brush;
        OnPropertyChanged(nameof(CaptureDotBrush));
    }

    private void ResetPreview()
    {
        _previewVersion = -1;
        _previewBuffer = Array.Empty<byte>();
        _nextPreviewUpdate = 0;
        SetHasPreview(false);
    }

    public void SetStatusMessage(string message, StatusSeverity severity = StatusSeverity.Info)
    {
        if (_disposed)
        {
            return;
        }

        SetStatus(message, severity);
    }

    private void SetStatus(string message, StatusSeverity severity)
    {
        _statusMessage = message;
        _statusBrush = severity switch
        {
            StatusSeverity.Success => SuccessBrush,
            StatusSeverity.Warning => WarningBrush,
            StatusSeverity.Error => ErrorBrush,
            _ => InfoBrush,
        };

        OnPropertyChanged(nameof(StatusMessage));
        OnPropertyChanged(nameof(StatusBrush));

        if (severity is StatusSeverity.Error or StatusSeverity.Warning)
        {
            AppLog.Write("Status", $"{severity}: {message}");
        }
    }

    private void NotifyConnectionStateChanged()
    {
        OnPropertyChanged(nameof(IsConnected));
        OnPropertyChanged(nameof(IsConnecting));
        OnPropertyChanged(nameof(IsDisconnecting));
        OnPropertyChanged(nameof(CanConnect));
        OnPropertyChanged(nameof(CanRunLifecycleCommand));
        OnPropertyChanged(nameof(SourceSelectionEnabled));
        OnPropertyChanged(nameof(CanControlCamera));
        OnPropertyChanged(nameof(ConnectButtonText));
        UpdateSettingAvailability();
        UpdateCaptureDotBrush();
        UpdatePlaceholder();
    }

    private void UpdateInstallButtonState()
    {
        OnPropertyChanged(nameof(CanInstallVirtualCamera));
        OnPropertyChanged(nameof(CanUninstallVirtualCamera));
        OnPropertyChanged(nameof(VirtualCameraButtonText));
        UpdateVirtualCameraStatusUi();
    }

    private void UpdateVirtualCameraStatusUi()
    {
        VirtualCameraStatus status = _virtualCameraStatus;
        string name = status.FriendlyName ?? VirtualCameraInstallation.RecommendedFriendlyName;
        string text;
        Brush dot;
        bool installed = status.IsInstalled;

        if (_isInstallingVirtualCamera)
        {
            text = "Installing virtual camera…";
            dot = AccentBrush;
        }
        else if (!installed)
        {
            text = "Virtual camera is not installed";
            dot = ErrorBrush;
        }
        else if (_engine is not null)
        {
            EngineStats stats = _engine.GetStats();
            if (stats.VirtualCameraOpen)
            {
                text = $"Streaming to “{name}”";
                dot = SuccessBrush;
            }
            else
            {
                text = $"Waiting for OBS to open “{name}”";
                dot = AccentBrush;
            }
        }
        else
        {
            text = $"Installed as “{name}”";
            dot = AccentBrush;
        }

        SetField(ref _virtualCameraStatusText, text, nameof(VirtualCameraStatusText));
        if (!ReferenceEquals(_virtualCameraDotBrush, dot))
        {
            _virtualCameraDotBrush = dot;
            OnPropertyChanged(nameof(VirtualCameraDotBrush));
        }

        string buttonText = _isInstallingVirtualCamera ? "Installing…" : "Install virtual camera";
        SetField(ref _virtualCameraButtonText, buttonText, nameof(VirtualCameraButtonText));
    }

    private OutputSettings GetOutputSettings() =>
        new(
            _selectedOutputResolution.Width,
            _selectedOutputResolution.Height,
            _selectedScalingMode.Mode);

    private string SelectedModeName => _selectedScalingMode.Mode switch
    {
        OutputScalingMode.Stretch => "Stretch",
        OutputScalingMode.Crop => "Crop",
        _ => "Fit",
    };

    private void ApplyOutputSettings(bool save)
    {
        _engine?.SetOutputSettings(GetOutputSettings());
        _loggedPreviewResolution = false;
        SetField(
            ref _liveOutputChipText,
            $"OUT {_selectedOutputResolution.Width}×{_selectedOutputResolution.Height} · {SelectedModeName}",
            nameof(LiveOutputChipText));

        if (!save)
        {
            return;
        }

        _settings.ObsOutputWidth = _selectedOutputResolution.Width;
        _settings.ObsOutputHeight = _selectedOutputResolution.Height;
        _settings.ObsOutputScaling = _selectedScalingMode.Mode;
        _settings.Save();
    }

    private void OnUiTimerTick(object? sender, EventArgs e)
    {
        if (_disposed)
        {
            return;
        }

        long now = Stopwatch.GetTimestamp();

        if (now >= _nextVirtualCameraProbe)
        {
            _nextVirtualCameraProbe = now + (long)(Stopwatch.Frequency * 3.0);
            RefreshVirtualCameraStatus();
        }

        FrameEngine? engine = _engine;
        ICameraSession? session = _session;

        if (engine is not null && session is { IsConnected: true })
        {
            // The virtual camera and encoder need every frame, but the in-app monitoring
            // preview does not. Updating it at 20 fps avoids two full-frame WPF copies at
            // 30 fps while leaving the OBS stream untouched at the camera's native rate.
            if (now >= _nextPreviewUpdate)
            {
                _nextPreviewUpdate = now + Stopwatch.Frequency / 20;
                TryUpdatePreview(engine, session);
            }

            if (now - _lastStatsTicks >= Stopwatch.Frequency / 4)
            {
                _lastStatsTicks = now;
                UpdateLiveStats(engine, session);
            }
        }
        else if (_hasPreview)
        {
            SetHasPreview(false);
        }

        UpdateVirtualCameraStatusUi();
    }

    private void TryUpdatePreview(FrameEngine engine, ICameraSession session)
    {
        EngineStats stats = engine.GetStats();
        int width = stats.OutputWidth;
        int height = stats.OutputHeight;
        if (width <= 0 || height <= 0)
        {
            return;
        }

        int required = checked(width * height * 4);
        if (_previewBuffer.Length != required)
        {
            _previewBuffer = new byte[required];
            _previewVersion = -1;
        }

        if (!engine.TryCopyPreview(ref _previewVersion, _previewBuffer, out int previewWidth, out int previewHeight))
        {
            return;
        }

        if (previewWidth != width || previewHeight != height)
        {
            return;
        }

        if (!_hasPreview)
        {
            SetHasPreview(true);
        }

        if (!_loggedPreviewResolution)
        {
            AppLog.Write(
                "Video",
                $"Live frames: {stats.SourceWidth}x{stats.SourceHeight} -> {stats.OutputWidth}x{stats.OutputHeight}; " +
                $"mode={SelectedModeName}; mock={session.IsMock}.");
            _loggedPreviewResolution = true;
        }

        PreviewUpdated?.Invoke(
            this,
            new PreviewFrameEventArgs(_previewBuffer, previewWidth, previewHeight));
    }

    private void UpdateLiveStats(FrameEngine engine, ICameraSession session)
    {
        EngineStats stats = engine.GetStats();
        string prefix = session.IsMock ? "SIM" : "USB";

        string sourceChip = stats.SourceWidth > 0
            ? $"{prefix} {stats.SourceWidth}×{stats.SourceHeight}"
            : "No frames";
        string outputChip = stats.OutputWidth > 0
            ? $"OUT {stats.OutputWidth}×{stats.OutputHeight} · {SelectedModeName}"
            : $"OUT {_selectedOutputResolution.Width}×{_selectedOutputResolution.Height} · {SelectedModeName}";
        string fpsChip = $"{stats.OutputFps:0.0} fps";

        SetField(ref _liveSourceChipText, sourceChip, nameof(LiveSourceChipText));
        SetField(ref _liveOutputChipText, outputChip, nameof(LiveOutputChipText));
        SetField(ref _liveFpsChipText, fpsChip, nameof(LiveFpsChipText));

        string outputInfo;
        if (stats.SourceWidth <= 0)
        {
            outputInfo = "Waiting for the first live-view frame…";
        }
        else
        {
            string modeNote = _selectedScalingMode.Mode switch
            {
                OutputScalingMode.Stretch => "Stretch; aspect ratio changed",
                OutputScalingMode.Crop => "Crop; aspect preserved, edges cropped",
                _ => "Fit; aspect preserved, bars if needed",
            };
            outputInfo = $"{prefix} {stats.SourceWidth}×{stats.SourceHeight} → {stats.OutputWidth}×{stats.OutputHeight} ({modeNote}).";
        }

        SetField(ref _outputInfoText, outputInfo, nameof(OutputInfoText));

        if (_logStats)
        {
            long now = Stopwatch.GetTimestamp();
            if (_lastStatsLogTimestamp == 0 ||
                (now - _lastStatsLogTimestamp) / (double)Stopwatch.Frequency >= 2.0)
            {
                _lastStatsLogTimestamp = now;
                AppLog.Write(
                    "FPS",
                    $"in={stats.InputFps:0.0}; out={stats.OutputFps:0.0}; vcOpen={stats.VirtualCameraOpen}; " +
                    $"send={stats.LastSendResult}; source={stats.SourceWidth}x{stats.SourceHeight}; " +
                    $"output={stats.OutputWidth}x{stats.OutputHeight}; mode={SelectedModeName}");
            }
        }
    }

    private void OnSessionFaulted(object? sender, CameraFaultedEventArgs e)
    {
        if (_disposed)
        {
            return;
        }

        if (!ReferenceEquals(sender, _session))
        {
            return;
        }

        if (!e.Fatal)
        {
            _dispatcher.BeginInvoke(() => SetStatus(e.Message, StatusSeverity.Warning));
            return;
        }

        _ = HandleFatalFaultAsync((ICameraSession)sender!, e);
    }

    private Task HandleFatalFaultAsync(ICameraSession source, CameraFaultedEventArgs e)
    {
        if (_disposed)
        {
            return Task.CompletedTask;
        }

        if (_dispatcher.CheckAccess())
        {
            return HandleFatalFaultOnUiAsync(source, e);
        }

        return _dispatcher.InvokeAsync(() => HandleFatalFaultOnUiAsync(source, e)).Task.Unwrap();
    }

    private async Task HandleFatalFaultOnUiAsync(ICameraSession source, CameraFaultedEventArgs e)
    {
        if (_disposed || !ReferenceEquals(source, _session))
        {
            return;
        }

        await _lifecycleGate.WaitAsync();
        try
        {
            if (_disposed || !_isConnected || !ReferenceEquals(source, _session))
            {
                return;
            }

            AppLog.Write("Camera fault", $"{e.Message} (0x{e.ErrorCode:X8})");
            await DisconnectInternalAsync(e.Message, StatusSeverity.Error);
            FatalError?.Invoke(this, e.Message);
        }
        finally
        {
            _lifecycleGate.Release();
        }
    }

    private void OnFrameEngineError(object? sender, string message)
    {
        if (_disposed)
        {
            return;
        }

        AppLog.Write("Frame engine", message);
        _dispatcher.BeginInvoke(() => SetStatus($"Preview error: {message}", StatusSeverity.Error));
    }

    private static string SettingDisplayName(CameraSetting setting) => setting switch
    {
        CameraSetting.ShutterSpeed => "Shutter speed",
        CameraSetting.Aperture => "Aperture",
        CameraSetting.Iso => "ISO",
        CameraSetting.ExposureCompensation => "Exposure compensation",
        CameraSetting.MeteringMode => "Metering mode",
        CameraSetting.WhiteBalance => "White balance",
        CameraSetting.ColorTemperature => "Color temperature",
        CameraSetting.PictureStyle => "Picture Style",
        CameraSetting.AfMode => "AF operation",
        CameraSetting.LiveViewAfMode => "Live-view AF mode",
        _ => "Setting"
    };

    private static Brush MakeBrush(byte red, byte green, byte blue)
    {
        var brush = new SolidColorBrush(Color.FromRgb(red, green, blue));
        brush.Freeze();
        return brush;
    }

    public async ValueTask DisposeAsync()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _uiTimer.Stop();
        _pollTimer.Stop();
        _uiTimer.Tick -= OnUiTimerTick;
        _pollTimer.Tick -= OnPollTimerTick;

        await _lifecycleGate.WaitAsync();
        try
        {
            if (_isConnected || _session is not null || _engine is not null)
            {
                await DisconnectInternalAsync(null, StatusSeverity.Info);
            }
        }
        finally
        {
            _lifecycleGate.Release();
        }
    }
}
