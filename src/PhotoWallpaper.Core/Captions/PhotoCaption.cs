using System.Collections.Concurrent;
using System.Globalization;
using PhotoWallpaper.Core.Geo;

namespace PhotoWallpaper.Core.Captions;

/// <summary>Text drawn on a photo: the date at bottom left, the place at bottom right.</summary>
public sealed record PhotoCaption(string? Date, string? Location)
{
    public static readonly PhotoCaption None = new(null, null);

    public bool IsEmpty => string.IsNullOrEmpty(Date) && string.IsNullOrEmpty(Location);
}

/// <summary>Builds captions from photo metadata, caching them per file.</summary>
public sealed class PhotoCaptionProvider
{
    private readonly Func<ReverseGeocoder> _geocoder;
    private readonly CultureInfo _culture;
    private readonly ConcurrentDictionary<(string Path, DateTime Modified), (PhotoMetadata Metadata, string? Location)> _cache =
        new();

    /// <param name="geocoder">Supplies the place list (loaded lazily on the first photo with GPS).</param>
    /// <param name="culture">Culture for month names; defaults to the user's.</param>
    public PhotoCaptionProvider(Func<ReverseGeocoder>? geocoder = null, CultureInfo? culture = null)
    {
        _geocoder = geocoder ?? (() => ReverseGeocoder.Default);
        _culture = culture ?? CultureInfo.CurrentCulture;
    }

    public PhotoCaption GetCaption(string path, bool showDate, bool showLocation)
    {
        if (!showDate && !showLocation) return PhotoCaption.None;

        DateTime modified;
        try
        {
            modified = File.GetLastWriteTimeUtc(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return PhotoCaption.None;
        }

        var (metadata, location) = _cache.GetOrAdd((path, modified), key =>
        {
            var m = PhotoMetadataReader.Read(key.Path);
            string? place = null;
            if (m.HasLocation)
            {
                var found = _geocoder().FindNearest(m.Latitude!.Value, m.Longitude!.Value);
                if (found != null) place = FormatPlace(found);
            }

            return (m, place);
        });

        return new PhotoCaption(
            showDate && metadata.DateTaken is { } date ? FormatDate(date, _culture) : null,
            showLocation ? location : null);
    }

    /// <summary>"Month day, year", e.g. "July 4, 2023".</summary>
    public static string FormatDate(DateTime date, CultureInfo? culture = null) =>
        date.ToString("MMMM d, yyyy", culture ?? CultureInfo.CurrentCulture);

    /// <summary>
    /// "City, State" in the USA; "City, Region, Country" elsewhere. Repeated parts are dropped,
    /// e.g. "Singapore, Singapore, Singapore" becomes "Singapore".
    /// </summary>
    public static string FormatPlace(Place place)
    {
        var parts = new List<string> { place.City, place.Region };
        if (!string.Equals(place.CountryCode, "US", StringComparison.OrdinalIgnoreCase))
        {
            parts.Add(CountryName(place.CountryCode));
        }

        var result = new List<string>();
        foreach (var part in parts.Select(p => p.Trim()).Where(p => p.Length > 0))
        {
            if (!result.Contains(part, StringComparer.OrdinalIgnoreCase)) result.Add(part);
        }

        return string.Join(", ", result);
    }

    public static string CountryName(string countryCode)
    {
        if (string.IsNullOrWhiteSpace(countryCode)) return "";
        try
        {
            return new RegionInfo(countryCode).EnglishName;
        }
        catch (ArgumentException)
        {
            return countryCode;
        }
    }
}
