using System.Diagnostics;
using System.Threading.Channels;
using Canon70DWebcam.Core.Camera;
using Canon70DWebcam.Core.Models;
using Canon70DWebcam.Core.VirtualCamera;

namespace Canon70DWebcam.Core.Imaging;

public sealed record EngineStats(
    double InputFps,
    double OutputFps,
    int SourceWidth,
    int SourceHeight,
    int OutputWidth,
    int OutputHeight,
    bool VirtualCameraOpen,
    VirtualCameraSendResult LastSendResult);

/// <summary>
/// Consumes native frames from a camera session, composes the output frame, feeds the virtual
/// camera, and keeps one latest preview frame for the UI. Frames are dropped when processing
/// cannot keep up, so the virtual camera always receives the newest image.
/// </summary>
public sealed class FrameEngine : IAsyncDisposable
{
    private readonly ICameraSession _session;
    private readonly FrameComposer _composer = new();
    private readonly UnityCaptureSender _sender = new();
    private readonly Channel<VideoFrame> _frames = Channel.CreateBounded<VideoFrame>(
        new BoundedChannelOptions(1)
        {
            FullMode = BoundedChannelFullMode.DropOldest,
            SingleReader = true,
            SingleWriter = false,
            AllowSynchronousContinuations = false,
        });

    private static readonly long PreviewCopyIntervalTicks = Stopwatch.Frequency / 20;

    private readonly CancellationTokenSource _cancellation = new();
    private readonly object _statsGate = new();
    private readonly object _previewGate = new();

    private Task? _processingTask;
    private bool _started;
    private bool _disposed;

    private long _inputFrames;
    private long _outputFrames;
    private long _lastStatsTimestamp;
    private long _lastInputFrames;
    private long _lastOutputFrames;
    private double _inputFps;
    private double _outputFps;
    private bool _fpsBaselineReady;

    private int _sourceWidth;
    private int _sourceHeight;
    private OutputSettings _output = OutputSettings.Default;
    private int _outputWidth;
    private int _outputHeight;
    private VirtualCameraSendResult _lastSendResult = VirtualCameraSendResult.NotOpen;

    private byte[] _preview = Array.Empty<byte>();
    private int _previewWidth;
    private int _previewHeight;
    private long _previewVersion;
    private long _nextPreviewCopyTicks;

    private string? _lastError;
    private string? _lastReportedError;
    private long _lastErrorReport;

    public FrameEngine(ICameraSession session)
    {
        _session = session ?? throw new ArgumentNullException(nameof(session));
        _lastStatsTimestamp = Stopwatch.GetTimestamp();
    }

    /// <summary>Raised at most once every two seconds for a repeated composition error.</summary>
    public event EventHandler<string>? ErrorOccurred;

    public bool IsStarted => _started;

    public string? LastError
    {
        get
        {
            lock (_statsGate)
            {
                return _lastError;
            }
        }
    }

    public void Start()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (_started)
        {
            return;
        }

