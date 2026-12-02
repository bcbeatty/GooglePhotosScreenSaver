using System.Globalization;
using System.IO.Compression;

namespace PhotoWallpaper.Core.Geo;

/// <summary>A populated place: city or town, its state/province/region, and ISO country code.</summary>
public sealed record Place(string City, string Region, string CountryCode);

/// <summary>
/// Turns a GPS position into the nearest town, entirely offline, using GeoNames' list of every place
/// with 1,000+ people (CC BY 4.0, https://www.geonames.org/). Photo locations are never sent anywhere.
/// </summary>
/// <remarks>
/// Each place is a single point, so a photo taken inside a big city can be nearer to a small neighbour's
/// point than to the city's own (Times Square is closer to Weehawken, NJ than to New York City's point at
/// City Hall). To fix that, every place "reaches" a distance that grows with its population, and the
/// place with the smallest distance-minus-reach wins.
/// </remarks>
public sealed class ReverseGeocoder
{
    private const double EarthRadiusKm = 6371.0;
    private const string ResourceName = "PhotoWallpaper.Core.Geo.places.tsv.gz";

    /// <summary>The largest reach any place gets (a city of about 40 million).</summary>
    public const double MaxReachKm = 10;

    private static readonly Lazy<ReverseGeocoder> LazyDefault = new(LoadEmbedded, LazyThreadSafetyMode.ExecutionAndPublication);

    private readonly float[] _lat;
    private readonly float[] _lon;
    private readonly Place[] _places;
    private readonly float[] _reachKm;

    // 1-degree grid: cell key -> indexes of the places in it.
    private readonly Dictionary<int, List<int>> _grid = new();

    public ReverseGeocoder(IEnumerable<(double Latitude, double Longitude, Place Place)> places)
        : this(places.Select(p => (p.Latitude, p.Longitude, p.Place, 0L)))
    {
    }

    public ReverseGeocoder(IEnumerable<(double Latitude, double Longitude, Place Place, long Population)> places)
    {
        var list = places.ToList();
        _lat = new float[list.Count];
        _lon = new float[list.Count];
        _places = new Place[list.Count];
        _reachKm = new float[list.Count];
        for (var i = 0; i < list.Count; i++)
        {
            _lat[i] = (float)list[i].Latitude;
            _lon[i] = (float)list[i].Longitude;
            _places[i] = list[i].Place;
            _reachKm[i] = (float)ReachKm(list[i].Population);
            var key = CellKey(CellOf(list[i].Latitude), CellOf(list[i].Longitude));
            if (!_grid.TryGetValue(key, out var cell)) _grid[key] = cell = new List<int>();
            cell.Add(i);
        }
    }

    /// <summary>The built-in world place list. Loads (about 0.2 s) on first use.</summary>
    public static ReverseGeocoder Default => LazyDefault.Value;

    public int Count => _places.Length;

    /// <summary>
    /// How far a place's name reaches: 0.05 km per square root of thousands of people, e.g.
    /// New York City (8.8 million) 4.7 km, Seattle (750,000) 1.4 km, a town of 2,000 people 0.07 km.
    /// Large enough that a big city beats a small neighbour's nearby point, small enough that it
    /// doesn't swallow the neighbour itself (e.g. across a river).
    /// </summary>
    public static double ReachKm(long population) =>
        Math.Min(MaxReachKm, 0.05 * Math.Sqrt(Math.Max(population, 1000) / 1000.0));

