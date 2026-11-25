namespace PhotoWallpaper.Core.Settings;

/// <summary>
/// Loads and saves the settings file that the wallpaper app and the screen saver share.
/// </summary>
public sealed class SettingsStore
{
    private readonly AppPaths _paths;

    public SettingsStore(AppPaths paths) => _paths = paths;

    public string FilePath => _paths.SettingsFile;

    /// <summary>Loads settings. On first run the user's Pictures folder is the default folder.</summary>
    public AppSettings Load() => JsonFileStore.LoadOrDefault(_paths.SettingsFile, CreateFirstRunSettings);

    public void Save(AppSettings settings) => JsonFileStore.Save(_paths.SettingsFile, settings);

    /// <summary>
    /// Re-reads the file, applies <paramref name="change"/> and saves. Use this rather than saving an
    /// in-memory copy, so a change the other app made (e.g. the screen saver's options) isn't overwritten.
    /// </summary>
    public AppSettings Update(Action<AppSettings> change)
    {
        var settings = Load();
        change(settings);
        Save(settings);
        return settings;
    }

    /// <summary>True when two settings objects would be saved identically.</summary>
    public static bool AreEqual(AppSettings a, AppSettings b) =>
        System.Text.Json.JsonSerializer.Serialize(a, JsonFileStore.Options) ==
        System.Text.Json.JsonSerializer.Serialize(b, JsonFileStore.Options);

    private static AppSettings CreateFirstRunSettings()
    {
        var settings = new AppSettings();
        var pictures = Environment.GetFolderPath(Environment.SpecialFolder.MyPictures);
        if (!string.IsNullOrEmpty(pictures)) settings.Folders.Add(pictures);
        return settings;
    }
}
