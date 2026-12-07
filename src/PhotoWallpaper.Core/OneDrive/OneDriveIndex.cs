using PhotoWallpaper.Core.Settings;

namespace PhotoWallpaper.Core.OneDrive;

/// <summary>
/// The last list of OneDrive photos, saved so the apps (especially the screen saver) can start straight away and
/// keep working offline with photos that are already cached.
/// </summary>
public sealed class OneDriveIndex
{
    /// <summary>The OneDrive folders the list was made from; a list for other folders isn't used.</summary>
    public List<string> Folders { get; set; } = new();

    public DateTimeOffset? Updated { get; set; }

    public List<OneDrivePhoto> Photos { get; set; } = new();

    /// <summary>True when this list was made for exactly these folders.</summary>
    public bool IsFor(IEnumerable<string> folders) =>
        Normalize(Folders).SequenceEqual(Normalize(folders), StringComparer.OrdinalIgnoreCase);

    public static OneDriveIndex Load(string path) => JsonFileStore.LoadOrDefault(path, () => new OneDriveIndex());

    public void Save(string path) => JsonFileStore.Save(path, this);

    private static IEnumerable<string> Normalize(IEnumerable<string> folders) =>
        folders.Where(f => !string.IsNullOrWhiteSpace(f))
            .Select(OneDriveClient.NormalizeFolderPath)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(f => f, StringComparer.OrdinalIgnoreCase);
}
