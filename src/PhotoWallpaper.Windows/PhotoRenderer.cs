using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using ImageMagick;
using PhotoWallpaper.Core.Scanning;

namespace PhotoWallpaper.Windows;

/// <summary>How a photo is placed on a screen-sized canvas.</summary>
public enum PhotoLayout
{
    /// <summary>Whole photo visible, black bars where the shapes differ.</summary>
    Fit,

    /// <summary>Covers the canvas, cropping the edges.</summary>
    Fill,

    /// <summary>Stretched to the canvas, ignoring the aspect ratio.</summary>
    Stretch,

    /// <summary>Actual size, centred (cropped if larger than the canvas).</summary>
    Center,

    /// <summary>Actual size, repeated from the top-left corner.</summary>
    Tile,
}

/// <summary>Loads a photo and draws it onto a canvas of exactly the screen's size.</summary>
public static class PhotoRenderer
{
    private const int ExifOrientationId = 0x0112;

    public static Bitmap Render(string path, Size target, PhotoLayout layout)
    {
        if (target.Width <= 0 || target.Height <= 0) throw new ArgumentException("Canvas has no size.", nameof(target));

        using var stream = OpenAsGdiStream(path);
        using var source = Image.FromStream(stream, useEmbeddedColorManagement: false, validateImageData: false);
        ApplyExifOrientation(source);

        var bitmap = new Bitmap(target.Width, target.Height, PixelFormat.Format32bppPArgb);
        using var graphics = Graphics.FromImage(bitmap);
        graphics.Clear(Color.Black);
        graphics.InterpolationMode = InterpolationMode.HighQualityBicubic;
        graphics.PixelOffsetMode = PixelOffsetMode.HighQuality;
        graphics.CompositingQuality = CompositingQuality.HighQuality;

        if (layout == PhotoLayout.Tile)
        {
            for (var y = 0; y < target.Height; y += source.Height)
            {
                for (var x = 0; x < target.Width; x += source.Width)
                {
                    graphics.DrawImage(source, new Rectangle(x, y, source.Width, source.Height));
                }
            }
        }
        else
        {
            graphics.DrawImage(source, Place(source.Size, target, layout));
        }

        return bitmap;
    }

    /// <summary>Where the photo goes on the canvas for a given layout.</summary>
    public static RectangleF Place(Size photo, Size canvas, PhotoLayout layout)
    {
        double scale = layout switch
        {
            PhotoLayout.Fill => Math.Max((double)canvas.Width / photo.Width, (double)canvas.Height / photo.Height),
            PhotoLayout.Fit => Math.Min((double)canvas.Width / photo.Width, (double)canvas.Height / photo.Height),
            _ => 1,
        };

        if (layout == PhotoLayout.Stretch) return new RectangleF(0, 0, canvas.Width, canvas.Height);

        var width = (float)(photo.Width * scale);
        var height = (float)(photo.Height * scale);
        return new RectangleF((canvas.Width - width) / 2, (canvas.Height - height) / 2, width, height);
    }

    /// <summary>Saves a rendered canvas as a high-quality JPEG.</summary>
    public static void SaveJpeg(Bitmap bitmap, string path, long quality = 95)
    {
        var codec = ImageCodecInfo.GetImageEncoders().First(c => c.FormatID == ImageFormat.Jpeg.Guid);
        using var parameters = new EncoderParameters(1);
        parameters.Param[0] = new EncoderParameter(Encoder.Quality, quality);
        bitmap.Save(path, codec, parameters);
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
