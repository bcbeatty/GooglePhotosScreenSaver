using PhotoWallpaper.Core.OneDrive;
using PhotoWallpaper.Core.Rotation;
using PhotoWallpaper.Core.Settings;

namespace PhotoWallpaper.Tests;

public class RotationPlannerTests
{
    private static readonly string[] Files = { "a.jpg", "b.jpg", "c.jpg", "d.jpg" };

    [Fact]
    public void Empty_set_returns_null()
    {
        var planner = new RotationPlanner();
        planner.SetFiles(Array.Empty<string>(), shuffle: true);
        Assert.Null(planner.Next());
    }

    [Fact]
    public void Sequential_mode_cycles_in_order()
    {
        var planner = new RotationPlanner();
        planner.SetFiles(Files, shuffle: false);
        var shown = Enumerable.Range(0, 6).Select(_ => planner.Next()).ToArray();
        Assert.Equal(new[] { "a.jpg", "b.jpg", "c.jpg", "d.jpg", "a.jpg", "b.jpg" }, shown);
    }

    [Fact]
    public void Shuffle_shows_every_photo_once_per_cycle()
    {
        var planner = new RotationPlanner(new Random(42));
        planner.SetFiles(Files, shuffle: true);
        for (var cycle = 0; cycle < 5; cycle++)
        {
            var shown = Enumerable.Range(0, Files.Length).Select(_ => planner.Next()!).ToArray();
            Assert.Equal(Files.OrderBy(f => f), shown.OrderBy(f => f));
        }
    }

    [Fact]
    public void Shuffle_never_repeats_across_cycle_boundary()
    {
        for (var seed = 0; seed < 200; seed++)
        {
            var planner = new RotationPlanner(new Random(seed));
            planner.SetFiles(Files, shuffle: true);
            string? previous = null;
            for (var i = 0; i < Files.Length * 4; i++)
            {
                var next = planner.Next();
                Assert.NotEqual(previous, next);
                previous = next;
            }
        }
    }

    [Fact]
    public void Same_file_set_does_not_restart_cycle()
    {
        var planner = new RotationPlanner();
        planner.SetFiles(Files, shuffle: false);
        planner.Next();
        planner.Next();
        planner.SetFiles(Files.ToList(), shuffle: false);
        Assert.Equal("c.jpg", planner.Next());
    }

    [Fact]
    public void Changed_set_continues_after_current_photo()
    {
        var planner = new RotationPlanner();
        planner.SetFiles(Files, shuffle: false);
        planner.Next(); // a
        planner.Next(); // b
        planner.SetFiles(new[] { "a.jpg", "b.jpg", "e.jpg" }, shuffle: false);
        Assert.Equal("e.jpg", planner.Next());
    }

    private static readonly string[] Local = { "a.jpg", "b.jpg", "c.jpg", "d.jpg", "e.jpg" };

    private static readonly string[] Cloud =
    {
        OneDrivePhotoKey.Create("drive", "1", "x.jpg"),
        OneDrivePhotoKey.Create("drive", "2", "y.jpg"),
    };

    private static string[] Mixed => Local.Concat(Cloud).ToArray();

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Alternating_takes_turns_between_local_and_OneDrive(bool shuffle)
    {
        var planner = new RotationPlanner(new Random(7));
        planner.SetFiles(Mixed, shuffle, alternateSources: true);

        var shown = Enumerable.Range(0, 20).Select(_ => planner.Next()!).ToArray();

        for (var i = 0; i < shown.Length; i++)
        {
            Assert.Equal(i % 2 == 1, OneDrivePhotoKey.IsOneDrive(shown[i]));
        }

        // Each source still cycles through all of its own photos.
        Assert.Equal(Local.OrderBy(f => f), shown.Where((_, i) => i % 2 == 0).Take(Local.Length).OrderBy(f => f));
        Assert.Equal(Cloud.OrderBy(f => f), shown.Where((_, i) => i % 2 == 1).Take(Cloud.Length).OrderBy(f => f));
    }

