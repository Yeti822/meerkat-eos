namespace Canon70DWebcam.Core.Models;

/// <summary>Camera settings the application can read or write through EDSDK.</summary>
public enum CameraSetting
{
    ShutterSpeed,
    Aperture,
    Iso,
    ExposureCompensation,
    MeteringMode,
    WhiteBalance,
    ColorTemperature,
    PictureStyle,
    AfMode,
    LiveViewAfMode
}

/// <summary>Manual focus drive steps exposed by EDSDK.</summary>
public enum FocusStep
{
    Near1,
    Near2,
    Near3,
    Far1,
    Far2,
    Far3
}

/// <summary>A selectable value for a camera setting.</summary>
public sealed record CameraOption(uint Value, string Label)
{
    public override string ToString() => Label;
}
