using PhotoWallpaper.Core.OneDrive;
using PhotoWallpaper.Core.Settings;

namespace PhotoWallpaper.Core.Rotation;

/// <summary>
/// Chooses the next wallpaper. In shuffle mode every photo is shown once per cycle in random order, and a new cycle
/// never starts with the photo that just ended the previous one.
/// When local and OneDrive photos alternate, each source has its own cycle and the two take turns 1:1.
/// With "on this day" (<see cref="UseOnThisDay"/>), photos taken around today's date have a cycle of their own,
/// and that share of the picks comes from it until each of them has been shown once that day; the other picks, and
/// every pick after that, come from the remaining photos as above.
/// With <see cref="SkipDuplicates"/>, copies of the same photo kept in more than one place are shown only once.
/// </summary>
public sealed class RotationPlanner
{
    private readonly Random _random;
    private readonly Func<DateTime> _today;
    private IReadOnlyList<string> _input = Array.Empty<string>();
    private IReadOnlyList<string> _files = Array.Empty<string>();
    private Func<string, PhotoIdentity?>? _identityOf;
    private bool _duplicatesStale;
    private bool _shuffle;
    private bool _alternate;
    private List<Cycle> _cycles = new();
    private int _turn = -1;

    private Func<string, DateTime?>? _dateOf;
    private Func<OnThisDaySettings>? _onThisDaySettings;
    private (DateTime Day, bool Enabled, int Before, int After)? _featuredFor;
    private HashSet<string> _featured = new(StringComparer.OrdinalIgnoreCase);
    private Cycle? _featuredCycle;
    private int _featuredPercent;

    // The "on this day" photos already shown today; each is shown once a day.
    private DateTime _featuredShownOn;
    private readonly HashSet<string> _featuredShown = new(StringComparer.OrdinalIgnoreCase);

    /// <param name="today">The current date, for tests; defaults to <see cref="DateTime.Today"/>.</param>
    public RotationPlanner(Random? random = null, Func<DateTime>? today = null)
    {
        _random = random ?? new Random();
        _today = today ?? (() => DateTime.Today);
    }

    public string? Current { get; private set; }

    /// <summary>How many photos are in the rotation, copies left out.</summary>
    public int Count
    {
        get
        {
            RefreshDuplicatesIfStale();
            return _files.Count;
        }
    }

    /// <summary>How many photos match "on this day" right now (0 when it's off).</summary>
    public int FeaturedCount
    {
        get
        {
            RefreshFeaturedIfStale();
            return _featuredCycle == null ? 0 : _featured.Count;
        }
    }

    /// <summary>
    /// Replaces the photo set. The current cycle restarts only if the set actually changed.
    /// With <paramref name="alternateSources"/>, local photos and OneDrive photos are shown in turn (one local,
    /// one OneDrive, ...) whenever there are both; otherwise all photos share one cycle.
    /// </summary>
    public void SetFiles(IReadOnlyList<string> files, bool shuffle, bool alternateSources = false)
    {
        var changed = shuffle != _shuffle || alternateSources != _alternate ||
                      !files.SequenceEqual(_input, StringComparer.OrdinalIgnoreCase);
        _input = files.ToList();
        _shuffle = shuffle;
        _alternate = alternateSources;
        if (!changed) return;

        _files = WithoutDuplicates();
        _duplicatesStale = false;
        _featured = FindFeatured();
        Rebuild();
    }

    /// <summary>
    /// Shows copies of the same photo only once (see <see cref="DuplicatePhotos"/>). <paramref name="identityOf"/>
    /// tells what is known about a photo; copies are found again after <see cref="RefreshPhotoDates"/>.
    /// </summary>
    public void SkipDuplicates(Func<string, PhotoIdentity?> identityOf)
    {
        _identityOf = identityOf;
        _duplicatesStale = true;
    }

    /// <summary>
    /// Turns on "on this day": <paramref name="dateOf"/> gives the date a photo was taken (null when unknown) and
    /// <paramref name="settings"/> the current settings, read again before each pick. The matches are found again
    /// when the date or the settings change, and after <see cref="RefreshPhotoDates"/>.
    /// </summary>
    public void UseOnThisDay(Func<string, DateTime?> dateOf, Func<OnThisDaySettings> settings)
    {
        _dateOf = dateOf;
        _onThisDaySettings = settings;
        _featuredFor = null;
    }

    /// <summary>
    /// Finds the "on this day" photos and the copies again, e.g. after more photo dates became known.
    /// </summary>
    public void RefreshPhotoDates()
    {
        _featuredFor = null;
        _duplicatesStale = true;
    }

    public string? Next()
    {
        RefreshFeaturedIfStale();
        if (_files.Count == 0 || _cycles.Count == 0)
        {
            Current = null;
            return null;
        }

        if (_featuredCycle != null && _random.Next(100) < _featuredPercent)
        {
            var featured = NextFeatured();
            if (featured != null)
            {
                Current = featured;
                return Current;
            }
        }

        _turn = (_turn + 1) % _cycles.Count;
        Current = _cycles[_turn].Next(_shuffle, _random);
        return Current;
    }

