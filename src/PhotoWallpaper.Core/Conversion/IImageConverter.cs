namespace PhotoWallpaper.Core.Conversion;

/// <summary>Converts one image file to a JPEG.</summary>
public interface IImageConverter
{
    /// <summary>Reads <paramref name="sourcePath"/> and writes a JPEG to <paramref name="destinationPath"/>.</summary>
    void ConvertToJpeg(string sourcePath, string destinationPath, int quality);
}
