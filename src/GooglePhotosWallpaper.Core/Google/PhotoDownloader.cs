using System.Net.Http.Headers;
using GooglePhotosWallpaper.Core.Models;

namespace GooglePhotosWallpaper.Core.Google;

/// <summary>Downloads a media item's image bytes at a bounded size.</summary>
public sealed class PhotoDownloader
{
    private readonly HttpClient _http;
    private readonly IAccessTokenProvider _tokens;

    public PhotoDownloader(HttpClient http, IAccessTokenProvider tokens)
    {
        _http = http;
        _tokens = tokens;
    }

    /// <summary>
    /// Base URLs need a size suffix; "=w{W}-h{H}" returns the image scaled to fit inside W x H
    /// with its aspect ratio kept. Base URLs expire about 60 minutes after they are issued.
    /// </summary>
    public static string BuildDownloadUrl(string baseUrl, int maxWidth, int maxHeight) =>
        $"{baseUrl}=w{Math.Max(1, maxWidth)}-h{Math.Max(1, maxHeight)}";

    public async Task DownloadAsync(RemoteMediaItem item, string destinationPath, int maxWidth, int maxHeight, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, BuildDownloadUrl(item.BaseUrl, maxWidth, maxHeight));
        if (item.RequiresAuthForDownload)
        {
            request.Headers.Authorization = new AuthenticationHeaderValue(
                "Bearer", await _tokens.GetAccessTokenAsync(cancellationToken).ConfigureAwait(false));
        }

        using var response = await _http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken).ConfigureAwait(false);
        if (!response.IsSuccessStatusCode)
        {
            throw new GoogleApiException(response.StatusCode, $"Downloading '{item.FileName ?? item.Id}' failed ({(int)response.StatusCode}).");
        }

        Directory.CreateDirectory(Path.GetDirectoryName(destinationPath)!);
        var temp = destinationPath + ".part";
        await using (var file = File.Create(temp))
        {
            await response.Content.CopyToAsync(file, cancellationToken).ConfigureAwait(false);
        }

        File.Move(temp, destinationPath, overwrite: true);
    }
}
