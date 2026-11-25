using GooglePhotosWallpaper.Core.Rotation;

namespace GooglePhotosWallpaper.Tests;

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
}
