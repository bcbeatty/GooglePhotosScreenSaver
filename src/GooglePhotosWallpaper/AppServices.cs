using GooglePhotosWallpaper.Core.Google;
using GooglePhotosWallpaper.Core.Rotation;
using GooglePhotosWallpaper.Core.Settings;
using GooglePhotosWallpaper.Core.Storage;

namespace GooglePhotosWallpaper;

/// <summary>Creates and holds the app's long-lived services.</summary>
internal sealed class AppServices : IDisposable
{
    private readonly SettingsStore _settingsStore;
    private readonly HttpClient _http;

    public AppServices()
    {
        Paths = AppPaths.CreateDefault();
        Paths.EnsureCreated();

        _settingsStore = new SettingsStore(Paths);
        Settings = _settingsStore.Load();

        _http = new HttpClient { Timeout = TimeSpan.FromMinutes(2) };
        Auth = new GoogleAuthService(Paths.TokenDirectory);
        Collections = new CollectionStore(Paths);
        Sync = new CollectionSyncService(
            new PhotosLibraryClient(_http, Auth),
            new PhotosPickerClient(_http, Auth),
            new PhotoDownloader(_http, Auth),
            Collections,
            Paths,
            () => Settings);
    }

    public AppPaths Paths { get; }

    public AppSettings Settings { get; private set; }

    public GoogleAuthService Auth { get; }

    public CollectionStore Collections { get; }

    public CollectionSyncService Sync { get; }

    public RotationPlanner Planner { get; } = new();

    public void SaveSettings(AppSettings settings)
    {
        Settings = settings;
        _settingsStore.Save(settings);
    }

    /// <summary>
    /// Finds the OAuth client secrets: the configured path, then %AppData%\GooglePhotosWallpaper\client_secret.json,
    /// then client_secret.json next to the executable.
    /// </summary>
    public string? ResolveClientSecretsPath(string? configured = null)
    {
        var candidates = new[]
        {
            configured ?? Settings.ClientSecretsPath,
            Paths.DefaultClientSecretsFile,
            Path.Combine(AppContext.BaseDirectory, "client_secret.json"),
        };

        return candidates.FirstOrDefault(p => !string.IsNullOrWhiteSpace(p) && File.Exists(p));
    }

    public void Dispose() => _http.Dispose();
}
