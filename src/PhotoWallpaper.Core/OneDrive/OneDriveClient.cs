using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using PhotoWallpaper.Core.Scanning;

namespace PhotoWallpaper.Core.OneDrive;

/// <summary>Result of listing OneDrive folders for photos.</summary>
/// <param name="MissingFolders">Configured folders that don't exist in OneDrive.</param>
public sealed record OneDriveListing(IReadOnlyList<OneDrivePhoto> Photos, IReadOnlyList<string> MissingFolders);

/// <summary>A folder in OneDrive, for the folder picker.</summary>
public sealed record OneDriveFolder(string Name, string Path, int ChildCount);

/// <summary>
/// Reads OneDrive through Microsoft Graph: lists photos (metadata only) and downloads a photo on request.
/// Only needs the read-only "Files.Read" permission.
/// </summary>
public sealed class OneDriveClient
{
    public const string GraphBase = "https://graph.microsoft.com/v1.0";

    private const string ItemFields = "id,name,size,eTag,file,folder,photo,lastModifiedDateTime,createdDateTime,webUrl,parentReference";
    private const int MaxAttempts = 4;

    private readonly HttpClient _http;
    private readonly IOneDriveTokenSource _tokens;

    public OneDriveClient(HttpClient http, IOneDriveTokenSource tokens)
    {
        _http = http;
        _tokens = tokens;
    }

    /// <summary>Waits between retries; replaceable so tests don't sleep.</summary>
    internal Func<TimeSpan, CancellationToken, Task> Delay { get; set; } = Task.Delay;

