using PhotoWallpaper.Core.Captions;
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
        if (!settings.ShowDate && !settings.ShowLocation)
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
            var size = screens[i].Size;
            var output = Path.Combine(_outputDirectory, $"monitor{i + 1}-{generation}.jpg");
            Compose(photos[i % photos.Count], size, ToLayout(style), new Rectangle(Point.Empty, size), new Rectangle(Point.Empty, size), settings, output);
            images.Add(output);
        }

        // Each image is exactly its monitor's size, so Fill shows it pixel for pixel.
        return new ComposedWallpaper(images, WallpaperStyle.Fill);
    }

    /// <summary>One picture across all monitors: date on the leftmost screen, place on the rightmost.</summary>
    private string ComposeSpan(string photo, IReadOnlyList<Rectangle> screens, AppSettings settings, int generation)
    {
        var all = screens.Aggregate(Rectangle.Union);
        Rectangle Relative(Rectangle r) => r with { X = r.X - all.X, Y = r.Y - all.Y };

        var leftmost = Relative(screens.OrderBy(s => s.Left).ThenByDescending(s => s.Bottom).First());
        var rightmost = Relative(screens.OrderByDescending(s => s.Right).ThenByDescending(s => s.Bottom).First());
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

    private static PhotoLayout ToLayout(WallpaperStyle style) => style switch
    {
        WallpaperStyle.Fit => PhotoLayout.Fit,
        WallpaperStyle.Stretch => PhotoLayout.Stretch,
        WallpaperStyle.Center => PhotoLayout.Center,
        WallpaperStyle.Tile => PhotoLayout.Tile,
        _ => PhotoLayout.Fill,
    };
}
