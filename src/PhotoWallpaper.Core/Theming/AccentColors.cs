using System.Drawing;

namespace PhotoWallpaper.Core.Theming;

/// <summary>Picks an accent color from a photo, and builds the shades Windows keeps for an accent.</summary>
public static class AccentColors
{
    private const int HueBins = 24;

    /// <summary>
    /// The photo's most prominent vivid color, adjusted to work as a Windows accent (not too pale, dark or dull).
    /// Null when the photo is almost all gray, black or white, so there is no color worth using.
    /// </summary>
    /// <param name="pixels">A sample of the photo's pixels; a small thumbnail is plenty.</param>
    public static Color? PickFromPhoto(IEnumerable<Color> pixels)
    {
        var weights = new double[HueBins];
        var sums = new (double X, double Y, double S, double L)[HueBins];
        var total = 0;

        foreach (var pixel in pixels)
        {
            if (pixel.A < 128) continue;
            total++;

            var (h, s, l) = ColorMath.ToHsl(pixel);
            if (s < 0.2 || l < 0.12 || l > 0.88) continue;

            // Favour saturated mid-tones: they read as "the color of the photo".
            var weight = s * (1 - Math.Abs(l - 0.5) * 1.4);
            if (weight <= 0) continue;

            var bin = (int)(h / 360 * HueBins) % HueBins;
            var radians = h * Math.PI / 180;
            weights[bin] += weight;
            sums[bin].X += Math.Cos(radians) * weight;
            sums[bin].Y += Math.Sin(radians) * weight;
            sums[bin].S += s * weight;
            sums[bin].L += l * weight;
        }

        if (total == 0) return null;

        // Score each bin with half of each neighbour, so a hue split across a bin edge isn't penalised.
        var best = -1;
        var bestScore = 0.0;
        for (var i = 0; i < HueBins; i++)
        {
            var score = weights[i] + 0.5 * (weights[(i + HueBins - 1) % HueBins] + weights[(i + 1) % HueBins]);
            if (score > bestScore)
            {
                bestScore = score;
                best = i;
            }
        }

        // Need roughly 3% of the photo to be clearly colored.
        if (best < 0 || bestScore < total * 0.03 * 0.35) return null;

        var w = weights[best];
        var hue = Math.Atan2(sums[best].Y, sums[best].X) * 180 / Math.PI;
        var saturation = Math.Clamp(sums[best].S / w, 0.45, 0.85);
        var lightness = Math.Clamp(sums[best].L / w, 0.38, 0.55);
        return ColorMath.FromHsl(hue, saturation, lightness);
    }

    /// <summary>
    /// The eight shades Windows stores in the AccentPalette registry value, lightest first:
    /// light 3, light 2, light 1, the accent itself, dark 1, dark 2, dark 3, and a muted dark tone.
    /// </summary>
    public static IReadOnlyList<Color> Shades(Color accent)
    {
        var (h, s, l) = ColorMath.ToHsl(accent);
        Color Shade(double delta) => ColorMath.FromHsl(h, s, Math.Clamp(l + delta, 0.05, 0.95));

        return new[]
        {
            Shade(0.30),
            Shade(0.20),
            Shade(0.10),
            Color.FromArgb(accent.R, accent.G, accent.B),
            Shade(-0.10),
            Shade(-0.20),
            Shade(-0.30),
            ColorMath.FromHsl(h, Math.Min(s, 0.15), Math.Clamp(l - 0.30, 0.05, 0.95)),
        };
    }

    /// <summary>The AccentPalette registry value: eight shades, each as R, G, B, 0.</summary>
    public static byte[] ToAccentPaletteBytes(IReadOnlyList<Color> shades)
    {
        var bytes = new byte[shades.Count * 4];
        for (var i = 0; i < shades.Count; i++)
        {
            bytes[i * 4] = shades[i].R;
            bytes[i * 4 + 1] = shades[i].G;
            bytes[i * 4 + 2] = shades[i].B;
        }

        return bytes;
    }
}