    /// <summary>
    /// Every photo in <paramref name="folders"/> and their subfolders. Downloads nothing but names, sizes and dates.
    /// </summary>
    /// <param name="progress">Reports the number of photos found so far.</param>
    public async Task<OneDriveListing> ListPhotosAsync(
        IEnumerable<string> folders, IProgress<int>? progress = null, CancellationToken cancellationToken = default)
    {
        var photos = new Dictionary<(string, string), OneDrivePhoto>();
        var missing = new List<string>();

        foreach (var folder in folders.Where(f => !string.IsNullOrWhiteSpace(f)).Select(NormalizeFolderPath).Distinct(StringComparer.OrdinalIgnoreCase))
        {
            var queue = new Queue<(string Url, string Path)>();
            queue.Enqueue((ChildrenUrl(folder), folder));
            var first = true;

            while (queue.Count > 0)
            {
                var (url, path) = queue.Dequeue();
                try
                {
                    await foreach (var item in PagesAsync(url, cancellationToken).ConfigureAwait(false))
                    {
                        var driveId = item.ParentReference?.DriveId ?? "me";
                        if (item.Folder != null && item.Id != null && item.Name != null)
                        {
                            queue.Enqueue(($"{GraphBase}/drives/{Uri.EscapeDataString(driveId)}/items/{Uri.EscapeDataString(item.Id)}/children?$select={ItemFields}&$top=500", Combine(path, item.Name)));
                        }
                        else if (item.File != null && item.Id != null && item.Name != null && IsPhotoName(item.Name))
                        {
                            photos[(driveId, item.Id)] = new OneDrivePhoto(
                                driveId, item.Id, item.Name, path, item.Size ?? 0, item.ETag,
                                item.LastModifiedDateTime, item.CreatedDateTime, item.Photo?.TakenDateTime, item.WebUrl);
                            progress?.Report(photos.Count);
                        }
                    }
                }
                catch (OneDriveException ex) when (first && ex.StatusCode == HttpStatusCode.NotFound)
                {
                    missing.Add(folder);
                }

                first = false;
            }
        }

        var ordered = photos.Values
            .OrderBy(p => p.FolderPath, StringComparer.OrdinalIgnoreCase)
            .ThenBy(p => p.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();
        return new OneDriveListing(ordered, missing);
    }

    /// <summary>The folders directly inside <paramref name="path"/> ("/" for the top of OneDrive).</summary>
    public async Task<IReadOnlyList<OneDriveFolder>> ListFoldersAsync(string path, CancellationToken cancellationToken = default)
    {
        var folder = NormalizeFolderPath(path);
        var folders = new List<OneDriveFolder>();
        await foreach (var item in PagesAsync(ChildrenUrl(folder), cancellationToken).ConfigureAwait(false))
        {
            if (item.Folder != null && item.Name != null)
            {
                folders.Add(new OneDriveFolder(item.Name, Combine(folder, item.Name), item.Folder.ChildCount ?? 0));
            }
        }

        return folders.OrderBy(f => f.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
    }

    /// <summary>Downloads the photo's original file to <paramref name="destination"/>.</summary>
    public async Task DownloadAsync(OneDrivePhoto photo, string destination, CancellationToken cancellationToken = default)
    {
        var url = $"{GraphBase}/drives/{Uri.EscapeDataString(photo.DriveId)}/items/{Uri.EscapeDataString(photo.ItemId)}/content";

        // Graph answers with a redirect to a pre-signed download URL; HttpClient follows it and doesn't
        // send our token to the other host.
        using var response = await SendAsync(url, HttpCompletionOption.ResponseHeadersRead, cancellationToken).ConfigureAwait(false);
        await using var file = File.Create(destination);
        await response.Content.CopyToAsync(file, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>"/Pictures/Camera Roll" from "Pictures\Camera Roll/", "pictures/camera roll" etc. Root is "/".</summary>
    public static string NormalizeFolderPath(string path)
    {
        var parts = path.Replace('\\', '/').Split('/', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        return "/" + string.Join('/', parts);
    }

    /// <summary>The Graph URL listing a folder's contents, addressed by its path in the user's OneDrive.</summary>
    public static string ChildrenUrl(string folderPath)
    {
        var path = NormalizeFolderPath(folderPath);
        if (path == "/") return $"{GraphBase}/me/drive/root/children?$select={ItemFields}&$top=500";
        var escaped = string.Join('/', path.TrimStart('/').Split('/').Select(Uri.EscapeDataString));
        return $"{GraphBase}/me/drive/root:/{escaped}:/children?$select={ItemFields}&$top=500";
    }

    public static bool IsPhotoName(string name) => PhotoScanner.IsSupported(name) || PhotoScanner.IsHeic(name);

    private static string Combine(string folder, string name) => folder == "/" ? "/" + name : folder + "/" + name;

    /// <summary>Every item in a listing, following Graph's "@odata.nextLink" paging.</summary>
    private async IAsyncEnumerable<GraphItem> PagesAsync(
        string url, [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken cancellationToken)
    {
        string? next = url;
        while (next != null)
        {
            using var response = await SendAsync(next, HttpCompletionOption.ResponseContentRead, cancellationToken).ConfigureAwait(false);
            await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
            var page = await JsonSerializer.DeserializeAsync<GraphPage>(stream, Json, cancellationToken).ConfigureAwait(false);
            foreach (var item in page?.Value ?? new List<GraphItem>()) yield return item;
            next = page?.NextLink;
        }
    }

    /// <summary>GET with the user's token, retrying when Graph is throttling (429) or briefly unavailable (503/504).</summary>
    private async Task<HttpResponseMessage> SendAsync(string url, HttpCompletionOption completion, CancellationToken cancellationToken)
    {
        for (var attempt = 1; ; attempt++)
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, url);
            request.Headers.Authorization = new AuthenticationHeaderValue(
                "Bearer", await _tokens.GetAccessTokenAsync(cancellationToken).ConfigureAwait(false));

            var response = await _http.SendAsync(request, completion, cancellationToken).ConfigureAwait(false);
            if (response.IsSuccessStatusCode) return response;

            var status = response.StatusCode;
            var retryable = status is HttpStatusCode.TooManyRequests or HttpStatusCode.ServiceUnavailable or HttpStatusCode.GatewayTimeout;
            if (retryable && attempt < MaxAttempts)
            {
                var wait = response.Headers.RetryAfter?.Delta ?? TimeSpan.FromSeconds(Math.Pow(2, attempt));
                response.Dispose();
                await Delay(wait < TimeSpan.FromMinutes(2) ? wait : TimeSpan.FromMinutes(2), cancellationToken).ConfigureAwait(false);
                continue;
            }

            var body = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
            response.Dispose();
            if (status == HttpStatusCode.Unauthorized)
            {
                throw new OneDriveSignInRequiredException("OneDrive refused the sign-in. Sign in again in Settings.");
            }

            throw new OneDriveException(status, $"OneDrive request failed ({(int)status} {status}): {Truncate(body)}");
        }
    }

    private static string Truncate(string text) => text.Length > 300 ? text[..300] + "..." : text;

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private sealed class GraphPage
    {
        public List<GraphItem>? Value { get; set; }

        [System.Text.Json.Serialization.JsonPropertyName("@odata.nextLink")]
        public string? NextLink { get; set; }
    }

    private sealed class GraphItem
    {
        public string? Id { get; set; }
        public string? Name { get; set; }
        public long? Size { get; set; }
        public string? ETag { get; set; }
        public DateTimeOffset? LastModifiedDateTime { get; set; }
        public DateTimeOffset? CreatedDateTime { get; set; }
        public string? WebUrl { get; set; }
        public FileFacet? File { get; set; }
        public FolderFacet? Folder { get; set; }
        public PhotoFacet? Photo { get; set; }
        public ParentReference? ParentReference { get; set; }
    }

    private sealed class FileFacet
    {
        public string? MimeType { get; set; }
    }

    private sealed class FolderFacet
    {
        public int? ChildCount { get; set; }
    }

    private sealed class PhotoFacet
    {
        public DateTimeOffset? TakenDateTime { get; set; }
    }

    private sealed class ParentReference
    {
        public string? DriveId { get; set; }
    }
}
