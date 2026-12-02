using System.Globalization;
using ImageMagick;
using PhotoWallpaper.Core.Captions;
using PhotoWallpaper.Core.Geo;

namespace PhotoWallpaper.Tests;

public class ReverseGeocoderTests
{
    [Theory]
    [InlineData(47.6097, -122.3331, "Seattle", "Washington", "US")]
    [InlineData(40.7580, -73.9855, "Manhattan", "New York", "US")]      // Times Square; GeoNames lists the borough
    [InlineData(40.7061, -74.0087, "New York City", "New York", "US")]  // Wall Street
    [InlineData(48.8584, 2.2945, "Paris", "Ile-de-France", "FR")]
    [InlineData(-33.8568, 151.2153, "Sydney", "New South Wales", "AU")]
    public void Finds_the_nearest_town(double lat, double lon, string city, string region, string country)
    {
        var place = ReverseGeocoder.Default.FindNearest(lat, lon);
        Assert.Equal(new Place(city, region, country), place);
    }

    [Fact]
    public void Big_city_wins_over_a_nearer_small_neighbour()
    {
        // Times Square is ~2 km from Weehawken, NJ's point but ~5 km from New York City's (at City Hall).
        var geocoder = new ReverseGeocoder(new[]
        {
            (40.7143, -74.0060, new Place("New York City", "New York", "US"), 8_804_190L),
            (40.7696, -74.0204, new Place("Weehawken", "New Jersey", "US"), 14_104L),
        });
        Assert.Equal("New York City", geocoder.FindNearest(40.7580, -73.9855)?.City);

        // Right next to the small town, the small town still wins.
        Assert.Equal("Weehawken", geocoder.FindNearest(40.7690, -74.0230)?.City);
    }

    [Theory]
    [InlineData(500, 0.05)]
    [InlineData(1_000_000, 1.58)]
    [InlineData(8_804_190, 4.69)]
    [InlineData(100_000_000, ReverseGeocoder.MaxReachKm)]
    public void Reach_grows_with_population(long population, double expectedKm)
    {
        Assert.Equal(expectedKm, ReverseGeocoder.ReachKm(population), 2);
    }

    [Fact]
    public void Middle_of_the_ocean_has_no_place()
    {
        Assert.Null(ReverseGeocoder.Default.FindNearest(-30.0, -140.0));
    }

    [Fact]
    public void Invalid_coordinates_have_no_place()
    {
        Assert.Null(ReverseGeocoder.Default.FindNearest(double.NaN, 0));
        Assert.Null(ReverseGeocoder.Default.FindNearest(95, 0));
    }

    [Fact]
    public void Search_wraps_around_the_date_line()
    {
        var geocoder = new ReverseGeocoder(new[] { (0.0, 179.9, new Place("East", "", "FJ")), (0.0, 170.0, new Place("Far", "", "FJ")) });
        Assert.Equal("East", geocoder.FindNearest(0.0, -179.9)?.City);
    }

    [Fact]
    public void Respects_maximum_distance()
    {
        var geocoder = new ReverseGeocoder(new[] { (10.0, 10.0, new Place("Town", "Region", "XX")) });
        Assert.NotNull(geocoder.FindNearest(10.5, 10.0, maxDistanceKm: 100));
        Assert.Null(geocoder.FindNearest(12.0, 10.0, maxDistanceKm: 100));
    }

    [Fact]
    public void Built_in_place_list_is_loaded()
    {
        Assert.True(ReverseGeocoder.Default.Count > 140_000);
    }
}

public class CaptionFormatTests
{
    [Fact]
    public void Date_is_month_name_day_year()
    {
        Assert.Equal("July 4, 2023", PhotoCaptionProvider.FormatDate(new DateTime(2023, 7, 4, 15, 30, 0), CultureInfo.GetCultureInfo("en-US")));
        Assert.Equal("December 25, 1999", PhotoCaptionProvider.FormatDate(new DateTime(1999, 12, 25), CultureInfo.GetCultureInfo("en-US")));
    }

    [Fact]
    public void Usa_shows_city_and_state_only()
    {
        Assert.Equal("Seattle, Washington", PhotoCaptionProvider.FormatPlace(new Place("Seattle", "Washington", "US")));
    }

    [Fact]
    public void Other_countries_include_the_country()
    {
        Assert.Equal("Paris, Ile-de-France, France", PhotoCaptionProvider.FormatPlace(new Place("Paris", "Ile-de-France", "FR")));
        Assert.Equal("Toronto, Ontario, Canada", PhotoCaptionProvider.FormatPlace(new Place("Toronto", "Ontario", "CA")));
    }

    [Fact]
    public void Repeated_and_missing_parts_are_dropped()
    {
        Assert.Equal("Singapore", PhotoCaptionProvider.FormatPlace(new Place("Singapore", "", "SG")));
        Assert.Equal("Zurich, Switzerland", PhotoCaptionProvider.FormatPlace(new Place("Zurich", "Zurich", "CH")));
    }
}

public class PhotoMetadataTests
{
    /// <summary>Writes a small JPEG with EXIF "date taken" and GPS, the way a phone camera does.</summary>
    private static string MakeJpeg(string directory, string name, string? dateTaken, (double Lat, double Lon)? gps)
    {
        var path = Path.Combine(directory, name);
        using var image = new MagickImage(MagickColors.SkyBlue, 32, 24);
        var exif = new ExifProfile();
        if (dateTaken != null) exif.SetValue(ExifTag.DateTimeOriginal, dateTaken);
        if (gps is { } position)
        {
            exif.SetValue(ExifTag.GPSLatitudeRef, position.Lat >= 0 ? "N" : "S");
            exif.SetValue(ExifTag.GPSLatitude, ToDms(position.Lat));
            exif.SetValue(ExifTag.GPSLongitudeRef, position.Lon >= 0 ? "E" : "W");
            exif.SetValue(ExifTag.GPSLongitude, ToDms(position.Lon));
        }

        image.SetProfile(exif);
        image.Write(path, MagickFormat.Jpeg);
        return path;
    }

