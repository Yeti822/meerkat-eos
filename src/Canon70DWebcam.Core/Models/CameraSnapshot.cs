namespace Canon70DWebcam.Core.Models;

/// <summary>
/// A complete point-in-time view of camera settings and the values currently accepted
/// by the camera. A null value means the setting could not be read.
/// </summary>
public sealed class CameraSnapshot
{
    public CameraInfo Info { get; init; } = CameraInfo.Unknown;

    public uint? AeMode { get; init; }

    public uint? Aperture { get; init; }

    public uint? ShutterSpeed { get; init; }

    public uint? Iso { get; init; }

    public uint? ExposureCompensation { get; init; }

    public uint? MeteringMode { get; init; }

    public uint? WhiteBalance { get; init; }

    public uint? ColorTemperature { get; init; }

    public uint? PictureStyle { get; init; }

    public uint? AfMode { get; init; }

    public uint? LiveViewAfMode { get; init; }

    public IReadOnlyList<CameraOption> ApertureOptions { get; init; } = Array.Empty<CameraOption>();

    public IReadOnlyList<CameraOption> ShutterSpeedOptions { get; init; } = Array.Empty<CameraOption>();

    public IReadOnlyList<CameraOption> IsoOptions { get; init; } = Array.Empty<CameraOption>();

    public IReadOnlyList<CameraOption> ExposureCompensationOptions { get; init; } = Array.Empty<CameraOption>();

    public IReadOnlyList<CameraOption> MeteringModeOptions { get; init; } = Array.Empty<CameraOption>();

    public IReadOnlyList<CameraOption> WhiteBalanceOptions { get; init; } = Array.Empty<CameraOption>();

    public IReadOnlyList<CameraOption> ColorTemperatureOptions { get; init; } = Array.Empty<CameraOption>();

    public IReadOnlyList<CameraOption> PictureStyleOptions { get; init; } = Array.Empty<CameraOption>();

    public IReadOnlyList<CameraOption> AfModeOptions { get; init; } = Array.Empty<CameraOption>();

    public IReadOnlyList<CameraOption> LiveViewAfModeOptions { get; init; } = Array.Empty<CameraOption>();
}
