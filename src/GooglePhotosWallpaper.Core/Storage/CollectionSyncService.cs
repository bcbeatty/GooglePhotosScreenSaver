using GooglePhotosWallpaper.Core.Google;
using GooglePhotosWallpaper.Core.Models;
using GooglePhotosWallpaper.Core.Settings;

namespace GooglePhotosWallpaper.Core.Storage;

/// <summary>Pulls collections from Google Photos and keeps the local photo cache up to date.</summary>
public sealed class CollectionSyncService
{
    private readonly PhotosLibraryClient _library;
    private readonly PhotosPickerClient _picker;
    private readonly PhotoDownloader _downloader;
    private readonly CollectionStore _store;
    private readonly AppPaths _paths;
    private readonly Func<AppSettings> _settings;

    public CollectionSyncService(
        PhotosLibraryClient library,
        PhotosPickerClient picker,
        PhotoDownloader downloader,
        CollectionStore store,
        AppPaths paths,
        Func<AppSettings> settings)
    {
        _library = library;
        _picker = picker;
        _downloader = downloader;
        _store = store;
        _paths = paths;
        _settings = settings;
    }

    /// <summary>
    /// Fetches the list of app-created albums from Google and updates the local index.
    /// Albums that no longer exist are removed along with their cached photos.
    /// </summary>
    public async Task<IReadOnlyList<PhotoCollection>> RefreshAlbumListAsync(CancellationToken cancellationToken)
    {
        var albums = await _library.ListAlbumsAsync(cancellationToken).ConfigureAwait(false);
        var remoteIds = albums.Select(a => a.Id).ToHashSet();

        foreach (var stale in _store.GetAll().Where(c => c.Source == CollectionSource.AppAlbum && !remoteIds.Contains(c.Id)))
        {
            _store.Remove(stale.Id);
        }

        foreach (var album in albums)
        {
            var existing = _store.Find(album.Id);
            var collection = existing ?? new PhotoCollection { Id = album.Id, Source = CollectionSource.AppAlbum };
            collection.Title = album.Title;
            collection.RemoteItemCount = album.MediaItemsCount;
            _store.Upsert(collection);
        }

        return _store.GetAll();
    }

    /// <summary>Downloads new photos for an app album and drops ones removed from it. Picker sets are fixed snapshots.</summary>
    public async Task SyncCollectionAsync(string collectionId, IProgress<string>? progress, CancellationToken cancellationToken)
    {
        var collection = _store.Find(collectionId);
        if (collection == null || collection.Source != CollectionSource.AppAlbum) return;

        progress?.Report($"Syncing '{collection.Title}'...");
        var items = await _library.ListAlbumMediaAsync(collection.Id, cancellationToken).ConfigureAwait(false);
        collection.Photos = await DownloadAsync(collection, items, progress, cancellationToken).ConfigureAwait(false);
        collection.LastSynced = DateTimeOffset.UtcNow;
        _store.Upsert(collection);
    }

    public async Task SyncCollectionsAsync(IEnumerable<string> collectionIds, IProgress<string>? progress, CancellationToken cancellationToken)
    {
        foreach (var id in collectionIds.ToList())
        {
            await SyncCollectionAsync(id, progress, cancellationToken).ConfigureAwait(false);
        }
    }

    /// <summary>
    /// Opens the Google Photos Picker so the user can choose photos (from any of their albums),
    /// then downloads the picked photos as a new local collection.
    /// </summary>
    /// <param name="openBrowser">Called with the picker URL; should open it in the user's browser.</param>
    public async Task<PhotoCollection> CreatePickerCollectionAsync(
        string title,
        Action<string> openBrowser,
        IProgress<string>? progress,
        CancellationToken cancellationToken)
    {
        var session = await _picker.CreateSessionAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            // "/autoclose" closes the picker tab once the user presses Done.
            openBrowser(session.PickerUri.TrimEnd('/') + "/autoclose");
            progress?.Report("Waiting for you to pick photos in the browser...");

            session = await _picker.WaitForSelectionAsync(session, cancellationToken).ConfigureAwait(false);
            var items = await _picker.ListPickedMediaAsync(session.Id, cancellationToken).ConfigureAwait(false);

            var collection = new PhotoCollection
            {
                Id = "picker-" + Guid.NewGuid().ToString("N"),
                Title = string.IsNullOrWhiteSpace(title) ? $"Picked {DateTime.Now:g}" : title.Trim(),
                Source = CollectionSource.PickerSelection,
            };

            // Picker base URLs expire after ~60 minutes, so download now rather than lazily.
            collection.Photos = await DownloadAsync(collection, items, progress, cancellationToken).ConfigureAwait(false);
            collection.RemoteItemCount = collection.Photos.Count;
            collection.LastSynced = DateTimeOffset.UtcNow;
            _store.Upsert(collection);
            return collection;
        }
        finally
        {
            try
            {
                await _picker.DeleteSessionAsync(session.Id, CancellationToken.None).ConfigureAwait(false);
            }
            catch (Exception)
            {
                // Sessions expire on their own; failing to delete one is not an error for the user.
            }
        }
    }

    private async Task<List<CachedPhoto>> DownloadAsync(
        PhotoCollection collection,
        IReadOnlyList<RemoteMediaItem> items,
        IProgress<string>? progress,
        CancellationToken cancellationToken)
    {
        var settings = _settings();
        var dir = _paths.GetCollectionCacheDirectory(collection.Id);
        Directory.CreateDirectory(dir);

        var photos = items.Where(i => i.IsPhoto).ToList();
        var result = new List<CachedPhoto>();
        var done = 0;
        foreach (var item in photos)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var fileName = AppPaths.SafeFileName(item.Id) + ExtensionFor(item.MimeType);
            var path = Path.Combine(dir, fileName);
            try
            {
                if (!File.Exists(path))
                {
                    await _downloader.DownloadAsync(item, path, settings.MaxImageWidth, settings.MaxImageHeight, cancellationToken).ConfigureAwait(false);
                }

                result.Add(new CachedPhoto { MediaItemId = item.Id, LocalFileName = fileName, OriginalFileName = item.FileName });
            }
            catch (GoogleApiException ex)
            {
                progress?.Report($"Skipped {item.FileName ?? item.Id}: {ex.Message}");
            }

            done++;
            progress?.Report($"'{collection.Title}': {done}/{photos.Count} photos");
        }

        RemoveOrphans(dir, result.Select(p => p.LocalFileName));
        return result;
    }

    private static void RemoveOrphans(string dir, IEnumerable<string> keep)
    {
        var keepSet = keep.ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var file in Directory.EnumerateFiles(dir))
        {
            if (keepSet.Contains(Path.GetFileName(file))) continue;
            try
            {
                File.Delete(file);
            }
            catch (IOException)
            {
                // In use; it will be cleaned up next sync.
            }
        }
    }

    internal static string ExtensionFor(string? mimeType) => mimeType?.ToLowerInvariant() switch
    {
        "image/png" => ".png",
        "image/bmp" => ".bmp",
        "image/gif" => ".gif",
        // Google serves sized JPEG renditions for JPEG, HEIC, RAW and most other formats.
        _ => ".jpg",
    };
}
