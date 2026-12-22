namespace Canon70DWebcam.Core.Models;

/// <summary>Desired frame size and fitting behaviour for the virtual camera and preview.</summary>
public sealed record OutputSettings(int Width, int Height, ScalingMode ScalingMode)
{
    public static OutputSettings Default { get; } = new(1920, 1080, ScalingMode.Fit);

    public string ResolutionLabel => $"{Width}×{Height}";
}
