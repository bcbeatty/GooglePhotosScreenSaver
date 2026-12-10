using System.Reflection;
using System.Text.Json;

namespace PhotoWallpaper.Core.Settings;

/// <summary>Helpers for the settings window: merging edits safely and checking them.</summary>
public static class SettingsEditing
{
    /// <summary>
    /// Copies onto <paramref name="target"/> (freshly loaded from disk) only the settings that the user
    /// changed, i.e. where <paramref name="edited"/> differs from <paramref name="original"/> (what the
    /// window loaded). A change another app saved meanwhile to a setting the user didn't touch is kept.
    /// </summary>
    public static void ApplyChanges(AppSettings target, AppSettings original, AppSettings edited)
    {
        CopyChangedProperties(target, original, edited);
        CopyChangedProperties(target.ScreenSaver, original.ScreenSaver, edited.ScreenSaver);
        CopyChangedProperties(target.WindowsTheme, original.WindowsTheme, edited.WindowsTheme);
        CopyChangedProperties(target.OneDrive, original.OneDrive, edited.OneDrive);
        CopyChangedProperties(target.OnThisDay, original.OnThisDay, edited.OnThisDay);
    }

    /// <summary>True when the user has changed anything compared to what was loaded.</summary>
    public static bool HasChanges(AppSettings original, AppSettings edited) => !SettingsStore.AreEqual(original, edited);

    /// <summary>A deep copy, via the same JSON used on disk.</summary>
    public static AppSettings Clone(AppSettings settings) =>
        JsonSerializer.Deserialize<AppSettings>(JsonSerializer.Serialize(settings, JsonFileStore.Options), JsonFileStore.Options)!;

    /// <summary>Problems worth telling the user about before saving. Empty when all is well.</summary>
    public static IReadOnlyList<string> Validate(AppSettings settings)
    {
        var warnings = new List<string>();
        var folders = settings.Folders.Where(f => !string.IsNullOrWhiteSpace(f)).ToList();
        var oneDriveFolders = settings.OneDrive.Folders.Where(f => !string.IsNullOrWhiteSpace(f)).ToList();
        if (folders.Count == 0 && oneDriveFolders.Count == 0)
        {
            warnings.Add("No photo folders are configured, so there is nothing to show.");
        }

        if (oneDriveFolders.Count > 0 && string.IsNullOrWhiteSpace(settings.OneDrive.ClientId))
        {
            warnings.Add("OneDrive folders are listed but there's no client ID, so OneDrive can't be used. See the OneDrive page.");
        }

        foreach (var folder in folders.Where(f => !Directory.Exists(Environment.ExpandEnvironmentVariables(f))))
        {
            warnings.Add($"Folder not found: {folder}");
        }

        var requested = AppSettings.ToIntervalUnclamped(settings.IntervalValue, settings.IntervalUnit);
        if (requested < AppSettings.MinimumInterval || requested > AppSettings.MaximumInterval)
        {
            warnings.Add($"The wallpaper interval must be between 10 seconds and 7 days; {settings.Interval} will be used.");
        }

        return warnings;
    }

    private static void CopyChangedProperties<T>(T target, T original, T edited)
        where T : class
    {
        foreach (var property in typeof(T).GetProperties(BindingFlags.Public | BindingFlags.Instance))
        {
            // Skip computed values and nested sections (handled separately).
            if (!property.CanRead || !property.CanWrite) continue;
            if (property.PropertyType == typeof(ScreenSaverSettings) ||
                property.PropertyType == typeof(ThemeSettings) ||
                property.PropertyType == typeof(OneDriveSettings) ||
                property.PropertyType == typeof(OnThisDaySettings))
            {
                continue;
            }

            var before = Serialize(property.GetValue(original));
            var after = Serialize(property.GetValue(edited));
            if (before != after)
            {
                // Deserialize a fresh copy so the target never shares a list with the window.
                var value = JsonSerializer.Deserialize(after, property.PropertyType, JsonFileStore.Options);
                property.SetValue(target, value);
            }
        }
    }

    private static string Serialize(object? value) => JsonSerializer.Serialize(value, JsonFileStore.Options);
}
