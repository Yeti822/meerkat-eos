using System.Drawing;
using System.Drawing.Imaging;
using Canon70DWebcam.Core.Imaging;

namespace Canon70DWebcam.Tests.Imaging;

public class JpegFrameDecoderTests
{
    [Fact]
    public void Decode_ReturnsCorrectDimensions_TopDownBgra_AndOpaqueAlpha()
    {
        const int width = 64;
        const int height = 48;
        using var bitmap = new Bitmap(width, height, PixelFormat.Format24bppRgb);
        using (Graphics graphics = Graphics.FromImage(bitmap))
        {
            graphics.Clear(Color.Red);
            graphics.FillRectangle(Brushes.Blue, 0, height / 2, width, height / 2);
        }

        using var stream = new MemoryStream();
        bitmap.Save(stream, ImageFormat.Jpeg);
        byte[] jpeg = stream.ToArray();

        var frame = JpegFrameDecoder.Decode(jpeg, sequence: 7);

        Assert.Equal(width, frame.Width);
        Assert.Equal(height, frame.Height);
        Assert.Equal(width * height * 4, frame.Pixels.Length);
        Assert.Equal(7, frame.Sequence);

        int topCenter = Offset(frame.Width, frame.Width / 2, height / 4);
        Assert.True(frame.Pixels[topCenter + 2] > 180); // red
        Assert.True(frame.Pixels[topCenter] < 80);      // not blue
        Assert.Equal(255, frame.Pixels[topCenter + 3]);

        int bottomCenter = Offset(frame.Width, frame.Width / 2, height * 3 / 4);
        Assert.True(frame.Pixels[bottomCenter] > 180);  // blue
        Assert.True(frame.Pixels[bottomCenter + 2] < 80);
        Assert.Equal(255, frame.Pixels[bottomCenter + 3]);
    }

    private static int Offset(int width, int x, int y) => (y * width + x) * 4;
}
