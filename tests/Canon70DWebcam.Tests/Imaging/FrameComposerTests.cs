using Canon70DWebcam.Core.Imaging;
using Canon70DWebcam.Core.Models;

namespace Canon70DWebcam.Tests.Imaging;

public class FrameComposerTests
{
    private static VideoFrame MakeFrame(int width, int height, Func<int, int, (byte Blue, byte Green, byte Red)> colorAt)
    {
        var pixels = new byte[width * height * 4];
        for (int y = 0; y < height; y++)
        {
            for (int x = 0; x < width; x++)
            {
                (byte blue, byte green, byte red) = colorAt(x, y);
                int offset = (y * width + x) * 4;
                pixels[offset] = blue;
                pixels[offset + 1] = green;
                pixels[offset + 2] = red;
                pixels[offset + 3] = 255;
            }
        }

        return new VideoFrame(pixels, width, height, 1, DateTimeOffset.UtcNow);
    }

    [Fact]
    public void Compose_ProducesUprightPreview_AndVerticallyFlippedRgbaForUnityCapture()
    {
        // Top row: A (left), B (right). Bottom row: C (left), D (right).
        (byte, byte, byte)[] colors =
        {
            (10, 20, 30),     // A
            (40, 50, 60),     // B
            (70, 80, 90),     // C
            (100, 110, 120),  // D
        };

        VideoFrame source = MakeFrame(2, 2, (x, y) => colors[y * 2 + x]);
        var composer = new FrameComposer();

        ComposedFrame composed = composer.Compose(source, 2, 2, ScalingMode.Fit, includeRgba: true);

        // Preview: top-left is A, in BGRA order.
        Assert.Equal(10, composed.Bgra[0]);
        Assert.Equal(20, composed.Bgra[1]);
        Assert.Equal(30, composed.Bgra[2]);
        Assert.Equal(255, composed.Bgra[3]);

        // Virtual camera: the sender expects bottom-up rows, so top-left is C and RGB is
        // stored in RGBA order.
        Assert.NotNull(composed.Rgba);
        byte[] rgba = composed.Rgba!;
        Assert.Equal(90, rgba[0]);    // C red
        Assert.Equal(80, rgba[1]);    // C green
        Assert.Equal(70, rgba[2]);    // C blue
        Assert.Equal(255, rgba[3]);

        Assert.Equal(120, rgba[4]);   // D red
        Assert.Equal(110, rgba[5]);
        Assert.Equal(100, rgba[6]);

        Assert.Equal(30, rgba[8]);    // bottom-left is A red
        Assert.Equal(20, rgba[9]);
        Assert.Equal(10, rgba[10]);
    }

    [Fact]
    public void Compose_Fit_LetterboxesAndCentresTheScaledImage()
    {
        VideoFrame source = MakeFrame(4, 2, (_, _) => (200, 100, 50));
        var composer = new FrameComposer();

        ComposedFrame composed = composer.Compose(source, 8, 8, ScalingMode.Fit, includeRgba: false);

        Assert.True(composed.IsLetterboxed);
        Assert.Equal(2.0, composed.ScaleFactor, 3);

        // 4x2 scaled by 2 becomes 8x4 and is vertically centred at y=2..5.
        AssertPixel(composed.Bgra, 8, 0, 0, 0, 0, 0);
        AssertPixel(composed.Bgra, 8, 4, 1, 0, 0, 0);
        AssertPixel(composed.Bgra, 8, 4, 2, 200, 100, 50, tolerance: 25);
        AssertPixel(composed.Bgra, 8, 0, 5, 200, 100, 50, tolerance: 25);
        AssertPixel(composed.Bgra, 8, 7, 6, 0, 0, 0);
    }

    [Fact]
    public void Compose_Fill_CropsAndDoesNotLeaveLetterboxBars()
    {
        VideoFrame source = MakeFrame(4, 2, (_, _) => (200, 100, 50));
        var composer = new FrameComposer();

        ComposedFrame composed = composer.Compose(source, 8, 8, ScalingMode.Fill, includeRgba: false);

        Assert.False(composed.IsLetterboxed);
        Assert.Equal(4.0, composed.ScaleFactor, 3);

        AssertPixel(composed.Bgra, 8, 0, 0, 200, 100, 50, tolerance: 25);
        AssertPixel(composed.Bgra, 8, 7, 0, 200, 100, 50, tolerance: 25);
        AssertPixel(composed.Bgra, 8, 0, 7, 200, 100, 50, tolerance: 25);
        AssertPixel(composed.Bgra, 8, 7, 7, 200, 100, 50, tolerance: 25);
    }

    [Theory]
    [InlineData(2560, 1440)]
    [InlineData(3840, 2160)]
    public void Compose_SupportsHigherResolutionOutputs(int width, int height)
    {
        VideoFrame source = MakeFrame(16, 9, (_, _) => (10, 20, 30));
        var composer = new FrameComposer();

        ComposedFrame composed = composer.Compose(source, width, height, ScalingMode.Fit, includeRgba: true);

        Assert.Equal(width, composed.Width);
        Assert.Equal(height, composed.Height);
        Assert.True(composed.IsUpscaled);
        Assert.Equal(width * height * 4, composed.Bgra.Length);
        Assert.NotNull(composed.Rgba);
        byte[] rgba = composed.Rgba!;
        Assert.Equal(width * height * 4, rgba.Length);
        Assert.Equal(30, rgba[0]);
        Assert.Equal(20, rgba[1]);
        Assert.Equal(10, rgba[2]);
        Assert.Equal(255, rgba[3]);
    }

    [Fact]
    public void Compose_RejectsOversizedTarget()
    {
        VideoFrame source = MakeFrame(2, 2, (_, _) => (1, 2, 3));
        var composer = new FrameComposer();

        Assert.Throws<ArgumentOutOfRangeException>(
            () => composer.Compose(source, 3841, 1080, ScalingMode.Fit, includeRgba: false));
    }

    private static void AssertPixel(
        byte[] bgra,
        int width,
        int x,
        int y,
        byte blue,
        byte green,
        byte red,
        int tolerance = 0)
    {
        int offset = (y * width + x) * 4;
        Assert.InRange(bgra[offset], blue - tolerance, blue + tolerance);
        Assert.InRange(bgra[offset + 1], green - tolerance, green + tolerance);
        Assert.InRange(bgra[offset + 2], red - tolerance, red + tolerance);
        Assert.Equal(255, bgra[offset + 3]);
    }
}
