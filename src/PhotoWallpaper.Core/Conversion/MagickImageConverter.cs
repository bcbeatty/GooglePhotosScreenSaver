using ImageMagick;

namespace PhotoWallpaper.Core.Conversion;

/// <summary>
/// Converts images with ImageMagick (Magick.NET). Its bundled libheif decodes HEIC without
/// needing the optional Windows "HEIF Image Extensions" codecs to be installed.
/// </summary>
public sealed class MagickImageConverter : IImageConverter
{
    public void ConvertToJpeg(string sourcePath, string destinationPath, int quality)
    {
        using var image = new MagickImage(sourcePath);

        // libheif already applies the HEIF container's rotation/mirroring while decoding, so the pixels
        // are upright. iPhone files also carry an EXIF orientation tag, which would be copied into the
        // JPG and make viewers rotate it a second time, so mark the output as "already upright".
        image.Orientation = Orientation.TopLeft;
        var exif = image.GetExifProfile();
        if (exif != null)
        {
            exif.SetValue(ExifTag.Orientation, (ushort)1);
            image.SetProfile(exif);
        }

        image.Format = MagickFormat.Jpeg;
        image.Quality = (uint)Math.Clamp(quality, 1, 100);

        // Format is set explicitly, so the destination's extension doesn't matter (temp files are fine).
        image.Write(destinationPath, MagickFormat.Jpeg);
    }
}
