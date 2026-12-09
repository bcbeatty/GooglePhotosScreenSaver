using PhotoWallpaper.Core.OneDrive;

namespace PhotoWallpaper.Core.Rotation;

/// <summary>
/// Chooses the next wallpaper. In shuffle mode every photo is shown once per cycle in random
/// order, and a new cycle never starts with the photo that just ended the previous one.
/// When local and OneDrive photos alternate, each source has its own cycle and the two take turns 1:1.
/// </summary>
public sealed class RotationPlanner
{
    private readonly Random _random;
    private IReadOnlyList<string> _files = Array.Empty<string>();
    private bool _shuffle;
    private bool _alternate;
    private List<Cycle> _cycles = new();
    private int _turn = -1;

    public RotationPlanner(Random? random = null) => _random = random ?? new Random();

    public string? Current { get; private set; }

    public int Count => _files.Count;

    /// <summary>
    /// Replaces the photo set. The current cycle restarts only if the set actually changed.
    /// With <paramref name="alternateSources"/>, local photos and OneDrive photos are shown in turn (one local,
    /// one OneDrive, ...) whenever there are both; otherwise all photos share one cycle.
    /// </summary>
    public void SetFiles(IReadOnlyList<string> files, bool shuffle, bool alternateSources = false)
    {
        var changed = shuffle != _shuffle || alternateSources != _alternate ||
                      !files.SequenceEqual(_files, StringComparer.OrdinalIgnoreCase);
        _files = files.ToList();
        _shuffle = shuffle;
        _alternate = alternateSources;
        if (!changed) return;

        var groups = alternateSources
            ? new[] { _files.Where(f => !OneDrivePhotoKey.IsOneDrive(f)).ToList(), _files.Where(OneDrivePhotoKey.IsOneDrive).ToList() }
                .Where(g => g.Count > 0)
                .ToList()
            : new List<List<string>> { _files.ToList() };

        _cycles = groups.Select(g => new Cycle(g, Current)).ToList();

        // Carry on with the other source after the current photo, so the 1:1 turns continue.
        var currentCycle = _cycles.FindIndex(c => c.Contains(Current));
        _turn = currentCycle >= 0 ? currentCycle : -1;
    }

    public string? Next()
    {
        if (_files.Count == 0 || _cycles.Count == 0)
        {
            Current = null;
            return null;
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
        var batch = new List<string>(Math.Max(0, count));
        if (count <= 0 || _files.Count == 0) return batch;

        if (_files.Count < count)
        {
            for (var i = 0; i < count; i++) batch.Add(Next()!);
            return batch;
        }

        // Skipping a duplicate just moves on in the cycle; within two cycles of every source each photo has
        // come up (turns alternate, hence the factor of four), so this always finds enough distinct ones.
        var attempts = 0;
        while (batch.Count < count && attempts++ < _files.Count * 4 + count)
        {
            var next = Next()!;
            if (!batch.Contains(next, StringComparer.OrdinalIgnoreCase)) batch.Add(next);
        }

        return batch;
    }

    /// <summary>One source's photos, shown once per cycle, in order or shuffled.</summary>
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
