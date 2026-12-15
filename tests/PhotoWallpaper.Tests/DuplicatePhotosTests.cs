using PhotoWallpaper.Core.OneDrive;
using PhotoWallpaper.Core.Rotation;

namespace PhotoWallpaper.Tests;

public class DuplicatePhotosTests
{
    private static readonly DateTime Taken = new(2019, 7, 4, 18, 30, 12);

    [Theory]
    [InlineData("IMG_0001.jpg", "img_0001")]
    [InlineData("IMG_0001 (2).JPG", "img_0001")]
    [InlineData("IMG_0001 - Copy.jpg", "img_0001")]
    [InlineData("IMG_0001 - Copy (3).jpeg", "img_0001")]
    [InlineData("IMG_0001.HEIC", "img_0001")]
    [InlineData("(1).jpg", "(1)")]
    [InlineData("Beach-copy.jpg", "beach-copy")]
    public void Stem_ignores_extension_case_and_copy_markers(string name, string stem) =>
        Assert.Equal(stem, DuplicatePhotos.Stem(name));

    [Fact]
    public void Same_name_and_date_taken_are_copies_even_across_formats()
    {
        Assert.True(DuplicatePhotos.AreCopies(new("IMG_0001.HEIC", 3_000_000, Taken), new("IMG_0001.jpg", 1_200_000, Taken.AddMilliseconds(400))));
        Assert.True(DuplicatePhotos.AreCopies(new("IMG_0001.jpg", 1, Taken), new("IMG_0001 (1).jpg", 2, Taken)));
    }

    [Fact]
    public void Same_name_with_a_different_date_is_another_photo()
    {
        // Camera numbers start again after IMG_9999.
        Assert.False(DuplicatePhotos.AreCopies(new("IMG_0001.jpg", 100, Taken), new("IMG_0001.jpg", 100, Taken.AddYears(2))));
        Assert.False(DuplicatePhotos.AreCopies(new("IMG_0001.jpg", 100, Taken), new("IMG_0002.jpg", 100, Taken)));
    }

    [Fact]
    public void Without_a_date_the_same_format_and_size_decide()
    {
        Assert.True(DuplicatePhotos.AreCopies(new("scan.png", 5000, null), new("scan.png", 5000, Taken)));
        Assert.False(DuplicatePhotos.AreCopies(new("scan.png", 5000, null), new("scan.png", 5001, null)));
        Assert.False(DuplicatePhotos.AreCopies(new("scan.png", 5000, null), new("scan.jpg", 5000, null)));
        Assert.False(DuplicatePhotos.AreCopies(new("scan.png", null, null), new("scan.png", null, null)));
    }

    [Fact]
    public void Remove_keeps_local_before_OneDrive_and_non_HEIC_before_HEIC_in_the_original_order()
    {
        var oneDrive = OneDrivePhotoKey.Create("d", "1", "IMG_0001.HEIC");
        var photos = new[]
        {
            oneDrive,
            @"C:\Photos\2019\IMG_0001.HEIC",
            @"C:\Photos\a.jpg",
            @"C:\Photos\Backup\IMG_0001.jpg",
            @"C:\Photos\IMG_0001 (1).jpg",
            @"C:\Photos\unknown.jpg",
        };
        var identities = new Dictionary<string, PhotoIdentity?>
        {
            [oneDrive] = new("IMG_0001.HEIC", 3_000_000, Taken),
            [photos[1]] = new("IMG_0001.HEIC", 3_000_000, Taken),
            [photos[2]] = new("a.jpg", 10, null),
            [photos[3]] = new("IMG_0001.jpg", 1_200_000, Taken),
            [photos[4]] = new("IMG_0001 (1).jpg", 1_200_000, Taken),
            [photos[5]] = null,
        };

        var kept = DuplicatePhotos.Remove(photos, p => identities[p]);

        Assert.Equal(new[] { @"C:\Photos\a.jpg", @"C:\Photos\Backup\IMG_0001.jpg", @"C:\Photos\unknown.jpg" }, kept);
    }

    [Fact]
    public void Planner_shows_each_photo_once_and_finds_copies_again_when_dates_are_known()
    {
        var identities = new Dictionary<string, PhotoIdentity?>
        {
            ["a.jpg"] = new("a.jpg", 1, Taken),
            ["copy\\a.jpg"] = null,   // date not read yet
            ["b.jpg"] = new("b.jpg", 2, Taken),
        };
        var planner = new RotationPlanner(new Random(2));
        planner.SkipDuplicates(p => identities[p]);
        planner.SetFiles(identities.Keys.ToList(), shuffle: false);
        Assert.Equal(3, planner.Count);

        identities["copy\\a.jpg"] = new("a.jpg", 1, Taken);
        Assert.Equal(3, planner.Count);   // not until the dates are refreshed
        planner.RefreshPhotoDates();
        Assert.Equal(2, planner.Count);
        Assert.Equal(new[] { "a.jpg", "b.jpg", "a.jpg", "b.jpg" }, Enumerable.Range(0, 4).Select(_ => planner.Next()).ToArray());
    }
}