    /// <summary>
    /// The place a photo was taken in, or null if nothing is within <paramref name="maxDistanceKm"/>
    /// (e.g. a photo taken far out at sea or in a remote wilderness).
    /// </summary>
    public Place? FindNearest(double latitude, double longitude, double maxDistanceKm = 100)
    {
        if (double.IsNaN(latitude) || double.IsNaN(longitude) || Math.Abs(latitude) > 90 || Math.Abs(longitude) > 180)
        {
            return null;
        }

        // How many 1-degree cells the search covers; longitude cells shrink towards the poles.
        // A big city's reach can beat a nearer town, so look a little further than the nearest.
        var searchKm = maxDistanceKm + MaxReachKm;
        var latCells = (int)Math.Ceiling(searchKm / 111.0);
        var cosLat = Math.Max(Math.Cos(latitude * Math.PI / 180), 0.01);
        var lonCells = Math.Min(180, (int)Math.Ceiling(searchKm / (111.0 * cosLat)));

        var centerLat = CellOf(latitude);
        var centerLon = CellOf(longitude);
        var best = -1;
        var bestScore = double.MaxValue;

        for (var dLat = -latCells; dLat <= latCells; dLat++)
        {
            var cellLat = centerLat + dLat;
            if (cellLat < -90 || cellLat > 90) continue;
            for (var dLon = -lonCells; dLon <= lonCells; dLon++)
            {
                // Wrap around the date line.
                var cellLon = ((centerLon + dLon + 180) % 360 + 360) % 360 - 180;
                if (!_grid.TryGetValue(CellKey(cellLat, cellLon), out var cell)) continue;
                foreach (var i in cell)
                {
                    var distance = DistanceKm(latitude, longitude, _lat[i], _lon[i]);
                    if (distance > maxDistanceKm) continue;
                    var score = distance - _reachKm[i];
                    if (score < bestScore)
                    {
                        bestScore = score;
                        best = i;
                    }
                }
            }
        }

        return best >= 0 ? _places[best] : null;
    }

    /// <summary>Great-circle distance (haversine).</summary>
    public static double DistanceKm(double lat1, double lon1, double lat2, double lon2)
    {
        static double Rad(double degrees) => degrees * Math.PI / 180;
        var dLat = Rad(lat2 - lat1);
        var dLon = Rad(lon2 - lon1);
        var a = Math.Sin(dLat / 2) * Math.Sin(dLat / 2) +
                Math.Cos(Rad(lat1)) * Math.Cos(Rad(lat2)) * Math.Sin(dLon / 2) * Math.Sin(dLon / 2);
        return 2 * EarthRadiusKm * Math.Asin(Math.Min(1, Math.Sqrt(a)));
    }

    /// <summary>Reads the tab-separated format written by tools/geodata/build_places.py.</summary>
    public static ReverseGeocoder Load(Stream gzipStream)
    {
        using var gzip = new GZipStream(gzipStream, CompressionMode.Decompress);
        using var reader = new StreamReader(gzip);

        // Many places share a region and country; reuse those strings instead of storing 144k copies.
        var pool = new Dictionary<string, string>(StringComparer.Ordinal);
        string Intern(string s) => pool.TryGetValue(s, out var existing) ? existing : pool[s] = s;

        var places = new List<(double, double, Place, long)>(150_000);
        while (reader.ReadLine() is { } line)
        {
            if (line.Length == 0 || line[0] == '#') continue;
            var parts = line.Split('\t');
            if (parts.Length < 5) continue;
            if (!double.TryParse(parts[0], NumberStyles.Float, CultureInfo.InvariantCulture, out var lat) ||
                !double.TryParse(parts[1], NumberStyles.Float, CultureInfo.InvariantCulture, out var lon))
            {
                continue;
            }

            long.TryParse(parts.Length > 5 ? parts[5] : null, NumberStyles.Integer, CultureInfo.InvariantCulture, out var population);
            places.Add((lat, lon, new Place(parts[2], Intern(parts[3]), Intern(parts[4])), population));
        }

        return new ReverseGeocoder(places);
    }

    private static ReverseGeocoder LoadEmbedded()
    {
        using var stream = typeof(ReverseGeocoder).Assembly.GetManifestResourceStream(ResourceName)
            ?? throw new InvalidOperationException($"Embedded resource {ResourceName} is missing.");
        return Load(stream);
    }

    private static int CellOf(double degrees) => (int)Math.Floor(degrees);

    private static int CellKey(int lat, int lon) => (lat + 90) * 361 + (lon + 180);
}
