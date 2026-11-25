using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using PhotoWallpaper.Core.Settings;
using Microsoft.Win32;

namespace PhotoWallpaper;

/// <summary>A monitor as Windows' wallpaper API sees it.</summary>
internal sealed record WallpaperMonitor(string Id, Rectangle Bounds);

/// <summary>
/// Sets the Windows desktop background, with a different photo on each monitor.
/// Uses the IDesktopWallpaper COM interface (Windows 8 and later), and falls back to
/// SystemParametersInfo (one photo on every monitor) if that isn't available.
/// </summary>
internal static class WallpaperSetter
{
    private const int SpiSetDeskWallpaper = 0x0014;
    private const int SpifUpdateIniFile = 0x01;
    private const int SpifSendWinIniChange = 0x02;

    /// <summary>Connected monitors, left to right (then top to bottom). Empty if the API isn't available.</summary>
    public static IReadOnlyList<WallpaperMonitor> GetMonitors()
    {
        IDesktopWallpaper? wallpaper = null;
        try
        {
            wallpaper = CreateDesktopWallpaper();
            var monitors = new List<WallpaperMonitor>();
            var count = wallpaper.GetMonitorDevicePathCount();
            for (uint i = 0; i < count; i++)
            {
                var id = wallpaper.GetMonitorDevicePathAt(i);
                try
                {
                    // Windows keeps entries for monitors that were unplugged; those throw here.
                    var rect = wallpaper.GetMonitorRECT(id);
                    if (rect.Right > rect.Left && rect.Bottom > rect.Top)
                    {
                        monitors.Add(new WallpaperMonitor(id, Rectangle.FromLTRB(rect.Left, rect.Top, rect.Right, rect.Bottom)));
                    }
                }
                catch (COMException)
                {
                }
            }

            return monitors.OrderBy(m => m.Bounds.Left).ThenBy(m => m.Bounds.Top).ToList();
        }
        catch (Exception ex) when (ex is COMException or InvalidCastException)
        {
            Debug.WriteLine($"IDesktopWallpaper unavailable: {ex.Message}");
            return Array.Empty<WallpaperMonitor>();
        }
        finally
        {
            if (wallpaper != null) Marshal.ReleaseComObject(wallpaper);
        }
    }

    /// <summary>
    /// Shows <paramref name="images"/>[i] on <paramref name="monitors"/>[i]. With one image (or the Span
    /// style, which stretches one picture across all monitors) the first image goes on every monitor.
    /// </summary>
    public static void Apply(IReadOnlyList<string> images, WallpaperStyle style, IReadOnlyList<WallpaperMonitor> monitors)
    {
        if (images.Count == 0) throw new ArgumentException("No image to show.", nameof(images));
        foreach (var image in images)
        {
            if (!File.Exists(image)) throw new FileNotFoundException("Wallpaper image not found.", image);
        }

        var perMonitor = style != WallpaperStyle.Span && monitors.Count > 1 && images.Count > 1;
        IDesktopWallpaper? wallpaper = null;
        try
        {
            wallpaper = CreateDesktopWallpaper();
            wallpaper.SetPosition(ToPosition(style));
            if (perMonitor)
            {
                for (var i = 0; i < monitors.Count; i++)
                {
                    wallpaper.SetWallpaper(monitors[i].Id, Path.GetFullPath(images[i % images.Count]));
                }
            }
            else
            {
                // A null monitor id means "all monitors".
                wallpaper.SetWallpaper(null, Path.GetFullPath(images[0]));
            }
        }
        catch (Exception ex) when (ex is COMException or InvalidCastException)
        {
            Debug.WriteLine($"IDesktopWallpaper failed, using SystemParametersInfo: {ex.Message}");
            ApplyLegacy(images[0], style);
        }
        finally
        {
            if (wallpaper != null) Marshal.ReleaseComObject(wallpaper);
        }
    }

    /// <summary>The pre-Windows 8 way: one image on every monitor.</summary>
    private static void ApplyLegacy(string imagePath, WallpaperStyle style)
    {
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

    private static DesktopWallpaperPosition ToPosition(WallpaperStyle style) => style switch
    {
        WallpaperStyle.Center => DesktopWallpaperPosition.Center,
        WallpaperStyle.Tile => DesktopWallpaperPosition.Tile,
        WallpaperStyle.Stretch => DesktopWallpaperPosition.Stretch,
        WallpaperStyle.Fit => DesktopWallpaperPosition.Fit,
        WallpaperStyle.Span => DesktopWallpaperPosition.Span,
        _ => DesktopWallpaperPosition.Fill,
    };

    private static IDesktopWallpaper CreateDesktopWallpaper() => (IDesktopWallpaper)new DesktopWallpaperClass();

    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SystemParametersInfo(int uiAction, int uiParam, string pvParam, int fWinIni);

    private enum DesktopWallpaperPosition
    {
        Center = 0,
        Tile = 1,
        Stretch = 2,
        Fit = 3,
        Fill = 4,
        Span = 5,
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct NativeRect
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }

    [ComImport]
    [Guid("C2CF3110-460E-4fc1-B9D0-8A1C0C9CC4BD")]
    private class DesktopWallpaperClass
    {
    }

    /// <summary>
    /// shobjidl_core.h IDesktopWallpaper. Methods must stay in vtable order; only the ones used
    /// (and everything before them) are declared.
    /// </summary>
    [ComImport]
    [Guid("B92B56A9-8B55-4E14-9A89-0199BBB6F93B")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IDesktopWallpaper
    {
        void SetWallpaper([MarshalAs(UnmanagedType.LPWStr)] string? monitorId, [MarshalAs(UnmanagedType.LPWStr)] string wallpaper);

        [return: MarshalAs(UnmanagedType.LPWStr)]
        string GetWallpaper([MarshalAs(UnmanagedType.LPWStr)] string? monitorId);

        [return: MarshalAs(UnmanagedType.LPWStr)]
        string GetMonitorDevicePathAt(uint monitorIndex);

        uint GetMonitorDevicePathCount();

        NativeRect GetMonitorRECT([MarshalAs(UnmanagedType.LPWStr)] string monitorId);

        void SetBackgroundColor(uint color);

        uint GetBackgroundColor();

        void SetPosition(DesktopWallpaperPosition position);
    }
}
