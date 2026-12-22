namespace Canon70DWebcam.Core.Models;

/// <summary>
/// A decoded camera frame. Pixels are always BGRA32 (8 bits per channel), top-down,
/// with no row padding. This is the native format for both GDI+ and WPF.
/// </summary>
public sealed class VideoFrame
{
    public VideoFrame(byte[] bgraPixels, int width, int height, long sequence, DateTimeOffset timestamp)
    {
        ArgumentNullException.ThrowIfNull(bgraPixels);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(width);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(height);

        long expected = (long)width * height * 4;
        if (bgraPixels.Length != expected)
        {
            throw new ArgumentException(
                $"BGRA buffer is {bgraPixels.Length:N0} bytes, expected {expected:N0} for {width}x{height}.",
                nameof(bgraPixels));
        }

        Pixels = bgraPixels;
        Width = width;
        Height = height;
        Sequence = sequence;
        Timestamp = timestamp;
    }

    public byte[] Pixels { get; }

    public int Width { get; }

    public int Height { get; }

    public int Stride => Width * 4;

    public long Sequence { get; }

    public DateTimeOffset Timestamp { get; }
}
