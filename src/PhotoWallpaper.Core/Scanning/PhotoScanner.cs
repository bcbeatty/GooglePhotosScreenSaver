namespace PhotoWallpaper.Core.Scanning;

/// <summary>The outcome of scanning the configured folders.</summary>
/// <param name="Files">Image files found, de-duplicated and sorted by path.</param>
/// <param name="MissingFolders">Configured folders that do not exist or cannot be opened.</param>
/// <param name="HeicWithoutJpg">
/// HEIC/HEIF files with no .jpg or .jpeg of the same name in the same folder.
/// Only filled in when the scan is asked to look for them.
/// </param>
public sealed record ScanResult(
    IReadOnlyList<string> Files,
    IReadOnlyList<string> MissingFolders,
    IReadOnlyList<string> HeicWithoutJpg);

/// <summary>Finds every image in a set of folders and all of their subfolders.</summary>
public static class PhotoScanner
{
    /// <summary>Formats Windows can use as a desktop background.</summary>
    public static readonly IReadOnlySet<string> SupportedExtensions = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
    {
        ".jpg", ".jpeg", ".jfif", ".jpe", ".png", ".bmp", ".dib", ".tif", ".tiff",
    };

    /// <summary>HEIF-family formats (e.g. iPhone photos) that can be converted to JPG.</summary>
    public static readonly IReadOnlySet<string> HeicExtensions = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
    {
        ".heic", ".heif",
    };

    /// <summary>Extensions that count as "a JPG with the same name".</summary>
    private static readonly string[] JpgExtensions = { ".jpg", ".jpeg" };

    public static bool IsSupported(string path) => SupportedExtensions.Contains(Path.GetExtension(path));

    public static bool IsHeic(string path) => HeicExtensions.Contains(Path.GetExtension(path));

    /// <summary>The JPG a HEIC file is converted to: same folder, same name, ".jpg".</summary>
    public static string GetJpgPathFor(string heicPath) => Path.ChangeExtension(heicPath, ".jpg");

    public static ScanResult Scan(IEnumerable<string> folders, CancellationToken cancellationToken = default) =>
        Scan(folders, findHeicWithoutJpg: false, cancellationToken);

    public static ScanResult Scan(IEnumerable<string> folders, bool findHeicWithoutJpg, CancellationToken cancellationToken = default)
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
        var heics = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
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
                    else if (findHeicWithoutJpg && IsHeic(file)) heics.Add(Path.GetFullPath(file));
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                missing.Add(folder);
            }
        }

        var heicWithoutJpg = heics
            .Where(heic => !HasMatchingJpg(heic, files))
            .OrderBy(f => f, StringComparer.OrdinalIgnoreCase)
            .ToList();

        return new ScanResult(files.OrderBy(f => f, StringComparer.OrdinalIgnoreCase).ToList(), missing, heicWithoutJpg);
    }

    private static bool HasMatchingJpg(string heicPath, HashSet<string> scannedFiles)
    {
        var stem = Path.ChangeExtension(heicPath, null);
        foreach (var extension in JpgExtensions)
        {
            var candidate = stem + extension;

            // File.Exists also catches a JPG the scan skipped (e.g. a hidden one), so it is never overwritten.
            if (scannedFiles.Contains(candidate) || File.Exists(candidate)) return true;
        }

        return false;
    }
}
