using System.Runtime.InteropServices;

namespace PhotoWallpaper.ScreenSaver;

internal static class NativeMethods
{
    public const int WsChild = 0x40000000;
    public const int WsVisible = 0x10000000;
    public const int WsClipChildren = 0x02000000;

    [StructLayout(LayoutKind.Sequential)]
    public struct Rect
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool GetClientRect(IntPtr hWnd, out Rect rect);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool IsWindow(IntPtr hWnd);
}

/// <summary>Wraps a raw window handle (from "/c:hwnd") so it can own a dialog.</summary>
internal sealed class Win32Window : IWin32Window
{
    public Win32Window(IntPtr handle) => Handle = handle;

    public IntPtr Handle { get; }
}
