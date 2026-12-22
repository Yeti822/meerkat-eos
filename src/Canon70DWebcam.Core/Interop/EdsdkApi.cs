using System.Runtime.InteropServices;
using Canon70DWebcam.Core.Models;

namespace Canon70DWebcam.Core.Interop;

internal readonly record struct LiveViewDownloadResult(uint Error, byte[]? Jpeg);

/// <summary>Thin error-checking helpers over the raw EDSDK calls.</summary>
internal static unsafe class EdsdkApi
{
    public static string ErrorName(uint code) => code switch
    {
        0x00000001 => "EDS_ERR_UNIMPLEMENTED",
        0x00000002 => "EDS_ERR_INTERNAL_ERROR",
        0x00000007 => "EDS_ERR_NOT_SUPPORTED",
        0x00000060 => "EDS_ERR_INVALID_PARAMETER",
        0x00000080 => "EDS_ERR_DEVICE_NOT_FOUND",
        0x00000081 => "EDS_ERR_DEVICE_BUSY",
        0x0000008A => "EDS_ERR_DEVICE_DIAL_CHANGED",
        0x000000C0 => "EDS_ERR_COMM_PORT_IS_IN_USE",
        0x000000C1 => "EDS_ERR_COMM_DISCONNECTED",
        0x000000C4 => "EDS_ERR_COMM_USB_BUS_ERR",
        0x00002003 => "EDS_ERR_SESSION_NOT_OPEN",
        0x0000201E => "EDS_ERR_SESSION_ALREADY_OPEN",
        0x0000A001 => "EDS_ERR_UNKNOWN_COMMAND",
        0x0000A005 => "EDS_ERR_OPERATION_REFUSED",
        0x0000A006 => "EDS_ERR_LENS_COVER_CLOSE",
        0x0000A101 => "EDS_ERR_LOW_BATTERY",
        0x0000A102 => "EDS_ERR_OBJECT_NOTREADY",
        _ => "EDSDK error"
    };

    public static string Describe(uint code)
    {
        return code switch
        {
            0 => "OK",
            0x00000007 => "The camera or the current shooting mode does not support this setting.",
            0x00000060 => "The camera rejected that value. The current shooting mode may not allow it.",
            0x00000080 => "No Canon camera was found over USB. Check the cable, turn the camera on, and close EOS Utility.",
            0x00000081 => "The camera is busy or refused the change. If EOS Utility / EOS Webcam Utility is running, close it; otherwise check the camera mode, lens AF/MF switch, and Live View state, then try again.",
            0x0000008A => "The camera's mode dial changed. Refresh the settings and try again.",
            0x000000C0 => "Another program is using the camera. EOS Utility (or another tethering app) must be closed.",
            0x000000C1 => "The camera was disconnected.",
            0x000000C4 => "The USB connection reported an error.",
            0x00002003 => "The camera session is not open.",
            0x0000201E => "A camera session is already open.",
            0x0000A001 => "The camera does not recognise that command.",
            0x0000A005 => "The camera refused the operation. Check its mode and settings.",
            0x0000A006 => "The lens cover may be closed.",
            0x0000A101 => "The camera battery is too low.",
            0x0000A102 => "Live view is not ready yet.",
            _ => $"Canon EDSDK returned {ErrorName(code)} (0x{code:X8})."
        };
    }

    public static void ThrowOnError(uint error, string operation)
    {
        if (error == EdsdkNative.EdsErrOk)
        {
            return;
        }

        throw new CameraException($"{operation} failed: {Describe(error)}", error, operation);
    }

    public static uint ReadUInt32(IntPtr @ref, uint propertyId, string operation, int inParam = 0)
    {
        uint value;
        uint error = EdsdkNative.EdsGetPropertyData(@ref, propertyId, inParam, sizeof(uint), (IntPtr)(&value));
        ThrowOnError(error, operation);
        return value;
    }

    public static uint? TryReadUInt32(IntPtr @ref, uint propertyId, int inParam = 0)
    {
        uint value;
        uint error = EdsdkNative.EdsGetPropertyData(@ref, propertyId, inParam, sizeof(uint), (IntPtr)(&value));
        return error == EdsdkNative.EdsErrOk ? value : null;
    }

