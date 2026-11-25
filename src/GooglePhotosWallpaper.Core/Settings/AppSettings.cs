using System.Text.Json.Serialization;

namespace GooglePhotosWallpaper.Core.Settings;

public enum IntervalUnit
{
    Seconds,
    Minutes,
    Hours,
    Days,
}

/// <summary>How Windows fits the image to the desktop.</summary>
public enum WallpaperStyle
{
    Fill,
    Fit,
    Stretch,
    Tile,
    Center,
    Span,
}

/// <summary>User-configurable settings, persisted as JSON.</summary>
public sealed class AppSettings
{
    public static readonly TimeSpan MinimumInterval = TimeSpan.FromSeconds(10);

    // WinForms timers take an int of milliseconds (~24.8 days), so cap well under that.
    public static readonly TimeSpan MaximumInterval = TimeSpan.FromDays(7);

    /// <summary>How many units between wallpaper changes.</summary>
    public int IntervalValue { get; set; } = 30;

    public IntervalUnit IntervalUnit { get; set; } = IntervalUnit.Minutes;

    /// <summary>Ids of the collections the rotation draws from.</summary>
    public HashSet<string> SelectedCollectionIds { get; set; } = new();

    public WallpaperStyle WallpaperStyle { get; set; } = WallpaperStyle.Fill;

    /// <summary>Show photos in random order (each photo once per cycle) instead of in order.</summary>
    public bool Shuffle { get; set; } = true;

    public bool StartWithWindows { get; set; }

    /// <summary>Hours between automatic re-syncs of app albums. 0 disables automatic sync.</summary>
    public int AlbumSyncHours { get; set; } = 12;

    /// <summary>Largest size requested from Google when downloading. Google keeps the aspect ratio.</summary>
    public int MaxImageWidth { get; set; } = 3840;

    public int MaxImageHeight { get; set; } = 2160;

    /// <summary>Path to the OAuth client secrets JSON downloaded from Google Cloud Console.</summary>
    public string? ClientSecretsPath { get; set; }

    /// <summary>The configured interval, clamped to the supported range.</summary>
    [JsonIgnore]
    public TimeSpan Interval => ToInterval(IntervalValue, IntervalUnit);

    public static TimeSpan ToInterval(int value, IntervalUnit unit)
    {
        var safeValue = Math.Max(1, value);
        var span = unit switch
        {
            IntervalUnit.Seconds => TimeSpan.FromSeconds(safeValue),
            IntervalUnit.Minutes => TimeSpan.FromMinutes(safeValue),
            IntervalUnit.Hours => TimeSpan.FromHours(safeValue),
            IntervalUnit.Days => TimeSpan.FromDays(safeValue),
            _ => TimeSpan.FromMinutes(safeValue),
        };

        if (span < MinimumInterval) return MinimumInterval;
        if (span > MaximumInterval) return MaximumInterval;
        return span;
    }
}