    [Fact]
    public void Alternating_in_order_keeps_each_source_in_order()
    {
        var planner = new RotationPlanner();
        planner.SetFiles(Mixed, shuffle: false, alternateSources: true);
        var shown = Enumerable.Range(0, 6).Select(_ => planner.Next()).ToArray();
        Assert.Equal(new[] { "a.jpg", Cloud[0], "b.jpg", Cloud[1], "c.jpg", Cloud[0] }, shown);
    }

    [Fact]
    public void Alternating_with_one_source_behaves_as_before()
    {
        var planner = new RotationPlanner();
        planner.SetFiles(Files, shuffle: false, alternateSources: true);
        var shown = Enumerable.Range(0, 5).Select(_ => planner.Next()).ToArray();
        Assert.Equal(new[] { "a.jpg", "b.jpg", "c.jpg", "d.jpg", "a.jpg" }, shown);
    }

    [Fact]
    public void Without_alternating_sources_share_one_cycle()
    {
        var planner = new RotationPlanner();
        planner.SetFiles(Mixed, shuffle: false);
        var shown = Enumerable.Range(0, Mixed.Length).Select(_ => planner.Next()).ToArray();
        Assert.Equal(Mixed, shown);
    }

    [Fact]
    public void Alternating_continues_with_the_other_source_after_a_rescan()
    {
        var planner = new RotationPlanner();
        planner.SetFiles(Mixed, shuffle: false, alternateSources: true);
        planner.Next(); // a.jpg (local)

        planner.SetFiles(Mixed.Append("f.jpg").ToArray(), shuffle: false, alternateSources: true);
        Assert.True(OneDrivePhotoKey.IsOneDrive(planner.Next()));
    }

    [Fact]
    public void Alternating_batch_gives_distinct_photos_from_both_sources()
    {
        var planner = new RotationPlanner(new Random(3));
        planner.SetFiles(Mixed, shuffle: true, alternateSources: true);
        for (var round = 0; round < 10; round++)
        {
            var batch = planner.NextBatch(3);
            Assert.Equal(3, batch.Distinct(StringComparer.OrdinalIgnoreCase).Count());
        }
    }

    // ---------------------------------------------------------------- on this day

    private static readonly DateTime Today = new(2026, 12, 10);

