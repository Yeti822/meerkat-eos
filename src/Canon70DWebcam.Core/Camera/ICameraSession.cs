using Canon70DWebcam.Core.Models;

namespace Canon70DWebcam.Core.Camera;

/// <summary>Raised when the live-view capture loop reports a problem.</summary>
public sealed class CameraFaultedEventArgs : EventArgs
{
    public CameraFaultedEventArgs(string message, uint errorCode, bool fatal)
    {
        Message = message;
        ErrorCode = errorCode;
        Fatal = fatal;
    }

    public string Message { get; }

    public uint ErrorCode { get; }

    /// <summary>True when the session should be considered unusable.</summary>
    public bool Fatal { get; }
}

/// <summary>Common abstraction for the real Canon camera and the built-in test pattern.</summary>
public interface ICameraSession : IAsyncDisposable
{
    CameraInfo? Info { get; }

    bool IsConnected { get; }

    bool IsLiveViewRunning { get; }

    bool IsMock { get; }

    /// <summary>Raised on a capture thread for every decoded native frame. Handlers must not block.</summary>
    event EventHandler<VideoFrame>? FrameArrived;

    event EventHandler<CameraFaultedEventArgs>? Faulted;

    Task<CameraInfo> ConnectAsync(CancellationToken cancellationToken = default);

    Task DisconnectAsync(CancellationToken cancellationToken = default);

    Task StartLiveViewAsync(CancellationToken cancellationToken = default);

    Task StopLiveViewAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Reads the current settings. When <paramref name="includeOptions"/> is false the option
    /// lists are returned empty, which makes the polling refresh cheap.
    /// </summary>
    Task<CameraSnapshot> ReadSnapshotAsync(bool includeOptions = true, CancellationToken cancellationToken = default);

    Task SetValueAsync(CameraSetting setting, uint value, CancellationToken cancellationToken = default);

    Task AutoFocusAsync(CancellationToken cancellationToken = default);

    Task FocusAsync(FocusStep step, CancellationToken cancellationToken = default);
}
