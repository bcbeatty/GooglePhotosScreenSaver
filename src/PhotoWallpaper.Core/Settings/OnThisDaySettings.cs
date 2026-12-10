using System.Text.Json.Serialization;

namespace PhotoWallpaper.Core.Settings;

/// <summary>
/// "On this day": photos taken around today's date (in any year) come up more often. A photo matches when its
/// month and day fall between <see cref="DaysBefore"/> days before today and <see cref="DaysAfter"/> days after,
/// and <see cref="Percent"/> of the photos shown are picked from the matches. Used by the wallpaper and the
/// screen saver.
/// </summary>
public sealed class OnThisDaySettings
{
    public const int MaximumDays = 60;

    public bool Enabled { get; set; } = true;

    /// <summary>How many days before today's date still count, e.g. 3 makes Dec 7 match on Dec 10.</summary>
    public int DaysBefore { get; set; } = 3;

    /// <summary>How many days after today's date count, e.g. 7 makes Dec 17 match on Dec 10.</summary>
    public int DaysAfter { get; set; } = 7;

    /// <summary>Share of the photos shown that are taken from the matches, 0-100.</summary>
    public int Percent { get; set; } = 80;

    [JsonIgnore]
    public int DaysBeforeClamped => Math.Clamp(DaysBefore, 0, MaximumDays);

    [JsonIgnore]
    public int DaysAfterClamped => Math.Clamp(DaysAfter, 0, MaximumDays);

    [JsonIgnore]
    public int PercentClamped => Math.Clamp(Percent, 0, 100);

    /// <summary>True when the feature changes anything: turned on, with a share above 0.</summary>
    [JsonIgnore]
    public bool IsActive => Enabled && PercentClamped > 0;
}
