namespace PhotoWallpaper.Core.Settings;

public sealed class SettingsStore
{
    private readonly AppPaths _paths;

    public SettingsStore(AppPaths paths) => _paths = paths;

    /// <summary>Loads settings. On first run the user's Pictures folder is the default folder.</summary>
    public AppSettings Load() => JsonFileStore.LoadOrDefault(_paths.SettingsFile, CreateFirstRunSettings);

    public void Save(AppSettings settings) => JsonFileStore.Save(_paths.SettingsFile, settings);

    private static AppSettings CreateFirstRunSettings()
    {
        var settings = new AppSettings();
        var pictures = Environment.GetFolderPath(Environment.SpecialFolder.MyPictures);
        if (!string.IsNullOrEmpty(pictures)) settings.Folders.Add(pictures);
        return settings;
    }
}