    /// <summary>Twenty photos, two of them taken around Dec 10 in earlier years.</summary>
    private static (string[] Files, Dictionary<string, DateTime?> Dates) OnThisDayLibrary()
    {
        var files = Enumerable.Range(0, 20).Select(i => $"p{i:00}.jpg").ToArray();
        var dates = files.ToDictionary(f => f, _ => (DateTime?)new DateTime(2020, 6, 1));
        dates["p03.jpg"] = new DateTime(2018, 12, 8);
        dates["p11.jpg"] = new DateTime(2022, 12, 15);
        dates["p15.jpg"] = null;
        return (files, dates);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void On_this_day_photos_are_shown_once_a_day(bool shuffle)
    {
        var (files, dates) = OnThisDayLibrary();
        var today = Today;
        var planner = new RotationPlanner(new Random(7), () => today);
        planner.UseOnThisDay(p => dates[p], () => new OnThisDaySettings { Percent = 80 });
        planner.SetFiles(files, shuffle);
        Assert.Equal(2, planner.FeaturedCount);

        // A day's worth of picks: each match once, and every other photo evenly, once per cycle.
        var shown = Enumerable.Range(0, 18 * 20).Select(_ => planner.Next()!).ToList();
        Assert.Equal(1, shown.Count(p => p == "p03.jpg"));
        Assert.Equal(1, shown.Count(p => p == "p11.jpg"));
        Assert.All(shown.Where(p => p is not ("p03.jpg" or "p11.jpg")).GroupBy(p => p), g => Assert.InRange(g.Count(), 19, 21));

        // A new day shows them again, once.
        today = Today.AddDays(1);
        shown = Enumerable.Range(0, 100).Select(_ => planner.Next()!).ToList();
        Assert.Equal(1, shown.Count(p => p == "p03.jpg"));
        Assert.Equal(1, shown.Count(p => p == "p11.jpg"));
    }

    [Fact]
    public void On_this_day_photos_come_first_and_are_not_shown_again_after_a_rescan()
    {
        var (files, dates) = OnThisDayLibrary();
        var planner = new RotationPlanner(new Random(1), () => Today);
        planner.UseOnThisDay(p => dates.GetValueOrDefault(p), () => new OnThisDaySettings { Percent = 100 });
        planner.SetFiles(files, shuffle: true);

        Assert.Equal(new[] { "p03.jpg", "p11.jpg" }, new[] { planner.Next()!, planner.Next()! }.OrderBy(p => p));

        // A rescan that finds a new photo, and more dates becoming known, start new cycles; neither repeats them.
        planner.SetFiles(files.Append("p20.jpg").ToArray(), shuffle: true);
        planner.RefreshPhotoDates();
        Assert.DoesNotContain(Enumerable.Range(0, 100).Select(_ => planner.Next()), p => p is "p03.jpg" or "p11.jpg");
    }

    [Fact]
    public void On_this_day_follows_the_settings_and_can_be_turned_off()
    {
        var (files, dates) = OnThisDayLibrary();
        var settings = new OnThisDaySettings { Percent = 100 };
        var planner = new RotationPlanner(new Random(1), () => Today);
        planner.UseOnThisDay(p => dates[p], () => settings);
        planner.SetFiles(files, shuffle: true);

        Assert.All(Enumerable.Range(0, 2).Select(_ => planner.Next()), p => Assert.Contains(p, new[] { "p03.jpg", "p11.jpg" }));

        settings.Enabled = false;
        Assert.Equal(0, planner.FeaturedCount);
        Assert.Equal(files.Length, Enumerable.Range(0, files.Length).Select(_ => planner.Next()).Distinct().Count());
    }

    [Fact]
    public void On_this_day_moves_with_the_date_and_new_dates()
    {
        var (files, dates) = OnThisDayLibrary();
        var today = Today;
        var planner = new RotationPlanner(new Random(3), () => today);
        planner.UseOnThisDay(p => dates[p], () => new OnThisDaySettings());
        planner.SetFiles(files, shuffle: false);
        Assert.Equal(2, planner.FeaturedCount);

        today = new DateTime(2027, 6, 1);
        Assert.Equal(17, planner.FeaturedCount);   // every June 1 photo; the two December ones and the undated one don't

        today = Today;
        Assert.Equal(2, planner.FeaturedCount);
        dates["p15.jpg"] = new DateTime(2011, 12, 10);
        Assert.Equal(2, planner.FeaturedCount);    // not until the dates are refreshed
        planner.RefreshPhotoDates();
        Assert.Equal(3, planner.FeaturedCount);
    }

    [Fact]
    public void On_this_day_with_fewer_matches_than_monitors_still_fills_every_monitor()
    {
        var (files, dates) = OnThisDayLibrary();
        for (var seed = 0; seed < 50; seed++)
        {
            var planner = new RotationPlanner(new Random(seed), () => Today);
            planner.UseOnThisDay(p => dates[p], () => new OnThisDaySettings { Percent = 100 });
            planner.SetFiles(files, shuffle: true);
            var batch = planner.NextBatch(3);
            Assert.Equal(3, batch.Distinct(StringComparer.OrdinalIgnoreCase).Count());
        }
    }

    [Fact]
    public void Without_matches_the_rotation_is_unchanged()
    {
        var planner = new RotationPlanner(new Random(5), () => Today);
        planner.UseOnThisDay(_ => new DateTime(2020, 6, 1), () => new OnThisDaySettings());
        planner.SetFiles(Files, shuffle: false);
        Assert.Equal(0, planner.FeaturedCount);
        Assert.Equal(new[] { "a.jpg", "b.jpg", "c.jpg", "d.jpg", "a.jpg" }, Enumerable.Range(0, 5).Select(_ => planner.Next()).ToArray());
    }
}
