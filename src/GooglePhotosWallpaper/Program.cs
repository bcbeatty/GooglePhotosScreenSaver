namespace GooglePhotosWallpaper;

internal static class Program
{
    [STAThread]
    private static void Main()
    {
        using var mutex = new Mutex(initiallyOwned: true, @"Local\GooglePhotosWallpaper", out var isFirstInstance);
        if (!isFirstInstance)
        {
            MessageBox.Show(
                "Google Photos Wallpaper is already running. Look for its icon in the notification area.",
                "Google Photos Wallpaper",
                MessageBoxButtons.OK,
                MessageBoxIcon.Information);
            return;
        }

        ApplicationConfiguration.Initialize();
        Application.Run(new TrayApplicationContext(new AppServices()));
    }
}
