namespace PhotoWallpaper.Core.OneDrive;

/// <summary>A photo in OneDrive: everything needed to show it, without having downloaded it.</summary>
/// <param name="FolderPath">The OneDrive folder it's in, e.g. "/Pictures/2024", for display and ordering.</param>
/// <param name="ETag">Changes when the file changes, so a cached download can be recognised as stale.</param>
public sealed record OneDrivePhoto(
    string DriveId,
    string ItemId,
    string Name,
    string FolderPath,
    long Size,
    string? ETag,
    DateTimeOffset? LastModified,
    DateTimeOffset? Created,
    DateTimeOffset? TakenAt,
    string? WebUrl)
{
    /// <summary>How this photo appears in the rotation alongside local file paths.</summary>
    public string Key => OneDrivePhotoKey.Create(DriveId, ItemId, Name);

    /// <summary>"/Pictures/2024/IMG_0001.jpg".</summary>
    public string DisplayPath => FolderPath.TrimEnd('/') + "/" + Name;
}

/// <summary>
/// The rotation works with strings; local photos are file paths, OneDrive photos are
/// "onedrive://{driveId}/{itemId}/{file name}". A key never looks like a Windows path.
/// </summary>
public static class OneDrivePhotoKey
{
    public const string Prefix = "onedrive://";

    public static string Create(string driveId, string itemId, string name) =>
        $"{Prefix}{Uri.EscapeDataString(driveId)}/{Uri.EscapeDataString(itemId)}/{Uri.EscapeDataString(name)}";

    public static bool IsOneDrive(string? photo) => photo != null && photo.StartsWith(Prefix, StringComparison.OrdinalIgnoreCase);

    public static bool TryParse(string? photo, out string driveId, out string itemId, out string name)
    {
        driveId = itemId = name = "";
        if (!IsOneDrive(photo)) return false;
        var parts = photo![Prefix.Length..].Split('/');
        if (parts.Length != 3 || parts.Any(p => p.Length == 0)) return false;
        driveId = Uri.UnescapeDataString(parts[0]);
        itemId = Uri.UnescapeDataString(parts[1]);
        name = Uri.UnescapeDataString(parts[2]);
        return true;
    }

    /// <summary>The file name to show for any photo, local or OneDrive.</summary>
    public static string FileNameOf(string photo) =>
        TryParse(photo, out _, out _, out var name) ? name : Path.GetFileName(photo);
}
