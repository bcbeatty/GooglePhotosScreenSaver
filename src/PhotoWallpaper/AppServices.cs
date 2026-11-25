using PhotoWallpaper.Core.Conversion;
using PhotoWallpaper.Core.Rotation;
using PhotoWallpaper.Core.Settings;

namespace PhotoWallpaper;

/// <summary>Creates and holds the app's long-lived services.</summary>
internal sealed class AppServices
{
    private readonly SettingsStore _settingsStore;

    public AppServices()
    {
        Paths = AppPaths.CreateDefault();
        Paths.EnsureCreated();

        _settingsStore = new SettingsStore(Paths);
        Settings = _settingsStore.Load();
    }

    public AppPaths Paths { get; }

    public AppSettings Settings { get; private set; }

    public RotationPlanner Planner { get; } = new();

    public HeicConverter HeicConverter { get; } = new(new MagickImageConverter());

    public void SaveSettings(AppSettings settings)
    {
        Settings = settings;
        _settingsStore.Save(settings);
    }
}
