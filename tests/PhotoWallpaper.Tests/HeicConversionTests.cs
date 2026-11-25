using ImageMagick;
using PhotoWallpaper.Core.Conversion;
using PhotoWallpaper.Core.Scanning;

namespace PhotoWallpaper.Tests;

public class HeicScanTests
{
    [Fact]
    public void Finds_heic_without_matching_jpg_in_subfolders()
    {
        using var dir = new TempDir();
        var lonely = dir.Touch("2024/trip/IMG_0001.HEIC");
        var heif = dir.Touch("IMG_0002.heif");
        dir.Touch("2024/IMG_0003.heic");
        dir.Touch("2024/IMG_0003.jpg");   // already has a JPG
        dir.Touch("IMG_0004.heic");
        dir.Touch("IMG_0004.JPEG");       // .jpeg counts too, any case
        dir.Touch("other/IMG_0001.jpg");  // same name in a different folder doesn't count

        var result = PhotoScanner.Scan(new[] { dir.Path }, findHeicWithoutJpg: true);

        Assert.Equal(new[] { heif, lonely }.OrderBy(f => f, StringComparer.OrdinalIgnoreCase), result.HeicWithoutJpg);
        Assert.DoesNotContain(result.Files, PhotoScanner.IsHeic);
    }

    [Fact]
    public void Heic_is_ignored_when_option_is_off()
    {
        using var dir = new TempDir();
        dir.Touch("IMG_0001.heic");
        Assert.Empty(PhotoScanner.Scan(new[] { dir.Path }, findHeicWithoutJpg: false).HeicWithoutJpg);
    }

    [Fact]
    public void Jpg_path_is_same_folder_and_name()
    {
        var heic = Path.Combine("photos", "2024", "IMG_0001.HEIC");
        Assert.Equal(Path.Combine("photos", "2024", "IMG_0001.jpg"), PhotoScanner.GetJpgPathFor(heic));
    }
}

public class HeicConverterTests
{
    private sealed class FakeConverter : IImageConverter
    {
        public HashSet<string> FailFor { get; } = new(StringComparer.OrdinalIgnoreCase);
        public List<string> Calls { get; } = new();

        public void ConvertToJpeg(string sourcePath, string destinationPath, int quality)
        {
            Calls.Add(sourcePath);
            if (FailFor.Contains(sourcePath)) throw new InvalidOperationException("corrupt file");
            File.WriteAllText(destinationPath, $"jpeg q{quality}");
        }
    }

    [Fact]
    public void Writes_jpg_next_to_heic_and_keeps_its_date()
    {
        using var dir = new TempDir();
        var heic = dir.Touch("a/IMG_1.heic");
        var date = new DateTime(2023, 7, 4, 12, 0, 0, DateTimeKind.Utc);
        File.SetLastWriteTimeUtc(heic, date);
        var converter = new HeicConverter(new FakeConverter());

        var result = converter.Convert(new[] { heic }, quality: 85);

        var jpg = Path.Combine(dir.Path, "a", "IMG_1.jpg");
        Assert.Equal(new[] { jpg }, result.Created);
        Assert.Empty(result.Failed);
        Assert.Equal("jpeg q85", File.ReadAllText(jpg));
        Assert.Equal(date, File.GetLastWriteTimeUtc(jpg));

        // No temp files left behind.
        Assert.Equal(new[] { "IMG_1.heic", "IMG_1.jpg" }, Directory.GetFiles(Path.Combine(dir.Path, "a")).Select(Path.GetFileName).OrderBy(n => n));
    }

    [Fact]
    public void Never_overwrites_an_existing_jpg()
    {
        using var dir = new TempDir();
        var heic = dir.Touch("IMG_1.heic");
        var jpg = Path.Combine(dir.Path, "IMG_1.jpg");
        File.WriteAllText(jpg, "original");
        var fake = new FakeConverter();

        var result = new HeicConverter(fake).Convert(new[] { heic }, 90);

        Assert.Equal(new[] { jpg }, result.Created);
        Assert.Empty(fake.Calls);
        Assert.Equal("original", File.ReadAllText(jpg));
    }

