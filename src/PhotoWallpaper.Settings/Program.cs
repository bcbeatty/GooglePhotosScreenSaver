using PhotoWallpaper.Core.Settings;
using PhotoWallpaper.Windows;

namespace PhotoWallpaper.Settings;

internal static class Program
{
    /// <summary>
    /// Opens the settings window. An optional argument picks the page:
    /// folders, onedrive, wallpaper, heic, screensaver, onthisday, theme or about (e.g. "PhotoWallpaperSettings.exe about").
    /// </summary>
    [STAThread]
    private static void Main(string[] args)
    {
        ApplicationConfiguration.Initialize();

        var paths = AppPaths.CreateDefault();
        paths.EnsureCreated();
        var store = new SettingsStore(paths);

        var page = args.Length > 0 && Enum.TryParse<SettingsPage>(args[0].TrimStart('-', '/'), ignoreCase: true, out var parsed)
            ? parsed
            : SettingsPage.Folders;

        // When the wallpaper app sits next to this program, "Start with Windows" is applied right away;
        // otherwise the running wallpaper app applies it when it notices the settings file changed.
        Application.Run(new SettingsEditorForm(store, page, wallpaperExePath: StartupRegistration.FindWallpaperExeNextToThisApp()));
    }
}
