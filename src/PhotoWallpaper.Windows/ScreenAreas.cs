using System.Runtime.InteropServices;
using PhotoWallpaper.Core.Captions;

namespace PhotoWallpaper.Windows;

/// <summary>One monitor as the caption layout sees it: all of it, the work area, and its DPI.</summary>
public sealed record MonitorArea(Rectangle Bounds, Rectangle WorkArea, uint Dpi);

/// <summary>
/// Reads monitor and taskbar rectangles straight from Windows, in physical pixels. WinForms'
/// <see cref="Screen"/> caches these and isn't told about a display scale change, which left the
/// caption sized for the old taskbar; this asks Windows each time instead.
/// </summary>
public static class ScreenAreas
{
    /// <summary>The part of the monitor at <paramref name="bounds"/> the caption can use. Falls back to the whole monitor.</summary>
    public static Rectangle FreeAreaOf(Rectangle bounds)
    {
        try
        {
            using var _ = new PhysicalPixels();
            var center = new NativePoint { X = bounds.Left + bounds.Width / 2, Y = bounds.Top + bounds.Height / 2 };
            var monitor = MonitorFromPoint(center, MONITOR_DEFAULTTONEAREST);
            var work = TryGetMonitorInfo(monitor, out var info) ? info.rcWork.ToRectangle() : Rectangle.Empty;
            return CaptionArea.Free(bounds, work, Taskbar());
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Could not read the work area: {ex.Message}");
            return bounds;
        }
    }

    /// <summary>
    /// Every monitor's size, work area and DPI, plus the taskbar, right now. When this changes (the
    /// taskbar moved or resized, the display scale changed, or a monitor changed) the captions need drawing again.
    /// </summary>
    public static IReadOnlyList<MonitorArea> Current()
    {
        try
        {
            using var _ = new PhysicalPixels();
            var monitors = new List<MonitorArea>();
            EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, (monitor, _, _, _) =>
            {
                if (TryGetMonitorInfo(monitor, out var info))
                {
                    monitors.Add(new MonitorArea(info.rcMonitor.ToRectangle(), info.rcWork.ToRectangle(), DpiOf(monitor)));
                }

                return true;
            }, IntPtr.Zero);
            monitors.Add(new MonitorArea(Taskbar(), Rectangle.Empty, 0));
            return monitors;
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Could not read the screen layout: {ex.Message}");
            return Array.Empty<MonitorArea>();
        }
    }

    private static Rectangle Taskbar()
    {
        var data = new AppBarData { cbSize = Marshal.SizeOf<AppBarData>() };
        return SHAppBarMessage(ABM_GETTASKBARPOS, ref data) != IntPtr.Zero ? data.rc.ToRectangle() : Rectangle.Empty;
    }

    private static bool TryGetMonitorInfo(IntPtr monitor, out MonitorInfo info)
    {
        info = new MonitorInfo { cbSize = Marshal.SizeOf<MonitorInfo>() };
        return monitor != IntPtr.Zero && GetMonitorInfo(monitor, ref info);
    }

    private static uint DpiOf(IntPtr monitor)
    {
        try
        {
            return GetDpiForMonitor(monitor, MDT_EFFECTIVE_DPI, out var dpi, out _) == 0 ? dpi : 0;
        }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException)
        {
            return 0;
        }
    }

    /// <summary>
    /// Makes this thread see physical pixels while it reads, whatever DPI mode it runs in: the monitor
    /// rectangles from IDesktopWallpaper are physical, so the work area must be too.
    /// </summary>
    private readonly struct PhysicalPixels : IDisposable
    {
        private static readonly IntPtr PerMonitorAwareV2 = new(-4);
        private readonly IntPtr _previous;

        public PhysicalPixels()
        {
            try
            {
                _previous = SetThreadDpiAwarenessContext(PerMonitorAwareV2);
            }
            catch (EntryPointNotFoundException)
            {
                _previous = IntPtr.Zero; // Older than Windows 10 1607: nothing to switch.
            }
        }

        public void Dispose()
        {
            if (_previous != IntPtr.Zero) SetThreadDpiAwarenessContext(_previous);
        }
    }

    private const int MONITOR_DEFAULTTONEAREST = 2;
    private const int MDT_EFFECTIVE_DPI = 0;
    private const int ABM_GETTASKBARPOS = 5;

    private delegate bool MonitorEnumProc(IntPtr monitor, IntPtr hdc, IntPtr rect, IntPtr data);

    [DllImport("user32.dll")]
    private static extern IntPtr MonitorFromPoint(NativePoint pt, int flags);

    [DllImport("user32.dll", EntryPoint = "GetMonitorInfoW")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetMonitorInfo(IntPtr monitor, ref MonitorInfo info);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool EnumDisplayMonitors(IntPtr hdc, IntPtr clip, MonitorEnumProc callback, IntPtr data);

    [DllImport("user32.dll")]
    private static extern IntPtr SetThreadDpiAwarenessContext(IntPtr context);

    [DllImport("shcore.dll")]
    private static extern int GetDpiForMonitor(IntPtr monitor, int type, out uint dpiX, out uint dpiY);

    [DllImport("shell32.dll")]
    private static extern IntPtr SHAppBarMessage(int message, ref AppBarData data);

    [StructLayout(LayoutKind.Sequential)]
    private struct NativePoint
    {
        public int X;
        public int Y;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct NativeRect
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;

        public readonly Rectangle ToRectangle() => Rectangle.FromLTRB(Left, Top, Right, Bottom);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MonitorInfo
    {
        public int cbSize;
        public NativeRect rcMonitor;
        public NativeRect rcWork;
        public uint dwFlags;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct AppBarData
    {
        public int cbSize;
        public IntPtr hWnd;
        public uint uCallbackMessage;
        public uint uEdge;
        public NativeRect rc;
        public IntPtr lParam;
    }
}
