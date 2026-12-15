using System.Drawing;
using PhotoWallpaper.Core.Captions;

namespace PhotoWallpaper.Tests;

public class CaptionAreaTests
{
    private static readonly Rectangle Monitor = new(0, 0, 1920, 1200);

    [Fact]
    public void UsesTheWorkAreaWhenTheTaskbarIsUnknown()
    {
        var work = Rectangle.FromLTRB(0, 0, 1920, 1128);
        Assert.Equal(work, CaptionArea.Free(Monitor, work, Rectangle.Empty));
    }

    [Fact]
    public void CutsOffATaskbarTheWorkAreaMissed()
    {
        // At 150% the taskbar is 72 px tall, but a stale work area still allows for the 48 px one.
        var staleWork = Rectangle.FromLTRB(0, 0, 1920, 1152);
        var taskbar = Rectangle.FromLTRB(0, 1128, 1920, 1200);

        Assert.Equal(Rectangle.FromLTRB(0, 0, 1920, 1128), CaptionArea.Free(Monitor, staleWork, taskbar));
    }

    [Fact]
    public void CutsOffAnAutoHidingTaskbar()
    {
        // An auto-hiding taskbar leaves the whole monitor as work area but covers the bottom when it pops up.
        var taskbar = Rectangle.FromLTRB(0, 1128, 1920, 1200);
        Assert.Equal(Rectangle.FromLTRB(0, 0, 1920, 1128), CaptionArea.Free(Monitor, Monitor, taskbar));
    }

    [Theory]
    [InlineData(0, 0, 1920, 72, 0, 72, 1920, 1200)] // top
    [InlineData(0, 0, 90, 1200, 90, 0, 1920, 1200)] // left
    [InlineData(1830, 0, 1920, 1200, 0, 0, 1830, 1200)] // right
    public void CutsOffATaskbarOnAnyEdge(int l, int t, int r, int b, int el, int et, int er, int eb)
    {
        var free = CaptionArea.Free(Monitor, Monitor, Rectangle.FromLTRB(l, t, r, b));
        Assert.Equal(Rectangle.FromLTRB(el, et, er, eb), free);
    }

    [Fact]
    public void IgnoresATaskbarOnAnotherMonitor()
    {
        var second = new Rectangle(1920, 0, 1024, 768);
        var taskbar = Rectangle.FromLTRB(0, 1128, 1920, 1200);
        Assert.Equal(second, CaptionArea.Free(second, second, taskbar));
    }

    [Fact]
    public void KeepsTheMoreCautiousOfWorkAreaAndTaskbar()
    {
        // A docked app bar above the taskbar shrinks the work area further; keep that.
        var work = Rectangle.FromLTRB(0, 0, 1920, 1000);
        var taskbar = Rectangle.FromLTRB(0, 1128, 1920, 1200);
        Assert.Equal(work, CaptionArea.Free(Monitor, work, taskbar));
    }

    [Fact]
    public void FallsBackToTheWholeMonitorWithoutAWorkArea()
    {
        Assert.Equal(Monitor, CaptionArea.Free(Monitor, Rectangle.Empty, Rectangle.Empty));
    }

    [Fact]
    public void IgnoresAnImplausibleTaskbar()
    {
        // Something covering most of the screen isn't a taskbar; don't squeeze the caption into a corner.
        var work = Rectangle.FromLTRB(0, 0, 1920, 1128);
        Assert.Equal(work, CaptionArea.Free(Monitor, work, Rectangle.FromLTRB(0, 300, 1920, 1200)));
    }
}
