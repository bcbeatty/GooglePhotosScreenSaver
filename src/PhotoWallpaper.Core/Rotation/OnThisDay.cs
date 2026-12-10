using PhotoWallpaper.Core.Captions;
using PhotoWallpaper.Core.OneDrive;
using PhotoWallpaper.Core.Settings;

namespace PhotoWallpaper.Core.Rotation;

/// <summary>Which photos were taken "on this day": around today's month and day, in any year.</summary>
public static class OnThisDay
{
    /// <summary>
    /// True when the month and day of <paramref name="taken"/> fall from <paramref name="daysBefore"/> days before
    /// <paramref name="today"/> to <paramref name="daysAfter"/> days after it, in any year (this one included).
    /// The window can cross New Year: on Jan 1 with 3 days before, Dec 29 matches. A Feb 29 photo counts as Feb 28
    /// in other years.
    /// </summary>
    public static bool IsInWindow(DateTime taken, DateTime today, int daysBefore, int daysAfter)
    {
        var day = today.Date;
        for (var year = day.Year - 1; year <= day.Year + 1; year++)
        {
            var offset = (Anniversary(taken, year) - day).Days;
            if (offset >= -daysBefore && offset <= daysAfter) return true;
        }

        return false;
    }

    /// <summary>The photos that match today's window. Photos with no known date never match.</summary>
    public static List<string> Find(IEnumerable<string> photos, Func<string, DateTime?> dateOf, DateTime today, OnThisDaySettings settings)
    {
        var matches = new List<string>();
        if (!settings.IsActive) return matches;
        foreach (var photo in photos)
        {
            var taken = dateOf(photo);
            if (taken.HasValue && IsInWindow(taken.Value, today, settings.DaysBeforeClamped, settings.DaysAfterClamped))
            {
                matches.Add(photo);
            }
        }

        return matches;
    }

    /// <summary>
    /// When each photo in the rotation was taken: a local photo's EXIF date from <paramref name="localDates"/>, or
    /// the date OneDrive reports for a OneDrive photo. That date is the camera's local time (Graph marks it UTC),
    /// so its date part is used as it is.
    /// </summary>
    public static Func<string, DateTime?> DateSource(PhotoDateIndex localDates, OneDriveService oneDrive) =>
        photo => OneDrivePhotoKey.IsOneDrive(photo) ? oneDrive.Find(photo)?.TakenAt?.DateTime : localDates.TakenOf(photo);

    /// <summary>"Dec 7 – Dec 17" for today's window, for the settings window.</summary>
    public static string DescribeWindow(DateTime today, int daysBefore, int daysAfter)
    {
        var from = today.Date.AddDays(-Math.Clamp(daysBefore, 0, OnThisDaySettings.MaximumDays));
        var to = today.Date.AddDays(Math.Clamp(daysAfter, 0, OnThisDaySettings.MaximumDays));
        return from == to ? from.ToString("MMM d") : $"{from:MMM d} – {to:MMM d}";
    }

    private static DateTime Anniversary(DateTime taken, int year)
    {
        var dayOfMonth = Math.Min(taken.Day, DateTime.DaysInMonth(year, taken.Month));
        return new DateTime(year, taken.Month, dayOfMonth);
    }
}
