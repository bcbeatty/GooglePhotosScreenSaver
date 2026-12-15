using PhotoWallpaper.Core.Captions;
using PhotoWallpaper.Core.Conversion;
using PhotoWallpaper.Core.OneDrive;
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
        OneDrive = new OneDriveService(Paths, () => Settings.OneDrive, new HttpClient { Timeout = TimeSpan.FromMinutes(2) });
        PhotoDates = PhotoDateIndex.Load(Paths.PhotoDatesFile);
        Planner.UseOnThisDay(OnThisDay.DateSource(PhotoDates, OneDrive), () => Settings.OnThisDay);
        Planner.SkipDuplicates(DuplicatePhotos.IdentitySource(PhotoDates, OneDrive));
    }

    /// <summary>When each local photo was taken, for "on this day"; filled in after each scan.</summary>
    public PhotoDateIndex PhotoDates { get; }

    public AppPaths Paths { get; }

    public SettingsStore Store { get; }

    /// <summary>The settings currently in effect.</summary>
    public AppSettings Settings { get; private set; }

    public RotationPlanner Planner { get; } = new();

    public HeicConverter HeicConverter { get; } = new(new MagickImageConverter());

    /// <summary>OneDrive photos: listing, and downloading each one only when it's shown.</summary>
    public OneDriveService OneDrive { get; }

    /// <summary>Re-reads the settings file. Returns true if anything changed.</summary>
    public bool ReloadSettings()
    {
        var fresh = Store.Load();
        if (SettingsStore.AreEqual(fresh, Settings)) return false;
        Settings = fresh;
        return true;
    }
}
