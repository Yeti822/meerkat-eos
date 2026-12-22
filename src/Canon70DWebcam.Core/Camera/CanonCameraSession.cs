using System.Diagnostics;
using Canon70DWebcam.Core.Imaging;
using Canon70DWebcam.Core.Interop;
using Canon70DWebcam.Core.Models;

namespace Canon70DWebcam.Core.Camera;

/// <summary>Live connection to a Canon camera through EDSDK.</summary>
public sealed class CanonCameraSession : ICameraSession
{
    // Poll at 60 Hz. The 70D's live-view stream is 30 fps, but polling at 30 Hz
    // left too little room for the download/decode work and capped effective capture
    // around 20 fps. Polling at 60 Hz lets EDSDK deliver the camera's real 30 fps.
    // This does not create 60 fps camera content.
    private const int TargetFrameIntervalMs = 16;
    private static readonly TimeSpan FirstFrameTimeout = TimeSpan.FromSeconds(5);

    private readonly EdsdkWorker _worker = new();
    private readonly SemaphoreSlim _operationGate = new(1, 1);

    private IntPtr _camera;
    private CameraInfo? _info;
    private bool _sdkInitialized;
    private bool _sdkTerminated;
    private long _sequence;
    private bool _disposed;

    private volatile bool _connected;
    private volatile bool _liveViewRunning;

    private CancellationTokenSource? _captureCancellation;
    private Task? _captureTask;

    public CameraInfo? Info => _info;

    public bool IsConnected => _connected;

    public bool IsLiveViewRunning => _liveViewRunning;

    public bool IsMock => false;

    public event EventHandler<VideoFrame>? FrameArrived;

    public event EventHandler<CameraFaultedEventArgs>? Faulted;

