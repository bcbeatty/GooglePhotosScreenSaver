using System.Drawing;
using System.Text;
using PhotoWallpaper.Core.Settings;

namespace PhotoWallpaper.Core.Theming;

/// <summary>What goes into a Windows .theme file.</summary>
public sealed record ThemeFileOptions
{
    /// <summary>The name shown in Settings > Personalization > Themes.</summary>
    public required string DisplayName { get; init; }

    /// <summary>The desktop picture. With a slideshow, Windows shows this until the slideshow starts.</summary>
    public string? WallpaperPath { get; init; }

    public WallpaperStyle WallpaperStyle { get; init; } = WallpaperStyle.Fill;

    /// <summary>When set, Windows itself rotates the photos in this folder (and its subfolders).</summary>
    public string? SlideshowFolder { get; init; }

    public TimeSpan SlideshowInterval { get; init; } = TimeSpan.FromMinutes(30);

    public bool SlideshowShuffle { get; init; } = true;

    /// <summary>The screen saver (.scr). Null leaves the screen saver out of the theme.</summary>
    public string? ScreenSaverPath { get; init; }

    /// <summary>The accent color. Null lets Windows pick one from the wallpaper automatically.</summary>
    public Color? AccentColor { get; init; }

    /// <summary>Dark (true) or light (false) Windows mode (taskbar, Start). Null keeps whatever is set.</summary>
    public bool? DarkSystemMode { get; init; }

    /// <summary>Dark (true) or light (false) app mode. Null keeps whatever is set.</summary>
    public bool? DarkAppMode { get; init; }
}

/// <summary>
/// Writes a Windows .theme file (an INI file). Saved in %LOCALAPPDATA%\Microsoft\Windows\Themes it appears
/// under Settings > Personalization > Themes; opening it applies it.
/// </summary>
public static class ThemeFile
{
    public const string Extension = ".theme";

    /// <summary>Where Windows lists the user's own themes.</summary>
    public static string UserThemesFolder => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Microsoft", "Windows", "Themes");

    public static string Create(ThemeFileOptions options)
    {
        var text = new StringBuilder();
        text.AppendLine("; Created by Photo Wallpaper");
        text.AppendLine();

        Section(text, "Theme");
        Value(text, "DisplayName", options.DisplayName);

        Section(text, @"Control Panel\Desktop");
        var (style, tile) = WallpaperStyles.ToRegistry(options.WallpaperStyle);
        Value(text, "Wallpaper", options.WallpaperPath ?? "");
        Value(text, "TileWallpaper", tile);
        Value(text, "WallpaperStyle", style);
        Value(text, "Pattern", "");

        if (!string.IsNullOrWhiteSpace(options.SlideshowFolder))
        {
            Section(text, "Slideshow");
            var interval = (long)Math.Clamp(options.SlideshowInterval.TotalMilliseconds, 10_000, int.MaxValue);
            Value(text, "Interval", interval.ToString(System.Globalization.CultureInfo.InvariantCulture));
            Value(text, "Shuffle", options.SlideshowShuffle ? "1" : "0");
            Value(text, "ImagesRootPath", options.SlideshowFolder);
        }

        if (!string.IsNullOrWhiteSpace(options.ScreenSaverPath))
        {
            Section(text, "boot");
            Value(text, "SCRNSAVE.EXE", options.ScreenSaverPath);
        }

        Section(text, "VisualStyles");
        Value(text, "Path", @"%SystemRoot%\resources\themes\Aero\Aero.msstyles");
        Value(text, "ColorStyle", "NormalColor");
        Value(text, "Size", "NormalSize");
        if (options.AccentColor is { } accent)
        {
            Value(text, "AutoColorization", "0");
            Value(text, "ColorizationColor", "0X" + ColorMath.ToArgb(accent, 0xC4).ToString("X8"));
        }
        else
        {
            Value(text, "AutoColorization", "1");
        }

        if (options.DarkSystemMode is { } darkSystem) Value(text, "SystemMode", darkSystem ? "Dark" : "Light");
        if (options.DarkAppMode is { } darkApps) Value(text, "AppMode", darkApps ? "Dark" : "Light");

        Section(text, "MasterThemeSelector");
        Value(text, "MTSM", "RJSPBS");

        return text.ToString();
    }

    private static void Section(StringBuilder text, string name)
    {
        if (text.Length > 0 && !text.ToString().EndsWith(Environment.NewLine + Environment.NewLine, StringComparison.Ordinal))
        {
            text.AppendLine();
        }

        text.Append('[').Append(name).AppendLine("]");
    }

    private static void Value(StringBuilder text, string key, string value)
    {
        // A line break would let a value start a new key or section.
        if (value.IndexOfAny(new[] { '\r', '\n' }) >= 0)
        {
            throw new ArgumentException($"The {key} value can't contain a line break.", nameof(value));
        }

        text.Append(key).Append('=').AppendLine(value);
    }
}
