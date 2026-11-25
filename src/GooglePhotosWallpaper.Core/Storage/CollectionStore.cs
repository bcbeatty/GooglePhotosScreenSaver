using GooglePhotosWallpaper.Core.Models;
using GooglePhotosWallpaper.Core.Settings;

namespace GooglePhotosWallpaper.Core.Storage;

/// <summary>Thread-safe index of known collections and their cached photos, persisted as JSON.</summary>
public sealed class CollectionStore
{
    private readonly AppPaths _paths;
    private readonly object _gate = new();
    private List<PhotoCollection> _collections;

    public CollectionStore(AppPaths paths)
    {
        _paths = paths;
        _collections = JsonFileStore.LoadOrDefault(paths.CollectionsFile, () => new List<PhotoCollection>());
    }

    /// <summary>Raised after any change is saved. May fire on a background thread.</summary>
    public event EventHandler? Changed;

    public IReadOnlyList<PhotoCollection> GetAll()
    {
        lock (_gate)
        {
            return _collections.ToList();
        }
    }

    public PhotoCollection? Find(string id)
    {
        lock (_gate)
        {
            return _collections.FirstOrDefault(c => c.Id == id);
        }
    }

    public void Upsert(PhotoCollection collection)
    {
        lock (_gate)
        {
            var index = _collections.FindIndex(c => c.Id == collection.Id);
            if (index >= 0) _collections[index] = collection;
            else _collections.Add(collection);
            SaveLocked();
        }

        Changed?.Invoke(this, EventArgs.Empty);
    }

    public void Remove(string id)
    {
        lock (_gate)
        {
            if (_collections.RemoveAll(c => c.Id == id) == 0) return;
            SaveLocked();
        }

        var cacheDir = _paths.GetCollectionCacheDirectory(id);
        try
        {
            if (Directory.Exists(cacheDir)) Directory.Delete(cacheDir, recursive: true);
        }
        catch (IOException)
        {
            // The current wallpaper may still be open; leftover files are harmless.
        }

        Changed?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Full paths of cached photos that exist on disk for the given collections.</summary>
    public IReadOnlyList<string> GetPhotoFiles(IEnumerable<string> collectionIds)
    {
        var wanted = collectionIds.ToHashSet();
        var files = new List<string>();
        foreach (var collection in GetAll().Where(c => wanted.Contains(c.Id)))
        {
            var dir = _paths.GetCollectionCacheDirectory(collection.Id);
            foreach (var photo in collection.Photos)
            {
                var path = Path.Combine(dir, photo.LocalFileName);
                if (File.Exists(path)) files.Add(path);
            }
        }

        return files;
    }

    private void SaveLocked() => JsonFileStore.Save(_paths.CollectionsFile, _collections);
}
