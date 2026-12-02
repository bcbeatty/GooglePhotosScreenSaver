using System.Text.Json.Serialization;

namespace PhotoWallpaper.Core.Settings;

/// <summary>How the screen saver fits a photo to the monitor.</summary>
public enum ScreenSaverFit
{
    /// <summary>Show the whole photo, with black bars where the shape doesn't match the screen.</summary>
    Fit,

    /// <summary>Fill the screen, cropping the edges of the photo.</summary>
    Fill,
}

/// <summary>Screen saver options. Photos come from the same folders as the wallpaper.</summary>
public sealed class ScreenSaverSettings
{
    public const int MinimumSeconds = 2;
    public const int MaximumSeconds = 3600;

    /// <summary>Seconds each photo stays on screen. Separate from the wallpaper's interval.</summary>
    public int IntervalSeconds { get; set; } = 10;

    public bool Shuffle { get; set; } = true;

    public ScreenSaverFit Fit { get; set; } = ScreenSaverFit.Fit;

    /// <summary>Show the date the photo was taken at the bottom left.</summary>
    public bool ShowDate { get; set; } = true;

    /// <summary>Show where the photo was taken (from its GPS data) at the bottom right.</summary>
    public bool ShowLocation { get; set; } = true;

    /// <summary>Show the photo's file name above the date.</summary>
    public bool ShowFileName { get; set; }

    /// <summary>The interval clamped to the supported range.</summary>
    [JsonIgnore]
    public TimeSpan Interval => TimeSpan.FromSeconds(Math.Clamp(IntervalSeconds, MinimumSeconds, MaximumSeconds));
}
