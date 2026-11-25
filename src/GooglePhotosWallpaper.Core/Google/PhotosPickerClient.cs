using System.Globalization;
using GooglePhotosWallpaper.Core.Models;

namespace GooglePhotosWallpaper.Core.Google;

/// <summary>A Picker session the user completes in their browser.</summary>
public sealed record PickerSession(
    string Id,
    string PickerUri,
    bool MediaItemsSet,
    TimeSpan PollInterval,
    TimeSpan Timeout);

/// <summary>
/// Google Photos Picker API: the user picks photos (from any album in their library) in Google's own UI,
/// and the app is then allowed to read just those items.
/// </summary>
public sealed class PhotosPickerClient : GoogleApiClientBase
{
    public const string BaseUrl = "https://photospicker.googleapis.com/v1";

    private static readonly TimeSpan DefaultPollInterval = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan DefaultTimeout = TimeSpan.FromMinutes(30);

    public PhotosPickerClient(HttpClient http, IAccessTokenProvider tokens)
        : base(http, tokens)
    {
    }

    public async Task<PickerSession> CreateSessionAsync(CancellationToken cancellationToken)
    {
        var dto = await SendAsync<SessionDto>(HttpMethod.Post, $"{BaseUrl}/sessions", new { }, cancellationToken).ConfigureAwait(false);
        return ToSession(dto);
    }

    public async Task<PickerSession> GetSessionAsync(string sessionId, CancellationToken cancellationToken)
    {
        var dto = await SendAsync<SessionDto>(HttpMethod.Get, $"{BaseUrl}/sessions/{Uri.EscapeDataString(sessionId)}", null, cancellationToken).ConfigureAwait(false);
        return ToSession(dto);
    }

    /// <summary>Polls the session until the user has finished picking, or the session times out.</summary>
    public async Task<PickerSession> WaitForSelectionAsync(PickerSession session, CancellationToken cancellationToken)
    {
        var deadline = DateTimeOffset.UtcNow + session.Timeout;
        var current = session;
        while (!current.MediaItemsSet)
        {
            if (DateTimeOffset.UtcNow > deadline)
            {
                throw new TimeoutException("The Google Photos picker session expired before any photos were selected.");
            }

            await Task.Delay(current.PollInterval, cancellationToken).ConfigureAwait(false);
            current = await GetSessionAsync(session.Id, cancellationToken).ConfigureAwait(false);
        }

        return current;
    }

    public async Task<IReadOnlyList<RemoteMediaItem>> ListPickedMediaAsync(string sessionId, CancellationToken cancellationToken)
    {
        var items = new List<RemoteMediaItem>();
        string? pageToken = null;
        do
        {
            var url = $"{BaseUrl}/mediaItems?sessionId={Uri.EscapeDataString(sessionId)}&pageSize=100";
            if (pageToken != null) url += "&pageToken=" + Uri.EscapeDataString(pageToken);

            var page = await SendAsync<MediaItemsPage>(HttpMethod.Get, url, null, cancellationToken).ConfigureAwait(false);
            foreach (var item in page.MediaItems ?? new())
            {
                var file = item.MediaFile;
                if (string.IsNullOrEmpty(item.Id) || string.IsNullOrEmpty(file?.BaseUrl)) continue;
                var isPhoto = string.Equals(item.Type, "PHOTO", StringComparison.OrdinalIgnoreCase);
                items.Add(new RemoteMediaItem(item.Id, file.BaseUrl, file.MimeType, file.Filename, isPhoto, RequiresAuthForDownload: true));
            }

            pageToken = page.NextPageToken;
        }
        while (!string.IsNullOrEmpty(pageToken));

        return items;
    }

    public async Task DeleteSessionAsync(string sessionId, CancellationToken cancellationToken)
    {
        using var _ = await SendRawAsync(HttpMethod.Delete, $"{BaseUrl}/sessions/{Uri.EscapeDataString(sessionId)}", null, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Parses a protobuf Duration in JSON form, e.g. "5s" or "1.5s".</summary>
    internal static TimeSpan ParseDuration(string? value, TimeSpan fallback)
    {
        if (string.IsNullOrWhiteSpace(value) || !value.EndsWith('s')) return fallback;
        return double.TryParse(value[..^1], NumberStyles.Float, CultureInfo.InvariantCulture, out var seconds) && seconds >= 0
            ? TimeSpan.FromSeconds(seconds)
            : fallback;
    }

    private static PickerSession ToSession(SessionDto dto)
    {
        if (string.IsNullOrEmpty(dto.Id) || string.IsNullOrEmpty(dto.PickerUri))
        {
            throw new GoogleApiException(System.Net.HttpStatusCode.OK, "Picker session response was missing id or pickerUri.");
        }

        var poll = ParseDuration(dto.PollingConfig?.PollInterval, DefaultPollInterval);
        if (poll < TimeSpan.FromSeconds(1)) poll = TimeSpan.FromSeconds(1);

        return new PickerSession(
            dto.Id,
            dto.PickerUri,
            dto.MediaItemsSet,
            poll,
            ParseDuration(dto.PollingConfig?.TimeoutIn, DefaultTimeout));
    }

    private sealed class SessionDto
    {
        public string? Id { get; set; }
        public string? PickerUri { get; set; }
        public bool MediaItemsSet { get; set; }
        public PollingConfigDto? PollingConfig { get; set; }
    }

    private sealed class PollingConfigDto
    {
        public string? PollInterval { get; set; }
        public string? TimeoutIn { get; set; }
    }

    private sealed class MediaItemsPage
    {
        public List<PickedItemDto>? MediaItems { get; set; }
        public string? NextPageToken { get; set; }
    }

    private sealed class PickedItemDto
    {
        public string? Id { get; set; }
        public string? Type { get; set; }
        public MediaFileDto? MediaFile { get; set; }
    }

    private sealed class MediaFileDto
    {
        public string? BaseUrl { get; set; }
        public string? MimeType { get; set; }
        public string? Filename { get; set; }
    }
}
