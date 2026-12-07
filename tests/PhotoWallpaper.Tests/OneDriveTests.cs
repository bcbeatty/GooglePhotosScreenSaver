using System.Net;
using System.Text;
using PhotoWallpaper.Core.OneDrive;
using PhotoWallpaper.Core.Settings;

namespace PhotoWallpaper.Tests;

internal sealed class FakeTokens : IOneDriveTokenSource
{
    public bool SignedIn { get; set; } = true;

    public Task<string> GetAccessTokenAsync(CancellationToken cancellationToken) =>
        SignedIn ? Task.FromResult("test-token") : throw new OneDriveSignInRequiredException("not signed in");
}

/// <summary>Answers HTTP requests with a function and records them.</summary>
internal sealed class FakeGraph : HttpMessageHandler
{
    private readonly Func<HttpRequestMessage, HttpResponseMessage> _respond;

    public FakeGraph(Func<HttpRequestMessage, HttpResponseMessage> respond) => _respond = respond;

    public List<HttpRequestMessage> Requests { get; } = new();

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        Requests.Add(request);
        return Task.FromResult(_respond(request));
    }

    public static HttpResponseMessage Json(string json) =>
        new(HttpStatusCode.OK) { Content = new StringContent(json, Encoding.UTF8, "application/json") };

    public static HttpResponseMessage Status(HttpStatusCode status, TimeSpan? retryAfter = null)
    {
        var response = new HttpResponseMessage(status) { Content = new StringContent("{\"error\":{}}") };
        if (retryAfter is { } wait) response.Headers.RetryAfter = new System.Net.Http.Headers.RetryConditionHeaderValue(wait);
        return response;
    }

    /// <summary>A Graph driveItem as JSON.</summary>
    public static string Item(string id, string name, bool folder = false, string? taken = null, string drive = "d1")
    {
        var item = new Dictionary<string, object?>
        {
            ["id"] = id,
            ["name"] = name,
            ["parentReference"] = new { driveId = drive },
        };

        if (folder)
        {
            item["folder"] = new { childCount = 1 };
        }
        else
        {
            item["size"] = 1234;
            item["eTag"] = $"\"{id},1\"";
            item["file"] = new { mimeType = "image/jpeg" };
            item["lastModifiedDateTime"] = "2024-05-01T10:00:00Z";
            item["createdDateTime"] = "2024-05-01T09:00:00Z";
            item["webUrl"] = $"https://onedrive.live.com/{id}";
            if (taken != null) item["photo"] = new { takenDateTime = taken };
        }

        return System.Text.Json.JsonSerializer.Serialize(item);
    }

    public static string Page(string? next, params string[] items) =>
        "{ \"value\": [" + string.Join(",", items) + "]" +
        (next == null ? "" : ", \"@odata.nextLink\": " + System.Text.Json.JsonSerializer.Serialize(next)) + " }";
}

public class OneDrivePhotoKeyTests
{
    [Fact]
    public void Keys_round_trip_even_with_awkward_names()
    {
        var key = OneDrivePhotoKey.Create("d!1", "ABC!123", "Beach day #2 (copy).HEIC");
        Assert.True(OneDrivePhotoKey.IsOneDrive(key));
        Assert.True(OneDrivePhotoKey.TryParse(key, out var drive, out var item, out var name));
        Assert.Equal(("d!1", "ABC!123", "Beach day #2 (copy).HEIC"), (drive, item, name));
        Assert.Equal("Beach day #2 (copy).HEIC", OneDrivePhotoKey.FileNameOf(key));
    }

    [Theory]
    [InlineData(@"C:\Photos\a.jpg")]
    [InlineData("/home/me/a.jpg")]
    [InlineData("onedrive://only-two/parts")]
    [InlineData(null)]
    public void Local_paths_and_bad_keys_are_not_onedrive_photos(string? value)
    {
        Assert.False(OneDrivePhotoKey.TryParse(value, out _, out _, out _));
    }

