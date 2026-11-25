namespace GooglePhotosWallpaper.Core.Models;

/// <summary>An album returned by the Photos Library API.</summary>
public sealed record RemoteAlbum(string Id, string Title, int MediaItemsCount);

/// <summary>A media item returned by either the Library API or the Picker API.</summary>
/// <param name="RequiresAuthForDownload">Picker base URLs must be fetched with an OAuth bearer token.</param>
public sealed record RemoteMediaItem(
    string Id,
    string BaseUrl,
    string? MimeType,
    string? FileName,
    bool IsPhoto,
    bool RequiresAuthForDownload);
