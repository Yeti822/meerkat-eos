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

        ComposedFrame composed = composer.Compose(
            source, 2, 2, OutputScalingMode.Fit, includeRgba: true);

        Assert.Equal(2, composed.Width);
        Assert.Equal(2, composed.Height);
        Assert.Equal(2, composed.SourceWidth);
        Assert.Equal(2, composed.SourceHeight);
        Assert.Equal(OutputScalingMode.Fit, composed.ScalingMode);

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
    public void DefaultOutput_Is960x720ForOBS()
    {
        Assert.Equal(960, FrameComposer.DefaultOutputWidth);
        Assert.Equal(720, FrameComposer.DefaultOutputHeight);
    }

    [Fact]
    public void Compose_FitCentresA960x640FrameAtOneToOneIn960x720WithBars()
    {
        // Equivalent to the 70D's 960x640 (3:2) source in the 960x720 (4:3) output.
        VideoFrame source = MakeFrame(8, 6, (x, y) => ((byte)(y + 1), (byte)(x + 10), 200));
        var composer = new FrameComposer();

        ComposedFrame composed = composer.Compose(
            source, 8, 8, OutputScalingMode.Fit, includeRgba: true);

        Assert.Equal(8, composed.Width);
        Assert.Equal(8, composed.Height);

        AssertBlack(composed.Bgra, 8, 0, 0);
        AssertBlack(composed.Bgra, 8, 7, 0);
        AssertBlack(composed.Bgra, 8, 0, 7);
        AssertBlack(composed.Bgra, 8, 7, 7);

        // Content row 0 is at output row 1; content row 5 is at output row 6.
        AssertPixel(composed.Bgra, 8, 0, 1, 1, 10, 200);
        AssertPixel(composed.Bgra, 8, 7, 1, 1, 17, 200);
        AssertPixel(composed.Bgra, 8, 0, 6, 6, 10, 200);
        AssertPixel(composed.Bgra, 8, 7, 6, 6, 17, 200);
    }

    [Fact]
    public void Compose_FitUpscalesWhenTheTargetIsLarger()
    {
        VideoFrame source = MakeFrame(4, 2, (_, _) => (10, 20, 30));
        var composer = new FrameComposer();

        ComposedFrame composed = composer.Compose(
            source, 8, 8, OutputScalingMode.Fit, includeRgba: false);

        // Fit scales 4x2 by 2 to 8x4 and centres it vertically at rows 2..5.
        AssertBlack(composed.Bgra, 8, 0, 0);
        AssertBlack(composed.Bgra, 8, 7, 0);
        AssertPixel(composed.Bgra, 8, 0, 2, 10, 20, 30, tolerance: 35);
        AssertPixel(composed.Bgra, 8, 7, 5, 10, 20, 30, tolerance: 35);
        AssertBlack(composed.Bgra, 8, 0, 7);
    }

    [Fact]
    public void Compose_FitDownscalesAndAddsPillarboxBars()
    {
        // 16x12 (4:3) into 16x9 (16:9): downsized to 12x9, centred with 2px bars.
        VideoFrame source = MakeFrame(16, 12, (_, _) => (200, 100, 50));
        var composer = new FrameComposer();

        ComposedFrame composed = composer.Compose(
            source, 16, 9, OutputScalingMode.Fit, includeRgba: false);

        AssertBlack(composed.Bgra, 16, 0, 4);
        AssertBlack(composed.Bgra, 16, 15, 4);
        AssertPixel(composed.Bgra, 16, 8, 4, 200, 100, 50, tolerance: 35);
    }

    [Fact]
    public void Compose_StretchFillsTheTargetAndChangesAspect()
    {
        VideoFrame source = MakeFrame(8, 6, (_, _) => (200, 100, 50));
        var composer = new FrameComposer();

        ComposedFrame composed = composer.Compose(
            source, 8, 8, OutputScalingMode.Stretch, includeRgba: false);

        // The whole target is image, including the rows that would be bars in Fit.
        AssertPixel(composed.Bgra, 8, 0, 0, 200, 100, 50, tolerance: 35);
        AssertPixel(composed.Bgra, 8, 7, 7, 200, 100, 50, tolerance: 35);
    }

    [Fact]
    public void Compose_CropFillsAndCropsTheEdges()
    {
        // 24x18 cropped to 24x12 at 1:1: top and bottom 3 rows are cut.
        VideoFrame source = MakeFrame(24, 18, (x, y) => ((byte)(y + 1), (byte)(x + 10), 200));
        var composer = new FrameComposer();

        ComposedFrame composed = composer.Compose(
            source, 24, 12, OutputScalingMode.Crop, includeRgba: false);

        AssertPixel(composed.Bgra, 24, 0, 0, 4, 10, 200);
        AssertPixel(composed.Bgra, 24, 23, 0, 4, 33, 200);
        AssertPixel(composed.Bgra, 24, 0, 11, 15, 10, 200);
        AssertPixel(composed.Bgra, 24, 23, 11, 15, 33, 200);
    }

    [Fact]
    public void Compose_OmitsRgbaWhenTheVirtualCameraIsNotOpen()
    {
        VideoFrame source = MakeFrame(4, 2, (_, _) => (1, 2, 3));
        var composer = new FrameComposer();

        ComposedFrame composed = composer.Compose(
            source, 8, 8, OutputScalingMode.Fit, includeRgba: false);

        Assert.Null(composed.Rgba);
        Assert.Equal(8 * 8 * 4, composed.Bgra.Length);
    }

    [Fact]
    public void Compose_ReusesItsOwnedBuffersBetweenFrames()
    {
        var composer = new FrameComposer();
        VideoFrame first = MakeFrame(4, 2, (_, _) => (1, 2, 3));
        VideoFrame second = MakeFrame(4, 2, (_, _) => (4, 5, 6));

        ComposedFrame firstComposed = composer.Compose(
            first, 8, 8, OutputScalingMode.Fit, includeRgba: true);
        ComposedFrame secondComposed = composer.Compose(
            second, 8, 8, OutputScalingMode.Fit, includeRgba: true);

        Assert.NotNull(firstComposed.Rgba);
        Assert.NotNull(secondComposed.Rgba);
        Assert.Same(firstComposed.Rgba, secondComposed.Rgba);
        Assert.Same(firstComposed.Bgra, secondComposed.Bgra);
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

    private static void AssertBlack(byte[] bgra, int width, int x, int y)
    {
        int offset = (y * width + x) * 4;
        Assert.Equal(0, bgra[offset]);
        Assert.Equal(0, bgra[offset + 1]);
        Assert.Equal(0, bgra[offset + 2]);
        Assert.Equal(255, bgra[offset + 3]);
    }
}
