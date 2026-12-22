using System.Runtime.InteropServices;
using Canon70DWebcam.Core.Interop;

namespace Canon70DWebcam.Core.VirtualCamera;

public enum VirtualCameraSendResult
{
    NotOpen,
    Busy,
    TooLarge,
    FrameSkipped,
    Success
}

/// <summary>
/// Sends RGBA frames to the UnityCapture user-mode DirectShow virtual camera filter.
/// The shared-memory layout and event names are defined by UnityCapture's shared.inl
/// (MIT licensed). The filter can be opened by OBS before or after this class is created.
/// </summary>
public sealed class UnityCaptureSender : IDisposable
{
    // UnityCapture 0-based device 0 uses no suffix; device N uses the character '0' + N.
    private const string MutexBaseName = "UnityCapture_Mutx";
    private const string WantEventBaseName = "UnityCapture_Want";
    private const string SentEventBaseName = "UnityCapture_Sent";
    private const string DataMappingBaseName = "UnityCapture_Data";
    private const int HeaderSize = 32;
    private const uint MaxImageSize = 3840 * 2160 * 4 * sizeof(short);

    private readonly string _mutexName;
    private readonly string _wantEventName;
    private readonly string _sentEventName;
    private readonly string _dataMappingName;

    private IntPtr _mutex = IntPtr.Zero;
    private IntPtr _wantEvent = IntPtr.Zero;
    private IntPtr _sentEvent = IntPtr.Zero;
    private IntPtr _mapping = IntPtr.Zero;
    private IntPtr _view = IntPtr.Zero;
    private bool _disposed;

    public UnityCaptureSender(int captureDevice = 0)
    {
        if (captureDevice is < 0 or > ('z' - '0'))
        {
            throw new ArgumentOutOfRangeException(nameof(captureDevice));
        }

        string suffix = captureDevice == 0
            ? string.Empty
            : ((char)('0' + captureDevice)).ToString();

        _mutexName = MutexBaseName + suffix;
        _wantEventName = WantEventBaseName + suffix;
        _sentEventName = SentEventBaseName + suffix;
        _dataMappingName = DataMappingBaseName + suffix;
    }

    public bool IsOpen => _view != IntPtr.Zero;

    /// <summary>
    /// Opens the shared objects created by the filter when a capture application opens the
    /// virtual camera. Returns false until that happens; it is safe to call every frame.
    /// </summary>
    public bool TryOpen()
    {
        if (_disposed)
        {
            return false;
        }

        if (_view != IntPtr.Zero)
        {
            return true;
        }

        // UnityCapture's protocol is asymmetric. The DirectShow filter creates the mutex
        // when it starts capturing. The sender creates the "Want" event; once that exists
        // the filter creates the "Sent" event and the shared-memory mapping. Keep any
        // handles acquired so far and retry the remaining steps on the next frame.
        if (_mutex == IntPtr.Zero)
        {
            IntPtr mutex = NativeMethods.OpenMutex(NativeMethods.Synchronize, false, _mutexName);
            if (NativeMethods.IsInvalidHandle(mutex))
            {
                return false;
            }

            _mutex = mutex;
        }

        if (_wantEvent == IntPtr.Zero)
        {
            IntPtr want = NativeMethods.CreateEvent(IntPtr.Zero, false, false, _wantEventName);
            if (NativeMethods.IsInvalidHandle(want))
            {
                CloseHandles();
                return false;
            }

            _wantEvent = want;
        }

        if (_sentEvent == IntPtr.Zero)
        {
            IntPtr sent = NativeMethods.OpenEvent(NativeMethods.EventModifyState, false, _sentEventName);
            if (NativeMethods.IsInvalidHandle(sent))
            {
                return false;
            }

            _sentEvent = sent;
        }

        if (_mapping == IntPtr.Zero)
        {
            IntPtr mapping = NativeMethods.OpenFileMapping(NativeMethods.FileMapWrite, false, _dataMappingName);
            if (NativeMethods.IsInvalidHandle(mapping))
            {
                return false;
            }

            _mapping = mapping;
        }

        IntPtr view = NativeMethods.MapViewOfFile(_mapping, NativeMethods.FileMapWrite, 0, 0, UIntPtr.Zero);
        if (view == IntPtr.Zero)
        {
            NativeMethods.CloseHandle(_mapping);
            _mapping = IntPtr.Zero;
            return false;
        }

        _view = view;
        return true;
    }

