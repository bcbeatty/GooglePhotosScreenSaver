namespace PhotoWallpaper.Core.Rotation;

/// <summary>
/// Chooses the next wallpaper. In shuffle mode every photo is shown once per cycle in random
/// order, and a new cycle never starts with the photo that just ended the previous one.
/// </summary>
public sealed class RotationPlanner
{
    private readonly Random _random;
    private readonly Queue<string> _queue = new();
    private IReadOnlyList<string> _files = Array.Empty<string>();
    private bool _shuffle;
    private int _sequentialIndex = -1;

    public RotationPlanner(Random? random = null) => _random = random ?? new Random();

    public string? Current { get; private set; }

    public int Count => _files.Count;

    /// <summary>Replaces the photo set. The current cycle restarts only if the set actually changed.</summary>
    public void SetFiles(IReadOnlyList<string> files, bool shuffle)
    {
        var changed = shuffle != _shuffle || !files.SequenceEqual(_files, StringComparer.OrdinalIgnoreCase);
        _files = files.ToList();
        _shuffle = shuffle;
        if (!changed) return;

        _queue.Clear();
        _sequentialIndex = Current == null ? -1 : IndexOf(Current);
    }

    public string? Next()
    {
        if (_files.Count == 0)
        {
            Current = null;
            return null;
        }

        Current = _shuffle ? NextShuffled() : NextSequential();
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

        // Skipping a duplicate just moves on in the cycle; within two cycles every photo has come up,
        // so this always finds enough distinct ones.
        var attempts = 0;
        while (batch.Count < count && attempts++ < _files.Count * 2 + count)
        {
            var next = Next()!;
            if (!batch.Contains(next, StringComparer.OrdinalIgnoreCase)) batch.Add(next);
        }

        return batch;
    }

    private string NextSequential()
    {
        _sequentialIndex = (_sequentialIndex + 1) % _files.Count;
        return _files[_sequentialIndex];
    }

    private string NextShuffled()
    {
        if (_queue.Count == 0)
        {
            var order = _files.ToArray();
            for (var i = order.Length - 1; i > 0; i--)
            {
                var j = _random.Next(i + 1);
                (order[i], order[j]) = (order[j], order[i]);
            }

            // Avoid showing the same photo twice in a row across cycles.
            if (order.Length > 1 && string.Equals(order[0], Current, StringComparison.OrdinalIgnoreCase))
            {
                (order[0], order[^1]) = (order[^1], order[0]);
            }

            foreach (var file in order) _queue.Enqueue(file);
        }

        return _queue.Dequeue();
    }

    private int IndexOf(string file)
    {
        for (var i = 0; i < _files.Count; i++)
        {
            if (string.Equals(_files[i], file, StringComparison.OrdinalIgnoreCase)) return i;
        }

        return -1;
    }
}
