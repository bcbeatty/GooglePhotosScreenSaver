namespace PhotoWallpaper.Core.Settings;

/// <summary>
/// Loads and saves the settings file that the wallpaper app, the screen saver and the settings app share.
/// Every read and write goes through <see cref="WithSettingsLock{T}"/>, so no process can read the file
/// part-way through another process's load-modify-save.
/// </summary>
public sealed class SettingsStore
{
    /// <summary>How long to wait for another process to finish with the file before giving up.</summary>
    public static readonly TimeSpan LockTimeout = TimeSpan.FromSeconds(10);

    private readonly AppPaths _paths;

    public SettingsStore(AppPaths paths) => _paths = paths;

    public string FilePath => _paths.SettingsFile;

    /// <summary>
    /// Loads settings. On first run the user's Pictures folder is the default folder. If the lock can't be
    /// had within <see cref="LockTimeout"/>, it reads without it: saves replace the file atomically, so an
    /// unlocked read still sees one whole version, and the apps keep starting even if another one hangs.
    /// </summary>
    public AppSettings Load() => WithSettingsLock(LoadUnlocked, onTimeout: LoadUnlocked);

    public void Save(AppSettings settings) => WithSettingsLock(() =>
    {
        SaveUnlocked(settings);
        return true;
    });

    /// <summary>
    /// Re-reads the file, applies <paramref name="change"/> and saves, all under one lock. Use this rather
    /// than saving an in-memory copy, so a change the other app made (e.g. the screen saver's options) isn't
    /// overwritten.
    /// </summary>
    public AppSettings Update(Action<AppSettings> change) => WithSettingsLock(() =>
    {
        var settings = LoadUnlocked();
        change(settings);
        SaveUnlocked(settings);
        return settings;
    });

    /// <summary>True when two settings objects would be saved identically.</summary>
    public static bool AreEqual(AppSettings a, AppSettings b) =>
        System.Text.Json.JsonSerializer.Serialize(a, JsonFileStore.Options) ==
        System.Text.Json.JsonSerializer.Serialize(b, JsonFileStore.Options);

    /// <summary>
    /// The mutex name for a settings file. The name is derived from the full path, so two stores pointing
    /// at different files (as the tests do) don't block each other.
    /// </summary>
    public static string MutexNameFor(string settingsFile)
    {
        var fullPath = Path.GetFullPath(settingsFile);
        var hash = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(
            System.Text.Encoding.UTF8.GetBytes(fullPath.ToUpperInvariant())));
        return $"PhotoWallpaper.Settings.{hash}";
    }

    private static AppSettings CreateFirstRunSettings()
    {
        var settings = new AppSettings();
        var pictures = Environment.GetFolderPath(Environment.SpecialFolder.MyPictures);
        if (!string.IsNullOrEmpty(pictures)) settings.Folders.Add(pictures);
        return settings;
    }

    private AppSettings LoadUnlocked() => JsonFileStore.LoadOrDefault(_paths.SettingsFile, CreateFirstRunSettings);

    private void SaveUnlocked(AppSettings settings) => JsonFileStore.Save(_paths.SettingsFile, settings);

    /// <summary>Runs <paramref name="action"/> while holding the machine-wide mutex for this settings file.</summary>
    /// <param name="onTimeout">Run instead of <paramref name="action"/> when the lock times out; when null, throw.</param>
    private T WithSettingsLock<T>(Func<T> action, Func<T>? onTimeout = null)
    {
        using var mutex = OpenMutex(MutexNameFor(_paths.SettingsFile));

        bool acquired;
        try
        {
            acquired = mutex.WaitOne(LockTimeout);
        }
        catch (AbandonedMutexException)
        {
            // The previous owner exited while holding the mutex; ownership passes to this thread. Writes are
            // atomic (temp file + replace), so the file itself is still whole.
            acquired = true;
        }

        if (!acquired)
        {
            if (onTimeout is not null) return onTimeout();
            throw new TimeoutException(
                $"Another PhotoWallpaper process held the settings file lock for more than {LockTimeout.TotalSeconds:0} seconds.");
        }

        try
        {
            return action();
        }
        finally
        {
            mutex.ReleaseMutex();
        }
    }

    /// <summary>
    /// Opens the settings mutex in the Global\ namespace so processes in different sessions (for example the
    /// console session and a Remote Desktop session for the same user) share one lock.
    /// </summary>
    /// <remarks>
    /// The settings file lives in the user's own %APPDATA%, so every process that touches it runs as the same
    /// user, and the default DACL a mutex gets (full access for its creator's account) is enough for all of
    /// them. Opening a Global\ object can still fail: another account may have created an object with the same
    /// name and a DACL that excludes this user, or policy may restrict the global namespace. In that case fall
    /// back to the Local\ (per-session) namespace, which still serialises the apps within this session.
    /// </remarks>
    private static Mutex OpenMutex(string name)
    {
        try
        {
            return new Mutex(initiallyOwned: false, $@"Global\{name}");
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or WaitHandleCannotBeOpenedException or IOException)
        {
            return new Mutex(initiallyOwned: false, $@"Local\{name}");
        }
    }
}
