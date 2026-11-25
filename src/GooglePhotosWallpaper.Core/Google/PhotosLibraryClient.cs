using GooglePhotosWallpaper.Core.Models;

namespace GooglePhotosWallpaper.Core.Google;

/// <summary>
/// Photos Library API. Since March 2025 Google only lets apps read albums and media they created,
/// so this lists the albums this app (the same OAuth client) has created.
/// </summary>
public sealed class PhotosLibraryClient : GoogleApiClientBase
{
    public const string BaseUrl = "https://photoslibrary.googleapis.com/v1";

    public PhotosLibraryClient(HttpClient http, IAccessTokenProvider tokens)
        : base(http, tokens)
    {
    }

    public async Task<IReadOnlyList<RemoteAlbum>> ListAlbumsAsync(CancellationToken cancellationToken)
    {
        var albums = new List<RemoteAlbum>();
        string? pageToken = null;
        do
        {
            var url = $"{BaseUrl}/albums?pageSize=50&excludeNonAppCreatedData=true";
            if (pageToken != null) url += "&pageToken=" + Uri.EscapeDataString(pageToken);

            var page = await SendAsync<AlbumsPage>(HttpMethod.Get, url, null, cancellationToken).ConfigureAwait(false);
            foreach (var album in page.Albums ?? new())
            {
                if (string.IsNullOrEmpty(album.Id)) continue;
                int.TryParse(album.MediaItemsCount, out var count);
                albums.Add(new RemoteAlbum(album.Id, album.Title ?? "(untitled album)", count));
            }

            pageToken = page.NextPageToken;
        }
        while (!string.IsNullOrEmpty(pageToken));

        return albums;
    }

    public async Task<IReadOnlyList<RemoteMediaItem>> ListAlbumMediaAsync(string albumId, CancellationToken cancellationToken)
    {
        var items = new List<RemoteMediaItem>();
        string? pageToken = null;
        do
        {
            var body = new SearchRequest(albumId, 100, pageToken);
            var page = await SendAsync<MediaItemsPage>(HttpMethod.Post, $"{BaseUrl}/mediaItems:search", body, cancellationToken).ConfigureAwait(false);
            foreach (var item in page.MediaItems ?? new())
            {
                if (string.IsNullOrEmpty(item.Id) || string.IsNullOrEmpty(item.BaseUrl)) continue;
                var isPhoto = item.MediaMetadata?.Video == null &&
                              (item.MimeType == null || item.MimeType.StartsWith("image/", StringComparison.OrdinalIgnoreCase));
                items.Add(new RemoteMediaItem(item.Id, item.BaseUrl, item.MimeType, item.Filename, isPhoto, RequiresAuthForDownload: false));
            }

            pageToken = page.NextPageToken;
        }
        while (!string.IsNullOrEmpty(pageToken));

        return items;
    }

    private sealed record SearchRequest(string AlbumId, int PageSize, string? PageToken);

    private sealed class AlbumsPage
    {
        public List<AlbumDto>? Albums { get; set; }
        public string? NextPageToken { get; set; }
    }

    private sealed class AlbumDto
    {
        public string? Id { get; set; }
        public string? Title { get; set; }

        // The API encodes int64 values as strings.
        public string? MediaItemsCount { get; set; }
    }

    private sealed class MediaItemsPage
    {
        public List<MediaItemDto>? MediaItems { get; set; }
        public string? NextPageToken { get; set; }
    }

    private sealed class MediaItemDto
    {
        public string? Id { get; set; }
        public string? BaseUrl { get; set; }
        public string? MimeType { get; set; }
        public string? Filename { get; set; }
        public MediaMetadataDto? MediaMetadata { get; set; }
    }

    private sealed class MediaMetadataDto
    {
        public object? Photo { get; set; }
        public object? Video { get; set; }
    }
}
