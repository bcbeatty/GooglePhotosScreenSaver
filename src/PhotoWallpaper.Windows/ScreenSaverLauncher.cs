using System.Diagnostics;
using Microsoft.Win32;

namespace PhotoWallpaper.Windows;

/// <summary>Finds and starts the screen saver, and opens Windows' Screen Saver Settings.</summary>
public static class ScreenSaverLauncher
{
    public const string ScreenSaverFileName = "PhotoScreenSaver.scr";

    /// <summary>
    /// The screen saver next to the running program, or the one Windows has installed
    /// (if it is this screen saver). Null if neither is found.
    /// </summary>
    public static string? Find()
    {
        var local = Path.Combine(AppContext.BaseDirectory, ScreenSaverFileName);
        if (File.Exists(local)) return local;

        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(@"Control Panel\Desktop");
            if (key?.GetValue("SCRNSAVE.EXE") is string installed &&
                string.Equals(Path.GetFileName(installed), ScreenSaverFileName, StringComparison.OrdinalIgnoreCase) &&
                File.Exists(installed))
            {
                return installed;
            }
        }
        catch (Exception ex)
        {
            Debug.WriteLine(ex);
        }

        return null;
    }

    /// <summary>Runs the screen saver full screen, as Windows would.</summary>
    public static bool Preview()
    {
        var path = Find();
        if (path == null) return false;
        Process.Start(new ProcessStartInfo(path, "/s") { UseShellExecute = false });
        return true;
    }

    public static void OpenWindowsScreenSaverSettings()
    {
        Process.Start(new ProcessStartInfo("control.exe", "desk.cpl,,@screensaver") { UseShellExecute = true });
    }
}
