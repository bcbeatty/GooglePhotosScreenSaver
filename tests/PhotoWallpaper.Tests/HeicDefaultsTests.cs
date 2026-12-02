using PhotoWallpaper.Core.Settings;

namespace PhotoWallpaper.Tests;

public class HeicDefaultsTests
{
    [Fact]
    public void Heic_conversion_to_the_temp_folder_is_on_by_default()
    {
        var settings = new AppSettings();
        Assert.True(settings.ConvertHeicToJpg);
        Assert.True(settings.HeicConvertToTempFolder);
    }

    [Fact]
    public void Older_settings_file_without_the_options_gets_the_new_defaults()
    {
        using var dir = new TempDir();
        var store = new SettingsStore(new AppPaths(dir.Path));
        File.WriteAllText(store.FilePath, """{ "folders": [ "C:\\Photos" ], "intervalValue": 5 }""");

        var loaded = store.Load();

        Assert.True(loaded.ConvertHeicToJpg);
        Assert.True(loaded.HeicConvertToTempFolder);
    }

    [Fact]
    public void A_choice_saved_in_the_settings_file_is_kept()
    {
        using var dir = new TempDir();
        var store = new SettingsStore(new AppPaths(dir.Path));
        File.WriteAllText(store.FilePath, """{ "convertHeicToJpg": false, "heicConvertToTempFolder": false }""");

        var loaded = store.Load();

        Assert.False(loaded.ConvertHeicToJpg);
        Assert.False(loaded.HeicConvertToTempFolder);
    }
}
