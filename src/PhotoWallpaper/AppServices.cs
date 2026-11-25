using PhotoWallpaper.Core.Conversion;
using PhotoWallpaper.Core.Rotation;
using PhotoWallpaper.Core.Settings;

namespace PhotoWallpaper;

/// <summary>Creates and holds the app's long-lived services.</summary>
internal sealed class AppServices
{
    public AppServices()
    {
        Paths = AppPaths.CreateDefault();
        Paths.EnsureCreated();

        Store = new SettingsStore(Paths);
        Settings = Store.Load();
    }

    public AppPaths Paths { get; }

    public SettingsStore Store { get; }

    /// <summary>The settings currently in effect.</summary>
    public AppSettings Settings { get; private set; }

    public RotationPlanner Planner { get; } = new();

    public HeicConverter HeicConverter { get; } = new(new MagickImageConverter());

    /// <summary>
    /// Changes settings on disk without touching sections this app doesn't own
    /// (the screen saver keeps its options in the same file).
    /// </summary>
    public void UpdateSettings(Action<AppSettings> change) => Settings = Store.Update(change);

    /// <summary>Re-reads the settings file. Returns true if anything changed.</summary>
    public bool ReloadSettings()
    {
        var fresh = Store.Load();
        if (SettingsStore.AreEqual(fresh, Settings)) return false;
        Settings = fresh;
        return true;
    }
}