    private static Rational[] ToDms(double value)
    {
        value = Math.Abs(value);
        var degrees = Math.Floor(value);
        var minutes = Math.Floor((value - degrees) * 60);
        var seconds = (value - degrees - minutes / 60) * 3600;
        return new[] { new Rational(degrees), new Rational(minutes), new Rational((uint)Math.Round(seconds * 1000), 1000) };
    }

    [Fact]
    public void Reads_date_taken_and_gps_from_exif()
    {
        using var dir = new TempDir();
        var path = MakeJpeg(dir.Path, "phone.jpg", "2023:07:04 15:30:00", (47.6097, -122.3331));

        var metadata = PhotoMetadataReader.Read(path);

        Assert.Equal(new DateTime(2023, 7, 4, 15, 30, 0), metadata.DateTaken);
        Assert.False(metadata.DateIsFromFile);
        Assert.Equal(47.6097, metadata.Latitude!.Value, 3);
        Assert.Equal(-122.3331, metadata.Longitude!.Value, 3);
    }

    [Fact]
    public void Falls_back_to_file_date_without_exif()
    {
        using var dir = new TempDir();
        var path = MakeJpeg(dir.Path, "scan.jpg", null, null);
        var fileDate = new DateTime(2001, 2, 3, 4, 5, 6);
        File.SetCreationTime(path, fileDate.AddYears(10));
        File.SetLastWriteTime(path, fileDate);

        var metadata = PhotoMetadataReader.Read(path);

        Assert.True(metadata.DateIsFromFile);
        Assert.Equal(fileDate, metadata.DateTaken);
        Assert.False(metadata.HasLocation);
    }

    [Fact]
    public void Caption_has_date_bottom_left_and_place_bottom_right()
    {
        using var dir = new TempDir();
        var seattle = MakeJpeg(dir.Path, "seattle.jpg", "2023:07:04 15:30:00", (47.6097, -122.3331));
        var paris = MakeJpeg(dir.Path, "paris.jpg", "2019:05:01 09:00:00", (48.8566, 2.3522));
        var captions = new PhotoCaptionProvider(culture: CultureInfo.GetCultureInfo("en-US"));

        var us = captions.GetCaption(seattle, showDate: true, showLocation: true);
        Assert.Equal("July 4, 2023", us.Date);
        Assert.Equal("Seattle, Washington", us.Location);

        var fr = captions.GetCaption(paris, showDate: true, showLocation: true);
        Assert.Equal("May 1, 2019", fr.Date);
        Assert.EndsWith(", France", fr.Location);
        Assert.StartsWith("Paris", fr.Location);
    }

    [Fact]
    public void Caption_respects_the_show_options()
    {
        using var dir = new TempDir();
        var path = MakeJpeg(dir.Path, "a.jpg", "2023:07:04 15:30:00", (47.6097, -122.3331));
        var captions = new PhotoCaptionProvider(culture: CultureInfo.GetCultureInfo("en-US"));

        Assert.Null(captions.GetCaption(path, showDate: false, showLocation: true).Date);
        Assert.Null(captions.GetCaption(path, showDate: true, showLocation: false).Location);
        Assert.True(captions.GetCaption(path, showDate: false, showLocation: false).IsEmpty);
    }

    [Fact]
    public void Photo_without_gps_has_no_place()
    {
        using var dir = new TempDir();
        var path = MakeJpeg(dir.Path, "a.jpg", "2023:07:04 15:30:00", null);
        Assert.Null(new PhotoCaptionProvider().GetCaption(path, true, true).Location);
    }

    [Fact]
    public void Heic_metadata_can_be_read()
    {
        using var dir = new TempDir();
        var heic = Path.Combine(dir.Path, "sample.heic");
        File.Copy(Path.Combine(AppContext.BaseDirectory, "Fixtures", "sample.heic"), heic);

        // The fixture has no EXIF, so this proves HEIC files are read without errors and fall back cleanly.
        var metadata = PhotoMetadataReader.Read(heic);
        Assert.True(metadata.DateIsFromFile);
        Assert.NotNull(metadata.DateTaken);
    }
}

public class CaptionedWallpaperOwnershipTests
{
    [Fact]
    public void Captioned_copies_count_as_the_apps_own_wallpaper()
    {
        // With the date/place on, Windows reports the captioned images in the cache, not the photos.
        // The tray app passes both lists, so its own pictures must not look like a Windows theme took over.
        var photos = new[] { @"C:\Photos\a.jpg", @"C:\Photos\b.jpg" };
        var captioned = new[] { @"C:\Cache\wallpaper\monitor1-0.jpg", @"C:\Cache\wallpaper\monitor2-0.jpg" };

        Assert.Equal(
            PhotoWallpaper.Core.Theming.WallpaperChange.None,
            PhotoWallpaper.Core.Theming.WallpaperOwnership.Detect(photos.Concat(captioned), captioned, windowsSlideshowConfigured: false));

        // Only the photos (the old behaviour) would have looked like someone else's picture.
        Assert.Equal(
            PhotoWallpaper.Core.Theming.WallpaperChange.ChangedByOther,
            PhotoWallpaper.Core.Theming.WallpaperOwnership.Detect(photos, captioned, windowsSlideshowConfigured: false));
    }
}
