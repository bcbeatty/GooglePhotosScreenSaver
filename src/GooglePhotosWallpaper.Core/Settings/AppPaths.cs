namespace GooglePhotosWallpaper.Core.Settings;

/// <summary>Where the app keeps its settings, tokens and downloaded photos.</summary>
public sealed class AppPaths
{
    public const string AppFolderName = "GooglePhotosWallpaper";

    public AppPaths(string dataDirectory, string cacheDirectory)
    {
        DataDirectory = dataDirectory;
        CacheDirectory = cacheDirectory;
    }

    /// <summary>Roaming data: settings, collection index, OAuth tokens.</summary>
    public string DataDirectory { get; }

    /// <summary>Local data: downloaded photos.</summary>
    public string CacheDirectory { get; }

    public string SettingsFile => Path.Combine(DataDirectory, "settings.json");

    public string CollectionsFile => Path.Combine(DataDirectory, "collections.json");

    public string TokenDirectory => Path.Combine(DataDirectory, "tokens");

    /// <summary>Default location checked for the OAuth client secrets file.</summary>
    public string DefaultClientSecretsFile => Path.Combine(DataDirectory, "client_secret.json");

    public string GetCollectionCacheDirectory(string collectionId) =>
        Path.Combine(CacheDirectory, "collections", SafeFileName(collectionId));

    public static AppPaths CreateDefault() => new(
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), AppFolderName),
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), AppFolderName));

    public void EnsureCreated()
    {
        Directory.CreateDirectory(DataDirectory);
        Directory.CreateDirectory(CacheDirectory);
    }

    public static string SafeFileName(string value)
    {
        var invalid = Path.GetInvalidFileNameChars();
        var chars = value.Select(c => invalid.Contains(c) || c == '/' || c == '\\' || c == ':' ? '_' : c).ToArray();
        var result = new string(chars).Trim();
        return result.Length == 0 ? "_" : result;
    }
}
