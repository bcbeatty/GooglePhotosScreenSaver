using GooglePhotosWallpaper.Core.Google;

namespace GooglePhotosWallpaper.Tests;

public class PhotosApiClientTests
{
    [Fact]
    public async Task Library_lists_albums_across_pages_with_auth()
    {
        var handler = new FakeHttpHandler((req, _) => req.RequestUri!.Query.Contains("pageToken=p2")
            ? FakeHttpHandler.Json("""{ "albums": [ { "id": "A2", "title": "Second", "mediaItemsCount": "3" } ] }""")
            : FakeHttpHandler.Json("""{ "albums": [ { "id": "A1", "title": "First", "mediaItemsCount": "12" } ], "nextPageToken": "p2" }"""));
        var client = new PhotosLibraryClient(new HttpClient(handler), new FakeTokens());

        var albums = await client.ListAlbumsAsync(CancellationToken.None);

        Assert.Equal(new[] { "A1", "A2" }, albums.Select(a => a.Id));
        Assert.Equal(12, albums[0].MediaItemsCount);
        Assert.All(handler.Requests, r => Assert.Equal("Bearer test-token", r.Request.Headers.Authorization?.ToString()));
        Assert.Contains("excludeNonAppCreatedData=true", handler.Requests[0].Request.RequestUri!.Query);
    }

    [Fact]
    public async Task Library_album_media_marks_videos()
    {
        var handler = new FakeHttpHandler((_, _) => FakeHttpHandler.Json("""
            { "mediaItems": [
                { "id": "p", "baseUrl": "https://lh3/p", "mimeType": "image/jpeg", "filename": "p.jpg", "mediaMetadata": { "photo": {} } },
                { "id": "v", "baseUrl": "https://lh3/v", "mimeType": "video/mp4", "filename": "v.mp4", "mediaMetadata": { "video": {} } }
            ] }
            """));
        var client = new PhotosLibraryClient(new HttpClient(handler), new FakeTokens());

        var items = await client.ListAlbumMediaAsync("A1", CancellationToken.None);

        Assert.True(items.Single(i => i.Id == "p").IsPhoto);
        Assert.False(items.Single(i => i.Id == "v").IsPhoto);
        Assert.Contains("\"albumId\":\"A1\"", handler.Requests[0].Body);
    }

    [Fact]
    public async Task Picker_session_and_items_are_parsed()
    {
        var handler = new FakeHttpHandler((req, _) => req.RequestUri!.AbsolutePath switch
        {
            "/v1/sessions" => FakeHttpHandler.Json("""
                { "id": "S1", "pickerUri": "https://photos.google.com/picker/S1", "mediaItemsSet": false,
                  "pollingConfig": { "pollInterval": "2.5s", "timeoutIn": "600s" } }
                """),
            "/v1/mediaItems" => FakeHttpHandler.Json("""
                { "mediaItems": [
                    { "id": "m1", "type": "PHOTO", "mediaFile": { "baseUrl": "https://lh3/m1", "mimeType": "image/heic", "filename": "m1.heic" } },
                    { "id": "m2", "type": "VIDEO", "mediaFile": { "baseUrl": "https://lh3/m2", "mimeType": "video/mp4", "filename": "m2.mp4" } }
                ] }
                """),
            _ => throw new InvalidOperationException(req.RequestUri.ToString()),
        });
        var client = new PhotosPickerClient(new HttpClient(handler), new FakeTokens());

        var session = await client.CreateSessionAsync(CancellationToken.None);
        Assert.Equal("S1", session.Id);
        Assert.Equal(TimeSpan.FromSeconds(2.5), session.PollInterval);
        Assert.Equal(TimeSpan.FromMinutes(10), session.Timeout);

        var items = await client.ListPickedMediaAsync("S1", CancellationToken.None);
        Assert.True(items[0].IsPhoto);
        Assert.True(items[0].RequiresAuthForDownload);
        Assert.False(items[1].IsPhoto);
        Assert.Contains("sessionId=S1", handler.Requests[1].Request.RequestUri!.Query);
    }

    [Fact]
    public async Task Errors_surface_status_code()
    {
        var handler = new FakeHttpHandler((_, _) => new HttpResponseMessage(System.Net.HttpStatusCode.Forbidden) { Content = new StringContent("nope") });
        var client = new PhotosLibraryClient(new HttpClient(handler), new FakeTokens());

        var ex = await Assert.ThrowsAsync<GoogleApiException>(() => client.ListAlbumsAsync(CancellationToken.None));
        Assert.Equal(System.Net.HttpStatusCode.Forbidden, ex.StatusCode);
    }

    [Theory]
    [InlineData("5s", 5)]
    [InlineData("0.5s", 0.5)]
    [InlineData(null, 9)]
    [InlineData("bogus", 9)]
    public void Duration_parsing(string? value, double expectedSeconds)
    {
        Assert.Equal(TimeSpan.FromSeconds(expectedSeconds), PhotosPickerClient.ParseDuration(value, TimeSpan.FromSeconds(9)));
    }

    [Fact]
    public void Download_url_has_size_suffix()
    {
        Assert.Equal("https://lh3/x=w3840-h2160", PhotoDownloader.BuildDownloadUrl("https://lh3/x", 3840, 2160));
    }
}
