using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;
using System.Runtime.Intrinsics.X86;
using Canon70DWebcam.Core.Models;

namespace Canon70DWebcam.Core.Imaging;

/// <summary>
/// A composed output frame. The BGRA and RGBA buffers are owned by
/// <see cref="FrameComposer"/> and are reused on the next call; do not hold references past
/// the current frame's processing.
/// </summary>
public sealed class ComposedFrame
{
    public required int Width { get; init; }

    public required int Height { get; init; }

    public required int SourceWidth { get; init; }

    public required int SourceHeight { get; init; }

    /// <summary>Top-down BGRA32 bytes for the preview, including any bars.</summary>
    public required byte[] Bgra { get; init; }

    /// <summary>Bottom-up RGBA32 bytes for the UnityCapture shared-memory protocol.</summary>
    public byte[]? Rgba { get; init; }

    public required OutputScalingMode ScalingMode { get; init; }
}

/// <summary>
/// Fits, stretches or crops a camera frame into the selected output size. The common
/// 960x640 -> 960x720 Fit case stays at 1:1 and is a fast centred copy; the other modes
/// use GDI+ for scaling and cropping.
/// </summary>
public sealed class FrameComposer
{
    public const int DefaultOutputWidth = OutputSettings.DefaultWidth;
    public const int DefaultOutputHeight = OutputSettings.DefaultHeight;

    private byte[] _bgra = Array.Empty<byte>();
    private byte[]? _rgba;
    private int _lastTargetWidth = -1;
    private int _lastTargetHeight = -1;
    private int _lastSourceWidth = -1;
    private int _lastSourceHeight = -1;
    private OutputScalingMode _lastMode = OutputScalingMode.Fit;

    public ComposedFrame Compose(
        VideoFrame source,
        int targetWidth,
        int targetHeight,
        OutputScalingMode scalingMode,
        bool includeRgba)
    {
        ArgumentNullException.ThrowIfNull(source);
        if (targetWidth is <= 0 or > 3840 || targetHeight is <= 0 or > 2160)
        {
            throw new ArgumentOutOfRangeException(
                nameof(targetWidth),
                $"Output size must be between 1x1 and 3840x2160; got {targetWidth}x{targetHeight}.");
        }

        bool stateChanged =
            _lastTargetWidth != targetWidth ||
            _lastTargetHeight != targetHeight ||
            _lastSourceWidth != source.Width ||
            _lastSourceHeight != source.Height ||
            _lastMode != scalingMode;

        EnsureBuffers(targetWidth, targetHeight, includeRgba);

        bool sameSize = source.Width == targetWidth && source.Height == targetHeight;
        if (sameSize)
        {
            Buffer.BlockCopy(source.Pixels, 0, _bgra, 0, _bgra.Length);
        }
        else if (scalingMode == OutputScalingMode.Fit)
        {
            double scale = Math.Min(
                targetWidth / (double)source.Width,
                targetHeight / (double)source.Height);

            if (Math.Abs(scale - 1.0) < 0.000001)
            {
                if (stateChanged)
                {
                    FillBlack();
                }

                CopyCentered(source, targetWidth, targetHeight);
            }
            else
            {
                DrawScaled(source, targetWidth, targetHeight, scalingMode);
                ForceOpaqueAlpha(_bgra);
            }
        }
        else if (scalingMode == OutputScalingMode.Crop &&
                 source.Width == targetWidth &&
                 source.Height >= targetHeight)
        {
            CopyVerticalCrop(source, targetHeight);
        }
        else if (scalingMode == OutputScalingMode.Crop &&
                 source.Height == targetHeight &&
                 source.Width >= targetWidth)
        {
            CopyHorizontalCrop(source, targetWidth);
        }
        else
        {
            DrawScaled(source, targetWidth, targetHeight, scalingMode);
            ForceOpaqueAlpha(_bgra);
        }

        _lastTargetWidth = targetWidth;
        _lastTargetHeight = targetHeight;
        _lastSourceWidth = source.Width;
        _lastSourceHeight = source.Height;
        _lastMode = scalingMode;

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
        };
    }

    private void EnsureBuffers(int width, int height, bool includeRgba)
    {
        int required = checked(width * height * 4);
        if (_bgra.Length == required)
        {
            if (includeRgba && _rgba is null)
            {
                _rgba = new byte[required];
            }

            return;
        }

        _bgra = new byte[required];
        _rgba = includeRgba ? new byte[required] : null;
    }

    private void FillBlack()
    {
        Span<uint> pixels = MemoryMarshal.Cast<byte, uint>(_bgra.AsSpan());
        pixels.Fill(0xFF000000u);
    }

    private void CopyCentered(VideoFrame source, int targetWidth, int targetHeight)
    {
        int sourceRow = checked(source.Width * 4);
        int targetRow = checked(targetWidth * 4);
        int left = (targetWidth - source.Width) / 2;
        int top = (targetHeight - source.Height) / 2;

        if (left == 0 && source.Width == targetWidth)
        {
            Buffer.BlockCopy(
                source.Pixels,
                0,
                _bgra,
                checked(top * targetRow),
                checked(source.Height * targetRow));
            return;
        }

        int destinationLeftBytes = checked(left * 4);
        for (int y = 0; y < source.Height; y++)
        {
            Buffer.BlockCopy(
                source.Pixels,
                y * sourceRow,
                _bgra,
                (top + y) * targetRow + destinationLeftBytes,
                sourceRow);
        }
    }

    private void CopyVerticalCrop(VideoFrame source, int targetHeight)
    {
        int rowSize = checked(source.Width * 4);
        int top = (source.Height - targetHeight) / 2;
        Buffer.BlockCopy(
            source.Pixels,
            top * rowSize,
            _bgra,
            0,
            targetHeight * rowSize);
    }

    private void CopyHorizontalCrop(VideoFrame source, int targetWidth)
    {
        int sourceRow = checked(source.Width * 4);
        int targetRow = checked(targetWidth * 4);
        int left = (source.Width - targetWidth) / 2;
        int leftBytes = checked(left * 4);

        for (int y = 0; y < source.Height; y++)
        {
            Buffer.BlockCopy(
                source.Pixels,
                y * sourceRow + leftBytes,
                _bgra,
                y * targetRow,
                targetRow);
        }
    }

    private unsafe void DrawScaled(
        VideoFrame source,
        int targetWidth,
        int targetHeight,
        OutputScalingMode scalingMode)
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
            graphics.InterpolationMode = (targetWidth > 2560 || targetHeight > 1440)
                ? InterpolationMode.HighQualityBilinear
                : InterpolationMode.HighQualityBicubic;
            graphics.PixelOffsetMode = PixelOffsetMode.HighQuality;
            graphics.SmoothingMode = SmoothingMode.HighQuality;
            graphics.CompositingQuality = CompositingQuality.HighQuality;

            double scaleX = targetWidth / (double)source.Width;
            double scaleY = targetHeight / (double)source.Height;
            double scale = scalingMode switch
            {
                OutputScalingMode.Stretch => 1.0,
                OutputScalingMode.Crop => Math.Max(scaleX, scaleY),
                _ => Math.Min(scaleX, scaleY),
            };

            float drawWidth = scalingMode == OutputScalingMode.Stretch
                ? targetWidth
                : (float)(source.Width * scale);
            float drawHeight = scalingMode == OutputScalingMode.Stretch
                ? targetHeight
                : (float)(source.Height * scale);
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
