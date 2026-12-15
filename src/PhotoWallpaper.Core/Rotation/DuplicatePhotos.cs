using System.Text.RegularExpressions;
using PhotoWallpaper.Core.Captions;
using PhotoWallpaper.Core.OneDrive;
using PhotoWallpaper.Core.Scanning;

namespace PhotoWallpaper.Core.Rotation;

/// <summary>What is known about a photo for telling copies apart, without opening it.</summary>
/// <param name="Name">The file name, e.g. "IMG_0001.jpg".</param>
/// <param name="Size">The file size in bytes, when known.</param>
/// <param name="Taken">When the camera took it, when known.</param>
public sealed record PhotoIdentity(string Name, long? Size, DateTime? Taken);

/// <summary>
/// Finds copies of the same photo kept in more than one place: in two folders, on this PC and in OneDrive, or as
/// "IMG_0001 (1).jpg" next to "IMG_0001.jpg". Two photos are the same when their names match, ignoring the
/// extension and a copy marker such as " (1)" or " - Copy", and either
/// <list type="bullet">
/// <item>both have a date taken and the dates are equal to the second (so a JPG converted from a HEIC matches its HEIC), or</item>
/// <item>a date is missing on either side, but both are the same format and the same size.</item>
/// </list>
/// Camera names repeat every 10,000 shots, so a matching name alone is never enough.
/// </summary>
public static partial class DuplicatePhotos
{
    /// <summary>
    /// The photos with every later copy left out, in their original order. Of each set of copies the one kept is
    /// a local file before a OneDrive one (no download needed), then a non-HEIC file before a HEIC one, then the
    /// first in the list. Photos with no identity are always kept.
    /// </summary>
    public static List<string> Remove(IReadOnlyList<string> photos, Func<string, PhotoIdentity?> identityOf)
    {
        var preferred = photos
            .Select((photo, index) => (photo, index))
            .OrderBy(p => OneDrivePhotoKey.IsOneDrive(p.photo) ? 1 : 0)
            .ThenBy(p => PhotoScanner.IsHeic(OneDrivePhotoKey.FileNameOf(p.photo)) ? 1 : 0)
            .ThenBy(p => p.index);

        var kept = new Dictionary<string, List<PhotoIdentity>>(StringComparer.Ordinal);
        var dropped = new HashSet<int>();
        foreach (var (photo, index) in preferred)
        {
            var identity = identityOf(photo);
            if (identity == null) continue;

            var stem = Stem(identity.Name);
            if (!kept.TryGetValue(stem, out var same))
            {
                kept[stem] = same = new List<PhotoIdentity>();
            }

            if (same.Any(other => AreCopies(identity, other))) dropped.Add(index);
            else same.Add(identity);
        }

        if (dropped.Count == 0) return photos.ToList();
        return photos.Where((_, index) => !dropped.Contains(index)).ToList();
    }

    /// <summary>True when <paramref name="a"/> and <paramref name="b"/> are copies of the same photo (see the class).</summary>
    public static bool AreCopies(PhotoIdentity a, PhotoIdentity b)
    {
        if (!string.Equals(Stem(a.Name), Stem(b.Name), StringComparison.Ordinal)) return false;
        if (a.Taken.HasValue && b.Taken.HasValue) return TruncateToSecond(a.Taken.Value) == TruncateToSecond(b.Taken.Value);
        return a.Size.HasValue && a.Size == b.Size &&
               string.Equals(Path.GetExtension(a.Name), Path.GetExtension(b.Name), StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>"img_0001" for "IMG_0001 (2).JPG", "IMG_0001 - Copy.jpg" or "IMG_0001 - Copy (3).jpeg".</summary>
    public static string Stem(string name)
    {
        var stem = Path.GetFileNameWithoutExtension(name).Trim();
        string previous;
        do
        {
            previous = stem;
            stem = CopyMarker().Replace(stem, "").TrimEnd();
        }
        while (stem.Length > 0 && stem != previous);

        return (stem.Length > 0 ? stem : previous).ToLowerInvariant();
    }

    /// <summary>
    /// What the wallpaper app and the screen saver know about each photo: a local photo's size and EXIF date from
    /// <paramref name="localDates"/> (nothing until its date has been read), or OneDrive's name, size and date taken.
    /// </summary>
    public static Func<string, PhotoIdentity?> IdentitySource(PhotoDateIndex localDates, OneDriveService oneDrive) =>
        photo =>
        {
            if (OneDrivePhotoKey.IsOneDrive(photo))
            {
                var item = oneDrive.Find(photo);
                return item == null ? null : new PhotoIdentity(item.Name, item.Size, item.TakenAt?.DateTime);
            }

            var entry = localDates.EntryOf(photo);
            return entry == null ? null : new PhotoIdentity(Path.GetFileName(photo), entry.Size, entry.Taken);
        };

    private static DateTime TruncateToSecond(DateTime value) => new(value.Ticks - value.Ticks % TimeSpan.TicksPerSecond);

    [GeneratedRegex(@"(\s*\(\d+\)|\s+-\s+copy)$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex CopyMarker();
}
