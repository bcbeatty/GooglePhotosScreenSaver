using PhotoWallpaper.Core.Settings;

namespace PhotoWallpaper.Tests;

public class SettingsEditingTests
{
    [Fact]
    public void Only_fields_the_user_changed_are_written()
    {
        var original = new AppSettings { IntervalValue = 30, Folders = { @"C:\A" } };
        var edited = SettingsEditing.Clone(original);
        edited.IntervalValue = 5;

        // Meanwhile the screen saver's dialog changed its speed and the folder list on disk.
        var onDisk = SettingsEditing.Clone(original);
        onDisk.ScreenSaver.IntervalSeconds = 99;
        onDisk.Folders.Add(@"D:\B");

        SettingsEditing.ApplyChanges(onDisk, original, edited);

        Assert.Equal(5, onDisk.IntervalValue);
        Assert.Equal(99, onDisk.ScreenSaver.IntervalSeconds);
        Assert.Equal(new[] { @"C:\A", @"D:\B" }, onDisk.Folders);
    }

    [Fact]
    public void Screen_saver_fields_merge_individually()
    {
        var original = new AppSettings();
        var edited = SettingsEditing.Clone(original);
        edited.ScreenSaver.Fit = ScreenSaverFit.Fill;

        var onDisk = SettingsEditing.Clone(original);
        onDisk.ScreenSaver.ShowFileName = true;

        SettingsEditing.ApplyChanges(onDisk, original, edited);

        Assert.Equal(ScreenSaverFit.Fill, onDisk.ScreenSaver.Fit);
        Assert.True(onDisk.ScreenSaver.ShowFileName);
    }

    [Fact]
    public void Edited_folder_list_replaces_the_one_on_disk_without_sharing_it()
    {
        var original = new AppSettings { Folders = { @"C:\A" } };
        var edited = SettingsEditing.Clone(original);
        edited.Folders.Remove(@"C:\A");
        edited.Folders.Add(@"E:\New");
        var onDisk = SettingsEditing.Clone(original);

        SettingsEditing.ApplyChanges(onDisk, original, edited);
        edited.Folders.Add(@"Z:\later");

        Assert.Equal(new[] { @"E:\New" }, onDisk.Folders);
    }

    [Fact]
    public void Clone_is_deep_and_HasChanges_detects_edits()
    {
        var original = new AppSettings { Folders = { "x" } };
        var copy = SettingsEditing.Clone(original);
        Assert.False(SettingsEditing.HasChanges(original, copy));

        copy.Folders.Add("y");
        Assert.Single(original.Folders);
        Assert.True(SettingsEditing.HasChanges(original, copy));
    }

    [Fact]
    public void Validate_reports_missing_and_absent_folders()
    {
        using var dir = new TempDir();
        Assert.Contains(SettingsEditing.Validate(new AppSettings()), w => w.Contains("No photo folders"));

        var missing = Path.Combine(dir.Path, "nope");
        var warnings = SettingsEditing.Validate(new AppSettings { Folders = { dir.Path, missing } });
        Assert.Equal(new[] { $"Folder not found: {missing}" }, warnings);
    }

    [Theory]
    [InlineData(5, IntervalUnit.Seconds, true)]
    [InlineData(10, IntervalUnit.Seconds, false)]
    [InlineData(7, IntervalUnit.Days, false)]
    [InlineData(8, IntervalUnit.Days, true)]
    public void Validate_flags_out_of_range_wallpaper_interval(int value, IntervalUnit unit, bool expectWarning)
    {
        using var dir = new TempDir();
        var warnings = SettingsEditing.Validate(new AppSettings { Folders = { dir.Path }, IntervalValue = value, IntervalUnit = unit });
        Assert.Equal(expectWarning, warnings.Any(w => w.Contains("interval")));
    }
}
