namespace PhotoWallpaper.Core.Settings;

/// <summary>Where the app keeps its settings.</summary>
public sealed class AppPaths
{
    public const string AppFolderName = "PhotoWallpaper";

    public AppPaths(string dataDirectory) => DataDirectory = dataDirectory;

    public string DataDirectory { get; }

    public string SettingsFile => Path.Combine(DataDirectory, "settings.json");

    public static AppPaths CreateDefault() => new(
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), AppFolderName));

    public void EnsureCreated() => Directory.CreateDirectory(DataDirectory);
}
