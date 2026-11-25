using PhotoWallpaper.Core.Rotation;
using PhotoWallpaper.Core.ScreenSaver;
using PhotoWallpaper.Core.Settings;

namespace PhotoWallpaper.Tests;

public class ScreenSaverArgumentsTests
{
    [Theory]
    [InlineData(new string[0], ScreenSaverMode.Configure, 0)]
    [InlineData(new[] { "/s" }, ScreenSaverMode.Show, 0)]
    [InlineData(new[] { "/S" }, ScreenSaverMode.Show, 0)]
    [InlineData(new[] { "-s" }, ScreenSaverMode.Show, 0)]
    [InlineData(new[] { "/p", "1234" }, ScreenSaverMode.Preview, 1234)]
    [InlineData(new[] { "/P:5678" }, ScreenSaverMode.Preview, 5678)]
    [InlineData(new[] { "/c" }, ScreenSaverMode.Configure, 0)]
    [InlineData(new[] { "/c:4321" }, ScreenSaverMode.Configure, 4321)]
    [InlineData(new[] { "/C", "99" }, ScreenSaverMode.Configure, 99)]
    [InlineData(new[] { "something" }, ScreenSaverMode.Configure, 0)]
    public void Parses_windows_screen_saver_arguments(string[] args, ScreenSaverMode mode, long handle)
    {
        var parsed = ScreenSaverArguments.Parse(args);
        Assert.Equal(mode, parsed.Mode);
        Assert.Equal(new IntPtr(handle), parsed.WindowHandle);
    }

    [Fact]
    public void Preview_without_a_window_handle_runs_full_screen()
    {
        Assert.Equal(ScreenSaverMode.Show, ScreenSaverArguments.Parse(new[] { "/p" }).Mode);
    }
}

public class MultiMonitorRotationTests
{
    private static readonly string[] Files = { "a.jpg", "b.jpg", "c.jpg", "d.jpg", "e.jpg" };

    [Theory]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(5)]
    public void Each_monitor_gets_a_different_photo(int monitors)
    {
        for (var seed = 0; seed < 100; seed++)
        {
            var planner = new RotationPlanner(new Random(seed));
            planner.SetFiles(Files, shuffle: true);
            for (var round = 0; round < 10; round++)
            {
                var batch = planner.NextBatch(monitors);
                Assert.Equal(monitors, batch.Count);
                Assert.Equal(monitors, batch.Distinct().Count());
            }
        }
    }

    [Fact]
    public void Sequential_mode_spreads_consecutive_photos_across_monitors()
    {
        var planner = new RotationPlanner();
        planner.SetFiles(Files, shuffle: false);
        Assert.Equal(new[] { "a.jpg", "b.jpg" }, planner.NextBatch(2));
        Assert.Equal(new[] { "c.jpg", "d.jpg" }, planner.NextBatch(2));
        Assert.Equal(new[] { "e.jpg", "a.jpg" }, planner.NextBatch(2));
    }

    [Fact]
    public void Fewer_photos_than_monitors_repeats_rather_than_leaving_a_monitor_empty()
    {
        var planner = new RotationPlanner();
        planner.SetFiles(new[] { "only.jpg" }, shuffle: true);
        Assert.Equal(new[] { "only.jpg", "only.jpg", "only.jpg" }, planner.NextBatch(3));
    }

    [Fact]
    public void No_photos_gives_empty_batch()
    {
        var planner = new RotationPlanner();
        Assert.Empty(planner.NextBatch(2));
    }
}

public class SharedSettingsTests
{
    [Fact]
    public void Screen_saver_defaults_when_section_is_missing_or_null()
    {
        using var dir = new TempDir();
        var store = new SettingsStore(new AppPaths(dir.Path));

        File.WriteAllText(store.FilePath, """{ "intervalValue": 5 }""");
        Assert.Equal(10, store.Load().ScreenSaver.IntervalSeconds);

        File.WriteAllText(store.FilePath, """{ "screenSaver": null }""");
        Assert.NotNull(store.Load().ScreenSaver);
    }

    [Fact]
    public void Screen_saver_has_its_own_speed_separate_from_wallpaper()
    {
        using var dir = new TempDir();
        var store = new SettingsStore(new AppPaths(dir.Path));
        store.Save(new AppSettings
        {
            IntervalValue = 30,
            IntervalUnit = IntervalUnit.Minutes,
            ScreenSaver = { IntervalSeconds = 7, Fit = ScreenSaverFit.Fill, ShowFileName = true },
        });

        var loaded = store.Load();
        Assert.Equal(TimeSpan.FromMinutes(30), loaded.Interval);
        Assert.Equal(TimeSpan.FromSeconds(7), loaded.ScreenSaver.Interval);
        Assert.Equal(ScreenSaverFit.Fill, loaded.ScreenSaver.Fit);
        Assert.True(loaded.ScreenSaver.ShowFileName);
        Assert.Contains("\"screenSaver\"", File.ReadAllText(store.FilePath));
    }

    [Theory]
    [InlineData(0, 2)]
    [InlineData(5, 5)]
    [InlineData(100000, 3600)]
    public void Screen_saver_interval_is_clamped(int seconds, int expected)
    {
        Assert.Equal(TimeSpan.FromSeconds(expected), new ScreenSaverSettings { IntervalSeconds = seconds }.Interval);
    }

    [Fact]
    public void Update_keeps_changes_the_other_app_made()
    {
        using var dir = new TempDir();
        var store = new SettingsStore(new AppPaths(dir.Path));
        store.Save(new AppSettings { Folders = { @"C:\Photos" } });

        // The wallpaper app loaded its copy, then the screen saver changed its own section...
        var wallpaperCopy = store.Load();
        store.Update(s => s.ScreenSaver.IntervalSeconds = 42);

        // ...and the wallpaper app saves only its fields: the screen saver's change survives.
        store.Update(s => s.IntervalValue = wallpaperCopy.IntervalValue + 1);

        var final = store.Load();
        Assert.Equal(42, final.ScreenSaver.IntervalSeconds);
        Assert.Equal(31, final.IntervalValue);
        Assert.Equal(new[] { @"C:\Photos" }, final.Folders);
    }

    [Fact]
    public void AreEqual_compares_saved_content()
    {
        var a = new AppSettings { Folders = { "x" } };
        var b = new AppSettings { Folders = { "x" } };
        Assert.True(SettingsStore.AreEqual(a, b));
        b.ScreenSaver.Shuffle = false;
        Assert.False(SettingsStore.AreEqual(a, b));
    }
}
