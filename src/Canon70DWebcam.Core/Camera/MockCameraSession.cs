using System.Diagnostics;
using Canon70DWebcam.Core.Imaging;
using Canon70DWebcam.Core.Interop;
using Canon70DWebcam.Core.Models;

namespace Canon70DWebcam.Core.Camera;

/// <summary>Synthetic camera used to exercise the UI and OBS pipeline without Canon hardware.</summary>
public sealed class MockCameraSession : ICameraSession
{
    private static readonly CameraInfo MockInfo = new(
        "EOS 70D (simulated)",
        "Test pattern",
        "Simulated lens",
        "Test pattern",
        IsMock: true);

    private readonly SemaphoreSlim _operationGate = new(1, 1);
    private readonly object _stateGate = new();

    private bool _disposed;
    private volatile bool _connected;
    private volatile bool _liveView;
    private long _sequence;

    private uint _aeMode = 3;
    private uint _aperture = 0x30;
    private uint _shutter = 0x70;
    private uint _iso = 0x48;
    private uint _exposureCompensation = 0x00;
    private uint _meteringMode = 3;
    private uint _whiteBalance = 0;
    private uint _colorTemperature = 5200;
    private uint _pictureStyle = 0x81;
    private uint _afMode = 0;
    private uint _liveViewAfMode = 1;

    private CancellationTokenSource? _captureCancellation;
    private Task? _captureTask;
    private byte[]? _baseFrame;

    public CameraInfo? Info { get; private set; }

    public bool IsConnected => _connected;

    public bool IsLiveViewRunning => _liveView;

    public bool IsMock => true;

    public event EventHandler<VideoFrame>? FrameArrived;

    public event EventHandler<CameraFaultedEventArgs>? Faulted;

    public async Task<CameraInfo> ConnectAsync(CancellationToken cancellationToken = default)
    {
        ThrowIfDisposed();
        await _operationGate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (!_connected)
            {
                Info = MockInfo;
                _connected = true;
            }

            return Info!;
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
            _connected = false;
            Info = null;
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
                throw new CameraException("Connect the test pattern source before starting live view.");
            }

            if (_liveView)
            {
                return;
            }

            _baseFrame ??= TestPatternRenderer.CreateBaseFrame();
            var cancellation = new CancellationTokenSource();
            _captureCancellation = cancellation;
            _liveView = true;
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

