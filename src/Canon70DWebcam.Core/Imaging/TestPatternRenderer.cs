using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Runtime.InteropServices;

namespace Canon70DWebcam.Core.Imaging;

/// <summary>Draws the clearly-labelled test card used when no Canon camera is connected.</summary>
public static class TestPatternRenderer
{
    public const int DefaultWidth = 1024;
    public const int DefaultHeight = 680;

    public static byte[] CreateBaseFrame(int width = DefaultWidth, int height = DefaultHeight)
    {
        using var bitmap = new Bitmap(width, height, PixelFormat.Format32bppArgb);
        using Graphics graphics = Graphics.FromImage(bitmap);

        graphics.SmoothingMode = SmoothingMode.AntiAlias;
        graphics.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
        graphics.PixelOffsetMode = PixelOffsetMode.HighQuality;

        var background = new LinearGradientBrush(
            new Rectangle(0, 0, width, height),
            Color.FromArgb(13, 17, 23),
            Color.FromArgb(30, 42, 56),
            LinearGradientMode.ForwardDiagonal);
        graphics.FillRectangle(background, 0, 0, width, height);

        using var gridPen = new Pen(Color.FromArgb(22, 30, 43), 1f);
        for (int x = 0; x < width; x += 64)
        {
            graphics.DrawLine(gridPen, x, 0, x, height);
        }

        for (int y = 0; y < height; y += 64)
        {
            graphics.DrawLine(gridPen, 0, y, width, y);
        }

        // Soft vignette-like side panels.
        using var shade = new SolidBrush(Color.FromArgb(90, 6, 10, 16));
        graphics.FillRectangle(shade, 0, 0, 42, height);
        graphics.FillRectangle(shade, width - 42, 0, 42, height);

        using var framePen = new Pen(Color.FromArgb(110, 59, 130, 246), 2f) { DashStyle = DashStyle.Dash };
        graphics.DrawRectangle(framePen, 90, 86, width - 180, height - 172);

        using var reticlePen = new Pen(Color.FromArgb(45, 59, 130, 246), 2f);
        int cx = width / 2;
        int cy = height / 2;
        graphics.DrawEllipse(reticlePen, cx - 220, cy - 170, 440, 340);
        graphics.DrawEllipse(reticlePen, cx - 160, cy - 110, 320, 220);
        graphics.DrawLine(reticlePen, cx - 250, cy, cx + 250, cy);
        graphics.DrawLine(reticlePen, cx, cy - 200, cx, cy + 200);

        using var accent = new SolidBrush(Color.FromArgb(59, 130, 246));
        using var panel = new SolidBrush(Color.FromArgb(210, 10, 15, 22));
        using var white = new SolidBrush(Color.FromArgb(240, 244, 248));
        using var muted = new SolidBrush(Color.FromArgb(155, 168, 186));
        using var darkText = new SolidBrush(Color.FromArgb(22, 24, 28));

        graphics.FillRectangle(accent, 110, 108, 170, 30);
        using var badgeFont = new Font("Segoe UI", 14, FontStyle.Bold, GraphicsUnit.Pixel);
        graphics.DrawString("TEST PATTERN", badgeFont, darkText, 120, 113);

        using var titleFont = new Font("Segoe UI", 38, FontStyle.Bold, GraphicsUnit.Pixel);
        using var subtitleFont = new Font("Segoe UI", 20, FontStyle.Regular, GraphicsUnit.Pixel);
        using var smallFont = new Font("Segoe UI", 14, FontStyle.Regular, GraphicsUnit.Pixel);

        var center = new StringFormat
        {
            Alignment = StringAlignment.Center,
            LineAlignment = StringAlignment.Center,
        };

        graphics.FillRectangle(panel, 180, 220, width - 360, 170);
        graphics.DrawString("SIMULATED 70D FEED", titleFont, white, new RectangleF(0, 244, width, 54), center);
        graphics.DrawString("No Canon camera is connected", subtitleFont, muted, new RectangleF(0, 304, width, 34), center);
        graphics.DrawString("For UI, virtual-camera and OBS setup only", smallFont, muted, new RectangleF(0, 344, width, 24), center);

        // Seven-bar colour reference.
        Color[] bars =
        {
            Color.FromArgb(210, 73, 60),
            Color.FromArgb(245, 178, 58),
            Color.FromArgb(110, 196, 122),
            Color.FromArgb(67, 184, 202),
            Color.FromArgb(72, 118, 225),
            Color.FromArgb(191, 103, 206),
            Color.FromArgb(230, 234, 238),
        };
        int barWidth = 70;
        int barGap = 10;
        int barsWidth = bars.Length * barWidth + (bars.Length - 1) * barGap;
        int barStart = (width - barsWidth) / 2;
        int barY = height - 150;
        for (int i = 0; i < bars.Length; i++)
        {
            using var barBrush = new SolidBrush(bars[i]);
            graphics.FillRectangle(barBrush, barStart + i * (barWidth + barGap), barY, barWidth, 34);
        }

        graphics.DrawString(
            "1024 × 680 simulated live view  ·  Meerkat EOS",
            smallFont,
            muted,
            new RectangleF(0, height - 74, width, 24),
            center);

        return ExtractBgra(bitmap);
    }

    private static byte[] ExtractBgra(Bitmap bitmap)
    {
        int width = bitmap.Width;
        int height = bitmap.Height;
        BitmapData data = bitmap.LockBits(
            new Rectangle(0, 0, width, height),
            ImageLockMode.ReadOnly,
            PixelFormat.Format32bppArgb);
        try
        {
            byte[] pixels = new byte[checked(width * height * 4)];
            for (int y = 0; y < height; y++)
            {
                Marshal.Copy(data.Scan0 + y * data.Stride, pixels, y * width * 4, width * 4);
            }

            for (int i = 3; i < pixels.Length; i += 4)
            {
                pixels[i] = 255;
            }

            return pixels;
        }
        finally
        {
            bitmap.UnlockBits(data);
        }
    }
}
