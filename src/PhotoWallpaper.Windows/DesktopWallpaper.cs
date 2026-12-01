using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using Microsoft.Win32;
using PhotoWallpaper.Core.Settings;
using PhotoWallpaper.Core.Theming;

namespace PhotoWallpaper.Windows;

/// <summary>A monitor as Windows' wallpaper API sees it.</summary>
public sealed record WallpaperMonitor(string Id, Rectangle Bounds);

/// <summary>What the desktop shows right now.</summary>
/// <param name="PerMonitor">The picture on each connected monitor, left to right; empty for a solid color.</param>
/// <param name="SlideshowConfigured">Windows reports its own slideshow as configured and enabled.</param>
public sealed record DesktopBackgroundState(IReadOnlyList<string?> PerMonitor, bool SlideshowConfigured);

/// <summary>
/// Reads and sets the Windows desktop background, with a different photo on each monitor.
/// Uses the IDesktopWallpaper COM interface (Windows 8 and later), and falls back to
/// SystemParametersInfo (one photo on every monitor) if that isn't available.
/// </summary>
public static class DesktopWallpaper
{
    private const int SpiGetDeskWallpaper = 0x0073;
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
            return GetMonitors(wallpaper);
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

    /// <summary>
    /// The picture on each monitor and whether Windows' slideshow is on. Null if Windows won't say,
    /// in which case nothing can be concluded about who set the background.
    /// </summary>
    public static DesktopBackgroundState? GetState()
    {
        IDesktopWallpaper? wallpaper = null;
        try
        {
            wallpaper = CreateDesktopWallpaper();
            var pictures = new List<string?>();
            foreach (var monitor in GetMonitors(wallpaper))
            {
                pictures.Add(wallpaper.GetWallpaper(monitor.Id));
            }

            var status = wallpaper.GetStatus();
            var slideshow = status.HasFlag(SlideshowState.Enabled) && status.HasFlag(SlideshowState.Slideshow);
            return new DesktopBackgroundState(pictures, slideshow);
        }
        catch (Exception ex) when (ex is COMException or InvalidCastException)
        {
            Debug.WriteLine($"Cannot read the desktop background: {ex.Message}");
            return null;
        }
        finally
        {
            if (wallpaper != null) Marshal.ReleaseComObject(wallpaper);
        }
    }

    /// <summary>The picture on the main monitor (or the only picture Windows reports), if any.</summary>
    public static string? GetPrimaryPicture()
    {
        var monitors = GetMonitors();
        var state = GetState();
        if (state != null && state.PerMonitor.Count == monitors.Count)
        {
            var primary = Screen.PrimaryScreen?.Bounds;
            for (var i = 0; i < monitors.Count; i++)
            {
                if (monitors[i].Bounds == primary && !string.IsNullOrEmpty(state.PerMonitor[i])) return state.PerMonitor[i];
            }

            var any = state.PerMonitor.FirstOrDefault(p => !string.IsNullOrEmpty(p));
            if (any != null) return any;
        }

        var buffer = new char[520];
        return SystemParametersInfo(SpiGetDeskWallpaper, buffer.Length, buffer, 0)
            ? new string(buffer).TrimEnd('\0') is { Length: > 0 } path ? path : null
            : null;
    }

    private static List<WallpaperMonitor> GetMonitors(IDesktopWallpaper wallpaper)
    {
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

    /// <summary>The pre-Windows 8 way: one image on every monitor.</summary>
    private static void ApplyLegacy(string imagePath, WallpaperStyle style)
    {
        var (wallpaperStyle, tile) = WallpaperStyles.ToRegistry(style);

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

    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SystemParametersInfo(int uiAction, int uiParam, [Out] char[] pvParam, int fWinIni);

    private enum DesktopWallpaperPosition
    {
        Center = 0,
        Tile = 1,
        Stretch = 2,
        Fit = 3,
        Fill = 4,
        Span = 5,
    }

    /// <summary>DESKTOP_SLIDESHOW_STATE.</summary>
    [Flags]
    private enum SlideshowState
    {
        Enabled = 0x1,
        Slideshow = 0x2,
        DisabledByRemoteSession = 0x4,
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
    /// (and everything before them) are declared, with unused parameters as IntPtr.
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

        DesktopWallpaperPosition GetPosition();

        void SetSlideshow(IntPtr items);

        IntPtr GetSlideshow();

        void SetSlideshowOptions(int options, uint slideshowTick);

        void GetSlideshowOptions(out int options, out uint slideshowTick);

        void AdvanceSlideshow([MarshalAs(UnmanagedType.LPWStr)] string? monitorId, int direction);

        SlideshowState GetStatus();
    }
}
