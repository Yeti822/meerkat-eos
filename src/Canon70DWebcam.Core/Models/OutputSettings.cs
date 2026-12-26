namespace Canon70DWebcam.Core.Models;

/// <summary>How the source picture is placed into the selected output frame.</summary>
public enum OutputScalingMode
{
    /// <summary>Preserve the aspect ratio; add bars if needed.</summary>
    Fit,

    /// <summary>Fill the whole output frame; changes the aspect ratio.</summary>
    Stretch,

    /// <summary>Fill the whole output frame; preserve aspect and crop the edges.</summary>
    Crop
}

/// <summary>Selected virtual-camera output size and fitting mode.</summary>
public sealed record OutputSettings(int Width, int Height, OutputScalingMode Mode)
{
    public const int DefaultWidth = 960;
    public const int DefaultHeight = 720;

    public static OutputSettings Default { get; } = new(
        DefaultWidth,
        DefaultHeight,
        OutputScalingMode.Fit);

    public string ResolutionLabel => $"{Width}×{Height}";

    public string ScalingModeLabel => Mode switch
    {
        OutputScalingMode.Stretch => "Stretch",
        OutputScalingMode.Crop => "Crop",
        _ => "Fit",
    };
}
