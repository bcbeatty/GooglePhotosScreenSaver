using PhotoWallpaper.Core.Settings;

namespace PhotoWallpaper.Core.Theming;

/// <summary>How each <see cref="WallpaperStyle"/> is written in the registry and in .theme files.</summary>
public static class WallpaperStyles
{
    /// <summary>The "WallpaperStyle" and "TileWallpaper" values under HKCU\Control Panel\Desktop.</summary>
    public static (string WallpaperStyle, string TileWallpaper) ToRegistry(WallpaperStyle style) => style switch
    {
        WallpaperStyle.Fill => ("10", "0"),
        WallpaperStyle.Fit => ("6", "0"),
        WallpaperStyle.Stretch => ("2", "0"),
        WallpaperStyle.Tile => ("0", "1"),
        WallpaperStyle.Center => ("0", "0"),
        WallpaperStyle.Span => ("22", "0"),
        _ => ("10", "0"),
    };
}
