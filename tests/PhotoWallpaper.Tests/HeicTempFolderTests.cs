using PhotoWallpaper.Core.Conversion;

namespace PhotoWallpaper.Tests;

/// <summary>The "save converted JPGs in a Temp folder" option.</summary>
public class HeicTempFolderTests
{
    private sealed class CountingConverter : IImageConverter
    {
        public List<string> Calls { get; } = new();

        public void ConvertToJpeg(string sourcePath, string destinationPath, int quality)
        {
            Calls.Add(sourcePath);
            File.WriteAllText(destinationPath, "jpeg");
        }
    }

    [Fact]
    public void Converts_into_the_output_folder_and_leaves_the_photo_folder_alone()
    {
        using var photos = new TempDir();
        using var output = new TempDir();
        var heic = photos.Touch("2024/IMG_0001.HEIC");
        var converter = new CountingConverter();

        var result = new HeicConverter(converter).Convert(new[] { heic }, 90, outputFolder: output.Path);

        var jpg = Assert.Single(result.Created);
        Assert.StartsWith(output.Path, jpg);
        Assert.Equal("IMG_0001.jpg", Path.GetFileName(jpg));
        Assert.True(File.Exists(jpg));
        Assert.Equal(File.GetLastWriteTimeUtc(heic), File.GetLastWriteTimeUtc(jpg));
        Assert.Empty(result.Failed);

        // Nothing new next to the original.
        Assert.Equal(new[] { heic }, Directory.GetFiles(Path.GetDirectoryName(heic)!));
    }

    [Fact]
    public void Reuses_an_up_to_date_jpg_instead_of_converting_again()
    {
        using var photos = new TempDir();
        using var output = new TempDir();
        var heic = photos.Touch("IMG_0001.heic");
        var converter = new CountingConverter();
        var heicConverter = new HeicConverter(converter);

        var first = heicConverter.Convert(new[] { heic }, 90, outputFolder: output.Path);
        var second = heicConverter.Convert(new[] { heic }, 90, outputFolder: output.Path);

        Assert.Single(converter.Calls);
        Assert.Equal(first.Created, second.Created);
    }

    [Fact]
    public void Converts_again_when_the_heic_changed()
    {
        using var photos = new TempDir();
        using var output = new TempDir();
        var heic = photos.Touch("IMG_0001.heic");
        var converter = new CountingConverter();
        var heicConverter = new HeicConverter(converter);

        heicConverter.Convert(new[] { heic }, 90, outputFolder: output.Path);
        File.SetLastWriteTimeUtc(heic, File.GetLastWriteTimeUtc(heic).AddMinutes(5));
        var result = heicConverter.Convert(new[] { heic }, 90, outputFolder: output.Path);

        Assert.Equal(2, converter.Calls.Count);
        Assert.Equal(File.GetLastWriteTimeUtc(heic), File.GetLastWriteTimeUtc(Assert.Single(result.Created)));
    }

    [Fact]
    public void Same_name_in_two_folders_gets_two_jpgs()
    {
        using var photos = new TempDir();
        using var output = new TempDir();
        var a = photos.Touch("a/IMG_0001.heic");
        var b = photos.Touch("b/IMG_0001.heic");

        var result = new HeicConverter(new CountingConverter()).Convert(new[] { a, b }, 90, outputFolder: output.Path);

        Assert.Equal(2, result.Created.Distinct(StringComparer.OrdinalIgnoreCase).Count());
        Assert.All(result.Created, jpg => Assert.Equal("IMG_0001.jpg", Path.GetFileName(jpg)));
    }

    [Fact]
    public void Screen_saver_uses_converted_jpgs_and_falls_back_to_the_heic()
    {
        using var photos = new TempDir();
        using var output = new TempDir();
        var converted = photos.Touch("IMG_0001.heic");
        var notYet = photos.Touch("IMG_0002.heic");
        new HeicConverter(new CountingConverter()).Convert(new[] { converted }, 90, outputFolder: output.Path);

        var files = HeicOutput.PreferConverted(new[] { converted, notYet }, output.Path);

        Assert.Equal(HeicOutput.JpgPathFor(converted, output.Path), files[0]);
        Assert.Equal(notYet, files[1]);
    }

    [Fact]
    public void Default_temp_folder_is_inside_the_users_temp_folder()
    {
        Assert.StartsWith(Path.GetTempPath(), HeicOutput.DefaultTempFolder);
        Assert.EndsWith(Path.Combine("PhotoWallpaper", "ConvertedHeic"), HeicOutput.DefaultTempFolder);
    }
}
