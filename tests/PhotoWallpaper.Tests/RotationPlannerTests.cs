using PhotoWallpaper.Core.OneDrive;
using PhotoWallpaper.Core.Rotation;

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
}
