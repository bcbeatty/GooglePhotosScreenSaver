using Microsoft.Win32;

namespace PhotoWallpaper.Windows;

/// <summary>Adds or removes the wallpaper app from the current user's Windows startup list.</summary>
public static class StartupRegistration
{
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string ValueName = "PhotoWallpaper";

    /// <summary>The wallpaper app's file name, used to find it next to the settings app.</summary>
    public const string WallpaperExeName = "PhotoWallpaper.exe";

    /// <param name="exePath">The wallpaper app to start. Required when <paramref name="enabled"/> is true.</param>
    public static void Apply(bool enabled, string? exePath)
    {
        using var key = Registry.CurrentUser.OpenSubKey(RunKey, writable: true) ?? Registry.CurrentUser.CreateSubKey(RunKey);
        if (enabled)
        {
            if (string.IsNullOrEmpty(exePath)) return;
            key.SetValue(ValueName, $"\"{exePath}\"");
        }
        else if (key.GetValue(ValueName) != null)
        {
            key.DeleteValue(ValueName);
        }
    }

    /// <summary>The wallpaper app installed alongside the running program, if there is one.</summary>
    public static string? FindWallpaperExeNextToThisApp()
    {
        var candidate = Path.Combine(AppContext.BaseDirectory, WallpaperExeName);
        return File.Exists(candidate) ? candidate : null;
    }
}
