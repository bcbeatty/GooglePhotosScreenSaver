using Microsoft.Win32;

namespace PhotoWallpaper.Windows;

/// <summary>
/// Raises <see cref="ColorsChanged"/> when the Windows light/dark mode or accent color changes, and
/// <see cref="DesktopChanged"/> when the desktop background changes. Events arrive on the thread that
/// created the watcher. Dispose it: SystemEvents holds its subscribers for the life of the process.
/// </summary>
public sealed class ThemeWatcher : IDisposable
{
    public ThemeWatcher() => SystemEvents.UserPreferenceChanged += OnUserPreferenceChanged;

    public event EventHandler? ColorsChanged;

    public event EventHandler? DesktopChanged;

    private void OnUserPreferenceChanged(object? sender, UserPreferenceChangedEventArgs e)
    {
        switch (e.Category)
        {
            // Light/dark mode and accent changes arrive as General ("ImmersiveColorSet"), Color or VisualStyle.
            case UserPreferenceCategory.General:
            case UserPreferenceCategory.Color:
            case UserPreferenceCategory.VisualStyle:
                ColorsChanged?.Invoke(this, EventArgs.Empty);
                break;
            case UserPreferenceCategory.Desktop:
                DesktopChanged?.Invoke(this, EventArgs.Empty);
                break;
        }
    }

    public void Dispose() => SystemEvents.UserPreferenceChanged -= OnUserPreferenceChanged;
}
