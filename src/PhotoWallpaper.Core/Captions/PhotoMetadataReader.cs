using MetadataExtractor;
using MetadataExtractor.Formats.Exif;

namespace PhotoWallpaper.Core.Captions;

/// <summary>When and where a photo was taken, as far as its metadata says.</summary>
/// <param name="DateTaken">Local date/time the photo was taken.</param>
/// <param name="DateIsFromFile">True when there was no EXIF date and the file's own date was used.</param>
public sealed record PhotoMetadata(DateTime? DateTaken, bool DateIsFromFile, double? Latitude, double? Longitude)
{
    public bool HasLocation => Latitude.HasValue && Longitude.HasValue;
}

/// <summary>Reads the capture date and GPS position from JPEG, HEIC, PNG, TIFF and other photo files.</summary>
public static class PhotoMetadataReader
{
    public static PhotoMetadata Read(string path)
    {
        IReadOnlyList<MetadataExtractor.Directory> directories;
        try
        {
            directories = ImageMetadataReader.ReadMetadata(path);
        }
        catch (Exception ex) when (ex is ImageProcessingException or IOException or UnauthorizedAccessException or NotSupportedException)
        {
            directories = Array.Empty<MetadataExtractor.Directory>();
        }

        var date = ReadExifDate(directories);
        var fromFile = false;
        if (date == null)
        {
            date = ReadFileDate(path);
            fromFile = date != null;
        }

        var gps = directories.OfType<GpsDirectory>().Select(d => d.GetGeoLocation()).FirstOrDefault(g => g is { IsZero: false });
        return new PhotoMetadata(date, fromFile, gps?.Latitude, gps?.Longitude);
    }

    /// <summary>"Date taken", then "date digitized", then the camera's last-modified date.</summary>
    private static DateTime? ReadExifDate(IReadOnlyList<MetadataExtractor.Directory> directories)
    {
        foreach (var directory in directories.OfType<ExifSubIfdDirectory>())
        {
            if (TryDate(directory, ExifDirectoryBase.TagDateTimeOriginal, out var taken)) return taken;
            if (TryDate(directory, ExifDirectoryBase.TagDateTimeDigitized, out var digitized)) return digitized;
        }

        foreach (var directory in directories.OfType<ExifIfd0Directory>())
        {
            if (TryDate(directory, ExifDirectoryBase.TagDateTime, out var modified)) return modified;
        }

        return null;
    }

    private static bool TryDate(MetadataExtractor.Directory directory, int tag, out DateTime value)
    {
        // Cameras write "0000:00:00 00:00:00" when the clock was never set.
        return directory.TryGetDateTime(tag, out value) && value.Year > 1900;
    }

    /// <summary>
    /// Without EXIF, use the earlier of the file's created and modified dates. Copying a file resets
    /// "created" to the copy time but keeps "modified", so the earlier one is usually the real date.
    /// </summary>
    private static DateTime? ReadFileDate(string path)
    {
        try
        {
            var info = new FileInfo(path);
            if (!info.Exists) return null;
            var created = info.CreationTime;
            var modified = info.LastWriteTime;
            return created < modified && created.Year > 1980 ? created : modified;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }
}
