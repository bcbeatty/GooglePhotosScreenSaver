using System.Text.Json.Serialization;

namespace PhotoWallpaper.Core.Settings;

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

/// <summary>
/// User-configurable settings, persisted as JSON and shared by the wallpaper app and the screen saver.
/// The wallpaper settings are at the top level; the screen saver has its own section.
/// </summary>
public sealed class AppSettings
{
    public static readonly TimeSpan MinimumInterval = TimeSpan.FromSeconds(10);

    // WinForms timers take an int of milliseconds (~24.8 days), so cap well under that.
    public static readonly TimeSpan MaximumInterval = TimeSpan.FromDays(7);

    /// <summary>How many units between wallpaper changes.</summary>
    public int IntervalValue { get; set; } = 30;

    public IntervalUnit IntervalUnit { get; set; } = IntervalUnit.Minutes;

    /// <summary>
    /// Folders to take photos from. Every image in each folder and all of its subfolders is used.
    /// </summary>
    public List<string> Folders { get; set; } = new();

    public WallpaperStyle WallpaperStyle { get; set; } = WallpaperStyle.Fill;

    /// <summary>Show photos in random order (each photo once per cycle) instead of in order.</summary>
    public bool Shuffle { get; set; } = true;

    public bool StartWithWindows { get; set; }

    /// <summary>Minutes between automatic rescans of the folders for added or removed photos. 0 disables it.</summary>
    public int RescanMinutes { get; set; } = 60;

    /// <summary>Show the date the photo was taken at the bottom left of the wallpaper.</summary>
    public bool ShowDate { get; set; } = true;

    /// <summary>Show where the photo was taken (from its GPS data) at the bottom right of the wallpaper.</summary>
    public bool ShowLocation { get; set; } = true;

    /// <summary>
    /// When true, a HEIC/HEIF photo with no JPG of the same name in its folder is converted to a JPG
    /// after each scan, so it can be used as a wallpaper. On by default; with
    /// <see cref="HeicConvertToTempFolder"/> (also on by default) nothing is written to the photo folders.
    /// </summary>
    public bool ConvertHeicToJpg { get; set; } = true;

    /// <summary>JPEG quality (1-100) for converted HEIC photos.</summary>
    public int HeicJpegQuality { get; set; } = 90;

    /// <summary>
    /// When true, converted JPGs are saved in a folder inside the user's Temp folder
    /// (<see cref="Conversion.HeicOutput.DefaultTempFolder"/>) instead of next to the HEIC, so nothing is
    /// written to the photo folders. The wallpaper and the screen saver use the JPGs from there.
    /// On by default; turn it off to keep the JPGs next to the HEIC photos instead.
    /// </summary>
    public bool HeicConvertToTempFolder { get; set; } = true;

    private ScreenSaverSettings _screenSaver = new();

    /// <summary>Screen saver options. The screen saver uses the same <see cref="Folders"/> as the wallpaper.</summary>
    public ScreenSaverSettings ScreenSaver
    {
        get => _screenSaver;
        set => _screenSaver = value ?? new ScreenSaverSettings();
    }

    private OneDriveSettings _oneDrive = new();

    /// <summary>Photos from OneDrive, used alongside <see cref="Folders"/> by the wallpaper and the screen saver.</summary>
    public OneDriveSettings OneDrive
    {
        get => _oneDrive;
        set => _oneDrive = value ?? new OneDriveSettings();
    }

    private ThemeSettings _windowsTheme = new();

    /// <summary>Light/dark appearance, accent color and how to behave when Windows changes the wallpaper.</summary>
    public ThemeSettings WindowsTheme
    {
        get => _windowsTheme;
        set => _windowsTheme = value ?? new ThemeSettings();
    }

    private OnThisDaySettings _onThisDay = new();

    /// <summary>Photos taken around today's date in past years come up more often, in the wallpaper and the screen saver.</summary>
    public OnThisDaySettings OnThisDay
    {
        get => _onThisDay;
        set => _onThisDay = value ?? new OnThisDaySettings();
    }

    /// <summary>The configured interval, clamped to the supported range.</summary>
    [JsonIgnore]
    public TimeSpan Interval => ToInterval(IntervalValue, IntervalUnit);

    /// <summary>The interval as entered, before clamping (values below 1 count as 1).</summary>
    public static TimeSpan ToIntervalUnclamped(int value, IntervalUnit unit)
    {
        var safeValue = Math.Max(1, value);
        return unit switch
        {
            IntervalUnit.Seconds => TimeSpan.FromSeconds(safeValue),
            IntervalUnit.Minutes => TimeSpan.FromMinutes(safeValue),
            IntervalUnit.Hours => TimeSpan.FromHours(safeValue),
            IntervalUnit.Days => TimeSpan.FromDays(Math.Min(safeValue, 10_000)),
            _ => TimeSpan.FromMinutes(safeValue),
        };
    }

    public static TimeSpan ToInterval(int value, IntervalUnit unit)
    {
        var span = ToIntervalUnclamped(value, unit);
        if (span < MinimumInterval) return MinimumInterval;
        if (span > MaximumInterval) return MaximumInterval;
        return span;
    }
}
