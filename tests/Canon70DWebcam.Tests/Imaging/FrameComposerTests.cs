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

        ComposedFrame composed = composer.Compose(source, includeRgba: true);

        // Preview: top-left is A, in BGRA order, using the source buffer without copying.
        Assert.Same(source.Pixels, composed.Bgra);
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
    public void Compose_KeepsTheCameraFrameAtItsNativeSize()
    {
        VideoFrame source = MakeFrame(7, 5, (_, _) => (10, 20, 30));
        var composer = new FrameComposer();

        ComposedFrame composed = composer.Compose(source, includeRgba: true);

        Assert.Equal(7, composed.Width);
        Assert.Equal(5, composed.Height);
        Assert.Same(source.Pixels, composed.Bgra);
        Assert.NotNull(composed.Rgba);
        Assert.Equal(7 * 5 * 4, composed.Rgba!.Length);
    }

    [Fact]
    public void Compose_OmitsRgbaWhenTheVirtualCameraIsNotOpen()
    {
        VideoFrame source = MakeFrame(4, 2, (_, _) => (1, 2, 3));
        var composer = new FrameComposer();

        ComposedFrame composed = composer.Compose(source, includeRgba: false);

        Assert.Null(composed.Rgba);
        Assert.Same(source.Pixels, composed.Bgra);
    }

    [Fact]
    public void Compose_ReusesItsRgbaBufferBetweenFrames()
    {
        var composer = new FrameComposer();
        VideoFrame first = MakeFrame(4, 2, (_, _) => (1, 2, 3));
        VideoFrame second = MakeFrame(4, 2, (_, _) => (4, 5, 6));

        ComposedFrame firstComposed = composer.Compose(first, includeRgba: true);
        ComposedFrame secondComposed = composer.Compose(second, includeRgba: true);

        Assert.NotNull(firstComposed.Rgba);
        Assert.NotNull(secondComposed.Rgba);
        Assert.Same(firstComposed.Rgba, secondComposed.Rgba);
    }
}
