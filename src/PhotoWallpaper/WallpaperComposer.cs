using PhotoWallpaper.Core.Captions;
using PhotoWallpaper.Core.Scanning;
using PhotoWallpaper.Core.Settings;
using PhotoWallpaper.Windows;

namespace PhotoWallpaper;

/// <summary>What to hand to Windows: one image per monitor (or one for all), and the position to use.</summary>
internal sealed record ComposedWallpaper(IReadOnlyList<string> Images, WallpaperStyle Style);

/// <summary>
/// Windows can only show an image file, so to put the date and place on the wallpaper the app draws
/// each monitor's picture itself, at that monitor's exact size, and saves it to the cache folder.
/// </summary>
internal sealed class WallpaperComposer
{
    private readonly string _outputDirectory;
    private readonly PhotoCaptionProvider _captions = new();

    // Alternate file names: Windows may not reload a wallpaper whose path hasn't changed.
    private int _generation;

    public WallpaperComposer(string outputDirectory) => _outputDirectory = outputDirectory;

    /// <param name="photos">One photo per monitor (just one for Span or a single monitor).</param>
    /// <param name="monitors">Monitor layout; empty if Windows' per-monitor API isn't available.</param>
    /// <param name="primaryScreen">Used when <paramref name="monitors"/> is empty.</param>
    public ComposedWallpaper Compose(
        IReadOnlyList<string> photos,
        IReadOnlyList<WallpaperMonitor> monitors,
        AppSettings settings,
        Rectangle primaryScreen)
    {
        var style = settings.WallpaperStyle;
        // Windows can't show HEIC (e.g. an iPhone photo straight from OneDrive), so those are always drawn into a JPG.
        if (!settings.ShowDate && !settings.ShowLocation && !photos.Any(PhotoScanner.IsHeic))
        {
            // No text: give Windows the original photos and let it scale them.
            return new ComposedWallpaper(photos, style);
        }

        Directory.CreateDirectory(_outputDirectory);
        var generation = Interlocked.Increment(ref _generation) % 2;
        var screens = monitors.Count > 0 ? monitors.Select(m => m.Bounds).ToList() : new List<Rectangle> { primaryScreen };

        if (style == WallpaperStyle.Span && screens.Count > 1)
        {
            return new ComposedWallpaper(new[] { ComposeSpan(photos[0], screens, settings, generation) }, WallpaperStyle.Span);
        }

        var images = new List<string>();
        for (var i = 0; i < screens.Count && i < Math.Max(photos.Count, 1); i++)
        {
            var bounds = screens[i];
            var output = Path.Combine(_outputDirectory, $"monitor{i + 1}-{generation}.jpg");
            // Keep the text inside the part of the screen the taskbar doesn't cover.
            var textArea = RelativeTo(bounds, WorkAreaOf(bounds));
            Compose(photos[i % photos.Count], bounds.Size, ToLayout(style), textArea, textArea, settings, output);
            images.Add(output);
        }

        // Each image is exactly its monitor's size, so Fill shows it pixel for pixel.
        return new ComposedWallpaper(images, WallpaperStyle.Fill);
    }

    /// <summary>One picture across all monitors: date on the leftmost screen, place on the rightmost.</summary>
    private string ComposeSpan(string photo, IReadOnlyList<Rectangle> screens, AppSettings settings, int generation)
    {
        var all = screens.Aggregate(Rectangle.Union);

        var leftmost = RelativeTo(all, WorkAreaOf(screens.OrderBy(s => s.Left).ThenByDescending(s => s.Bottom).First()));
        var rightmost = RelativeTo(all, WorkAreaOf(screens.OrderByDescending(s => s.Right).ThenByDescending(s => s.Bottom).First()));
        var output = Path.Combine(_outputDirectory, $"span-{generation}.jpg");
        Compose(photo, all.Size, PhotoLayout.Fill, leftmost, rightmost, settings, output);
        return output;
    }

    private void Compose(string photo, Size size, PhotoLayout layout, Rectangle dateArea, Rectangle locationArea, AppSettings settings, string output)
    {
        using var bitmap = PhotoRenderer.Render(photo, size, layout);
        var caption = _captions.GetCaption(photo, settings.ShowDate, settings.ShowLocation);
        using (var graphics = Graphics.FromImage(bitmap))
        {
            CaptionPainter.Draw(graphics, dateArea, locationArea, caption);
        }

        var temp = output + ".tmp";
        PhotoRenderer.SaveJpeg(bitmap, temp);
        File.Move(temp, output, overwrite: true);
    }

    /// <summary>
    /// The part of the monitor at <paramref name="bounds"/> that the taskbar (and any docked app bar)
    /// leaves free, so the caption sits above the taskbar instead of under it. The app is per-monitor
    /// DPI aware, so these are physical pixels like the monitor rectangles. Falls back to the whole monitor.
    /// </summary>
    private static Rectangle WorkAreaOf(Rectangle bounds)
    {
        try
        {
            var screen = Screen.AllScreens.FirstOrDefault(s => s.Bounds == bounds) ?? Screen.FromRectangle(bounds);
            var work = Rectangle.Intersect(screen.WorkingArea, bounds);
            return work.Width > 0 && work.Height > 0 ? work : bounds;
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Could not read the work area: {ex.Message}");
            return bounds;
        }
    }

    /// <summary>
    /// Each monitor's size and taskbar-free area right now. When this changes (the taskbar moved, was
    /// resized or set to auto-hide, or a monitor changed) the captions need drawing again.
    /// </summary>
    public static IReadOnlyList<Rectangle> CurrentScreenLayout()
    {
        try
        {
            return Screen.AllScreens.SelectMany(s => new[] { s.Bounds, s.WorkingArea }).ToList();
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Could not read the screen layout: {ex.Message}");
            return Array.Empty<Rectangle>();
        }
    }

    private static Rectangle RelativeTo(Rectangle origin, Rectangle r) => r with { X = r.X - origin.X, Y = r.Y - origin.Y };

    private static PhotoLayout ToLayout(WallpaperStyle style) => style switch
    {
        WallpaperStyle.Fit => PhotoLayout.Fit,
        WallpaperStyle.Stretch => PhotoLayout.Stretch,
        WallpaperStyle.Center => PhotoLayout.Center,
        WallpaperStyle.Tile => PhotoLayout.Tile,
        _ => PhotoLayout.Fill,
    };
}
