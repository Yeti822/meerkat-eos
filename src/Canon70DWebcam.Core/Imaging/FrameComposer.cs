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

    /// <summary>Top-down BGRA32 bytes for the preview, including any padding.</summary>
    public required byte[] Bgra { get; init; }

    /// <summary>Bottom-up RGBA32 bytes for the UnityCapture shared-memory protocol.</summary>
    public byte[]? Rgba { get; init; }
}

/// <summary>
/// Fits a camera frame into the fixed Meerkat OBS output without upscaling. 960x720 is a
/// standard UnityCapture/OBS mode, so the virtual-camera filter can use it as its default
/// instead of a 16:9 mode. A 960x640 70D frame stays at 1:1 and is centred with 40-pixel
/// black bars top and bottom. Larger frames are downscaled; smaller frames are never
/// enlarged.
/// </summary>
public sealed class FrameComposer
{
    public const int DefaultOutputWidth = 960;
    public const int DefaultOutputHeight = 720;

    private readonly int _targetWidth;
    private readonly int _targetHeight;
    private byte[] _bgra = Array.Empty<byte>();
    private byte[]? _rgba;
    private int _lastSourceWidth = -1;
    private int _lastSourceHeight = -1;
    private bool _lastWasScaled;

    public FrameComposer(
        int targetWidth = DefaultOutputWidth,
        int targetHeight = DefaultOutputHeight)
    {
        if (targetWidth is <= 0 or > 3840 || targetHeight is <= 0 or > 2160)
        {
            throw new ArgumentOutOfRangeException(
                nameof(targetWidth),
                $"Output size must be between 1x1 and 3840x2160; got {targetWidth}x{targetHeight}.");
        }

        _targetWidth = targetWidth;
        _targetHeight = targetHeight;
    }

    public int OutputWidth => _targetWidth;

    public int OutputHeight => _targetHeight;

    public ComposedFrame Compose(VideoFrame source, bool includeRgba)
    {
        ArgumentNullException.ThrowIfNull(source);
        EnsureBuffers(includeRgba);

        bool sourceFitsAtOneToOne =
            source.Width <= _targetWidth && source.Height <= _targetHeight;

        if (sourceFitsAtOneToOne)
        {
            if (_lastWasScaled ||
                _lastSourceWidth != source.Width ||
                _lastSourceHeight != source.Height)
            {
                FillBlack();
            }

            CopyCentered(source);
        }
        else
        {
            DrawFitted(source);
            ForceOpaqueAlpha(_bgra);
        }

        _lastSourceWidth = source.Width;
        _lastSourceHeight = source.Height;
        _lastWasScaled = !sourceFitsAtOneToOne;

        if (includeRgba && _rgba is not null)
        {
            BgraToRgba(_bgra, _rgba, _targetWidth, _targetHeight);
        }

        return new ComposedFrame
        {
            Width = _targetWidth,
            Height = _targetHeight,
            SourceWidth = source.Width,
            SourceHeight = source.Height,
            Bgra = _bgra,
            Rgba = includeRgba ? _rgba : null,
        };
    }

    private void EnsureBuffers(bool includeRgba)
    {
        int required = checked(_targetWidth * _targetHeight * 4);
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
        FillBlack();
        _lastSourceWidth = -1;
        _lastSourceHeight = -1;
        _lastWasScaled = false;
    }

    private void FillBlack()
    {
        Span<uint> pixels = MemoryMarshal.Cast<byte, uint>(_bgra.AsSpan());
        pixels.Fill(0xFF000000u);
    }

    private void CopyCentered(VideoFrame source)
    {
        int sourceRow = checked(source.Width * 4);
        int targetRow = checked(_targetWidth * 4);
        int left = (_targetWidth - source.Width) / 2;
        int top = (_targetHeight - source.Height) / 2;

        if (left == 0 && source.Width == _targetWidth)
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

    private unsafe void DrawFitted(VideoFrame source)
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
                _targetWidth,
                _targetHeight,
                _targetWidth * 4,
                PixelFormat.Format32bppArgb,
                (IntPtr)destinationPointer);
            using Graphics graphics = Graphics.FromImage(destinationBitmap);

            graphics.Clear(Color.Black);
            graphics.CompositingMode = CompositingMode.SourceCopy;
            graphics.InterpolationMode = InterpolationMode.HighQualityBicubic;
            graphics.PixelOffsetMode = PixelOffsetMode.HighQuality;
            graphics.SmoothingMode = SmoothingMode.HighQuality;
            graphics.CompositingQuality = CompositingQuality.HighQuality;

            double scale = Math.Min(
                _targetWidth / (double)source.Width,
                _targetHeight / (double)source.Height);
            scale = Math.Min(scale, 1.0);

            float drawWidth = (float)(source.Width * scale);
            float drawHeight = (float)(source.Height * scale);
            float x = (_targetWidth - drawWidth) / 2f;
            float y = (_targetHeight - drawHeight) / 2f;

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
