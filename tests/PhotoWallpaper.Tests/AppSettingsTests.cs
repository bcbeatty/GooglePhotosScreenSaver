using PhotoWallpaper.Core.Settings;

namespace PhotoWallpaper.Tests;

public class AppSettingsTests
{
    [Theory]
    [InlineData(30, IntervalUnit.Minutes, 30 * 60)]
    [InlineData(2, IntervalUnit.Hours, 2 * 3600)]
    [InlineData(1, IntervalUnit.Days, 86400)]
    [InlineData(45, IntervalUnit.Seconds, 45)]
    public void Interval_converts_units(int value, IntervalUnit unit, int expectedSeconds)
    {
        Assert.Equal(TimeSpan.FromSeconds(expectedSeconds), AppSettings.ToInterval(value, unit));
    }

    [Fact]
    public void Interval_is_clamped_to_supported_range()
    {
        Assert.Equal(AppSettings.MinimumInterval, AppSettings.ToInterval(1, IntervalUnit.Seconds));
        Assert.Equal(AppSettings.MinimumInterval, AppSettings.ToInterval(-5, IntervalUnit.Seconds));
        Assert.Equal(AppSettings.MaximumInterval, AppSettings.ToInterval(365, IntervalUnit.Days));
    }

    [Fact]
    public void Settings_round_trip_through_json()
    {
        using var dir = new TempDir();
        var store = new SettingsStore(new AppPaths(dir.Path));
        store.Save(new AppSettings
        {
            IntervalValue = 5,
            IntervalUnit = IntervalUnit.Hours,
            WallpaperStyle = WallpaperStyle.Fit,
            Shuffle = false,
            Folders = { @"C:\Photos", @"D:\Holidays" },
            RescanMinutes = 15,
        });

        var loaded = store.Load();
        Assert.Equal(5, loaded.IntervalValue);
        Assert.Equal(IntervalUnit.Hours, loaded.IntervalUnit);
        Assert.Equal(WallpaperStyle.Fit, loaded.WallpaperStyle);
        Assert.False(loaded.Shuffle);
        Assert.Equal(new[] { @"C:\Photos", @"D:\Holidays" }, loaded.Folders);
        Assert.Equal(15, loaded.RescanMinutes);
        Assert.Contains("\"Hours\"", File.ReadAllText(Path.Combine(dir.Path, "settings.json")));
    }

    [Fact]
    public void Corrupt_settings_file_falls_back_to_defaults()
    {
        using var dir = new TempDir();
        File.WriteAllText(Path.Combine(dir.Path, "settings.json"), "{ not json");
        var loaded = new SettingsStore(new AppPaths(dir.Path)).Load();
        Assert.Equal(30, loaded.IntervalValue);
    }

    [Fact]
    public void Hand_edited_settings_file_is_read()
    {
        using var dir = new TempDir();
        File.WriteAllText(Path.Combine(dir.Path, "settings.json"), """
            { "intervalValue": 2, "intervalUnit": "Hours", "folders": [ "C:\\Pics", "%USERPROFILE%\\Pictures" ] }
            """);
        var loaded = new SettingsStore(new AppPaths(dir.Path)).Load();
        Assert.Equal(TimeSpan.FromHours(2), loaded.Interval);
        Assert.Equal(new[] { @"C:\Pics", @"%USERPROFILE%\Pictures" }, loaded.Folders);
    }
}
