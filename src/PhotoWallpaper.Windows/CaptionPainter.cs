using System.Drawing.Drawing2D;
using PhotoWallpaper.Core.Captions;

namespace PhotoWallpaper.Windows;

/// <summary>
/// Draws the photo caption: the date at the bottom left and the place at the bottom right,
/// as white text with a dark outline so it stays readable on bright and dark photos alike.
/// </summary>
public static class CaptionPainter
{
    /// <param name="dateArea">The screen area whose bottom-left corner gets the date (and file name).</param>
    /// <param name="locationArea">The screen area whose bottom-right corner gets the place.</param>
    /// <param name="fileName">Optional extra line drawn above the date.</param>
    public static void Draw(Graphics graphics, Rectangle dateArea, Rectangle locationArea, PhotoCaption caption, string? fileName = null)
    {
        if (caption.IsEmpty && string.IsNullOrEmpty(fileName)) return;

        graphics.SmoothingMode = SmoothingMode.AntiAlias;
        graphics.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;

        // Scale with the screen: about 1/40 of the height, so it reads the same on 1080p and 4K.
        var size = Math.Clamp(Math.Min(dateArea.Height, locationArea.Height) / 40f, 14f, 72f);
        var margin = size * 1.2f;
        using var family = PickFontFamily();

        var dateBottom = dateArea.Bottom - margin;
        if (!string.IsNullOrEmpty(caption.Date))
        {
            var bounds = DrawText(graphics, family, size, caption.Date, dateArea.Left + margin, dateBottom, alignRight: false);
            dateBottom = bounds.Top - size * 0.35f;
        }

        if (!string.IsNullOrEmpty(fileName))
        {
            DrawText(graphics, family, size * 0.75f, fileName, dateArea.Left + margin, dateBottom, alignRight: false);
        }

        if (!string.IsNullOrEmpty(caption.Location))
        {
            DrawText(graphics, family, size, caption.Location, locationArea.Right - margin, locationArea.Bottom - margin, alignRight: true);
        }
    }

    /// <summary>Draws one line with its bottom at <paramref name="bottom"/>; returns where it went.</summary>
    private static RectangleF DrawText(Graphics graphics, FontFamily family, float size, string text, float x, float bottom, bool alignRight)
    {
        using var path = new GraphicsPath();
        path.AddString(text, family, (int)FontStyle.Regular, size, PointF.Empty, StringFormat.GenericTypographic);
        var bounds = path.GetBounds();

        // Move the text so its visible edge sits on the corner (right edge for the place, left for the date).
        var dx = (alignRight ? x - bounds.Right : x - bounds.Left);
        var dy = bottom - bounds.Bottom;
        using (var move = new Matrix())
        {
            move.Translate(dx, dy);
            path.Transform(move);
        }

        using var outline = new Pen(Color.FromArgb(190, 0, 0, 0), Math.Max(2f, size / 6f)) { LineJoin = LineJoin.Round };
        using var fill = new SolidBrush(Color.FromArgb(245, 255, 255, 255));
        graphics.DrawPath(outline, path);
        graphics.FillPath(fill, path);
        return new RectangleF(bounds.X + dx, bounds.Y + dy, bounds.Width, bounds.Height);
    }

    private static FontFamily PickFontFamily()
    {
        try
        {
            return new FontFamily("Segoe UI");
        }
        catch (ArgumentException)
        {
            return new FontFamily(System.Drawing.Text.GenericFontFamilies.SansSerif);
        }
    }
}