    public async Task<CameraInfo> ConnectAsync(CancellationToken cancellationToken = default)
    {
        ThrowIfDisposed();
        await _operationGate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (_connected && _info is not null)
            {
                return _info;
            }

            CameraInfo info = await _worker.InvokeAsync(ConnectCore, cancellationToken).ConfigureAwait(false);
            _info = info;
            _connected = true;
            return info;
        }
        finally
        {
            _operationGate.Release();
        }
    }

    public async Task DisconnectAsync(CancellationToken cancellationToken = default)
    {
        if (_disposed)
        {
            return;
        }

        await _operationGate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            await StopLiveViewCoreAsync().ConfigureAwait(false);
            await CloseCameraCoreAsync().ConfigureAwait(false);
        }
        finally
        {
            _operationGate.Release();
        }
    }

    public async Task StartLiveViewAsync(CancellationToken cancellationToken = default)
    {
        ThrowIfDisposed();
        await _operationGate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (!_connected)
            {
                throw new CameraException("Connect the camera before starting live view.");
            }

            if (_liveViewRunning)
            {
                return;
            }

            await _worker.InvokeAsync(StartLiveViewCore, cancellationToken).ConfigureAwait(false);
            _liveViewRunning = true;

            var cancellation = new CancellationTokenSource();
            _captureCancellation = cancellation;
            _captureTask = Task.Run(() => CaptureLoopAsync(cancellation.Token), CancellationToken.None);
        }
        finally
        {
            _operationGate.Release();
        }
    }

    public async Task StopLiveViewAsync(CancellationToken cancellationToken = default)
    {
        if (_disposed)
        {
            return;
        }

        await _operationGate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            await StopLiveViewCoreAsync().ConfigureAwait(false);
        }
        finally
        {
            _operationGate.Release();
        }
    }

    public async Task<CameraSnapshot> ReadSnapshotAsync(
        bool includeOptions = true,
        CancellationToken cancellationToken = default)
    {
        ThrowIfDisposed();
        if (!_connected)
        {
            throw new CameraException("The camera is not connected.");
        }

        return await _worker.InvokeAsync(() => BuildSnapshot(includeOptions), cancellationToken).ConfigureAwait(false);
    }

    public async Task SetValueAsync(
        CameraSetting setting,
        uint value,
        CancellationToken cancellationToken = default)
    {
        ThrowIfDisposed();
        if (!_connected)
        {
            throw new CameraException("The camera is not connected.");
        }

        await _worker.InvokeAsync(() => SetValueCore(setting, value), cancellationToken).ConfigureAwait(false);
    }

    public async Task AutoFocusAsync(CancellationToken cancellationToken = default)
    {
        ThrowIfDisposed();
        if (!_connected)
        {
            throw new CameraException("The camera is not connected.");
        }

        await _worker.InvokeAsync(() =>
        {
            // EDSDK's live-view AF command is a press/release pair. A start without the
            // matching stop leaves some EOS bodies in an AF-busy state, blocking later
            // property writes. Hold it long enough for one autofocus acquisition, then
            // always release it.
            uint error = EdsdkNative.EdsSendCommand(
                _camera,
                EdsdkNative.CameraCommandDoEvfAf,
                EdsdkNative.EvfAfOn);
            EdsdkApi.ThrowOnError(error, "Start autofocus");

            try
            {
                Thread.Sleep(1500);
            }
            finally
            {
                uint stopError = EdsdkNative.EdsSendCommand(
                    _camera,
                    EdsdkNative.CameraCommandDoEvfAf,
                    EdsdkNative.EvfAfOff);
                EdsdkApi.ThrowOnError(stopError, "Stop autofocus");
            }
        }, cancellationToken).ConfigureAwait(false);
    }

    public async Task FocusAsync(FocusStep step, CancellationToken cancellationToken = default)
    {
        ThrowIfDisposed();
        if (!_connected)
        {
            throw new CameraException("The camera is not connected.");
        }

        uint commandParameter = step switch
        {
            FocusStep.Near1 => EdsdkNative.FocusNear1,
            FocusStep.Near2 => EdsdkNative.FocusNear2,
            FocusStep.Near3 => EdsdkNative.FocusNear3,
            FocusStep.Far1 => EdsdkNative.FocusFar1,
            FocusStep.Far2 => EdsdkNative.FocusFar2,
            FocusStep.Far3 => EdsdkNative.FocusFar3,
            _ => throw new ArgumentOutOfRangeException(nameof(step), step, null)
        };

        await _worker.InvokeAsync(() =>
        {
            uint error = EdsdkNative.EdsSendCommand(
                _camera,
                EdsdkNative.CameraCommandDriveLensEvf,
                unchecked((int)commandParameter));
            EdsdkApi.ThrowOnError(error, "Drive focus");
        }, cancellationToken).ConfigureAwait(false);
    }

    private CameraInfo ConnectCore()
    {
        if (!EdsdkRuntime.EnsureLoaded(out string? sdkError))
        {
            throw new CameraException(sdkError ?? "Canon EDSDK could not be loaded.");
        }

        try
        {
            if (!_sdkInitialized)
            {
                uint initError = EdsdkNative.EdsInitializeSDK();
                EdsdkApi.ThrowOnError(initError, "Initialize EDSDK");
                _sdkInitialized = true;
                _sdkTerminated = false;
            }

            IntPtr cameraList = IntPtr.Zero;
            IntPtr camera = IntPtr.Zero;
            bool sessionOpen = false;

            try
            {
                uint error = EdsdkNative.EdsGetCameraList(out cameraList);
                EdsdkApi.ThrowOnError(error, "List cameras");

                error = EdsdkNative.EdsGetChildCount(cameraList, out int cameraCount);
                EdsdkApi.ThrowOnError(error, "Count cameras");

                if (cameraCount <= 0)
                {
                    throw new CameraException(
                        "No Canon camera was found over USB. Turn the 70D on, use a data-capable USB cable, close EOS Utility, and try again.",
                        EdsdkNative.EdsErrDeviceNotFound,
                        "List cameras");
                }

                error = EdsdkNative.EdsGetChildAtIndex(cameraList, 0, out camera);
                EdsdkApi.ThrowOnError(error, "Open camera");

                string portName = string.Empty;
                try
                {
                    if (EdsdkNative.EdsGetDeviceInfo(camera, out EdsdkNative.EdsDeviceInfo deviceInfo) == EdsdkNative.EdsErrOk)
                    {
                        portName = deviceInfo.PortName ?? string.Empty;
                    }
                }
                catch
                {
                    // Device info is informational only.
                }

                error = EdsdkNative.EdsOpenSession(camera);
                EdsdkApi.ThrowOnError(error, "Open camera session");
                sessionOpen = true;

                string productName;
                try
                {
                    productName = EdsdkApi.ReadString(camera, EdsdkNative.PropIdProductName, "Read camera model");
                }
                catch (CameraException)
                {
                    productName = "Canon camera";
                }

                string firmware = string.Empty;
                try
                {
                    firmware = EdsdkApi.ReadString(camera, EdsdkNative.PropIdFirmwareVersion, "Read firmware version");
                }
                catch (CameraException)
                {
                    // Informational only.
                }

                string lensName = string.Empty;
                try
                {
                    lensName = EdsdkApi.ReadString(camera, EdsdkNative.PropIdLensName, "Read lens name");
                }
                catch (CameraException)
                {
                    // Some bodies/lenses do not report this.
                }

                _camera = camera;
                return new CameraInfo(
                    productName,
                    string.IsNullOrWhiteSpace(firmware) ? "Unknown" : firmware,
                    string.IsNullOrWhiteSpace(lensName) ? "Unknown" : lensName,
                    portName,
                    IsMock: false);
            }
            catch
            {
                if (sessionOpen)
                {
                    EdsdkNative.EdsCloseSession(camera);
                }

                if (camera != IntPtr.Zero)
                {
                    EdsdkNative.EdsRelease(camera);
                }

                throw;
            }
            finally
            {
                if (cameraList != IntPtr.Zero)
                {
                    EdsdkNative.EdsRelease(cameraList);
                }
            }
        }
        catch (DllNotFoundException ex)
        {
            throw new CameraException(
                "Canon's EDSDK.dll or one of its companion DLLs could not be loaded. Copy every DLL from the Canon EDSDK Windows 64-bit folder into the EDSDK folder next to this app.",
                innerException: ex);
        }
        catch (BadImageFormatException ex)
        {
            throw new CameraException(
                "The EDSDK.dll that was found is not a 64-bit Windows library. Use the Windows 64-bit EDSDK download.",
                innerException: ex);
        }
        catch (EntryPointNotFoundException ex)
        {
            throw new CameraException(
                "This EDSDK version does not contain a function the app needs. Use a current Canon EDSDK 13.x Windows 64-bit release.",
                innerException: ex);
        }
    }

    private void StartLiveViewCore()
    {
        uint device = EdsdkApi.TryReadUInt32(_camera, EdsdkNative.PropIdEvfOutputDevice) ?? 0;
        if (device == 0xFFFFFFFF)
        {
            device = 0;
        }

        device |= EdsdkNative.EvfOutputDevicePc;
        EdsdkApi.SetUInt32(_camera, EdsdkNative.PropIdEvfOutputDevice, device, "Start live view");
    }

    private async Task StopLiveViewCoreAsync()
    {
        CancellationTokenSource? cancellation = _captureCancellation;
        Task? captureTask = _captureTask;
        _captureCancellation = null;
        _captureTask = null;

        if (cancellation is not null)
        {
            try
            {
                cancellation.Cancel();
            }
            catch (ObjectDisposedException)
            {
                // Already stopped.
            }
        }

        if (captureTask is not null)
        {
            try
            {
                await captureTask.ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                // Normal shutdown.
            }
            catch
            {
                // Capture faults are already reported through Faulted.
            }
        }

        cancellation?.Dispose();

        if (_connected && _camera != IntPtr.Zero)
        {
            try
            {
                await _worker.InvokeAsync(() =>
                {
                    uint device = EdsdkApi.TryReadUInt32(_camera, EdsdkNative.PropIdEvfOutputDevice) ?? 0;
                    if (device == 0xFFFFFFFF)
                    {
                        device = 0;
                    }

                    device &= ~EdsdkNative.EvfOutputDevicePc;
                    EdsdkApi.TrySetUInt32(_camera, EdsdkNative.PropIdEvfOutputDevice, device);
                }).ConfigureAwait(false);
            }
            catch
            {
                // Best effort; the camera may already be gone.
            }
        }

        _liveViewRunning = false;
    }

    private async Task CloseCameraCoreAsync()
    {
        if (_camera == IntPtr.Zero)
        {
            _connected = false;
            return;
        }

        IntPtr camera = _camera;
        _camera = IntPtr.Zero;
        _connected = false;
        _info = null;

        try
        {
            await _worker.InvokeAsync(() =>
            {
                EdsdkNative.EdsCloseSession(camera);
                EdsdkNative.EdsRelease(camera);
            }).ConfigureAwait(false);
        }
        catch
        {
            // The camera may have been unplugged, which is not an error when disconnecting.
        }
    }

    private async Task CaptureLoopAsync(CancellationToken cancellationToken)
    {
        using HighResolutionTimerScope timerScope = HighResolutionTimerScope.Enter();
        IntPtr camera = _camera;
        long startedAt = Stopwatch.GetTimestamp();
        long lastFrameAt = 0;
        int consecutiveErrors = 0;
        bool faultReported = false;

        try
        {
            while (!cancellationToken.IsCancellationRequested)
            {
                long iterationStart = Stopwatch.GetTimestamp();

                if (camera == IntPtr.Zero)
                {
                    break;
                }

                LiveViewDownloadResult result;
                try
                {
                    result = await _worker.InvokeAsync(
                        () => EdsdkApi.DownloadLiveViewJpeg(camera),
                        cancellationToken).ConfigureAwait(false);
                }
                catch (OperationCanceledException)
                {
                    break;
                }
                catch (Exception ex)
                {
                    if (!faultReported)
                    {
                        faultReported = true;
                        Faulted?.Invoke(
                            this,
                            new CameraFaultedEventArgs(
                                $"Live view failed: {ex.Message}",
                                0,
                                fatal: true));
                    }

                    break;
                }

                long now = Stopwatch.GetTimestamp();

                if (result.Error == EdsdkNative.EdsErrOk && result.Jpeg is { Length: > 0 })
                {
                    VideoFrame? frame = null;
                    try
                    {
                        frame = JpegFrameDecoder.Decode(
                            result.Jpeg,
                            Interlocked.Increment(ref _sequence));
                    }
                    catch (Exception ex)
                    {
                        consecutiveErrors++;
                        if (consecutiveErrors == 1)
                        {
                            Faulted?.Invoke(
                                this,
                                new CameraFaultedEventArgs(
                                    $"The camera sent a frame that could not be decoded: {ex.Message}",
                                    0,
                                    fatal: false));
                        }
                    }

                    if (frame is not null)
                    {
                        lastFrameAt = now;
                        consecutiveErrors = 0;
                        FrameArrived?.Invoke(this, frame);
                    }
                }
                else if (result.Error != EdsdkNative.EdsErrObjectNotReady)
                {
                    consecutiveErrors++;

                    if (IsFatalError(result.Error) || consecutiveErrors >= 3)
                    {
                        if (!faultReported)
                        {
                            faultReported = true;
                            Faulted?.Invoke(
                                this,
                                new CameraFaultedEventArgs(
                                    $"Live view stopped: {EdsdkApi.Describe(result.Error)}",
                                    result.Error,
                                    fatal: true));
                        }

                        break;
                    }
                }
                else
                {
                    consecutiveErrors++;
                }

                if (lastFrameAt == 0)
                {
                    if (now - startedAt > (long)(FirstFrameTimeout.TotalSeconds * Stopwatch.Frequency))
                    {
                        if (!faultReported)
                        {
                            faultReported = true;
                            Faulted?.Invoke(
                                this,
                                new CameraFaultedEventArgs(
                                    "Live view did not start. Set the camera's mode dial to Movie (or enable Live View on the camera), close EOS Utility, then reconnect.",
                                    result.Error,
                                    fatal: true));
                        }

                        break;
                    }
                }
                else if (now - lastFrameAt > (long)(FirstFrameTimeout.TotalSeconds * Stopwatch.Frequency))
                {
                    if (!faultReported)
                    {
                        faultReported = true;
                        Faulted?.Invoke(
                            this,
                            new CameraFaultedEventArgs(
                                "Live view stopped sending frames. Check the USB cable and camera power, then reconnect.",
                                0,
                                fatal: true));
                    }

                    break;
                }

                double elapsedMs = (Stopwatch.GetTimestamp() - iterationStart) * 1000.0 / Stopwatch.Frequency;
                int delay = TargetFrameIntervalMs - (int)Math.Floor(elapsedMs);
                if (delay > 0)
                {
                    try
                    {
                        await Task.Delay(delay, cancellationToken).ConfigureAwait(false);
                    }
                    catch (OperationCanceledException)
                    {
                        break;
                    }
                }
            }
        }
        catch (OperationCanceledException)
        {
            // Normal shutdown.
        }
    }

    private static bool IsFatalError(uint error) =>
        error is EdsdkNative.EdsErrCommDisconnected
            or EdsdkNative.EdsErrCommUsbBusErr
            or EdsdkNative.EdsErrDeviceNotFound
            or EdsdkNative.EdsErrSessionNotOpen;

    private CameraSnapshot BuildSnapshot(bool includeOptions)
    {
        uint? aeMode = EdsdkApi.TryReadUInt32(_camera, EdsdkNative.PropIdAeMode);
        uint? aperture = EdsdkApi.TryReadUInt32(_camera, EdsdkNative.PropIdAv);
        uint? shutter = EdsdkApi.TryReadUInt32(_camera, EdsdkNative.PropIdTv);
        uint? iso = EdsdkApi.TryReadUInt32(_camera, EdsdkNative.PropIdIsoSpeed);
        uint? exposureCompensation = EdsdkApi.TryReadUInt32(_camera, EdsdkNative.PropIdExposureCompensation);
        uint? metering = EdsdkApi.TryReadUInt32(_camera, EdsdkNative.PropIdMeteringMode);
        uint? pictureStyle = EdsdkApi.TryReadUInt32(_camera, EdsdkNative.PropIdPictureStyle);
        uint? afMode = EdsdkApi.TryReadUInt32(_camera, EdsdkNative.PropIdAfMode);
        uint? liveViewAfMode = EdsdkApi.TryReadUInt32(_camera, EdsdkNative.PropIdEvfAfMode);

        // The live view stream has its own white balance settings. Read those first while
        // live view is active, then fall back to the still-image properties.
        uint? whiteBalance = null;
        uint? colorTemperature = null;
        if (_liveViewRunning)
        {
            whiteBalance = EdsdkApi.TryReadUInt32(_camera, EdsdkNative.PropIdEvfWhiteBalance);
            colorTemperature = EdsdkApi.TryReadUInt32(_camera, EdsdkNative.PropIdEvfColorTemperature);
        }

        whiteBalance ??= EdsdkApi.TryReadUInt32(_camera, EdsdkNative.PropIdWhiteBalance);
        colorTemperature ??= EdsdkApi.TryReadUInt32(_camera, EdsdkNative.PropIdColorTemperature);

        var snapshot = new CameraSnapshot
        {
            Info = _info ?? CameraInfo.Unknown,
            AeMode = aeMode,
            Aperture = aperture,
            ShutterSpeed = shutter,
            Iso = iso,
            ExposureCompensation = exposureCompensation,
            MeteringMode = metering,
            WhiteBalance = whiteBalance,
            ColorTemperature = colorTemperature,
            PictureStyle = pictureStyle,
            AfMode = afMode,
            LiveViewAfMode = liveViewAfMode,
        };

        if (!includeOptions)
        {
            return snapshot;
        }

        List<uint>? apertureValues = GetPropertyValuesIfAvailable(EdsdkNative.PropIdAv);
        List<uint>? shutterValues = GetPropertyValuesIfAvailable(EdsdkNative.PropIdTv);
        List<uint>? isoValues = GetPropertyValuesIfAvailable(EdsdkNative.PropIdIsoSpeed);
        List<uint>? exposureValues = GetPropertyValuesIfAvailable(EdsdkNative.PropIdExposureCompensation);
        List<uint>? meteringValues = GetPropertyValuesIfAvailable(EdsdkNative.PropIdMeteringMode);
        List<uint>? pictureStyleValues = GetNonEmptyPropertyValues(EdsdkNative.PropIdPictureStyle);
        List<uint>? whiteBalanceValues = GetNonEmptyPropertyValues(EdsdkNative.PropIdWhiteBalance);

        return new CameraSnapshot
        {
            Info = snapshot.Info,
            AeMode = snapshot.AeMode,
            Aperture = snapshot.Aperture,
            ShutterSpeed = snapshot.ShutterSpeed,
            Iso = snapshot.Iso,
            ExposureCompensation = snapshot.ExposureCompensation,
            MeteringMode = snapshot.MeteringMode,
            WhiteBalance = snapshot.WhiteBalance,
            ColorTemperature = snapshot.ColorTemperature,
            PictureStyle = snapshot.PictureStyle,
            AfMode = snapshot.AfMode,
            LiveViewAfMode = snapshot.LiveViewAfMode,
            ApertureOptions = CameraValueCatalog.BuildOptions(CameraValueKind.Aperture, apertureValues, aperture),
            ShutterSpeedOptions = CameraValueCatalog.BuildOptions(CameraValueKind.ShutterSpeed, shutterValues, shutter),
            IsoOptions = CameraValueCatalog.BuildOptions(CameraValueKind.Iso, isoValues, iso),
            ExposureCompensationOptions = CameraValueCatalog.BuildOptions(
                CameraValueKind.ExposureCompensation,
                exposureValues,
                exposureCompensation),
            MeteringModeOptions = CameraValueCatalog.BuildOptions(
                CameraValueKind.MeteringMode,
                meteringValues,
                metering),
            WhiteBalanceOptions = CameraValueCatalog.BuildOptions(
                CameraValueKind.WhiteBalance,
                whiteBalanceValues,
                whiteBalance),
            ColorTemperatureOptions = CameraValueCatalog.BuildOptions(
                CameraValueKind.ColorTemperature,
                availableValues: null,
                colorTemperature),
            PictureStyleOptions = CameraValueCatalog.BuildOptions(
                CameraValueKind.PictureStyle,
                pictureStyleValues,
                pictureStyle),
            AfModeOptions = CameraValueCatalog.BuildOptions(CameraValueKind.AfMode, null, afMode),
            LiveViewAfModeOptions = CameraValueCatalog.BuildOptions(
                CameraValueKind.LiveViewAfMode,
                null,
                liveViewAfMode),
        };
    }

    private List<uint>? GetPropertyValuesIfAvailable(uint propertyId)
    {
        return EdsdkApi.TryGetPropertyDesc(_camera, propertyId, out List<uint> values) ? values : null;
    }

    private List<uint>? GetNonEmptyPropertyValues(uint propertyId)
    {
        return EdsdkApi.TryGetPropertyDesc(_camera, propertyId, out List<uint> values) && values.Count > 0
            ? values
            : null;
    }

    private void SetValueCore(CameraSetting setting, uint value)
    {
        switch (setting)
        {
            case CameraSetting.ShutterSpeed:
                EdsdkApi.SetUInt32(_camera, EdsdkNative.PropIdTv, value, "Set shutter speed");
                break;

            case CameraSetting.Aperture:
                EdsdkApi.SetUInt32(_camera, EdsdkNative.PropIdAv, value, "Set aperture");
                break;

            case CameraSetting.Iso:
                EdsdkApi.SetUInt32(_camera, EdsdkNative.PropIdIsoSpeed, value, "Set ISO");
                break;

            case CameraSetting.ExposureCompensation:
                EdsdkApi.SetUInt32(
                    _camera,
                    EdsdkNative.PropIdExposureCompensation,
                    value,
                    "Set exposure compensation");
                break;

            case CameraSetting.MeteringMode:
                EdsdkApi.SetUInt32(_camera, EdsdkNative.PropIdMeteringMode, value, "Set metering mode");
                break;

            case CameraSetting.WhiteBalance:
                SetWhiteBalanceCore(value);
                break;

            case CameraSetting.ColorTemperature:
                SetColorTemperatureCore(value);
                break;

            case CameraSetting.PictureStyle:
                EdsdkApi.SetUInt32(_camera, EdsdkNative.PropIdPictureStyle, value, "Set Picture Style");
                break;

            case CameraSetting.AfMode:
                EdsdkApi.SetUInt32(_camera, EdsdkNative.PropIdAfMode, value, "Set AF operation");
                break;

            case CameraSetting.LiveViewAfMode:
                EdsdkApi.SetUInt32(_camera, EdsdkNative.PropIdEvfAfMode, value, "Set live-view AF mode");
                break;

            default:
                throw new ArgumentOutOfRangeException(nameof(setting), setting, null);
        }
    }

    private void SetWhiteBalanceCore(uint value)
    {
        uint stillsError = EdsdkApi.TrySetUInt32(_camera, EdsdkNative.PropIdWhiteBalance, value);
        uint liveError = EdsdkApi.TrySetUInt32(_camera, EdsdkNative.PropIdEvfWhiteBalance, value);

        if (stillsError != EdsdkNative.EdsErrOk && liveError != EdsdkNative.EdsErrOk)
        {
            throw new CameraException(
                $"Set white balance failed: {EdsdkApi.Describe(stillsError)}",
                stillsError,
                "Set white balance");
        }
    }

    private void SetColorTemperatureCore(uint value)
    {
        if (value is < 2500 or > 10000)
        {
            throw new CameraException(
                "Color temperature must be between 2500 K and 10000 K.",
                EdsdkNative.EdsErrInvalidParameter,
                "Set color temperature");
        }

        // The camera must be in Color Temperature white balance mode for this value to apply.
        uint stillsWbError = EdsdkApi.TrySetUInt32(
            _camera,
            EdsdkNative.PropIdWhiteBalance,
            EdsdkNative.WhiteBalanceColorTemperature);
        uint liveWbError = EdsdkApi.TrySetUInt32(
            _camera,
            EdsdkNative.PropIdEvfWhiteBalance,
            EdsdkNative.WhiteBalanceColorTemperature);

        if (stillsWbError != EdsdkNative.EdsErrOk && liveWbError != EdsdkNative.EdsErrOk)
        {
            throw new CameraException(
                $"Set color temperature failed: {EdsdkApi.Describe(stillsWbError)}",
                stillsWbError,
                "Set color temperature");
        }

        uint stillsError = EdsdkApi.TrySetUInt32(_camera, EdsdkNative.PropIdColorTemperature, value);
        uint liveError = EdsdkApi.TrySetUInt32(_camera, EdsdkNative.PropIdEvfColorTemperature, value);

        if (stillsError != EdsdkNative.EdsErrOk && liveError != EdsdkNative.EdsErrOk)
        {
            throw new CameraException(
                $"Set color temperature failed: {EdsdkApi.Describe(stillsError)}",
                stillsError,
                "Set color temperature");
        }
    }

    private void ThrowIfDisposed()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
    }

    public async ValueTask DisposeAsync()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        await _operationGate.WaitAsync().ConfigureAwait(false);
        try
        {
            await StopLiveViewCoreAsync().ConfigureAwait(false);
            await CloseCameraCoreAsync().ConfigureAwait(false);

            if (_sdkInitialized && !_sdkTerminated)
            {
                try
                {
                    await _worker.InvokeAsync(() =>
                    {
                        EdsdkNative.EdsTerminateSDK();
                        _sdkTerminated = true;
                    }).ConfigureAwait(false);
                }
                catch
                {
                    // Shutdown is best effort.
                }
            }
        }
        finally
        {
            _operationGate.Release();
            _operationGate.Dispose();
            _worker.Dispose();
        }
    }
}
