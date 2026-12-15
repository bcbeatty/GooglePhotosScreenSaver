using System.Globalization;
using PhotoWallpaper.Core;

namespace PhotoWallpaper.Tests;

public class BuildInfoTests
{
    [Fact]
    public void Parses_version_commit_and_build_date()
    {
        var info = BuildInfo.Parse("0.8.0+0cf5462cd1402f9b25af3c0c57b2a570bd0fc9f3", "2026-12-15T19:05:00.0000000Z");
        Assert.Equal("0.8.0", info.Version);
        Assert.Equal("0cf5462", info.Commit);
        Assert.Equal(new DateTime(2026, 12, 15, 19, 5, 0, DateTimeKind.Utc), info.Built);
        Assert.Equal(DateTimeKind.Utc, info.Built!.Value.Kind);
    }

    [Fact]
    public void Missing_parts_are_unknown()
    {
        var info = BuildInfo.Parse("0.8.0", null);
        Assert.Null(info.Commit);
        Assert.Null(info.Built);
        Assert.Equal("unknown", info.BuiltText());
        Assert.Null(BuildInfo.Parse("0.8.0+", "not a date").Built);
    }

    [Fact]
    public void Build_date_is_shown_in_local_time()
    {
        var info = BuildInfo.Parse("0.8.0", "2026-12-15T19:05:00Z");
        var central = TimeZoneInfo.CreateCustomTimeZone("Test Central", TimeSpan.FromHours(-6), "Test Central", "Test Central");
        Assert.Equal("December 15, 2026, 1:05 PM", info.BuiltText(central, CultureInfo.GetCultureInfo("en-US")));
    }

    [Fact]
    public void Every_assembly_carries_its_version_and_build_date()
    {
        var info = BuildInfo.From(typeof(BuildInfo).Assembly);
        Assert.Matches(@"^\d+\.\d+\.\d+$", info.Version);
        Assert.NotNull(info.Built);
        Assert.InRange(info.Built!.Value, DateTime.UtcNow.AddDays(-30), DateTime.UtcNow.AddMinutes(5));
    }
}
