using System.Runtime.InteropServices;

namespace Canon70DWebcam.Core.Interop;

/// <summary>
/// Minimal P/Invoke surface for the Canon EOS Digital SDK (EDSDK.dll).
/// The DLL itself is not redistributed; the user supplies it from Canon's developer portal.
/// </summary>
internal static class EdsdkNative
{
    internal const string DllName = "EDSDK.dll";

    // EDSDK error codes used by this app.
    internal const uint EdsErrOk = 0x00000000;
    internal const uint EdsErrNotSupported = 0x00000007;
    internal const uint EdsErrInvalidParameter = 0x00000060;
    internal const uint EdsErrDeviceNotFound = 0x00000080;
    internal const uint EdsErrDeviceBusy = 0x00000081;
    internal const uint EdsErrDeviceDialChanged = 0x0000008A;
    internal const uint EdsErrCommPortIsInUse = 0x000000C0;
    internal const uint EdsErrCommDisconnected = 0x000000C1;
    internal const uint EdsErrCommUsbBusErr = 0x000000C4;
    internal const uint EdsErrSessionNotOpen = 0x00002003;
    internal const uint EdsErrSessionAlreadyOpen = 0x0000201E;
    internal const uint EdsErrUnknownCommand = 0x0000A001;
    internal const uint EdsErrOperationRefused = 0x0000A005;
    internal const uint EdsErrLensCoverClose = 0x0000A006;
    internal const uint EdsErrLowBattery = 0x0000A101;
    internal const uint EdsErrObjectNotReady = 0x0000A102;

    // Property IDs.
    internal const uint PropIdProductName = 0x00000002;
    internal const uint PropIdFirmwareVersion = 0x00000007;
    internal const uint PropIdWhiteBalance = 0x00000106;
    internal const uint PropIdColorTemperature = 0x00000107;
    internal const uint PropIdPictureStyle = 0x00000114;
    internal const uint PropIdAeMode = 0x00000400;
    internal const uint PropIdIsoSpeed = 0x00000402;
    internal const uint PropIdMeteringMode = 0x00000403;
    internal const uint PropIdAfMode = 0x00000404;
    internal const uint PropIdAv = 0x00000405;
    internal const uint PropIdTv = 0x00000406;
    internal const uint PropIdExposureCompensation = 0x00000407;
    internal const uint PropIdLensName = 0x0000040D;
    internal const uint PropIdEvfOutputDevice = 0x00000500;
    internal const uint PropIdEvfMode = 0x00000501;
    internal const uint PropIdEvfWhiteBalance = 0x00000502;
    internal const uint PropIdEvfColorTemperature = 0x00000503;
    internal const uint PropIdEvfAfMode = 0x0000050E;

    // Live view / commands.
    internal const uint EvfOutputDeviceTft = 0x00000001;
    internal const uint EvfOutputDevicePc = 0x00000002;
    internal const uint CameraCommandDoEvfAf = 0x00000102;
    internal const uint CameraCommandDriveLensEvf = 0x00000103;
    internal const int EvfAfOn = 1;
    internal const int EvfAfOff = 0;
    internal const uint FocusNear1 = 0x00000001;
    internal const uint FocusNear2 = 0x00000002;
    internal const uint FocusNear3 = 0x00000003;
    internal const uint FocusFar1 = 0x00008001;
    internal const uint FocusFar2 = 0x00008002;
    internal const uint FocusFar3 = 0x00008003;
    internal const uint WhiteBalanceColorTemperature = 9;
    internal const uint AeModeMovie = 20;

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Ansi)]
    internal struct EdsDeviceInfo
    {
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)]
        public string PortName;

        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)]
        public string DeviceDescription;

        public uint DeviceSubType;
        public uint Reserved;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct EdsPropertyDesc
    {
        public int Form;
        public uint Access;
        public int NumElements;

        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 128)]
        public int[] PropDesc;
    }

    [DllImport(DllName, CallingConvention = CallingConvention.StdCall)]
    internal static extern uint EdsInitializeSDK();

    [DllImport(DllName, CallingConvention = CallingConvention.StdCall)]
    internal static extern uint EdsTerminateSDK();

    [DllImport(DllName, CallingConvention = CallingConvention.StdCall)]
    internal static extern uint EdsGetCameraList(out IntPtr cameraList);

    [DllImport(DllName, CallingConvention = CallingConvention.StdCall)]
    internal static extern uint EdsGetChildCount(IntPtr @ref, out int count);

    [DllImport(DllName, CallingConvention = CallingConvention.StdCall)]
    internal static extern uint EdsGetChildAtIndex(IntPtr @ref, int index, out IntPtr child);

    [DllImport(DllName, CallingConvention = CallingConvention.StdCall)]
    internal static extern uint EdsRelease(IntPtr @ref);

    [DllImport(DllName, CallingConvention = CallingConvention.StdCall)]
    internal static extern uint EdsGetDeviceInfo(IntPtr camera, out EdsDeviceInfo deviceInfo);

    [DllImport(DllName, CallingConvention = CallingConvention.StdCall)]
    internal static extern uint EdsOpenSession(IntPtr camera);

    [DllImport(DllName, CallingConvention = CallingConvention.StdCall)]
    internal static extern uint EdsCloseSession(IntPtr camera);

    [DllImport(DllName, CallingConvention = CallingConvention.StdCall)]
    internal static extern uint EdsGetPropertyData(
        IntPtr @ref,
        uint propertyId,
        int inParam,
        int propertySize,
        IntPtr outPropertyData);

    [DllImport(DllName, CallingConvention = CallingConvention.StdCall)]
    internal static extern uint EdsSetPropertyData(
        IntPtr @ref,
        uint propertyId,
        int inParam,
        int propertySize,
        IntPtr inPropertyData);

    [DllImport(DllName, CallingConvention = CallingConvention.StdCall)]
    internal static extern uint EdsGetPropertyDesc(
        IntPtr camera,
        uint propertyId,
        out EdsPropertyDesc outPropertyDesc);

    [DllImport(DllName, CallingConvention = CallingConvention.StdCall)]
    internal static extern uint EdsSendCommand(IntPtr camera, uint command, int inParam);

    [DllImport(DllName, CallingConvention = CallingConvention.StdCall)]
    internal static extern uint EdsCreateMemoryStream(ulong bufferSize, out IntPtr stream);

    [DllImport(DllName, CallingConvention = CallingConvention.StdCall)]
    internal static extern uint EdsCreateEvfImageRef(IntPtr stream, out IntPtr evfImageRef);

    [DllImport(DllName, CallingConvention = CallingConvention.StdCall)]
    internal static extern uint EdsDownloadEvfImage(IntPtr camera, IntPtr evfImageRef);

    [DllImport(DllName, CallingConvention = CallingConvention.StdCall)]
    internal static extern uint EdsGetPointer(IntPtr stream, out IntPtr pointer);

    [DllImport(DllName, CallingConvention = CallingConvention.StdCall)]
    internal static extern uint EdsGetLength(IntPtr stream, out ulong length);
}
