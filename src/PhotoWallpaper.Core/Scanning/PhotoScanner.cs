namespace PhotoWallpaper.Core.Scanning;

/// <summary>The outcome of scanning the configured folders.</summary>
/// <param name="Files">Image files found, de-duplicated and sorted by path.</param>
/// <param name="MissingFolders">Configured folders that do not exist or cannot be opened.</param>
public sealed record ScanResult(IReadOnlyList<string> Files, IReadOnlyList<string> MissingFolders);

/// <summary>Finds every image in a set of folders and all of their subfolders.</summary>
public static class PhotoScanner
{
    /// <summary>Formats Windows can use as a desktop background.</summary>
    public static readonly IReadOnlySet<string> SupportedExtensions = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
    {
        ".jpg", ".jpeg", ".jfif", ".jpe", ".png", ".bmp", ".dib", ".tif", ".tiff",
    };

    public static bool IsSupported(string path) => SupportedExtensions.Contains(Path.GetExtension(path));

    public static ScanResult Scan(IEnumerable<string> folders, CancellationToken cancellationToken = default)
    {
        var options = new EnumerationOptions
        {
            RecurseSubdirectories = true,
            // Skip folders the user cannot read instead of failing the whole scan.
            IgnoreInaccessible = true,
            AttributesToSkip = FileAttributes.Hidden | FileAttributes.System,
            MatchCasing = MatchCasing.CaseInsensitive,
        };

        // Overlapping folders (a parent and its child both configured) must not list a photo twice.
        var files = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var missing = new List<string>();

        foreach (var folder in folders.Where(f => !string.IsNullOrWhiteSpace(f)).Select(f => f.Trim()).Distinct(StringComparer.OrdinalIgnoreCase))
        {
            cancellationToken.ThrowIfCancellationRequested();
            var expanded = Environment.ExpandEnvironmentVariables(folder);
            if (!Directory.Exists(expanded))
            {
                missing.Add(folder);
                continue;
            }

            try
            {
                foreach (var file in Directory.EnumerateFiles(expanded, "*", options))
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    if (IsSupported(file)) files.Add(Path.GetFullPath(file));
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                missing.Add(folder);
            }
        }

        return new ScanResult(files.OrderBy(f => f, StringComparer.OrdinalIgnoreCase).ToList(), missing);
    }
}
