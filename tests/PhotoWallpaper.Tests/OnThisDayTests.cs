using PhotoWallpaper.Core.Captions;
using PhotoWallpaper.Core.Rotation;
using PhotoWallpaper.Core.Settings;

namespace PhotoWallpaper.Tests;

public class OnThisDayTests
{
    private static readonly DateTime Dec10 = new(2026, 12, 10);

    [Theory]
    [InlineData(2019, 12, 7, true)]    // 3 days before
    [InlineData(2019, 12, 6, false)]   // 4 days before
    [InlineData(2023, 12, 17, true)]   // 7 days after
    [InlineData(2023, 12, 18, false)]  // 8 days after
    [InlineData(2026, 12, 8, true)]    // this year counts too
    [InlineData(2010, 12, 10, true)]
    [InlineData(2010, 6, 10, false)]
    public void Window_is_three_days_before_to_seven_after_in_any_year(int year, int month, int day, bool expected)
    {
        Assert.Equal(expected, OnThisDay.IsInWindow(new DateTime(year, month, day, 14, 30, 0), Dec10, 3, 7));
    }

    [Fact]
    public void Window_crosses_new_year_both_ways()
    {
        Assert.True(OnThisDay.IsInWindow(new DateTime(2020, 12, 29), new DateTime(2027, 1, 1), 3, 7));
        Assert.True(OnThisDay.IsInWindow(new DateTime(2020, 1, 5), new DateTime(2026, 12, 30), 3, 7));
        Assert.False(OnThisDay.IsInWindow(new DateTime(2020, 1, 7), new DateTime(2026, 12, 30), 3, 7));
    }

    [Fact]
    public void Leap_day_photos_count_as_Feb_28_in_other_years()
    {
        var leapDay = new DateTime(2024, 2, 29);
        Assert.True(OnThisDay.IsInWindow(leapDay, new DateTime(2027, 2, 28), 0, 0));
        Assert.False(OnThisDay.IsInWindow(leapDay, new DateTime(2027, 3, 1), 0, 0));
        Assert.True(OnThisDay.IsInWindow(leapDay, new DateTime(2028, 2, 29), 0, 0));
    }

    [Fact]
    public void Find_skips_photos_without_a_date_and_returns_nothing_when_off()
    {
        var dates = new Dictionary<string, DateTime?>
        {
            ["a.jpg"] = new DateTime(2015, 12, 9),
            ["b.jpg"] = new DateTime(2015, 7, 4),
            ["c.jpg"] = null,
        };
        var settings = new OnThisDaySettings();

        Assert.Equal(new[] { "a.jpg" }, OnThisDay.Find(dates.Keys, p => dates[p], Dec10, settings));

        settings.Enabled = false;
        Assert.Empty(OnThisDay.Find(dates.Keys, p => dates[p], Dec10, settings));
    }

    [Fact]
    public void Defaults_are_on_three_before_seven_after_eighty_percent()
    {
        var settings = new AppSettings().OnThisDay;
        Assert.True(settings.Enabled);
        Assert.Equal(3, settings.DaysBefore);
        Assert.Equal(7, settings.DaysAfter);
        Assert.Equal(80, settings.Percent);
        Assert.Equal("Dec 7 – Dec 17", OnThisDay.DescribeWindow(Dec10, settings.DaysBefore, settings.DaysAfter));
    }

    [Fact]
    public void Settings_section_merges_like_the_others()
    {
        var original = new AppSettings();
        var edited = SettingsEditing.Clone(original);
        edited.OnThisDay.Percent = 50;

        var onDisk = SettingsEditing.Clone(original);
        onDisk.OnThisDay.DaysAfter = 14;

        SettingsEditing.ApplyChanges(onDisk, original, edited);

        Assert.Equal(50, onDisk.OnThisDay.Percent);
        Assert.Equal(14, onDisk.OnThisDay.DaysAfter);
    }

    [Fact]
    public void Old_settings_file_without_the_section_gets_defaults()
    {
        using var dir = new TempDir();
        var paths = new AppPaths(dir.Path);
        File.WriteAllText(paths.SettingsFile, "{ \"intervalValue\": 5 }");
        var settings = new SettingsStore(paths).Load();
        Assert.Equal(5, settings.IntervalValue);
        Assert.True(settings.OnThisDay.Enabled);
        Assert.Equal(80, settings.OnThisDay.Percent);
    }

    [Fact]
    public void Date_index_reads_each_photo_once_and_again_when_it_changes()
    {
        using var dir = new TempDir();
        var a = dir.Touch("a.jpg");
        var b = dir.Touch("b.jpg");
        var reads = new List<string>();
        DateTime? Read(string path)
        {
            reads.Add(Path.GetFileName(path));
            return path == a ? new DateTime(2019, 12, 9) : null;
        }

        var index = new PhotoDateIndex();
        Assert.Equal(2, index.Update(new[] { a, b }, readDate: Read));
        Assert.Equal(new DateTime(2019, 12, 9), index.TakenOf(a));
        Assert.Null(index.TakenOf(b));

        Assert.Equal(0, index.Update(new[] { a, b }, readDate: Read));

        File.WriteAllBytes(b, new byte[] { 1, 2, 3 });
        Assert.Equal(1, index.Update(new[] { a, b }, readDate: Read));
        Assert.Equal(new[] { "a.jpg", "b.jpg", "b.jpg" }, reads);
    }

    [Fact]
    public void Date_index_never_opens_online_only_files()
    {
        using var dir = new TempDir();
        var local = dir.Touch("local.jpg");
        var cloud = dir.Touch("cloud.jpg");
        File.SetAttributes(cloud, File.GetAttributes(cloud) | FileAttributes.Offline);
        var reads = new List<string>();

        var index = new PhotoDateIndex();
        index.Update(new[] { local, cloud }, readDate: p => { reads.Add(Path.GetFileName(p)); return null; });

        Assert.Equal(new[] { "local.jpg" }, reads);
        Assert.Equal(1, index.Count);   // no entry, so it's read once it's on this PC

        File.SetAttributes(cloud, FileAttributes.Normal);
        index.Update(new[] { local, cloud }, readDate: p => { reads.Add(Path.GetFileName(p)); return null; });
        Assert.Equal(new[] { "local.jpg", "cloud.jpg" }, reads);

        Assert.True(PhotoDateIndex.IsOnlineOnly((FileAttributes)0x0040_0020));   // recall on data access + archive
        Assert.False(PhotoDateIndex.IsOnlineOnly(FileAttributes.Archive | FileAttributes.ReadOnly));
    }

    [Fact]
    public void Date_index_survives_a_save_and_forgets_deleted_photos()
    {
        using var dir = new TempDir();
        var a = dir.Touch("a.jpg");
        var b = dir.Touch("b.jpg");
        var file = Path.Combine(dir.Path, "dates.json");

        var index = new PhotoDateIndex();
        index.Update(new[] { a, b }, readDate: _ => new DateTime(2018, 12, 12, 9, 15, 0));
        index.Save(file);

        var loaded = PhotoDateIndex.Load(file);
        Assert.Equal(new DateTime(2018, 12, 12, 9, 15, 0), loaded.TakenOf(a));
        Assert.Equal(0, loaded.Update(new[] { a, b }, readDate: _ => throw new InvalidOperationException("should not read")));

        // A photo outside this scan is kept while the file exists (the other app may use it), dropped once it's gone.
        loaded.Update(new[] { a }, readDate: _ => null);
        Assert.Equal(2, loaded.Count);
        File.Delete(b);
        loaded.Update(new[] { a }, readDate: _ => null);
        Assert.Equal(1, loaded.Count);
    }
}