        _started = true;
        _session.FrameArrived += OnFrameArrived;
        _processingTask = Task.Run(() => ProcessLoopAsync(_cancellation.Token));
    }

    public void SetOutputSettings(OutputSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        if (settings.Width is <= 0 or > 3840 || settings.Height is <= 0 or > 2160)
        {
            throw new ArgumentOutOfRangeException(
                nameof(settings),
                $"Output size must be between 1x1 and 3840x2160; got {settings.Width}x{settings.Height}.");
        }

        lock (_statsGate)
        {
            _output = settings;
        }
    }

    public OutputSettings GetOutputSettings()
    {
        lock (_statsGate)
        {
            return _output;
        }
    }

    public EngineStats GetStats()
    {
        lock (_statsGate)
        {
            long now = Stopwatch.GetTimestamp();

            // Do not count the camera-connect / first-frame delay as part of the frame rate.
            // Start measuring only once the first processed frame has actually arrived.
            if (!_fpsBaselineReady && _outputFrames > 0)
            {
                _fpsBaselineReady = true;
                _lastStatsTimestamp = now;
                _lastInputFrames = _inputFrames;
                _lastOutputFrames = _outputFrames;
            }

            double elapsed = (now - _lastStatsTimestamp) / (double)Stopwatch.Frequency;
            // A one-second window is more useful than sub-second noise on the UI and does
            // not present a misleading 60 fps number when the camera is a 30 fps source.
            if (_fpsBaselineReady && elapsed >= 1.0)
            {
                _inputFps = (_inputFrames - _lastInputFrames) / elapsed;
                _outputFps = (_outputFrames - _lastOutputFrames) / elapsed;
                _lastStatsTimestamp = now;
                _lastInputFrames = _inputFrames;
                _lastOutputFrames = _outputFrames;
            }

            return new EngineStats(
                InputFps: _inputFps,
                OutputFps: _outputFps,
                SourceWidth: _sourceWidth,
                SourceHeight: _sourceHeight,
                OutputWidth: _outputWidth,
                OutputHeight: _outputHeight,
                VirtualCameraOpen: _sender.IsOpen,
                LastSendResult: _lastSendResult);
        }
    }

    /// <summary>
    /// Copies the latest preview into <paramref name="destination"/> when the frame is newer
    /// than <paramref name="lastVersion"/>. The destination must be large enough for the
    /// current output size (BGRA32).
    /// </summary>
    public bool TryCopyPreview(ref long lastVersion, byte[] destination, out int width, out int height)
    {
        ArgumentNullException.ThrowIfNull(destination);
        lock (_previewGate)
        {
            width = _previewWidth;
            height = _previewHeight;

            if (_previewVersion == lastVersion || width == 0 || height == 0)
            {
                return false;
            }

            int required = checked(width * height * 4);
            if (destination.Length < required)
            {
                return false;
            }

            Buffer.BlockCopy(_preview, 0, destination, 0, required);
            lastVersion = _previewVersion;
            return true;
        }
    }

    private void OnFrameArrived(object? sender, VideoFrame frame)
    {
        lock (_statsGate)
        {
            _inputFrames++;
        }

        _frames.Writer.TryWrite(frame);
    }

    private async Task ProcessLoopAsync(CancellationToken cancellationToken)
    {
        try
        {
            await foreach (VideoFrame frame in _frames.Reader.ReadAllAsync(cancellationToken))
            {
                try
                {
                    ProcessFrame(frame);
                }
                catch (OperationCanceledException)
                {
                    break;
                }
                catch (Exception ex)
                {
                    RecordError(ex);
                }
            }
        }
        catch (OperationCanceledException)
        {
            // Normal shutdown.
        }
        catch (Exception ex)
        {
            RecordError(ex);
        }
    }

    private void ProcessFrame(VideoFrame frame)
    {
        if (!_sender.IsOpen)
        {
            // Opening is cheap; retrying each frame lets the handshake complete as soon as
            // OBS (or another capture app) opens the DirectShow filter.
            _sender.TryOpen();
        }

        bool virtualCameraOpen = _sender.IsOpen;
        OutputSettings output;
        lock (_statsGate)
        {
            output = _output;
        }

        ComposedFrame composed = _composer.Compose(
            frame,
            output.Width,
            output.Height,
            output.Mode,
            virtualCameraOpen);

        VirtualCameraSendResult sendResult = VirtualCameraSendResult.NotOpen;
        if (virtualCameraOpen && composed.Rgba is not null)
        {
            sendResult = _sender.Send(composed.Rgba, composed.Width, composed.Height);
        }

        PublishPreview(composed);

        lock (_statsGate)
        {
            _outputFrames++;
            _lastSendResult = sendResult;
            _sourceWidth = frame.Width;
            _sourceHeight = frame.Height;
            _outputWidth = composed.Width;
            _outputHeight = composed.Height;
            _lastError = null;
        }
    }

    private void PublishPreview(ComposedFrame composed)
    {
        // The composer reuses its BGRA buffer, so the preview needs its own copy. Copy at
        // 20 fps (the UI's preview rate) rather than at the camera's full frame rate; the
        // virtual-camera stream is not affected.
        long now = Stopwatch.GetTimestamp();
        if (now < _nextPreviewCopyTicks)
        {
            return;
        }

        _nextPreviewCopyTicks = now + PreviewCopyIntervalTicks;

        lock (_previewGate)
        {
            int length = checked(composed.Width * composed.Height * 4);
            if (_previewWidth != composed.Width ||
                _previewHeight != composed.Height ||
                _preview.Length != length)
            {
                _preview = new byte[length];
                _previewWidth = composed.Width;
                _previewHeight = composed.Height;
            }

            Buffer.BlockCopy(composed.Bgra, 0, _preview, 0, length);
            _previewVersion++;
        }
    }

    private void RecordError(Exception exception)
    {
        string message = exception.Message;
        lock (_statsGate)
        {
            _lastError = message;
        }

        long now = Stopwatch.GetTimestamp();
        bool shouldReport = _lastReportedError != message ||
                            (now - _lastErrorReport) / (double)Stopwatch.Frequency >= 2.0;
        if (!shouldReport)
        {
            return;
        }

        _lastReportedError = message;
        _lastErrorReport = now;
        ErrorOccurred?.Invoke(this, message);
    }

    public async ValueTask DisposeAsync()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _session.FrameArrived -= OnFrameArrived;
        _frames.Writer.TryComplete();
        _cancellation.Cancel();

        if (_processingTask is not null)
        {
            try
            {
                await _processingTask.ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                // Normal shutdown.
            }
        }

        _sender.Dispose();
        _frames.Writer.TryComplete();
        _cancellation.Dispose();
    }
}
