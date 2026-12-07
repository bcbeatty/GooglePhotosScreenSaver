using System.Diagnostics;
using PhotoWallpaper.Core.Settings;

namespace PhotoWallpaper.Core.OneDrive;

/// <summary>What happened when OneDrive was listed.</summary>
/// <param name="Problem">Why the list couldn't be refreshed (the saved list was used instead), or null.</param>
public sealed record OneDriveScanResult(
    IReadOnlyList<OneDrivePhoto> Photos,
    IReadOnlyList<string> MissingFolders,
    string? Problem,
    bool SignInRequired)
{
    public static readonly OneDriveScanResult NotConfigured = new(Array.Empty<OneDrivePhoto>(), Array.Empty<string>(), null, false);
}

/// <summary>
/// OneDrive for the wallpaper app and the screen saver: lists the configured folders, remembers the list, and turns
/// a photo in the rotation into a local file, downloading it only when it's needed.
/// </summary>
public sealed class OneDriveService
{
    private readonly AppPaths _paths;
    private readonly Func<OneDriveSettings> _settings;
    private readonly HttpClient _http;
    private readonly object _gate = new();
    private OneDriveAuth? _auth;
    private Dictionary<string, OneDrivePhoto> _photos = new(StringComparer.Ordinal);

    public OneDriveService(AppPaths paths, Func<OneDriveSettings> settings, HttpClient http)
    {
        _paths = paths;
        _settings = settings;
        _http = http;
        Cache = new OneDrivePhotoCache(paths.OneDrivePhotoDirectory, () => _settings().CacheSizeBytes);
    }

    public OneDrivePhotoCache Cache { get; }

    public bool IsConfigured => _settings().IsConfigured;

    /// <summary>Sign-in for the current client ID (recreated if the client ID or tenant changes).</summary>
    public OneDriveAuth Auth
    {
        get
        {
            var settings = _settings();
            var clientId = settings.ClientId?.Trim() ?? "";
            var tenant = string.IsNullOrWhiteSpace(settings.Tenant) ? "common" : settings.Tenant.Trim();
            lock (_gate)
            {
                if (_auth == null || _auth.ClientId != clientId || _auth.Tenant != tenant)
                {
                    _auth = new OneDriveAuth(clientId, tenant, _paths.OneDriveDirectory);
                }

                return _auth;
            }
        }
    }

    /// <summary>Tests supply a fake token here instead of signing in.</summary>
    internal IOneDriveTokenSource? TokenSourceOverride { get; set; }

    public OneDriveClient Client => new(_http, TokenSourceOverride ?? Auth);

    /// <summary>
    /// The saved photo list, without contacting OneDrive (used at start-up and by the screen saver).
    /// Empty if it was made for different folders.
    /// </summary>
    public IReadOnlyList<OneDrivePhoto> LoadSavedList()
    {
        var settings = _settings();
        if (!settings.IsConfigured) return Remember(Array.Empty<OneDrivePhoto>());
        var index = OneDriveIndex.Load(_paths.OneDriveIndexFile);
        return Remember(index.IsFor(settings.Folders) ? index.Photos : Array.Empty<OneDrivePhoto>());
    }

    /// <summary>
    /// Lists the OneDrive folders again (names and dates only) and saves the list. If OneDrive can't be reached
    /// or the sign-in has expired, the saved list is used so cached photos keep showing.
    /// </summary>
    public async Task<OneDriveScanResult> ScanAsync(IProgress<int>? progress = null, CancellationToken cancellationToken = default)
    {
        var settings = _settings();
        if (!settings.IsConfigured)
        {
            Remember(Array.Empty<OneDrivePhoto>());
            return OneDriveScanResult.NotConfigured;
        }

        try
        {
            var listing = await Client.ListPhotosAsync(settings.Folders, progress, cancellationToken).ConfigureAwait(false);
            var index = new OneDriveIndex { Folders = settings.Folders.ToList(), Updated = DateTimeOffset.Now, Photos = listing.Photos.ToList() };
            try
            {
                index.Save(_paths.OneDriveIndexFile);
            }
            catch (IOException ex)
            {
                Debug.WriteLine($"Could not save the OneDrive photo list: {ex.Message}");
            }

            return new OneDriveScanResult(Remember(listing.Photos), listing.MissingFolders, null, false);
        }
        catch (OneDriveSignInRequiredException ex)
        {
            return new OneDriveScanResult(LoadSavedList(), Array.Empty<string>(), ex.Message, true);
        }
        catch (Exception ex) when (ex is HttpRequestException or OneDriveException or TaskCanceledException && !cancellationToken.IsCancellationRequested)
        {
            return new OneDriveScanResult(LoadSavedList(), Array.Empty<string>(), $"OneDrive couldn't be reached: {ex.Message}", false);
        }
    }

    /// <summary>The OneDrive photo a rotation entry refers to, if it's one from the current list.</summary>
    public OneDrivePhoto? Find(string photo)
    {
        if (!OneDrivePhotoKey.IsOneDrive(photo)) return null;
        lock (_gate)
        {
            return _photos.GetValueOrDefault(photo);
        }
    }

    /// <summary>Whether a rotation entry can be shown: a local file that exists, or a photo in the OneDrive list.</summary>
    public bool IsAvailable(string photo) => OneDrivePhotoKey.IsOneDrive(photo) ? Find(photo) != null : File.Exists(photo);

    /// <summary>
    /// The local file for a rotation entry: a local photo as it is, or a OneDrive photo downloaded into the cache
    /// (only if it isn't cached already).
    /// </summary>
    public async Task<string> GetLocalFileAsync(string photo, CancellationToken cancellationToken = default)
    {
        if (!OneDrivePhotoKey.IsOneDrive(photo)) return photo;
        var item = Find(photo) ?? throw new FileNotFoundException("This photo is no longer in the OneDrive list.", OneDrivePhotoKey.FileNameOf(photo));
        var client = Client;
        return await Cache.GetAsync(item, client.DownloadAsync, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Where to open a photo for the user: the OneDrive web page, or null for a local file.</summary>
    public string? WebUrlOf(string photo) => Find(photo)?.WebUrl;

    private IReadOnlyList<OneDrivePhoto> Remember(IReadOnlyList<OneDrivePhoto> photos)
    {
        var map = new Dictionary<string, OneDrivePhoto>(StringComparer.Ordinal);
        foreach (var photo in photos) map[photo.Key] = photo;
        lock (_gate)
        {
            _photos = map;
        }

        return photos;
    }
}