    [Fact]
    public void File_name_of_a_local_path()
    {
        Assert.Equal("a.jpg", OneDrivePhotoKey.FileNameOf(Path.Combine("photos", "a.jpg")));
    }
}

public class OneDriveClientTests
{
    [Theory]
    [InlineData("Pictures/Camera Roll", "/Pictures/Camera Roll")]
    [InlineData(@"\Pictures\Camera Roll\", "/Pictures/Camera Roll")]
    [InlineData("/", "/")]
    [InlineData("", "/")]
    public void Folder_paths_are_normalised(string input, string expected)
    {
        Assert.Equal(expected, OneDriveClient.NormalizeFolderPath(input));
    }

    [Fact]
    public void Folder_urls_escape_each_segment()
    {
        Assert.StartsWith("https://graph.microsoft.com/v1.0/me/drive/root:/Pictures/Camera%20Roll%20%232:/children?",
            OneDriveClient.ChildrenUrl("/Pictures/Camera Roll #2"));
        Assert.StartsWith("https://graph.microsoft.com/v1.0/me/drive/root/children?", OneDriveClient.ChildrenUrl("/"));
    }

    [Fact]
    public async Task Lists_photos_in_subfolders_across_pages_and_skips_other_files()
    {
        var graph = new FakeGraph(request =>
        {
            var url = request.RequestUri!.ToString();
            if (url.Contains("root:/Pictures:/children"))
            {
                return FakeGraph.Json(FakeGraph.Page("https://graph.microsoft.com/v1.0/page2",
                    FakeGraph.Item("p1", "a.jpg", taken: "2023-07-04T15:30:00Z"),
                    FakeGraph.Item("n1", "notes.txt"),
                    FakeGraph.Item("f1", "2024", folder: true)));
            }

            if (url.EndsWith("/page2")) return FakeGraph.Json(FakeGraph.Page(null, FakeGraph.Item("p2", "b.HEIC")));
            if (url.Contains("/drives/d1/items/f1/children")) return FakeGraph.Json(FakeGraph.Page(null, FakeGraph.Item("p3", "c.png"), FakeGraph.Item("v1", "clip.mp4")));
            return FakeGraph.Status(HttpStatusCode.NotFound);
        });
        var client = new OneDriveClient(new HttpClient(graph), new FakeTokens());

        var listing = await client.ListPhotosAsync(new[] { "Pictures" });

        Assert.Empty(listing.MissingFolders);
        // Ordered by folder, then name: a folder's own photos come before its subfolders'.
        Assert.Equal(new[] { "/Pictures/a.jpg", "/Pictures/b.HEIC", "/Pictures/2024/c.png" }, listing.Photos.Select(p => p.DisplayPath));
        var a = listing.Photos.Single(p => p.Name == "a.jpg");
        Assert.Equal(new DateTimeOffset(2023, 7, 4, 15, 30, 0, TimeSpan.Zero), a.TakenAt);
        Assert.Equal("https://onedrive.live.com/p1", a.WebUrl);
        Assert.All(graph.Requests, r => Assert.Equal("Bearer test-token", r.Headers.Authorization?.ToString()));
    }

    [Fact]
    public async Task Missing_folder_is_reported_and_others_still_listed()
    {
        var graph = new FakeGraph(request => request.RequestUri!.ToString().Contains("root:/Gone:")
            ? FakeGraph.Status(HttpStatusCode.NotFound)
            : FakeGraph.Json(FakeGraph.Page(null, FakeGraph.Item("p1", "a.jpg"))));
        var client = new OneDriveClient(new HttpClient(graph), new FakeTokens());

        var listing = await client.ListPhotosAsync(new[] { "/Gone", "/Pictures" });

        Assert.Equal(new[] { "/Gone" }, listing.MissingFolders);
        Assert.Single(listing.Photos);
    }

    [Fact]
    public async Task Throttling_is_retried_after_the_requested_wait()
    {
        var calls = 0;
        var graph = new FakeGraph(_ => ++calls == 1
            ? FakeGraph.Status(HttpStatusCode.TooManyRequests, TimeSpan.FromSeconds(7))
            : FakeGraph.Json(FakeGraph.Page(null, FakeGraph.Item("p1", "a.jpg"))));
        var waits = new List<TimeSpan>();
        var client = new OneDriveClient(new HttpClient(graph), new FakeTokens())
        {
            Delay = (wait, _) => { waits.Add(wait); return Task.CompletedTask; },
        };

        var listing = await client.ListPhotosAsync(new[] { "/Pictures" });

        Assert.Single(listing.Photos);
        Assert.Equal(new[] { TimeSpan.FromSeconds(7) }, waits);
    }

    [Fact]
    public async Task Rejected_token_means_sign_in_again()
    {
        var client = new OneDriveClient(new HttpClient(new FakeGraph(_ => FakeGraph.Status(HttpStatusCode.Unauthorized))), new FakeTokens());
        await Assert.ThrowsAsync<OneDriveSignInRequiredException>(() => client.ListPhotosAsync(new[] { "/Pictures" }));
    }

    [Fact]
    public async Task Lists_only_folders_for_the_picker()
    {
        var graph = new FakeGraph(_ => FakeGraph.Json(FakeGraph.Page(null,
            FakeGraph.Item("f2", "Vacation", folder: true), FakeGraph.Item("p1", "a.jpg"), FakeGraph.Item("f1", "2024", folder: true))));
        var client = new OneDriveClient(new HttpClient(graph), new FakeTokens());

        var folders = await client.ListFoldersAsync("/Pictures");

        Assert.Equal(new[] { "/Pictures/2024", "/Pictures/Vacation" }, folders.Select(f => f.Path));
    }
}

public class OneDriveCacheTests
{
    private static OneDrivePhoto Photo(string id, string etag = "1", long size = 10) =>
        new("d1", id, id + ".jpg", "/Pictures", size, etag,
            new DateTimeOffset(2024, 5, 1, 10, 0, 0, TimeSpan.Zero), new DateTimeOffset(2024, 5, 1, 9, 0, 0, TimeSpan.Zero),
            new DateTimeOffset(2023, 7, 4, 15, 30, 0, TimeSpan.Zero), null);

    private static Func<OneDrivePhoto, string, CancellationToken, Task> Downloader(List<string> log, int bytes = 10) =>
        (photo, path, _) =>
        {
            log.Add(photo.ItemId);
            File.WriteAllBytes(path, new byte[bytes]);
            return Task.CompletedTask;
        };

    [Fact]
    public async Task Downloads_only_once_and_gives_the_file_the_photos_dates()
    {
        using var dir = new TempDir();
        var cache = new OneDrivePhotoCache(dir.Path, () => 1_000_000);
        var log = new List<string>();

        var first = await cache.GetAsync(Photo("a"), Downloader(log));
        var second = await cache.GetAsync(Photo("a"), Downloader(log));

        Assert.Equal(first, second);
        Assert.Equal(new[] { "a" }, log);
        Assert.Equal(new DateTime(2024, 5, 1, 10, 0, 0, DateTimeKind.Utc), File.GetLastWriteTimeUtc(first));

        // Windows can set a file's creation date (to when the photo was taken); Linux can't.
        if (OperatingSystem.IsWindows())
        {
            Assert.Equal(new DateTime(2023, 7, 4, 15, 30, 0, DateTimeKind.Utc), File.GetCreationTimeUtc(first));
        }
    }

    [Fact]
    public async Task Concurrent_requests_for_the_same_photo_download_it_once()
    {
        using var dir = new TempDir();
        var cache = new OneDrivePhotoCache(dir.Path, () => 1_000_000);
        var count = 0;
        var gate = new TaskCompletionSource();
        async Task SlowDownload(OneDrivePhoto photo, string path, CancellationToken token)
        {
            Interlocked.Increment(ref count);
            await gate.Task;
            await File.WriteAllBytesAsync(path, new byte[5], token);
        }

        var one = cache.GetAsync(Photo("a"), SlowDownload);
        var two = cache.GetAsync(Photo("a"), SlowDownload);
        gate.SetResult();
        await Task.WhenAll(one, two);

        Assert.Equal(1, count);
    }

    [Fact]
    public async Task Edited_photo_replaces_the_old_cached_version()
    {
        using var dir = new TempDir();
        var cache = new OneDrivePhotoCache(dir.Path, () => 1_000_000);
        var log = new List<string>();

        var old = await cache.GetAsync(Photo("a", etag: "v1"), Downloader(log));
        var updated = await cache.GetAsync(Photo("a", etag: "v2"), Downloader(log));

        Assert.NotEqual(old, updated);
        Assert.False(File.Exists(old));
        Assert.True(File.Exists(updated));
    }

    [Fact]
    public async Task Least_recently_shown_photos_are_removed_when_over_the_limit()
    {
        using var dir = new TempDir();
        var cache = new OneDrivePhotoCache(dir.Path, () => 25);   // room for two 10-byte photos
        var log = new List<string>();

        var a = await cache.GetAsync(Photo("a"), Downloader(log));
        File.SetLastAccessTimeUtc(a, DateTime.UtcNow.AddHours(-2));
        var b = await cache.GetAsync(Photo("b"), Downloader(log));
        File.SetLastAccessTimeUtc(b, DateTime.UtcNow.AddHours(-1));
        var c = await cache.GetAsync(Photo("c"), Downloader(log));

        Assert.False(File.Exists(a));   // oldest goes
        Assert.True(File.Exists(b));
        Assert.True(File.Exists(c));    // the one just downloaded always stays
        Assert.True(cache.SizeInBytes() <= 25);
    }

    [Fact]
    public async Task Failed_download_leaves_nothing_behind()
    {
        using var dir = new TempDir();
        var cache = new OneDrivePhotoCache(dir.Path, () => 1_000_000);

        await Assert.ThrowsAsync<HttpRequestException>(() => cache.GetAsync(Photo("a"), (_, path, _) =>
        {
            File.WriteAllText(path, "half");
            throw new HttpRequestException("offline");
        }));

        Assert.Empty(Directory.GetFiles(dir.Path));
        Assert.False(cache.IsCached(Photo("a")));
    }
}

public class OneDriveServiceTests
{
    private static (OneDriveService Service, AppSettings Settings, AppPaths Paths) Create(TempDir dir, FakeGraph graph)
    {
        var paths = new AppPaths(Path.Combine(dir.Path, "data"), Path.Combine(dir.Path, "cache"));
        var settings = new AppSettings { OneDrive = { ClientId = "00000000-0000-0000-0000-000000000000", Folders = { "/Pictures" } } };
        var service = new OneDriveService(paths, () => settings.OneDrive, new HttpClient(graph)) { TokenSourceOverride = new FakeTokens() };
        return (service, settings, paths);
    }

    [Fact]
    public void Not_configured_without_a_client_id_or_folders()
    {
        Assert.False(new OneDriveSettings().IsConfigured);
        Assert.False(new OneDriveSettings { ClientId = "x" }.IsConfigured);
        Assert.False(new OneDriveSettings { Folders = { "/Pictures" } }.IsConfigured);
        Assert.True(new OneDriveSettings { ClientId = "x", Folders = { "/Pictures" } }.IsConfigured);
    }

    [Fact]
    public void Saved_list_is_only_used_for_the_same_folders()
    {
        using var dir = new TempDir();
        var (service, settings, paths) = Create(dir, new FakeGraph(_ => FakeGraph.Status(HttpStatusCode.NotFound)));
        var photo = new OneDrivePhoto("d1", "p1", "a.jpg", "/Pictures", 1, "1", null, null, null, null);
        new OneDriveIndex { Folders = { "pictures/" }, Photos = { photo } }.Save(paths.OneDriveIndexFile);

        Assert.Single(service.LoadSavedList());
        Assert.True(service.IsAvailable(photo.Key));

        settings.OneDrive.Folders = new List<string> { "/Other" };
        Assert.Empty(service.LoadSavedList());
        Assert.False(service.IsAvailable(photo.Key));
    }

    [Fact]
    public async Task Local_files_pass_through_unchanged()
    {
        using var dir = new TempDir();
        var (service, _, _) = Create(dir, new FakeGraph(_ => FakeGraph.Status(HttpStatusCode.NotFound)));
        var local = dir.Touch("a.jpg");

        Assert.True(service.IsAvailable(local));
        Assert.Equal(local, await service.GetLocalFileAsync(local));
    }

    [Fact]
    public async Task Offline_scan_keeps_the_saved_list()
    {
        using var dir = new TempDir();
        var (service, _, paths) = Create(dir, new FakeGraph(_ => throw new HttpRequestException("no network")));
        var photo = new OneDrivePhoto("d1", "p1", "a.jpg", "/Pictures", 1, "1", null, null, null, null);
        new OneDriveIndex { Folders = { "/Pictures" }, Photos = { photo } }.Save(paths.OneDriveIndexFile);

        var result = await service.ScanAsync();

        Assert.Single(result.Photos);
        Assert.Contains("couldn't be reached", result.Problem);
        Assert.False(result.SignInRequired);
    }

    [Fact]
    public async Task Scan_saves_the_list_and_photos_download_on_demand()
    {
        using var dir = new TempDir();
        var downloads = 0;
        var graph = new FakeGraph(request =>
        {
            if (request.RequestUri!.AbsolutePath.EndsWith("/content"))
            {
                downloads++;
                return new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(new byte[] { 1, 2, 3 }) };
            }

            return FakeGraph.Json(FakeGraph.Page(null, FakeGraph.Item("p1", "a.jpg"), FakeGraph.Item("p2", "b.jpg")));
        });
        var (service, _, paths) = Create(dir, graph);

        var result = await service.ScanAsync();

        Assert.Equal(2, result.Photos.Count);
        Assert.Equal(0, downloads);                       // listing downloads nothing
        Assert.True(File.Exists(paths.OneDriveIndexFile));

        var local = await service.GetLocalFileAsync(result.Photos[0].Key);
        Assert.Equal(new byte[] { 1, 2, 3 }, File.ReadAllBytes(local));
        Assert.Equal(1, downloads);                       // only the photo that was asked for

        await service.GetLocalFileAsync(result.Photos[0].Key);
        Assert.Equal(1, downloads);                       // cached
    }

    [Fact]
    public void OneDrive_settings_merge_like_the_other_sections()
    {
        var original = new AppSettings();
        var edited = SettingsEditing.Clone(original);
        edited.OneDrive.Folders.Add("/Pictures");

        var onDisk = SettingsEditing.Clone(original);
        onDisk.OneDrive.ClientId = "set-by-another-window";

        SettingsEditing.ApplyChanges(onDisk, original, edited);

        Assert.Equal(new[] { "/Pictures" }, onDisk.OneDrive.Folders);
        Assert.Equal("set-by-another-window", onDisk.OneDrive.ClientId);
    }

    [Fact]
    public void OneDrive_folders_without_a_client_id_are_flagged()
    {
        using var dir = new TempDir();
        var warnings = SettingsEditing.Validate(new AppSettings { Folders = { dir.Path }, OneDrive = { Folders = { "/Pictures" } } });
        Assert.Contains(warnings, w => w.Contains("client ID"));
    }

    [Fact]
    public void OneDrive_folders_alone_are_enough_photos()
    {
        var warnings = SettingsEditing.Validate(new AppSettings { OneDrive = { ClientId = "x", Folders = { "/Pictures" } } });
        Assert.DoesNotContain(warnings, w => w.Contains("No photo folders"));
    }
}
