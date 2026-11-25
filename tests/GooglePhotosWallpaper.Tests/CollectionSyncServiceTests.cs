using GooglePhotosWallpaper.Core.Google;
using GooglePhotosWallpaper.Core.Models;
using GooglePhotosWallpaper.Core.Settings;
using GooglePhotosWallpaper.Core.Storage;

namespace GooglePhotosWallpaper.Tests;

public class CollectionSyncServiceTests
{
    private static (CollectionSyncService Sync, CollectionStore Store, AppPaths Paths, FakeHttpHandler Handler) Create(
        TempDir dir, Func<HttpRequestMessage, string?, HttpResponseMessage> respond)
    {
        var paths = new AppPaths(Path.Combine(dir.Path, "data"), Path.Combine(dir.Path, "cache"));
        paths.EnsureCreated();
        var handler = new FakeHttpHandler(respond);
        var http = new HttpClient(handler);
        var tokens = new FakeTokens();
        var store = new CollectionStore(paths);
        var settings = new AppSettings();
        var sync = new CollectionSyncService(
            new PhotosLibraryClient(http, tokens),
            new PhotosPickerClient(http, tokens),
            new PhotoDownloader(http, tokens),
            store,
            paths,
            () => settings);
        return (sync, store, paths, handler);
    }

    [Fact]
    public async Task Album_sync_downloads_photos_and_skips_videos()
    {
        using var dir = new TempDir();
        var (sync, store, _, handler) = Create(dir, (req, _) => req.RequestUri!.Host switch
        {
            "photoslibrary.googleapis.com" when req.RequestUri.AbsolutePath == "/v1/albums" =>
                FakeHttpHandler.Json("""{ "albums": [ { "id": "A1", "title": "Trip", "mediaItemsCount": "2" } ] }"""),
            "photoslibrary.googleapis.com" => FakeHttpHandler.Json("""
                { "mediaItems": [
                    { "id": "p1", "baseUrl": "https://lh3.example/p1", "mimeType": "image/png", "mediaMetadata": { "photo": {} } },
                    { "id": "v1", "baseUrl": "https://lh3.example/v1", "mimeType": "video/mp4", "mediaMetadata": { "video": {} } }
                ] }
                """),
            _ => FakeHttpHandler.Bytes(new byte[] { 1, 2, 3 }),
        });

        await sync.RefreshAlbumListAsync(CancellationToken.None);
        await sync.SyncCollectionAsync("A1", null, CancellationToken.None);

        var files = store.GetPhotoFiles(new[] { "A1" });
        Assert.Single(files);
        Assert.EndsWith("p1.png", files[0]);
        Assert.Equal(new byte[] { 1, 2, 3 }, File.ReadAllBytes(files[0]));

        // Library base URLs are fetched without our bearer token.
        var download = handler.Requests.Single(r => r.Request.RequestUri!.Host == "lh3.example").Request;
        Assert.Null(download.Headers.Authorization);
        Assert.EndsWith("=w3840-h2160", download.RequestUri!.ToString());
    }

    [Fact]
    public async Task Refresh_removes_albums_that_no_longer_exist()
    {
        using var dir = new TempDir();
        var (sync, store, _, _) = Create(dir, (_, _) => FakeHttpHandler.Json("""{ "albums": [] }"""));
        store.Upsert(new PhotoCollection { Id = "gone", Title = "Old", Source = CollectionSource.AppAlbum });
        store.Upsert(new PhotoCollection { Id = "picked", Title = "Mine", Source = CollectionSource.PickerSelection });

        await sync.RefreshAlbumListAsync(CancellationToken.None);

        Assert.Equal(new[] { "picked" }, store.GetAll().Select(c => c.Id));
    }

    [Fact]
    public async Task Picker_flow_creates_collection_and_cleans_up_session()
    {
        using var dir = new TempDir();
        var (sync, store, _, handler) = Create(dir, (req, _) => (req.Method.Method, req.RequestUri!.AbsolutePath) switch
        {
            ("POST", "/v1/sessions") => FakeHttpHandler.Json("""
                { "id": "S1", "pickerUri": "https://photos.google.com/picker/S1", "mediaItemsSet": true }
                """),
            ("GET", "/v1/mediaItems") => FakeHttpHandler.Json("""
                { "mediaItems": [ { "id": "m1", "type": "PHOTO", "mediaFile": { "baseUrl": "https://lh3.example/m1", "mimeType": "image/jpeg" } } ] }
                """),
            ("DELETE", "/v1/sessions/S1") => FakeHttpHandler.Json("{}"),
            _ => FakeHttpHandler.Bytes(new byte[] { 9 }),
        });

        string? opened = null;
        var collection = await sync.CreatePickerCollectionAsync("Favourites", url => opened = url, null, CancellationToken.None);

        Assert.Equal("https://photos.google.com/picker/S1/autoclose", opened);
        Assert.Equal("Favourites", collection.Title);
        Assert.Equal(CollectionSource.PickerSelection, collection.Source);
        Assert.Single(store.GetPhotoFiles(new[] { collection.Id }));

        // Picker base URLs require the bearer token.
        var download = handler.Requests.Single(r => r.Request.RequestUri!.Host == "lh3.example").Request;
        Assert.Equal("Bearer test-token", download.Headers.Authorization?.ToString());
        Assert.Contains(handler.Requests, r => r.Request.Method == HttpMethod.Delete);
    }

    [Fact]
    public void Collections_persist_across_store_instances()
    {
        using var dir = new TempDir();
        var paths = new AppPaths(dir.Path, dir.Path);
        new CollectionStore(paths).Upsert(new PhotoCollection { Id = "x", Title = "X", Source = CollectionSource.PickerSelection });
        Assert.Equal("X", new CollectionStore(paths).Find("x")?.Title);
    }
}
