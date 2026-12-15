using System.Drawing;

namespace PhotoWallpaper.Core.Captions;

/// <summary>Works out which part of a monitor the caption can use without the taskbar covering it.</summary>
public static class CaptionArea
{
    /// <summary>
    /// The part of the monitor at <paramref name="bounds"/> that is free for the caption: its work area,
    /// with the taskbar cut off as well when it sits along one of this monitor's edges. Windows can report
    /// a work area that is stale or too large (after a display scale change, or with an auto-hiding
    /// taskbar), so the taskbar's own rectangle is checked too. All values are physical pixels.
    /// </summary>
    /// <param name="bounds">The whole monitor.</param>
    /// <param name="workArea">The monitor's work area as Windows reports it; empty if unknown.</param>
    /// <param name="taskbar">The taskbar's rectangle; empty if unknown.</param>
    public static Rectangle Free(Rectangle bounds, Rectangle workArea, Rectangle taskbar)
    {
        var reported = Rectangle.Intersect(workArea, bounds);
        if (reported.Width <= 0 || reported.Height <= 0) reported = bounds;

        var bar = Rectangle.Intersect(taskbar, bounds);
        if (bar.Width <= 0 || bar.Height <= 0) return reported;

        var free = reported;

        // A taskbar runs along a whole edge: cut the side of the free area it overlaps.
        var horizontal = bar.Width >= bar.Height;
        if (horizontal && bar.Bottom >= bounds.Bottom) free = Rectangle.FromLTRB(free.Left, free.Top, free.Right, Math.Min(free.Bottom, bar.Top));
        else if (horizontal && bar.Top <= bounds.Top) free = Rectangle.FromLTRB(free.Left, Math.Max(free.Top, bar.Bottom), free.Right, free.Bottom);
        else if (!horizontal && bar.Left <= bounds.Left) free = Rectangle.FromLTRB(Math.Max(free.Left, bar.Right), free.Top, free.Right, free.Bottom);
        else if (!horizontal && bar.Right >= bounds.Right) free = Rectangle.FromLTRB(free.Left, free.Top, Math.Min(free.Right, bar.Left), free.Bottom);

        // Never let a strange rectangle leave nothing to draw in.
        return free.Width > bounds.Width / 2 && free.Height > bounds.Height / 2 ? free : reported;
    }
}
