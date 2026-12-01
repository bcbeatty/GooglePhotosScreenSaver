using System.Globalization;

namespace PhotoWallpaper.Core.ScreenSaver;

public enum ScreenSaverMode
{
    /// <summary>"/s": run full screen.</summary>
    Show,

    /// <summary>"/p hwnd": draw inside the small preview in Windows' Screen Saver Settings.</summary>
    Preview,

    /// <summary>"/c" or no arguments: show the settings dialog.</summary>
    Configure,
}

/// <summary>
/// Parses the command line Windows passes to a screen saver. Windows uses several spellings:
/// "/s", "/S", "-s", "/p 1234", "/p:1234", "/c", "/c:1234".
/// </summary>
public sealed record ScreenSaverArguments(ScreenSaverMode Mode, IntPtr WindowHandle)
{
    public static ScreenSaverArguments Parse(IReadOnlyList<string> args)
    {
        if (args.Count == 0) return new(ScreenSaverMode.Configure, IntPtr.Zero);

        var first = args[0].Trim();
        if (first.Length < 2 || (first[0] != '/' && first[0] != '-'))
        {
            return new(ScreenSaverMode.Configure, IntPtr.Zero);
        }

        var option = char.ToLowerInvariant(first[1]);

        // The window handle is either after a colon or in the next argument.
        string? handleText = first.Length > 2 ? first[2..].TrimStart(':', ' ') : args.Count > 1 ? args[1] : null;
        var handle = long.TryParse(handleText, NumberStyles.Integer, CultureInfo.InvariantCulture, out var value)
            ? new IntPtr(value)
            : IntPtr.Zero;

        return option switch
        {
            's' => new(ScreenSaverMode.Show, IntPtr.Zero),
            'p' when handle != IntPtr.Zero => new(ScreenSaverMode.Preview, handle),
            'p' => new(ScreenSaverMode.Show, IntPtr.Zero),
            _ => new(ScreenSaverMode.Configure, handle),
        };
    }
}
