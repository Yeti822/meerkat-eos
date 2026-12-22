namespace Canon70DWebcam.Core.Interop;

/// <summary>
/// Temporarily raises Windows' scheduler/timer resolution to 1 ms for capture pacing.
/// Reference-counted so overlapping live-view sessions do not restore the old resolution
/// while another capture is still running.
/// </summary>
internal sealed class HighResolutionTimerScope : IDisposable
{
    private static readonly object Gate = new();
    private static int _activeScopes;
    private bool _disposed;

    private HighResolutionTimerScope()
    {
    }

    public static HighResolutionTimerScope Enter()
    {
        lock (Gate)
        {
            if (_activeScopes++ == 0)
            {
                NativeMethods.timeBeginPeriod(1);
            }
        }

        return new HighResolutionTimerScope();
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        lock (Gate)
        {
            if (_activeScopes > 0 && --_activeScopes == 0)
            {
                NativeMethods.timeEndPeriod(1);
            }
        }
    }
}
