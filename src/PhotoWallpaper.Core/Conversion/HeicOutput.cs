using System.Security.Cryptography;
using System.Text;

namespace PhotoWallpaper.Core.Conversion;

/// <summary>
/// Where converted HEIC photos go when they are kept in a Temp folder instead of next to the original.
/// Each HEIC gets its own subfolder, named from a hash of its full path, holding a JPG with the photo's own
/// name: IMG_0001.HEIC in two different folders can't collide, and captions still show "IMG_0001.jpg".
/// </summary>
public static class HeicOutput
{
    /// <summary>%TEMP%\PhotoWallpaper\ConvertedHeic</summary>
    public static string DefaultTempFolder => Path.Combine(Path.GetTempPath(), "PhotoWallpaper", "ConvertedHeic");

    /// <summary>The JPG that <paramref name="heicPath"/> converts to inside <paramref name="outputFolder"/>.</summary>
    public static string JpgPathFor(string heicPath, string outputFolder)
    {
        var fullPath = Path.GetFullPath(heicPath);
        var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(fullPath.ToUpperInvariant())))[..16];
        return Path.Combine(outputFolder, hash, Path.GetFileNameWithoutExtension(fullPath) + ".jpg");
    }

    /// <summary>
    /// True when <paramref name="jpgPath"/> exists and was made from the current version of
    /// <paramref name="heicPath"/>. Converted files are given the HEIC's modified time, so a HEIC edited or
    /// replaced since then has a different time and is converted again.
    /// </summary>
    public static bool IsUpToDate(string jpgPath, string heicPath)
    {
        try
        {
            return File.Exists(jpgPath) && File.GetLastWriteTimeUtc(jpgPath) == File.GetLastWriteTimeUtc(heicPath);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    /// <summary>
    /// For each HEIC, its up-to-date converted JPG in <paramref name="outputFolder"/> if there is one,
    /// otherwise the HEIC itself. Used by the screen saver, which reads the folder but never converts.
    /// </summary>
    public static IReadOnlyList<string> PreferConverted(IEnumerable<string> heicFiles, string outputFolder) =>
        heicFiles.Select(heic =>
        {
            var jpg = JpgPathFor(heic, outputFolder);
            return IsUpToDate(jpg, heic) ? jpg : heic;
        }).ToList();
}
