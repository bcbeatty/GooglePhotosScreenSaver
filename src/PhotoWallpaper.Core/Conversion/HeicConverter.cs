using PhotoWallpaper.Core.Scanning;

namespace PhotoWallpaper.Core.Conversion;

/// <summary>The outcome of converting a batch of HEIC files.</summary>
/// <param name="Created">JPG files now available (newly written, or already present).</param>
/// <param name="Failed">HEIC files that could not be converted, with the reason.</param>
public sealed record HeicConversionResult(
    IReadOnlyList<string> Created,
    IReadOnlyList<(string Path, string Error)> Failed);

/// <summary>
/// Converts HEIC/HEIF photos to a JPG of the same name in the same folder.
/// A file that fails is not retried until it changes on disk, so a bad file doesn't cost time on every scan.
/// </summary>
public sealed class HeicConverter
{
    private readonly IImageConverter _converter;
    private readonly Dictionary<string, DateTime> _failedAt = new(StringComparer.OrdinalIgnoreCase);
    private readonly object _gate = new();

    public HeicConverter(IImageConverter converter) => _converter = converter;

    /// <param name="progress">Reports (done, total) after each file.</param>
    public HeicConversionResult Convert(
        IReadOnlyList<string> heicFiles,
        int quality,
        IProgress<(int Done, int Total)>? progress = null,
        CancellationToken cancellationToken = default)
    {
        var created = new List<string>();
        var failed = new List<(string, string)>();

        for (var i = 0; i < heicFiles.Count; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var source = heicFiles[i];
            var target = PhotoScanner.GetJpgPathFor(source);

            if (File.Exists(target))
            {
                // Created by someone else since the scan; never overwrite an existing JPG.
                created.Add(target);
            }
            else if (!ShouldSkipPreviousFailure(source))
            {
                try
                {
                    ConvertOne(source, target, quality);
                    created.Add(target);
                    lock (_gate) _failedAt.Remove(source);
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    failed.Add((source, ex.Message));
                    lock (_gate) _failedAt[source] = SafeLastWriteUtc(source);
                }
            }

            progress?.Report((i + 1, heicFiles.Count));
        }

        return new HeicConversionResult(created, failed);
    }

    private void ConvertOne(string source, string target, int quality)
    {
        // Write to a temp file and move it into place, so a crash or full disk never leaves a
        // half-written JPG that would stop the photo from being converted next time.
        // The ".tmp" extension also keeps the scanner from picking it up meanwhile.
        var directory = Path.GetDirectoryName(target)!;
        var temp = Path.Combine(directory, $".{Path.GetFileNameWithoutExtension(target)}.{Guid.NewGuid():N}.tmp");
        try
        {
            _converter.ConvertToJpeg(source, temp, quality);

            // Keep the photo's date so tools that sort by file date still order it correctly.
            File.SetLastWriteTimeUtc(temp, File.GetLastWriteTimeUtc(source));

            File.Move(temp, target, overwrite: false);
        }
        catch (IOException) when (File.Exists(target))
        {
            // Another process created the JPG at the same moment; theirs wins.
        }
        finally
        {
            if (File.Exists(temp)) File.Delete(temp);
        }
    }

    private bool ShouldSkipPreviousFailure(string source)
    {
        lock (_gate)
        {
            return _failedAt.TryGetValue(source, out var stamp) && stamp == SafeLastWriteUtc(source);
        }
    }

    private static DateTime SafeLastWriteUtc(string path)
    {
        try
        {
            return File.GetLastWriteTimeUtc(path);
        }
        catch (Exception)
        {
            return DateTime.MinValue;
        }
    }
}