    /// <summary>
    /// Copies an RGBA8 frame into UnityCapture's shared memory. The caller must call
    /// <see cref="TryOpen"/> first and check its result.
    /// </summary>
    public VirtualCameraSendResult Send(byte[] rgbaPixels, int width, int height)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentNullException.ThrowIfNull(rgbaPixels);

        if (_view == IntPtr.Zero)
        {
            return VirtualCameraSendResult.NotOpen;
        }

        if (width <= 0 || height <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(width), "Frame dimensions must be positive.");
        }

        long expected = (long)width * height * 4;
        if (rgbaPixels.Length != expected)
        {
            throw new ArgumentException(
                $"RGBA buffer is {rgbaPixels.Length:N0} bytes, expected {expected:N0} for {width}x{height}.",
                nameof(rgbaPixels));
        }

        if (expected > MaxImageSize)
        {
            return VirtualCameraSendResult.TooLarge;
        }

        uint wait = NativeMethods.WaitForSingleObject(_mutex, 250);
        if (wait != NativeMethods.WaitObject0 && wait != 0x00000080) // WAIT_ABANDONED
        {
            return VirtualCameraSendResult.Busy;
        }

        try
        {
            uint maxSize = unchecked((uint)Marshal.ReadInt32(_view, 0));
            if (maxSize < (uint)expected)
            {
                return VirtualCameraSendResult.TooLarge;
            }

            // SharedMemHeader layout (32 bytes before pixel data).
            Marshal.WriteInt32(_view, 4, width);
            Marshal.WriteInt32(_view, 8, height);
            Marshal.WriteInt32(_view, 12, width);     // stride in pixels
            Marshal.WriteInt32(_view, 16, 0);         // FORMAT_UINT8
            Marshal.WriteInt32(_view, 20, 0);         // resize disabled; the app scales
            Marshal.WriteInt32(_view, 24, 0);         // no mirror
            Marshal.WriteInt32(_view, 28, 1000);      // 1 s stopped threshold
            Marshal.Copy(rgbaPixels, 0, _view + HeaderSize, rgbaPixels.Length);
        }
        finally
        {
            NativeMethods.ReleaseMutex(_mutex);
        }

        NativeMethods.SetEvent(_sentEvent);
        uint want = NativeMethods.WaitForSingleObject(_wantEvent, 0);
        return want == NativeMethods.WaitObject0
            ? VirtualCameraSendResult.Success
            : VirtualCameraSendResult.FrameSkipped;
    }

    private void CloseHandles()
    {
        if (_view != IntPtr.Zero)
        {
            NativeMethods.UnmapViewOfFile(_view);
            _view = IntPtr.Zero;
        }

        if (_mapping != IntPtr.Zero)
        {
            NativeMethods.CloseHandle(_mapping);
            _mapping = IntPtr.Zero;
        }

        if (_sentEvent != IntPtr.Zero)
        {
            NativeMethods.CloseHandle(_sentEvent);
            _sentEvent = IntPtr.Zero;
        }

        if (_wantEvent != IntPtr.Zero)
        {
            NativeMethods.CloseHandle(_wantEvent);
            _wantEvent = IntPtr.Zero;
        }

        if (_mutex != IntPtr.Zero)
        {
            NativeMethods.CloseHandle(_mutex);
            _mutex = IntPtr.Zero;
        }
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        CloseHandles();
    }
}