    public Task<CameraSnapshot> ReadSnapshotAsync(
        bool includeOptions = true,
        CancellationToken cancellationToken = default)
    {
        ThrowIfDisposed();
        if (!_connected)
        {
            throw new CameraException("The test pattern source is not connected.");
        }

        uint aperture, shutter, iso, exposure, metering, whiteBalance, temperature, pictureStyle, afMode, liveAf;
        uint aeMode;
        lock (_stateGate)
        {
            aeMode = _aeMode;
            aperture = _aperture;
            shutter = _shutter;
            iso = _iso;
            exposure = _exposureCompensation;
            metering = _meteringMode;
            whiteBalance = _whiteBalance;
            temperature = _colorTemperature;
            pictureStyle = _pictureStyle;
            afMode = _afMode;
            liveAf = _liveViewAfMode;
        }

        var snapshot = new CameraSnapshot
        {
            Info = MockInfo,
            AeMode = aeMode,
            Aperture = aperture,
            ShutterSpeed = shutter,
            Iso = iso,
            ExposureCompensation = exposure,
            MeteringMode = metering,
            WhiteBalance = whiteBalance,
            ColorTemperature = temperature,
            PictureStyle = pictureStyle,
            AfMode = afMode,
            LiveViewAfMode = liveAf,
        };

        if (!includeOptions)
        {
            return Task.FromResult(snapshot);
        }

        return Task.FromResult(new CameraSnapshot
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
            ApertureOptions = CameraValueCatalog.BuildOptions(CameraValueKind.Aperture, null, aperture),
            ShutterSpeedOptions = CameraValueCatalog.BuildOptions(CameraValueKind.ShutterSpeed, null, shutter),
            IsoOptions = CameraValueCatalog.BuildOptions(CameraValueKind.Iso, null, iso),
            ExposureCompensationOptions = CameraValueCatalog.BuildOptions(
                CameraValueKind.ExposureCompensation,
                null,
                exposure),
            MeteringModeOptions = CameraValueCatalog.BuildOptions(CameraValueKind.MeteringMode, null, metering),
            WhiteBalanceOptions = CameraValueCatalog.BuildOptions(CameraValueKind.WhiteBalance, null, whiteBalance),
            ColorTemperatureOptions = CameraValueCatalog.BuildOptions(
                CameraValueKind.ColorTemperature,
                null,
                temperature),
            PictureStyleOptions = CameraValueCatalog.BuildOptions(CameraValueKind.PictureStyle, null, pictureStyle),
            AfModeOptions = CameraValueCatalog.BuildOptions(CameraValueKind.AfMode, null, afMode),
            LiveViewAfModeOptions = CameraValueCatalog.BuildOptions(
                CameraValueKind.LiveViewAfMode,
                null,
                liveAf),
        });
    }

    public Task SetValueAsync(CameraSetting setting, uint value, CancellationToken cancellationToken = default)
    {
        ThrowIfDisposed();
        if (!_connected)
        {
            throw new CameraException("The test pattern source is not connected.");
        }

        lock (_stateGate)
        {
            switch (setting)
            {
                case CameraSetting.ShutterSpeed:
                    _shutter = value;
                    break;
                case CameraSetting.Aperture:
                    _aperture = value;
                    break;
                case CameraSetting.Iso:
                    _iso = value;
                    break;
                case CameraSetting.ExposureCompensation:
                    _exposureCompensation = value;
                    break;
                case CameraSetting.MeteringMode:
                    _meteringMode = value;
                    break;
                case CameraSetting.WhiteBalance:
                    _whiteBalance = value;
                    break;
                case CameraSetting.ColorTemperature:
                    _colorTemperature = value;
                    _whiteBalance = 9;
                    break;
                case CameraSetting.PictureStyle:
                    _pictureStyle = value;
                    break;
                case CameraSetting.AfMode:
                    _afMode = value;
                    break;
                case CameraSetting.LiveViewAfMode:
                    _liveViewAfMode = value;
                    break;
                default:
                    throw new ArgumentOutOfRangeException(nameof(setting), setting, null);
            }
        }

        return Task.CompletedTask;
    }

    public Task AutoFocusAsync(CancellationToken cancellationToken = default)
    {
        ThrowIfDisposed();
        if (!_liveView)
        {
            throw new CameraException("Start live view before using autofocus.");
        }

        return Task.CompletedTask;
    }

    public Task FocusAsync(FocusStep step, CancellationToken cancellationToken = default)
    {
        ThrowIfDisposed();
        if (!_liveView)
        {
            throw new CameraException("Start live view before driving focus.");
        }

        return Task.CompletedTask;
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
        }

        cancellation?.Dispose();
        _liveView = false;
    }

    private async Task CaptureLoopAsync(CancellationToken cancellationToken)
    {
        using HighResolutionTimerScope timerScope = HighResolutionTimerScope.Enter();
        byte[] baseFrame = _baseFrame ?? TestPatternRenderer.CreateBaseFrame();
        int width = TestPatternRenderer.DefaultWidth;
        int height = TestPatternRenderer.DefaultHeight;
        byte[] frameBuffer = new byte[baseFrame.Length];

        try
        {
            while (!cancellationToken.IsCancellationRequested)
            {
                long start = Stopwatch.GetTimestamp();
                long sequence = Interlocked.Increment(ref _sequence);

                Buffer.BlockCopy(baseFrame, 0, frameBuffer, 0, frameBuffer.Length);

                // A slowly moving blue scan line proves the feed is live.
                int lineX = (int)((sequence * 4) % width);
                for (int xOffset = 0; xOffset < 4; xOffset++)
                {
                    int x = (lineX + xOffset) % width;
                    for (int y = 0; y < height; y++)
                    {
                        int offset = (y * width + x) * 4;
                        frameBuffer[offset] = 0xF6;
                        frameBuffer[offset + 1] = 0x82;
                        frameBuffer[offset + 2] = 0x3B;
                        frameBuffer[offset + 3] = 0xFF;
                    }
                }

                FrameArrived?.Invoke(
                    this,
                    new VideoFrame(frameBuffer, width, height, sequence, DateTimeOffset.UtcNow));

                // The consumer takes ownership of the buffer, so allocate a new one for
                // the next tick. Allocations here are acceptable for a test pattern.
                frameBuffer = new byte[baseFrame.Length];

                double elapsedMs = (Stopwatch.GetTimestamp() - start) * 1000.0 / Stopwatch.Frequency;
                int delay = 33 - (int)Math.Floor(elapsedMs);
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
        catch (Exception ex)
        {
            Faulted?.Invoke(this, new CameraFaultedEventArgs($"Test pattern failed: {ex.Message}", 0, fatal: true));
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
            _connected = false;
            Info = null;
            _baseFrame = null;
        }
        finally
        {
            _operationGate.Release();
            _operationGate.Dispose();
        }
    }
}
