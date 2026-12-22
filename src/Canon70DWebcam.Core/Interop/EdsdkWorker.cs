using System.Collections.Concurrent;

namespace Canon70DWebcam.Core.Interop;

/// <summary>
/// Runs every EDSDK call on one dedicated STA thread. Canon's SDK is not designed for
/// concurrent calls, so all camera access funnels through this queue.
/// </summary>
internal sealed class EdsdkWorker : IDisposable
{
    private readonly BlockingCollection<Action> _queue = new();
    private readonly Thread _thread;
    private bool _disposed;

    public EdsdkWorker()
    {
        _thread = new Thread(ThreadMain)
        {
            IsBackground = true,
            Name = "EDSDK worker (STA)"
        };
        _thread.SetApartmentState(ApartmentState.STA);
        _thread.Start();
    }

    public Task<T> InvokeAsync<T>(Func<T> function, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(function);

        if (cancellationToken.IsCancellationRequested)
        {
            return Task.FromCanceled<T>(cancellationToken);
        }

        var completion = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);

        void Work()
        {
            if (cancellationToken.IsCancellationRequested)
            {
                completion.TrySetCanceled(cancellationToken);
                return;
            }

            try
            {
                completion.TrySetResult(function());
            }
            catch (OperationCanceledException ex)
            {
                completion.TrySetCanceled(ex.CancellationToken);
            }
            catch (Exception ex)
            {
                completion.TrySetException(ex);
            }
        }

        try
        {
            _queue.Add(Work);
        }
        catch (InvalidOperationException)
        {
            completion.TrySetException(new ObjectDisposedException(nameof(EdsdkWorker)));
        }

        return completion.Task;
    }

    public Task InvokeAsync(Action action, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(action);
        return InvokeAsync(() =>
        {
            action();
            return true;
        }, cancellationToken);
    }

    private void ThreadMain()
    {
        // The EDSDK examples use an STA thread for camera access. Initialize COM for
        // this thread even though most calls are plain C-style P/Invokes.
        int comResult = NativeMethods.CoInitializeEx(IntPtr.Zero, 0x2);
        try
        {
            foreach (Action work in _queue.GetConsumingEnumerable())
            {
                try
                {
                    work();
                }
                catch
                {
                    // Queued work captures its own exceptions in the TaskCompletionSource.
                    // This catch protects the worker thread from anything unexpected.
                }
            }
        }
        finally
        {
            if (comResult >= 0)
            {
                NativeMethods.CoUninitialize();
            }
        }
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        try
        {
            _queue.CompleteAdding();
        }
        catch (ObjectDisposedException)
        {
            // Already torn down.
        }

        if (Thread.CurrentThread != _thread)
        {
            _thread.Join(TimeSpan.FromSeconds(5));
        }

        _queue.Dispose();
    }
}
