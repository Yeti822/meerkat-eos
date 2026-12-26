using Canon70DWebcam.Core.Models;

namespace Canon70DWebcam.App.ViewModels;

public enum CameraSourceKind
{
    Canon70D,
    TestPattern
}

public sealed record SourceOption(CameraSourceKind Kind, string Label)
{
    public override string ToString() => Label;
}

public sealed record OutputResolutionOption(int Width, int Height, string Label)
{
    public override string ToString() => Label;
}

public sealed record OutputScalingModeOption(OutputScalingMode Mode, string Label)
{
    public override string ToString() => Label;
}

public enum StatusSeverity
{
    Info,
    Success,
    Warning,
    Error
}

public sealed class PreviewFrameEventArgs : EventArgs
{
    public PreviewFrameEventArgs(byte[] pixels, int width, int height)
    {
        Pixels = pixels;
        Width = width;
        Height = height;
    }

    public byte[] Pixels { get; }

    public int Width { get; }

    public int Height { get; }
}
