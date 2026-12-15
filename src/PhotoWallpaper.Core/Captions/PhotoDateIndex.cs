using System.Diagnostics;
using PhotoWallpaper.Core.Settings;

namespace PhotoWallpaper.Core.Captions;

/// <summary>
/// The date each local photo was taken, read from its EXIF data once and saved, so "on this day" can find
/// matching photos without opening every file again. An entry is read again when the file's size or
/// last-modified time changes. Photos without an EXIF date are remembered as having none: a file date
/// says when the file was copied or converted, not when the photo was taken. Online-only files (OneDrive Files
/// On-Demand) are skipped until they're on this PC, because reading one would download it.
/// Safe to use from several threads.
/// </summary>
public sealed class PhotoDateIndex
{
    private readonly object _gate = new();
    private Dictionary<string, Entry> _entries;

    public PhotoDateIndex()
        : this(new Dictionary<string, Entry>(StringComparer.OrdinalIgnoreCase))
    {
    }

    private PhotoDateIndex(Dictionary<string, Entry> entries) => _entries = entries;

    /// <summary>What is saved for one photo.</summary>
    /// <param name="Taken">The EXIF date taken, or null when the photo has none.</param>
    public sealed record Entry(long Size, DateTime Modified, DateTime? Taken);

    public int Count
    {
        get
        {
            lock (_gate) return _entries.Count;
        }
    }

    /// <summary>The date a photo was taken, if it's known. Never opens the file.</summary>
    public DateTime? TakenOf(string path)
    {
        lock (_gate)
        {
            return _entries.TryGetValue(path, out var entry) ? entry.Taken : null;
        }
    }

    /// <summary>What was read for a photo (its size and date taken), or null when it hasn't been read. Never opens the file.</summary>
    public Entry? EntryOf(string path)
    {
        lock (_gate)
        {
            return _entries.TryGetValue(path, out var entry) ? entry : null;
        }
    }

    /// <summary>
    /// Reads the date of each photo that is new or changed since it was last read, and forgets photos that no
    /// longer exist. Returns how many photos were read. Cancelling keeps what was read so far.
    /// </summary>
    /// <param name="readDate">Reads one file's date taken; defaults to the EXIF date.</param>
    public int Update(IEnumerable<string> photos, CancellationToken cancellationToken = default, Func<string, DateTime?>? readDate = null)
    {
        readDate ??= ReadExifDate;
        var wanted = new HashSet<string>(photos, StringComparer.OrdinalIgnoreCase);
        var read = 0;
        try
        {
            foreach (var path in wanted)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (!TryStat(path, out var size, out var modified, out var attributes)) continue;

                // Opening an online-only file (OneDrive Files On-Demand and the like) downloads it. Leave it unread,
                // with no entry, so it's read once it's on this PC.
                if (IsOnlineOnly(attributes)) continue;

                Entry? existing;
                lock (_gate) _entries.TryGetValue(path, out existing);
                if (existing != null && existing.Size == size && existing.Modified == modified) continue;

                var entry = new Entry(size, modified, readDate(path));
                lock (_gate) _entries[path] = entry;
                read++;
            }
        }
        finally
        {
            // The wallpaper app and the screen saver scan different sets (the screen saver adds HEIC photos), so a
            // photo outside this set is forgotten only once the file is gone.
            List<string> stale;
            lock (_gate) stale = _entries.Keys.Where(k => !wanted.Contains(k)).ToList();
            var gone = stale.Where(p => !File.Exists(p)).ToList();
            lock (_gate)
            {
                foreach (var path in gone) _entries.Remove(path);
            }
        }

        return read;
    }

    public static PhotoDateIndex Load(string path)
    {
        var saved = JsonFileStore.LoadOrDefault(path, () => new Saved());
        var entries = new Dictionary<string, Entry>(saved.Photos ?? new(), StringComparer.OrdinalIgnoreCase);
        return new PhotoDateIndex(entries);
    }

    /// <summary>Saves the index; a failure is only logged, as the dates are simply read again next time.</summary>
    public void Save(string path)
    {
        Saved snapshot;
        lock (_gate) snapshot = new Saved { Photos = new Dictionary<string, Entry>(_entries, StringComparer.OrdinalIgnoreCase) };
        try
        {
            JsonFileStore.Save(path, snapshot);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Debug.WriteLine($"Could not save the photo dates: {ex.Message}");
        }
    }

    /// <summary>The EXIF date taken, or null when the photo has none (the file's own date isn't used).</summary>
    public static DateTime? ReadExifDate(string path)
    {
        var metadata = PhotoMetadataReader.Read(path);
        return metadata.DateIsFromFile ? null : metadata.DateTaken;
    }

    /// <summary>FILE_ATTRIBUTE_RECALL_ON_DATA_ACCESS: reading the file's contents downloads it first.</summary>
    private const FileAttributes RecallOnDataAccess = (FileAttributes)0x0040_0000;

    /// <summary>FILE_ATTRIBUTE_RECALL_ON_OPEN: opening the file at all fetches it first.</summary>
    private const FileAttributes RecallOnOpen = (FileAttributes)0x0004_0000;

    /// <summary>True for a cloud placeholder whose contents aren't on this PC, so reading it would download it.</summary>
    public static bool IsOnlineOnly(FileAttributes attributes) =>
        (attributes & (FileAttributes.Offline | RecallOnDataAccess | RecallOnOpen)) != 0;

    private static bool TryStat(string path, out long size, out DateTime modified, out FileAttributes attributes)
    {
        try
        {
            var info = new FileInfo(path);
            if (info.Exists)
            {
                size = info.Length;
                modified = info.LastWriteTimeUtc;
                attributes = info.Attributes;
                return true;
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
        }

        size = 0;
        modified = default;
        attributes = default;
        return false;
    }

    private sealed class Saved
    {
        public Dictionary<string, Entry>? Photos { get; set; }
    }
}
