using PhotoWallpaper.Core.ScreenSaver;
using PhotoWallpaper.Core.Settings;
using PhotoWallpaper.Windows;

namespace PhotoWallpaper.ScreenSaver;

internal static class Program
{
    /// <summary>
    /// Windows starts a screen saver with "/s" (run), "/p hwnd" (preview box) or "/c[:hwnd]" (settings).
    /// </summary>
    [STAThread]
    private static void Main(string[] args)
    {
        ApplicationConfiguration.Initialize();

        var arguments = ScreenSaverArguments.Parse(args);
        var paths = AppPaths.CreateDefault();
        var store = new SettingsStore(paths);

        switch (arguments.Mode)
        {
            case ScreenSaverMode.Configure:
                // The same settings window as the wallpaper app, opened on the screen saver page.
                using (var form = new SettingsEditorForm(store, SettingsPage.ScreenSaver, wallpaperExePath: StartupRegistration.FindWallpaperExeNextToThisApp()))
                {
                    if (arguments.WindowHandle != IntPtr.Zero && NativeMethods.IsWindow(arguments.WindowHandle))
                    {
                        form.StartPosition = FormStartPosition.CenterParent;
                        form.ShowDialog(new Win32Window(arguments.WindowHandle));
                    }
                    else
                    {
                        form.ShowDialog();
                    }
                }

                break;

            case ScreenSaverMode.Preview:
                if (!NativeMethods.IsWindow(arguments.WindowHandle)) return;
                var previewSettings = store.Load();
                Application.Run(new SlideshowContext(
                    previewSettings,
                    paths,
                    new[] { PhotoWindow.ForPreview(arguments.WindowHandle, previewSettings.ScreenSaver) },
                    arguments.WindowHandle));
                break;

            default:
                var settings = store.Load();

                // One window per monitor, left to right, each showing its own photo.
                var windows = Screen.AllScreens
                    .OrderBy(s => s.Bounds.Left)
                    .ThenBy(s => s.Bounds.Top)
                    .Select(s => PhotoWindow.ForScreen(s, settings.ScreenSaver))
                    .ToList();
                Application.Run(new SlideshowContext(settings, paths, windows));
                break;
        }
    }
}
