using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.Intrinsics;
using System.Runtime.Intrinsics.X86;
using Canon70DWebcam.Core.Models;

namespace Canon70DWebcam.Core.Imaging;

/// <summary>
/// A composed output frame. The buffers are owned by <see cref="FrameComposer"/> and are
/// reused on the next call; do not hold references past the current frame's processing.
/// </summary>
public sealed class ComposedFrame
{
    public required int Width { get; init; }

    public required int Height { get; init; }

    public required int SourceWidth { get; init; }

    public required int SourceHeight { get; init; }

    /// <summary>BGRA32 bytes for the preview.</summary>
    public required byte[] Bgra { get; init; }

    /// <summary>RGBA32 bytes for the UnityCapture shared-memory protocol, when requested.</summary>
    public byte[]? Rgba { get; init; }

    public required ScalingMode ScalingMode { get; init; }

    public required double ScaleFactor { get; init; }

    public bool IsUpscaled => ScaleFactor > 1.001;

    public bool IsLetterboxed =>
        ScalingMode == ScalingMode.Fit &&
        (Math.Abs(SourceWidth * ScaleFactor - Width) > 1 || Math.Abs(SourceHeight * ScaleFactor - Height) > 1);
}

/// <summary>Scales and pads/letterboxes a native camera frame for the virtual camera.</summary>
public sealed class FrameComposer
{
    private byte[] _bgra = Array.Empty<byte>();
    private byte[]? _rgba;
    private int _width;
    private int _height;

    public ComposedFrame Compose(
        VideoFrame source,
        int targetWidth,
        int targetHeight,
        ScalingMode scalingMode,
        bool includeRgba)
    {
        ArgumentNullException.ThrowIfNull(source);
        if (targetWidth is <= 0 or > 3840 || targetHeight is <= 0 or > 2160)
        {
            throw new ArgumentOutOfRangeException(
                nameof(targetWidth),
                $"Output size must be between 1x1 and 3840x2160; got {targetWidth}x{targetHeight}.");
        }

        EnsureBuffers(targetWidth, targetHeight, includeRgba);

        double scaleX = targetWidth / (double)source.Width;
        double scaleY = targetHeight / (double)source.Height;
        double scale = scalingMode == ScalingMode.Fit
            ? Math.Min(scaleX, scaleY)
            : Math.Max(scaleX, scaleY);

        if (source.Width == targetWidth && source.Height == targetHeight)
        {
            Buffer.BlockCopy(source.Pixels, 0, _bgra, 0, _bgra.Length);
        }
        else
        {
            DrawScaled(source, targetWidth, targetHeight, scalingMode);
            ForceOpaqueAlpha(_bgra);
        }

        if (includeRgba && _rgba is not null)
        {
            BgraToRgba(_bgra, _rgba, targetWidth, targetHeight);
        }

        return new ComposedFrame
        {
            Width = targetWidth,
            Height = targetHeight,
            SourceWidth = source.Width,
            SourceHeight = source.Height,
            Bgra = _bgra,
            Rgba = includeRgba ? _rgba : null,
            ScalingMode = scalingMode,
            ScaleFactor = scale,
        };
    }

    private void EnsureBuffers(int width, int height, bool includeRgba)
    {
        if (_width == width && _height == height && _bgra.Length > 0)
        {
            if (includeRgba && _rgba is null)
            {
                _rgba = new byte[checked(width * height * 4)];
            }

            return;
        }

        _width = width;
        _height = height;
        _bgra = new byte[checked(width * height * 4)];
        _rgba = includeRgba ? new byte[_bgra.Length] : null;
    }

