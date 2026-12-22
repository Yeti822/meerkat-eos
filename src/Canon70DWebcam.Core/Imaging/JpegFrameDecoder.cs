using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using Canon70DWebcam.Core.Models;

namespace Canon70DWebcam.Core.Imaging;

/// <summary>Decodes a camera live-view JPEG into a top-down BGRA32 frame.</summary>
public static class JpegFrameDecoder
{
    public static VideoFrame Decode(byte[] jpegBytes, long sequence)
    {
        ArgumentNullException.ThrowIfNull(jpegBytes);

        using var stream = new MemoryStream(jpegBytes, writable: false);
        using var bitmap = new Bitmap(stream);
        byte[] pixels = ExtractBgra(bitmap);

        return new VideoFrame(pixels, bitmap.Width, bitmap.Height, sequence, DateTimeOffset.UtcNow);
    }

    private static byte[] ExtractBgra(Bitmap source)
    {
        int width = source.Width;
        int height = source.Height;

        if (source.PixelFormat == PixelFormat.Format24bppRgb)
        {
            BitmapData data = source.LockBits(
                new Rectangle(0, 0, width, height),
                ImageLockMode.ReadOnly,
                PixelFormat.Format24bppRgb);
            try
            {
                byte[] destination = new byte[checked(width * height * 4)];
                int sourceStride = data.Stride;
                int sourceRowSize = checked(width * 3);
                byte[] row = new byte[sourceRowSize];

                for (int y = 0; y < height; y++)
                {
                    Marshal.Copy(data.Scan0 + y * sourceStride, row, 0, sourceRowSize);
                    int destinationRow = y * width * 4;

                    for (int x = 0; x < width; x++)
                    {
                        int s = x * 3;
                        int d = destinationRow + x * 4;
                        destination[d] = row[s];
                        destination[d + 1] = row[s + 1];
                        destination[d + 2] = row[s + 2];
                        destination[d + 3] = 255;
                    }
                }

                return destination;
            }
            finally
            {
                source.UnlockBits(data);
            }
        }

        if (source.PixelFormat is PixelFormat.Format32bppArgb or PixelFormat.Format32bppRgb or PixelFormat.Format32bppPArgb)
        {
            BitmapData data = source.LockBits(
                new Rectangle(0, 0, width, height),
                ImageLockMode.ReadOnly,
                PixelFormat.Format32bppArgb);
            try
            {
                byte[] destination = new byte[checked(width * height * 4)];
                int rowSize = width * 4;

                for (int y = 0; y < height; y++)
                {
                    int destinationRow = y * width * 4;
                    Marshal.Copy(data.Scan0 + y * data.Stride, destination, destinationRow, rowSize);
                }

                for (int i = 3; i < destination.Length; i += 4)
                {
                    destination[i] = 255;
                }

                return destination;
            }
            finally
            {
                source.UnlockBits(data);
            }
        }

        // Rare decoders produce indexed or 16-bit bitmaps. Let GDI+ normalise those.
        using var normalised = new Bitmap(width, height, PixelFormat.Format32bppArgb);
        using (Graphics graphics = Graphics.FromImage(normalised))
        {
            graphics.CompositingMode = System.Drawing.Drawing2D.CompositingMode.SourceCopy;
            graphics.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.NearestNeighbor;
            graphics.PixelOffsetMode = System.Drawing.Drawing2D.PixelOffsetMode.HighQuality;
            graphics.DrawImage(source, new Rectangle(0, 0, width, height), 0, 0, width, height, GraphicsUnit.Pixel);
        }

        BitmapData fallback = normalised.LockBits(
            new Rectangle(0, 0, width, height),
            ImageLockMode.ReadOnly,
            PixelFormat.Format32bppArgb);
        try
        {
            byte[] destination = new byte[checked(width * height * 4)];
            for (int y = 0; y < height; y++)
            {
                Marshal.Copy(fallback.Scan0 + y * fallback.Stride, destination, y * width * 4, width * 4);
            }

            for (int i = 3; i < destination.Length; i += 4)
            {
                destination[i] = 255;
            }

            return destination;
        }
        finally
        {
            normalised.UnlockBits(fallback);
        }
    }
}
