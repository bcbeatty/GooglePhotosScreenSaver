using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using ImageMagick;
using PhotoWallpaper.Core.Scanning;
using PhotoWallpaper.Core.Settings;

namespace PhotoWallpaper.ScreenSaver;

/// <summary>Loads a photo and draws it at exactly the monitor's size, so painting is just a copy.</summary>
internal static class PhotoRenderer
{
    private const int ExifOrientationId = 0x0112;

    public static Bitmap Render(string path, Size target, ScreenSaverFit fit)
    {
        if (target.Width <= 0 || target.Height <= 0) throw new ArgumentException("Window has no size.");

        using var stream = OpenAsGdiStream(path);
        using var source = Image.FromStream(stream, useEmbeddedColorManagement: false, validateImageData: false);
        ApplyExifOrientation(source);

        var scale = fit == ScreenSaverFit.Fill
            ? Math.Max((double)target.Width / source.Width, (double)target.Height / source.Height)
            : Math.Min((double)target.Width / source.Width, (double)target.Height / source.Height);
        var width = (float)(source.Width * scale);
        var height = (float)(source.Height * scale);
        var destination = new RectangleF((target.Width - width) / 2, (target.Height - height) / 2, width, height);

        var bitmap = new Bitmap(target.Width, target.Height, PixelFormat.Format32bppPArgb);
        using var graphics = Graphics.FromImage(bitmap);
        graphics.Clear(Color.Black);
        graphics.InterpolationMode = InterpolationMode.HighQualityBicubic;
        graphics.PixelOffsetMode = PixelOffsetMode.HighQuality;
        graphics.CompositingQuality = CompositingQuality.HighQuality;
        graphics.DrawImage(source, destination);
        return bitmap;
    }

    /// <summary>
    /// Reads the file into memory (so it isn't kept locked). HEIC/HEIF, which GDI+ can't read,
    /// is decoded with ImageMagick and handed over as a lossless PNG, without writing any file.
    /// </summary>
    private static MemoryStream OpenAsGdiStream(string path)
    {
        if (!PhotoScanner.IsHeic(path)) return new MemoryStream(File.ReadAllBytes(path));

        using var image = new MagickImage(path);

        // libheif already applied the rotation; stop GDI+ applying the EXIF tag again.
        image.RemoveProfile("exif");
        var stream = new MemoryStream();
        image.Write(stream, MagickFormat.Png);
        stream.Position = 0;
        return stream;
    }

    /// <summary>Cameras and phones store "rotate me" in EXIF instead of rotating the pixels.</summary>
    private static void ApplyExifOrientation(Image image)
    {
        if (!image.PropertyIdList.Contains(ExifOrientationId)) return;
        var value = image.GetPropertyItem(ExifOrientationId)?.Value;
        if (value is not { Length: > 0 }) return;

        // GDI+ hands property values over in machine (little-endian) order.
        var orientation = value.Length >= 2 ? BitConverter.ToUInt16(value, 0) : value[0];
        var flip = orientation switch
        {
            2 => RotateFlipType.RotateNoneFlipX,
            3 => RotateFlipType.Rotate180FlipNone,
            4 => RotateFlipType.Rotate180FlipX,
            5 => RotateFlipType.Rotate90FlipX,
            6 => RotateFlipType.Rotate90FlipNone,
            7 => RotateFlipType.Rotate270FlipX,
            8 => RotateFlipType.Rotate270FlipNone,
            _ => RotateFlipType.RotateNoneFlipNone,
        };
        if (flip != RotateFlipType.RotateNoneFlipNone) image.RotateFlip(flip);
    }
}
