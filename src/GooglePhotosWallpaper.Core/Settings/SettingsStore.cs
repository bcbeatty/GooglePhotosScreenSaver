namespace GooglePhotosWallpaper.Core.Settings;

public sealed class SettingsStore
{
    private readonly AppPaths _paths;

    public SettingsStore(AppPaths paths) => _paths = paths;

    public AppSettings Load() => JsonFileStore.LoadOrDefault(_paths.SettingsFile, () => new AppSettings());

    public void Save(AppSettings settings) => JsonFileStore.Save(_paths.SettingsFile, settings);
}
