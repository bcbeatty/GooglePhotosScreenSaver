using System.Drawing;

namespace PhotoWallpaper.Core.Theming;

/// <summary>
/// The colors the apps' windows and menus are drawn with, close to Windows 11's own light and dark styles,
/// with the Windows accent color for links, selection and the default button.
/// </summary>
public sealed record ThemePalette(
    bool IsDark,
    Color Background,
    Color Surface,
    Color Text,
    Color MutedText,
    Color Border,
    Color Hover,
    Color Accent,
    Color TextOnAccent,
    Color AccentText,
    Color WarningText)
{
    /// <summary>The Windows default accent (blue), used when the real one can't be read.</summary>
    public static readonly Color DefaultAccent = Color.FromArgb(0x00, 0x78, 0xD4);

    public static ThemePalette Create(bool dark, Color accent)
    {
        accent = Color.FromArgb(accent.R, accent.G, accent.B);
        var background = dark ? Color.FromArgb(0x20, 0x20, 0x20) : Color.FromArgb(0xF9, 0xF9, 0xF9);
        var surface = dark ? Color.FromArgb(0x2B, 0x2B, 0x2B) : Color.White;

        return new ThemePalette(
            IsDark: dark,
            Background: background,
            Surface: surface,
            Text: dark ? Color.White : Color.FromArgb(0x1B, 0x1B, 0x1B),
            MutedText: dark ? Color.FromArgb(0xAB, 0xAB, 0xAB) : Color.FromArgb(0x5F, 0x5F, 0x5F),
            Border: dark ? Color.FromArgb(0x45, 0x45, 0x45) : Color.FromArgb(0xD1, 0xD1, 0xD1),
            Hover: dark ? Color.FromArgb(0x38, 0x38, 0x38) : Color.FromArgb(0xE9, 0xE9, 0xE9),
            Accent: accent,
            TextOnAccent: ColorMath.TextOn(accent),
            // Links and highlighted text must stay readable on both the window and input backgrounds.
            AccentText: ColorMath.EnsureContrast(ColorMath.EnsureContrast(accent, background), surface),
            WarningText: ColorMath.EnsureContrast(
                dark ? Color.FromArgb(0xFC, 0xE1, 0x00) : Color.FromArgb(0x9D, 0x5D, 0x00), background));
    }
}