    public static uint TryReadUInt32(IntPtr @ref, uint propertyId, out uint error, int inParam = 0)
    {
        uint value = 0;
        error = EdsdkNative.EdsGetPropertyData(@ref, propertyId, inParam, sizeof(uint), (IntPtr)(&value));
        return value;
    }

    public static void SetUInt32(IntPtr @ref, uint propertyId, uint value, string operation, int inParam = 0)
    {
        uint error = EdsdkNative.EdsSetPropertyData(@ref, propertyId, inParam, sizeof(uint), (IntPtr)(&value));
        ThrowOnError(error, operation);
    }

    public static uint TrySetUInt32(IntPtr @ref, uint propertyId, uint value, int inParam = 0)
    {
        return EdsdkNative.EdsSetPropertyData(@ref, propertyId, inParam, sizeof(uint), (IntPtr)(&value));
    }

    public static string ReadString(IntPtr @ref, uint propertyId, string operation)
    {
        const int bufferSize = 256;
        IntPtr buffer = Marshal.AllocHGlobal(bufferSize);
        try
        {
            for (int i = 0; i < bufferSize; i++)
            {
                Marshal.WriteByte(buffer, i, 0);
            }

            uint error = EdsdkNative.EdsGetPropertyData(@ref, propertyId, 0, bufferSize, buffer);
            ThrowOnError(error, operation);
            return Marshal.PtrToStringAnsi(buffer)?.Trim() ?? string.Empty;
        }
        finally
        {
            Marshal.FreeHGlobal(buffer);
        }
    }

    public static bool TryGetPropertyDesc(IntPtr camera, uint propertyId, out List<uint> values)
    {
        values = new List<uint>();
        try
        {
            uint error = EdsdkNative.EdsGetPropertyDesc(camera, propertyId, out EdsdkNative.EdsPropertyDesc desc);
            if (error != EdsdkNative.EdsErrOk)
            {
                return false;
            }

            int[]? raw = desc.PropDesc;
            if (raw is null)
            {
                return true;
            }

            int count = Math.Clamp(desc.NumElements, 0, raw.Length);
            for (int i = 0; i < count; i++)
            {
                uint value = unchecked((uint)raw[i]);
                if (value != 0xFFFFFFFF)
                {
                    values.Add(value);
                }
            }

            return true;
        }
        catch
        {
            return false;
        }
    }

    public static LiveViewDownloadResult DownloadLiveViewJpeg(IntPtr camera)
    {
        IntPtr stream = IntPtr.Zero;
        IntPtr evfImage = IntPtr.Zero;

        try
        {
            uint error = EdsdkNative.EdsCreateMemoryStream(0, out stream);
            if (error != EdsdkNative.EdsErrOk)
            {
                return new LiveViewDownloadResult(error, null);
            }

            error = EdsdkNative.EdsCreateEvfImageRef(stream, out evfImage);
            if (error != EdsdkNative.EdsErrOk)
            {
                return new LiveViewDownloadResult(error, null);
            }

            error = EdsdkNative.EdsDownloadEvfImage(camera, evfImage);
            if (error != EdsdkNative.EdsErrOk)
            {
                return new LiveViewDownloadResult(error, null);
            }

            error = EdsdkNative.EdsGetLength(stream, out ulong length);
            if (error != EdsdkNative.EdsErrOk)
            {
                return new LiveViewDownloadResult(error, null);
            }

            if (length == 0 || length > int.MaxValue)
            {
                return new LiveViewDownloadResult(EdsdkNative.EdsErrOk, null);
            }

            error = EdsdkNative.EdsGetPointer(stream, out IntPtr pointer);
            if (error != EdsdkNative.EdsErrOk)
            {
                return new LiveViewDownloadResult(error, null);
            }

            var jpeg = new byte[(int)length];
            Marshal.Copy(pointer, jpeg, 0, jpeg.Length);
            return new LiveViewDownloadResult(EdsdkNative.EdsErrOk, jpeg);
        }
        finally
        {
            if (evfImage != IntPtr.Zero)
            {
                EdsdkNative.EdsRelease(evfImage);
            }

            if (stream != IntPtr.Zero)
            {
                EdsdkNative.EdsRelease(stream);
            }
        }
    }
}
