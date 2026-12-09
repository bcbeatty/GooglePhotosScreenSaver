using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text;

namespace PhotoWallpaper.Core.OneDrive;

/// <summary>
/// OneDrive photos downloaded on demand. A photo is fetched the first time it's shown and kept until the cache
/// is over its size limit, when the least recently shown photos are removed first.
/// </summary>
public sealed class OneDrivePhotoCache
{
    private readonly string _directory;
    private readonly Func<long> _maxBytes;
    private readonly ConcurrentDictionary<string, SemaphoreSlim> _downloads = new(StringComparer.OrdinalIgnoreCase);

    public OneDrivePhotoCache(string directory, Func<long> maxBytes)
    {
        _directory = directory;
        _maxBytes = maxBytes;
    }

    public string Directory => _directory;

    /// <summary>Where this version of the photo is (or would be) cached. A new version gets a new file name.</summary>
    public string PathFor(OneDrivePhoto photo)
    {
        var extension = Path.GetExtension(photo.Name).ToLowerInvariant();
        return Path.Combine(_directory, $"{SafeName(photo.ItemId)}-{ShortHash(photo.ETag ?? photo.Size.ToString())}{extension}");
    }

    public bool IsCached(OneDrivePhoto photo) => File.Exists(PathFor(photo));

    /// <summary>The local copy of the photo, downloading it first if it isn't cached yet.</summary>
    /// <param name="download">Writes the photo to the given path (normally <see cref="OneDriveClient.DownloadAsync"/>).</param>
    public async Task<string> GetAsync(
        OneDrivePhoto photo, Func<OneDrivePhoto, string, CancellationToken, Task> download, CancellationToken cancellationToken = default)
    {
        var path = PathFor(photo);
        if (TryUse(path)) return path;

        // Two monitors (or the wallpaper and the screen saver) can ask for the same photo at once; fetch it once.
        var gate = _downloads.GetOrAdd(path, _ => new SemaphoreSlim(1, 1));
        await gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (TryUse(path)) return path;

            System.IO.Directory.CreateDirectory(_directory);
            var temp = Path.Combine(_directory, $".{Guid.NewGuid():N}.part");
            try
            {
                await download(photo, temp, cancellationToken).ConfigureAwait(false);

                // Give the file the photo's own dates: captions fall back to them when a photo has no EXIF date.
                var created = (photo.TakenAt ?? photo.Created)?.UtcDateTime;
                if (created is { } c) File.SetCreationTimeUtc(temp, c);
                if (photo.LastModified is { } m) File.SetLastWriteTimeUtc(temp, m.UtcDateTime);

                try
                {
                    File.Move(temp, path, overwrite: false);
                }
                catch (IOException) when (File.Exists(path))
                {
                    // Another process (the wallpaper app or the screen saver) finished the same download first.
                }
            }
            finally
            {
                if (File.Exists(temp)) File.Delete(temp);
            }

            MarkUsed(path);
            RemoveOlderVersions(photo, path);
            Trim(keep: path);
            return path;
        }
        finally
        {
            gate.Release();
        }
    }

    /// <summary>Deletes the least recently shown photos until the cache fits its limit.</summary>
    public void Trim(string? keep = null)
    {
        if (!System.IO.Directory.Exists(_directory)) return;
        var files = new DirectoryInfo(_directory).GetFiles()
            .Where(f => !f.Name.EndsWith(".part", StringComparison.OrdinalIgnoreCase))
            .OrderBy(f => f.LastAccessTimeUtc)
            .ToList();
        var total = files.Sum(f => f.Length);
        var max = _maxBytes();
        foreach (var file in files)
        {
            if (total <= max) break;
            if (keep != null && string.Equals(file.FullName, Path.GetFullPath(keep), StringComparison.OrdinalIgnoreCase)) continue;

            // Read the size first: FileInfo re-reads a deleted file's details and would throw.
            var length = file.Length;
            try
            {
                file.Delete();
                total -= length;
            }
            catch (IOException)
            {
                // In use (e.g. the current wallpaper); try again next time.
            }
            catch (UnauthorizedAccessException)
            {
            }
        }
    }

    /// <summary>Deletes every cached photo.</summary>
    public void Clear()
    {
        if (!System.IO.Directory.Exists(_directory)) return;
        foreach (var file in System.IO.Directory.EnumerateFiles(_directory))
        {
            try
            {
                File.Delete(file);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
            }
        }
    }

    /// <summary>Total size of the cached photos, in bytes.</summary>
    public long SizeInBytes() =>
        System.IO.Directory.Exists(_directory) ? new DirectoryInfo(_directory).GetFiles().Sum(f => f.Length) : 0;

    private static bool TryUse(string path)
    {
        if (!File.Exists(path)) return false;
        MarkUsed(path);
        return true;
    }

    /// <summary>
    /// The last-access time records when a photo was last shown, for the "least recently shown" order.
    /// Windows doesn't always update it by itself, so it's set explicitly.
    /// </summary>
    private static void MarkUsed(string path)
    {
        try
        {
            File.SetLastAccessTimeUtc(path, DateTime.UtcNow);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
        }
    }

    /// <summary>A photo edited in OneDrive gets a new cache file; the old version is no longer needed.</summary>
    private void RemoveOlderVersions(OneDrivePhoto photo, string current)
    {
        foreach (var file in System.IO.Directory.EnumerateFiles(_directory, SafeName(photo.ItemId) + "-*"))
        {
            if (string.Equals(file, current, StringComparison.OrdinalIgnoreCase)) continue;
            try
            {
                File.Delete(file);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
            }
        }
    }

    private static string SafeName(string value)
    {
        var invalid = Path.GetInvalidFileNameChars();
        return new string(value.Select(c => invalid.Contains(c) || c == '!' ? '_' : c).ToArray());
    }

    private static string ShortHash(string value) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value)))[..12].ToLowerInvariant();
}
