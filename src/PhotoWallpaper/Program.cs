namespace PhotoWallpaper;

internal static class Program
{
    [STAThread]
    private static void Main()
    {
        using var mutex = new Mutex(initiallyOwned: true, @"Local\PhotoWallpaper", out var isFirstInstance);
        if (!isFirstInstance)
        {
            MessageBox.Show(
                "Photo Wallpaper is already running. Look for its icon in the notification area.",
                "Photo Wallpaper",
                MessageBoxButtons.OK,
                MessageBoxIcon.Information);
            return;
        }

        ApplicationConfiguration.Initialize();
        Application.Run(new TrayApplicationContext(new AppServices()));
    }
}
