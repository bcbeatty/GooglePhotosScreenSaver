namespace PhotoWallpaper.Core.Settings;

/// <summary>Where the app keeps its settings and generated files.</summary>
public sealed class AppPaths
{
    public const string AppFolderName = "PhotoWallpaper";

    public AppPaths(string dataDirectory, string? cacheDirectory = null)
    {
        DataDirectory = dataDirectory;
        CacheDirectory = cacheDirectory ?? Path.Combine(dataDirectory, "cache");
    }

    /// <summary>Roaming data: the settings file.</summary>
    public string DataDirectory { get; }

    /// <summary>Local, disposable files, such as the captioned wallpaper images.</summary>
    public string CacheDirectory { get; }

    /// <summary>OneDrive: the sign-in token cache, the photo list and downloaded photos.</summary>
    public string OneDriveDirectory => Path.Combine(CacheDirectory, "onedrive");

    /// <summary>Downloaded OneDrive photos (size-limited; see <see cref="OneDriveSettings.CacheSizeMB"/>).</summary>
    public string OneDrivePhotoDirectory => Path.Combine(OneDriveDirectory, "photos");

    /// <summary>The last list of OneDrive photos, so the apps can start without listing OneDrive again.</summary>
    public string OneDriveIndexFile => Path.Combine(OneDriveDirectory, "index.json");

    /// <summary>The date each local photo was taken, read once from its EXIF data (for "on this day").</summary>
    public string PhotoDatesFile => Path.Combine(CacheDirectory, "photo-dates.json");

    /// <summary>Where the wallpaper app writes the images it hands to Windows.</summary>
    public string WallpaperImageDirectory => Path.Combine(CacheDirectory, "wallpaper");

    public string SettingsFile => Path.Combine(DataDirectory, "settings.json");

    public static AppPaths CreateDefault() => new(
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), AppFolderName),
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), AppFolderName));

    public void EnsureCreated() => Directory.CreateDirectory(DataDirectory);
}
