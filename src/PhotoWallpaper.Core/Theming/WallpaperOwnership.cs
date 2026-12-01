namespace PhotoWallpaper.Core.Theming;

/// <summary>What the desktop background looks like compared with what the wallpaper app last set.</summary>
public enum WallpaperChange
{
    /// <summary>Every monitor still shows a photo the app set (or nothing can be told).</summary>
    None,

    /// <summary>Something else set a different picture or a solid color, e.g. a Windows theme.</summary>
    ChangedByOther,

    /// <summary>Windows' own slideshow is running and would fight with the app.</summary>
    WindowsSlideshow,
}

/// <summary>Tells whether the wallpaper app still "owns" the desktop background.</summary>
public static class WallpaperOwnership
{
    /// <param name="ours">The photos the app last set, on any monitor.</param>
    /// <param name="actual">The picture Windows reports for each connected monitor; empty for a solid color.</param>
    /// <param name="windowsSlideshowConfigured">
    /// Whether Windows reports its own slideshow as configured. Windows can keep reporting that after another
    /// app sets a picture, so it only decides how a change is described; a foreign picture is the real signal.
    /// </param>
    public static WallpaperChange Detect(IEnumerable<string> ours, IReadOnlyList<string?> actual, bool windowsSlideshowConfigured)
    {
        var set = new HashSet<string>(ours.Select(Normalize).Where(p => p.Length > 0), StringComparer.OrdinalIgnoreCase);
        if (set.Count == 0 || actual.Count == 0) return WallpaperChange.None;
        if (actual.All(path => set.Contains(Normalize(path)))) return WallpaperChange.None;

        return windowsSlideshowConfigured ? WallpaperChange.WindowsSlideshow : WallpaperChange.ChangedByOther;
    }

    private static string Normalize(string? path)
    {
        if (string.IsNullOrWhiteSpace(path)) return "";
        try
        {
            return Path.GetFullPath(path.Trim());
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return path.Trim();
        }
    }
}
