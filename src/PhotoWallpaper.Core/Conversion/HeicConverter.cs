using PhotoWallpaper.Core.Scanning;

namespace PhotoWallpaper.Core.Conversion;

/// <summary>The outcome of converting a batch of HEIC files.</summary>
/// <param name="Created">JPG files now available (newly written, or already present).</param>
/// <param name="Failed">HEIC files that could not be converted, with the reason.</param>
public sealed record HeicConversionResult(
    IReadOnlyList<string> Created,
    IReadOnlyList<(string Path, string Error)> Failed);

/// <summary>
/// Converts HEIC/HEIF photos to a JPG of the same name, either in the same folder or in an output folder
/// such as <see cref="HeicOutput.DefaultTempFolder"/>.
/// A file that fails is not retried until it changes on disk, so a bad file doesn't cost time on every scan.
/// </summary>
public sealed class HeicConverter
{
    private readonly IImageConverter _converter;
    private readonly Dictionary<string, DateTime> _failedAt = new(StringComparer.OrdinalIgnoreCase);
    private readonly object _gate = new();

    public HeicConverter(IImageConverter converter) => _converter = converter;

    /// <param name="progress">Reports (done, total) after each file.</param>
    /// <param name="outputFolder">
    /// Null to write each JPG next to its HEIC. Otherwise the folder to keep converted JPGs in (see
    /// <see cref="HeicOutput"/>): a JPG already there for the current version of the HEIC is used as is,
    /// and an out-of-date one is replaced.
    /// </param>
    public HeicConversionResult Convert(
        IReadOnlyList<string> heicFiles,
        int quality,
        IProgress<(int Done, int Total)>? progress = null,
        CancellationToken cancellationToken = default,
        string? outputFolder = null)
    {
        var created = new List<string>();
        var failed = new List<(string, string)>();

        for (var i = 0; i < heicFiles.Count; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var source = heicFiles[i];
            var inPlace = outputFolder == null;
            var target = inPlace ? PhotoScanner.GetJpgPathFor(source) : HeicOutput.JpgPathFor(source, outputFolder!);

            if (inPlace ? File.Exists(target) : HeicOutput.IsUpToDate(target, source))
            {
                // In place: created by someone else since the scan, and an existing JPG is never overwritten.
                // Output folder: converted on an earlier run and the HEIC hasn't changed since.
                created.Add(target);
            }
            else if (!ShouldSkipPreviousFailure(source))
            {
                try
                {
                    ConvertOne(source, target, quality, overwrite: !inPlace);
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

    /// <param name="overwrite">
    /// True only for the app's own output folder, where an out-of-date JPG is replaced. Next to the
    /// photo, an existing JPG is never overwritten.
    /// </param>
    private void ConvertOne(string source, string target, int quality, bool overwrite)
    {
        // Write to a temp file and move it into place, so a crash or full disk never leaves a
        // half-written JPG that would stop the photo from being converted next time.
        // The ".tmp" extension also keeps the scanner from picking it up meanwhile.
        var directory = Path.GetDirectoryName(target)!;
        Directory.CreateDirectory(directory);
        var temp = Path.Combine(directory, $".{Path.GetFileNameWithoutExtension(target)}.{Guid.NewGuid():N}.tmp");
        try
        {
            _converter.ConvertToJpeg(source, temp, quality);

            // Keep the photo's date so tools that sort by file date still order it correctly. In the output
            // folder this is also how an up-to-date JPG is recognised (HeicOutput.IsUpToDate).
            File.SetLastWriteTimeUtc(temp, File.GetLastWriteTimeUtc(source));

            File.Move(temp, target, overwrite);
        }
        catch (IOException) when (!overwrite && File.Exists(target))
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