    private unsafe void DrawScaled(VideoFrame source, int targetWidth, int targetHeight, ScalingMode scalingMode)
    {
        fixed (byte* sourcePointer = source.Pixels)
        fixed (byte* destinationPointer = _bgra)
        {
            using var sourceBitmap = new Bitmap(
                source.Width,
                source.Height,
                source.Width * 4,
                PixelFormat.Format32bppArgb,
                (IntPtr)sourcePointer);
            using var destinationBitmap = new Bitmap(
                targetWidth,
                targetHeight,
                targetWidth * 4,
                PixelFormat.Format32bppArgb,
                (IntPtr)destinationPointer);
            using Graphics graphics = Graphics.FromImage(destinationBitmap);

            graphics.Clear(Color.Black);
            graphics.CompositingMode = CompositingMode.SourceCopy;
            // 4K is a 4x upscale of a 960x640 feed. The bilinear high-quality path is
            // substantially cheaper and visually appropriate at that scale; smaller outputs
            // keep the sharper bicubic filter.
            graphics.InterpolationMode = (targetWidth > 2560 || targetHeight > 1440)
                ? InterpolationMode.HighQualityBilinear
                : InterpolationMode.HighQualityBicubic;
            graphics.PixelOffsetMode = PixelOffsetMode.HighQuality;
            graphics.SmoothingMode = SmoothingMode.HighQuality;
            graphics.CompositingQuality = CompositingQuality.HighQuality;

            double scale = scalingMode == ScalingMode.Fit
                ? Math.Min(targetWidth / (double)source.Width, targetHeight / (double)source.Height)
                : Math.Max(targetWidth / (double)source.Width, targetHeight / (double)source.Height);

            float drawWidth = (float)(source.Width * scale);
            float drawHeight = (float)(source.Height * scale);
            float x = (targetWidth - drawWidth) / 2f;
            float y = (targetHeight - drawHeight) / 2f;

            // TileFlipXY makes the bicubic filter mirror edge pixels instead of sampling
            // transparent black outside the source, which avoids dark/transparent fringes.
            using var imageAttributes = new ImageAttributes();
            imageAttributes.SetWrapMode(WrapMode.TileFlipXY);

            var destination = new Rectangle(
                (int)Math.Round(x),
                (int)Math.Round(y),
                (int)Math.Round(drawWidth),
                (int)Math.Round(drawHeight));

            graphics.DrawImage(
                sourceBitmap,
                destination,
                0,
                0,
                source.Width,
                source.Height,
                GraphicsUnit.Pixel,
                imageAttributes);
        }
    }

    private static unsafe void ForceOpaqueAlpha(byte[] bgra)
    {
        fixed (byte* pixels = bgra)
        {
            int offset = 0;
            if (Sse2.IsSupported)
            {
                Vector128<byte> alphaMask = Vector128.Create(
                    (byte)0, (byte)0, (byte)0, (byte)255,
                    (byte)0, (byte)0, (byte)0, (byte)255,
                    (byte)0, (byte)0, (byte)0, (byte)255,
                    (byte)0, (byte)0, (byte)0, (byte)255);

                for (; offset <= bgra.Length - 16; offset += 16)
                {
                    Vector128<byte> block = Vector128.Load(pixels + offset) | alphaMask;
                    Vector128.Store(block, pixels + offset);
                }
            }

            for (; offset < bgra.Length; offset += 4)
            {
                pixels[offset + 3] = 255;
            }
        }
    }

    private static unsafe void BgraToRgba(byte[] bgra, byte[] rgba, int width, int height)
    {
        int rowSize = checked(width * 4);

        fixed (byte* sourceBase = bgra)
        fixed (byte* destinationBase = rgba)
        {
            if (Ssse3.IsSupported)
            {
                // Reorder BGRA -> RGBA for four pixels at a time.
                Vector128<byte> channelMask = Vector128.Create(
                    (byte)2, (byte)1, (byte)0, (byte)3,
                    (byte)6, (byte)5, (byte)4, (byte)7,
                    (byte)10, (byte)9, (byte)8, (byte)11,
                    (byte)14, (byte)13, (byte)12, (byte)15);
                Vector128<byte> alphaMask = Vector128.Create(
                    (byte)0, (byte)0, (byte)0, (byte)255,
                    (byte)0, (byte)0, (byte)0, (byte)255,
                    (byte)0, (byte)0, (byte)0, (byte)255,
                    (byte)0, (byte)0, (byte)0, (byte)255);

                for (int y = 0; y < height; y++)
                {
                    byte* sourceRow = sourceBase + (height - 1 - y) * rowSize;
                    byte* destinationRow = destinationBase + y * rowSize;
                    int x = 0;

                    for (; x <= rowSize - 16; x += 16)
                    {
                        Vector128<byte> block = Ssse3.Shuffle(Vector128.Load(sourceRow + x), channelMask) | alphaMask;
                        Vector128.Store(block, destinationRow + x);
                    }

                    for (; x < rowSize; x += 4)
                    {
                        destinationRow[x] = sourceRow[x + 2];
                        destinationRow[x + 1] = sourceRow[x + 1];
                        destinationRow[x + 2] = sourceRow[x];
                        destinationRow[x + 3] = 255;
                    }
                }

                return;
            }

            for (int y = 0; y < height; y++)
            {
                int sourceRow = (height - 1 - y) * rowSize;
                int destinationRow = y * rowSize;

                for (int x = 0; x < rowSize; x += 4)
                {
                    rgba[destinationRow + x] = bgra[sourceRow + x + 2];
                    rgba[destinationRow + x + 1] = bgra[sourceRow + x + 1];
                    rgba[destinationRow + x + 2] = bgra[sourceRow + x];
                    rgba[destinationRow + x + 3] = 255;
                }
            }
        }
    }
}
