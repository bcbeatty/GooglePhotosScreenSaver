namespace PhotoWallpaper.Core.Settings;

/// <summary>Whether the apps' windows and menus are light or dark.</summary>
public enum AppearanceMode
{
    /// <summary>Follow the Windows "app mode" (Settings > Personalization > Colors), switching when it changes.</summary>
    System,
    Light,
    Dark,
}

/// <summary>How the apps fit in with Windows themes, colors and the desktop background.</summary>
public sealed class ThemeSettings
{
    /// <summary>Light or dark windows and menus. The Windows accent color is always used for highlights.</summary>
    public AppearanceMode Appearance { get; set; } = AppearanceMode.System;

    /// <summary>
    /// After each wallpaper change, set the Windows accent color from the photo on the main monitor.
    /// Off by default because it changes a Windows-wide setting.
    /// </summary>
    public bool AccentFromPhoto { get; set; }

    /// <summary>
    /// Pause the wallpaper rotation when something else changes the desktop background, such as applying a
    /// Windows theme or turning on Windows' own slideshow, instead of overwriting it at the next change.
    /// </summary>
    public bool PauseWhenWindowsChangesWallpaper { get; set; } = true;
}
