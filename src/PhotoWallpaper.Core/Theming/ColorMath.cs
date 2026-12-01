using System.Drawing;

namespace PhotoWallpaper.Core.Theming;

/// <summary>Color conversions and contrast checks used for theming.</summary>
public static class ColorMath
{
    /// <summary>
    /// Windows stores accent colors in the registry as 0xAABBGGRR (red in the low byte). Alpha is ignored.
    /// </summary>
    public static Color FromAbgr(uint abgr) =>
        Color.FromArgb((int)(abgr & 0xFF), (int)((abgr >> 8) & 0xFF), (int)((abgr >> 16) & 0xFF));

    /// <summary>The 0xAABBGGRR form Windows uses for accent colors, fully opaque.</summary>
    public static uint ToAbgr(Color color) =>
        0xFF000000u | ((uint)color.B << 16) | ((uint)color.G << 8) | color.R;

    /// <summary>The 0xAARRGGBB form used by DWM's ColorizationColor and by .theme files.</summary>
    public static uint ToArgb(Color color, byte alpha = 0xFF) =>
        ((uint)alpha << 24) | ((uint)color.R << 16) | ((uint)color.G << 8) | color.B;

    /// <summary>WCAG relative luminance, 0 (black) to 1 (white).</summary>
    public static double RelativeLuminance(Color color)
    {
        static double Channel(byte value)
        {
            var c = value / 255.0;
            return c <= 0.03928 ? c / 12.92 : Math.Pow((c + 0.055) / 1.055, 2.4);
        }

        return 0.2126 * Channel(color.R) + 0.7152 * Channel(color.G) + 0.0722 * Channel(color.B);
    }

    /// <summary>WCAG contrast ratio between two colors, 1 to 21. Body text needs at least 4.5.</summary>
    public static double ContrastRatio(Color a, Color b)
    {
        var la = RelativeLuminance(a);
        var lb = RelativeLuminance(b);
        return (Math.Max(la, lb) + 0.05) / (Math.Min(la, lb) + 0.05);
    }

    /// <summary>Black or white, whichever is easier to read on <paramref name="background"/>.</summary>
    public static Color TextOn(Color background) =>
        ContrastRatio(Color.White, background) >= ContrastRatio(Color.Black, background) ? Color.White : Color.Black;

    /// <summary>
    /// Keeps the hue of <paramref name="color"/> but makes it lighter (on dark backgrounds) or darker (on light
    /// ones) until it reaches <paramref name="minimumRatio"/> against <paramref name="background"/>.
    /// </summary>
    public static Color EnsureContrast(Color color, Color background, double minimumRatio = 4.5)
    {
        if (ContrastRatio(color, background) >= minimumRatio) return color;

        var (h, s, l) = ToHsl(color);
        var lighten = RelativeLuminance(background) < 0.5;
        for (var step = 1; step <= 100; step++)
        {
            var candidate = FromHsl(h, s, Math.Clamp(lighten ? l + step / 100.0 : l - step / 100.0, 0, 1));
            if (ContrastRatio(candidate, background) >= minimumRatio) return candidate;
        }

        return TextOn(background);
    }

    /// <summary>Hue 0-360, saturation and lightness 0-1.</summary>
    public static (double H, double S, double L) ToHsl(Color color)
    {
        var r = color.R / 255.0;
        var g = color.G / 255.0;
        var b = color.B / 255.0;
        var max = Math.Max(r, Math.Max(g, b));
        var min = Math.Min(r, Math.Min(g, b));
        var l = (max + min) / 2;
        if (max == min) return (0, 0, l);

        var d = max - min;
        var s = l > 0.5 ? d / (2 - max - min) : d / (max + min);
        double h;
        if (max == r) h = (g - b) / d + (g < b ? 6 : 0);
        else if (max == g) h = (b - r) / d + 2;
        else h = (r - g) / d + 4;
        return (h * 60, s, l);
    }

    public static Color FromHsl(double h, double s, double l)
    {
        h = ((h % 360) + 360) % 360 / 360;
        s = Math.Clamp(s, 0, 1);
        l = Math.Clamp(l, 0, 1);
        if (s == 0)
        {
            var gray = ToByte(l);
            return Color.FromArgb(gray, gray, gray);
        }

        var q = l < 0.5 ? l * (1 + s) : l + s - l * s;
        var p = 2 * l - q;
        return Color.FromArgb(ToByte(Hue(p, q, h + 1.0 / 3)), ToByte(Hue(p, q, h)), ToByte(Hue(p, q, h - 1.0 / 3)));

        static double Hue(double p, double q, double t)
        {
            if (t < 0) t += 1;
            if (t > 1) t -= 1;
            if (t < 1.0 / 6) return p + (q - p) * 6 * t;
            if (t < 1.0 / 2) return q;
            if (t < 2.0 / 3) return p + (q - p) * (2.0 / 3 - t) * 6;
            return p;
        }
    }

    private static int ToByte(double value) => (int)Math.Round(Math.Clamp(value, 0, 1) * 255);
}
