using System.ComponentModel;
using System.Runtime.InteropServices;
using GooglePhotosWallpaper.Core.Settings;
using Microsoft.Win32;

namespace GooglePhotosWallpaper;

/// <summary>Sets the Windows desktop background.</summary>
internal static class WallpaperSetter
{
    private const int SpiSetDeskWallpaper = 0x0014;
    private const int SpifUpdateIniFile = 0x01;
    private const int SpifSendWinIniChange = 0x02;

    public static void Apply(string imagePath, WallpaperStyle style)
    {
        if (!File.Exists(imagePath)) throw new FileNotFoundException("Wallpaper image not found.", imagePath);

        var (wallpaperStyle, tile) = style switch
        {
            WallpaperStyle.Fill => ("10", "0"),
            WallpaperStyle.Fit => ("6", "0"),
            WallpaperStyle.Stretch => ("2", "0"),
            WallpaperStyle.Tile => ("0", "1"),
            WallpaperStyle.Center => ("0", "0"),
            WallpaperStyle.Span => ("22", "0"),
            _ => ("10", "0"),
        };

        using (var key = Registry.CurrentUser.OpenSubKey(@"Control Panel\Desktop", writable: true))
        {
            key?.SetValue("WallpaperStyle", wallpaperStyle);
            key?.SetValue("TileWallpaper", tile);
        }

        if (!SystemParametersInfo(SpiSetDeskWallpaper, 0, Path.GetFullPath(imagePath), SpifUpdateIniFile | SpifSendWinIniChange))
        {
            throw new Win32Exception(Marshal.GetLastWin32Error(), "Windows refused to set the wallpaper.");
        }
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SystemParametersInfo(int uiAction, int uiParam, string pvParam, int fWinIni);
}