    /// <summary>
    /// Picks one photo per monitor. The photos are all different whenever there are at least
    /// <paramref name="count"/> photos; with fewer photos than monitors some must repeat.
    /// </summary>
    public IReadOnlyList<string> NextBatch(int count)
    {
        RefreshFeaturedIfStale();
        var batch = new List<string>(Math.Max(0, count));
        if (count <= 0 || _files.Count == 0) return batch;

        if (_files.Count < count)
        {
            for (var i = 0; i < count; i++) batch.Add(Next()!);
            return batch;
        }

        // Skipping a duplicate just moves on in the cycle, so this nearly always finds enough distinct photos.
        // When "on this day" has fewer matches than monitors, the rest are filled in from the other photos.
        var attempts = 0;
        while (batch.Count < count && attempts++ < (_files.Count + count) * 4)
        {
            var next = Next()!;
            if (!batch.Contains(next, StringComparer.OrdinalIgnoreCase)) batch.Add(next);
        }

        foreach (var file in _files)
        {
            if (batch.Count >= count) break;
            if (!batch.Contains(file, StringComparer.OrdinalIgnoreCase)) batch.Add(file);
        }

        return batch;
    }

    /// <summary>
    /// The next "on this day" photo not shown yet today, or null when all of them have been. Two passes over the
    /// cycle are enough to reach every photo whatever point the cycle is at.
    /// </summary>
    private string? NextFeatured()
    {
        var today = _today().Date;
        if (_featuredShownOn != today)
        {
            _featuredShownOn = today;
            _featuredShown.Clear();
        }

        for (var attempt = 0; attempt < _featured.Count * 2; attempt++)
        {
            var photo = _featuredCycle!.Next(_shuffle, _random);
            if (_featuredShown.Add(photo)) return photo;
        }

        return null;
    }

    private List<string> WithoutDuplicates() =>
        _identityOf == null ? _input.ToList() : DuplicatePhotos.Remove(_input, _identityOf);

    private void RefreshDuplicatesIfStale()
    {
        if (!_duplicatesStale) return;
        _duplicatesStale = false;
        var files = WithoutDuplicates();
        if (files.SequenceEqual(_files, StringComparer.OrdinalIgnoreCase)) return;
        _files = files;
        _featured = FindFeatured();
        Rebuild();
    }

    private void RefreshFeaturedIfStale()
    {
        RefreshDuplicatesIfStale();
        if (_onThisDaySettings == null) return;
        var settings = _onThisDaySettings();
        var key = (_today().Date, settings.IsActive, settings.DaysBeforeClamped, settings.DaysAfterClamped);
        _featuredPercent = settings.PercentClamped;
        if (_featuredFor == key) return;
        _featuredFor = key;

        var featured = FindFeatured();
        if (featured.SetEquals(_featured)) return;
        _featured = featured;
        Rebuild();
    }

    private HashSet<string> FindFeatured()
    {
        var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (_dateOf == null || _onThisDaySettings == null) return set;
        set.UnionWith(OnThisDay.Find(_files, _dateOf, _today(), _onThisDaySettings()));
        return set;
    }

    /// <summary>Sets up the cycles: the "on this day" photos, and the rest by source.</summary>
    private void Rebuild()
    {
        var rest = _featured.Count == 0 ? _files.ToList() : _files.Where(f => !_featured.Contains(f)).ToList();

        // When every photo matches, there's nothing else to show between them.
        if (rest.Count == 0) rest = _files.ToList();
        _featuredCycle = _featured.Count > 0 && rest.Count < _files.Count ? new Cycle(_files.Where(_featured.Contains).ToList(), Current) : null;

        var groups = _alternate
            ? new[] { rest.Where(f => !OneDrivePhotoKey.IsOneDrive(f)).ToList(), rest.Where(OneDrivePhotoKey.IsOneDrive).ToList() }
                .Where(g => g.Count > 0)
                .ToList()
            : new List<List<string>> { rest };

        _cycles = groups.Where(g => g.Count > 0).Select(g => new Cycle(g, Current)).ToList();

        // Carry on with the other source after the current photo, so the 1:1 turns continue.
        var currentCycle = _cycles.FindIndex(c => c.Contains(Current));
        _turn = currentCycle >= 0 ? currentCycle : -1;
    }

    /// <summary>One set of photos, shown once per cycle, in order or shuffled.</summary>
    private sealed class Cycle
    {
        private readonly List<string> _files;
        private readonly Queue<string> _queue = new();
        private int _sequentialIndex;
        private string? _last;

        public Cycle(List<string> files, string? current)
        {
            _files = files;
            _sequentialIndex = IndexOf(current);
            if (_sequentialIndex >= 0) _last = _files[_sequentialIndex];
        }

        public bool Contains(string? file) => IndexOf(file) >= 0;

        public string Next(bool shuffle, Random random)
        {
            _last = shuffle ? NextShuffled(random) : NextSequential();
            return _last;
        }

        private string NextSequential()
        {
            _sequentialIndex = (_sequentialIndex + 1) % _files.Count;
            return _files[_sequentialIndex];
        }

        private string NextShuffled(Random random)
        {
            if (_queue.Count == 0)
            {
                var order = _files.ToArray();
                for (var i = order.Length - 1; i > 0; i--)
                {
                    var j = random.Next(i + 1);
                    (order[i], order[j]) = (order[j], order[i]);
                }

                // Avoid showing the same photo twice in a row across cycles.
                if (order.Length > 1 && string.Equals(order[0], _last, StringComparison.OrdinalIgnoreCase))
                {
                    (order[0], order[^1]) = (order[^1], order[0]);
                }

                foreach (var file in order) _queue.Enqueue(file);
            }

            return _queue.Dequeue();
        }

        private int IndexOf(string? file)
        {
            if (file == null) return -1;
            for (var i = 0; i < _files.Count; i++)
            {
                if (string.Equals(_files[i], file, StringComparison.OrdinalIgnoreCase)) return i;
            }

            return -1;
        }
    }
}