    [Fact]
    public void Failed_file_is_reported_cleaned_up_and_not_retried_until_it_changes()
    {
        using var dir = new TempDir();
        var bad = dir.Touch("bad.heic");
        var good = dir.Touch("good.heic");
        var fake = new FakeConverter { FailFor = { bad } };
        var converter = new HeicConverter(fake);

        var first = converter.Convert(new[] { bad, good }, 90);
        Assert.Single(first.Failed);
        Assert.Equal(bad, first.Failed[0].Path);
        Assert.Contains("corrupt", first.Failed[0].Error);
        Assert.False(File.Exists(Path.Combine(dir.Path, "bad.jpg")));
        Assert.DoesNotContain(Directory.GetFiles(dir.Path), f => f.EndsWith(".tmp"));

        // Next scan: the unchanged bad file is skipped silently.
        fake.Calls.Clear();
        var second = converter.Convert(new[] { bad }, 90);
        Assert.Empty(fake.Calls);
        Assert.Empty(second.Failed);

        // Once the file changes (e.g. re-synced from the phone), it is tried again.
        File.SetLastWriteTimeUtc(bad, DateTime.UtcNow.AddMinutes(5));
        converter.Convert(new[] { bad }, 90);
        Assert.Equal(new[] { bad }, fake.Calls);
    }

    [Fact]
    public void Reports_progress()
    {
        using var dir = new TempDir();
        var files = new[] { dir.Touch("1.heic"), dir.Touch("2.heic") };
        var reports = new List<(int, int)>();

        new HeicConverter(new FakeConverter()).Convert(files, 90, new SyncProgress(reports.Add));

        Assert.Equal(new[] { (1, 2), (2, 2) }, reports);
    }

    [Fact]
    public void Converts_a_real_heic_file_with_magick()
    {
        using var dir = new TempDir();
        var heic = Path.Combine(dir.Path, "sample.HEIC");
        File.Copy(Path.Combine(AppContext.BaseDirectory, "Fixtures", "sample.heic"), heic);

        var scan = PhotoScanner.Scan(new[] { dir.Path }, findHeicWithoutJpg: true);
        var result = new HeicConverter(new MagickImageConverter()).Convert(scan.HeicWithoutJpg, 90);

        Assert.Empty(result.Failed);
        var jpg = Assert.Single(result.Created);
        Assert.Equal(Path.Combine(dir.Path, "sample.jpg"), jpg);

        using var image = new MagickImage(jpg);
        Assert.Equal(MagickFormat.Jpeg, image.Format);
        Assert.Equal(64u, image.Width);
        Assert.Equal(48u, image.Height);

        // Left half is red, right half is blue (allowing for lossy compression).
        var left = image.GetPixels().GetPixel(8, 24).ToColor()!;
        var right = image.GetPixels().GetPixel(56, 24).ToColor()!;
        Assert.True(left.R > 200 && left.B < 60, $"left pixel was {left}");
        Assert.True(right.B > 200 && right.R < 60, $"right pixel was {right}");

        // The converted file now counts as the HEIC's JPG.
        var rescan = PhotoScanner.Scan(new[] { dir.Path }, findHeicWithoutJpg: true);
        Assert.Empty(rescan.HeicWithoutJpg);
        Assert.Contains(jpg, rescan.Files);
    }

    /// <summary>Progress&lt;T&gt; posts asynchronously; this reports inline so the test can assert.</summary>
    private sealed class SyncProgress : IProgress<(int, int)>
    {
        private readonly Action<(int, int)> _report;
        public SyncProgress(Action<(int, int)> report) => _report = report;
        public void Report((int, int) value) => _report(value);
    }
}
