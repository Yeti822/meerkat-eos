using System.Runtime.Intrinsics;
using System.Runtime.Intrinsics.X86;
using Canon70DWebcam.Core.Models;

namespace Canon70DWebcam.Core.Imaging;

/// <summary>
/// A native output frame. The preview BGRA buffer is borrowed from the source frame;
/// the RGBA buffer is reused by the composer. Do not hold references past the current
/// frame's processing.
/// </summary>
public sealed class ComposedFrame
{
    public required int Width { get; init; }

    public required int Height { get; init; }

    /// <summary>Top-down BGRA32 bytes for the preview; borrowed from the camera frame.</summary>
    public required byte[] Bgra { get; init; }

    /// <summary>Bottom-up RGBA32 bytes for the UnityCapture shared-memory protocol.</summary>
    public byte[]? Rgba { get; init; }
}

/// <summary>
/// Prepares a native camera frame for the wire formats used by Meerkat EOS. No scaling,
/// cropping, letterboxing or resampling happens here; OBS or the capture application
/// handles the display size.
/// </summary>
public sealed class FrameComposer
{
    private byte[]? _rgba;

    public ComposedFrame Compose(VideoFrame source, bool includeRgba)
    {
        ArgumentNullException.ThrowIfNull(source);

        if (includeRgba)
        {
            long required = (long)source.Width * source.Height * 4;
            if (_rgba is null || _rgba.Length != required)
            {
                _rgba = new byte[required];
            }

            BgraToRgba(source.Pixels, _rgba, source.Width, source.Height);
        }

        return new ComposedFrame
        {
            Width = source.Width,
            Height = source.Height,
            Bgra = source.Pixels,
            Rgba = includeRgba ? _rgba : null,
        };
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
