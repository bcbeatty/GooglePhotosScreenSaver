using PhotoWallpaper.Core.Scanning;

namespace PhotoWallpaper.Tests;

public class PhotoScannerTests
{
    [Fact]
    public void Finds_images_in_folder_and_all_subfolders()
    {
        using var dir = new TempDir();
        var top = dir.Touch("a.jpg");
        var nested = dir.Touch("2024/summer/beach/b.PNG");
        var mid = dir.Touch("2024/c.jpeg");
        dir.Touch("2024/notes.txt");
        dir.Touch("2024/summer/clip.mp4");

        var result = PhotoScanner.Scan(new[] { dir.Path });

        Assert.Equal(new[] { top, mid, nested }.OrderBy(f => f, StringComparer.OrdinalIgnoreCase), result.Files);
        Assert.Empty(result.MissingFolders);
    }

    [Fact]
    public void Combines_multiple_folders_without_duplicates()
    {
        using var dir = new TempDir();
        var a = dir.Touch("one/a.jpg");
        var b = dir.Touch("one/sub/b.jpg");
        var c = dir.Touch("two/c.bmp");

        // "one/sub" overlaps "one"; its photo must only appear once.
        var result = PhotoScanner.Scan(new[]
        {
            Path.Combine(dir.Path, "one"),
            Path.Combine(dir.Path, "one", "sub"),
            Path.Combine(dir.Path, "two"),
        });

        Assert.Equal(3, result.Files.Count);
        Assert.Contains(a, result.Files);
        Assert.Contains(b, result.Files);
        Assert.Contains(c, result.Files);
    }

    [Fact]
    public void Reports_missing_folders_and_still_scans_the_rest()
    {
        using var dir = new TempDir();
        var photo = dir.Touch("ok/a.jpg");
        var missing = Path.Combine(dir.Path, "does-not-exist");

        var result = PhotoScanner.Scan(new[] { missing, Path.Combine(dir.Path, "ok"), "  " });

        Assert.Equal(new[] { photo }, result.Files);
        Assert.Equal(new[] { missing }, result.MissingFolders);
    }

    [Fact]
    public void Expands_environment_variables()
    {
        using var dir = new TempDir();
        var photo = dir.Touch("a.jpg");
        Environment.SetEnvironmentVariable("PW_TEST_DIR", dir.Path);
        try
        {
            Assert.Equal(new[] { photo }, PhotoScanner.Scan(new[] { "%PW_TEST_DIR%" }).Files);
        }
        finally
        {
            Environment.SetEnvironmentVariable("PW_TEST_DIR", null);
        }
    }

    [Theory]
    [InlineData("x.jpg", true)]
    [InlineData("x.JPEG", true)]
    [InlineData("x.png", true)]
    [InlineData("x.tiff", true)]
    [InlineData("x.heic", false)]
    [InlineData("x.mp4", false)]
    [InlineData("x", false)]
    public void Supported_extensions(string file, bool expected) => Assert.Equal(expected, PhotoScanner.IsSupported(file));
}
