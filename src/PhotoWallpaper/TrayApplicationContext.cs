using System.Diagnostics;
using PhotoWallpaper.Core.Scanning;
using Timer = System.Windows.Forms.Timer;

namespace PhotoWallpaper;

/// <summary>
/// Runs in the notification area: changes the wallpaper on a timer and rescans the folders periodically.
/// </summary>
internal sealed class TrayApplicationContext : ApplicationContext
{
    private readonly AppServices _services;
    private readonly NotifyIcon _icon;
    private readonly Timer _rotationTimer = new();
    private readonly Timer _rescanTimer = new();
    private readonly ToolStripMenuItem _pauseItem;
    private readonly ToolStripMenuItem _rescanItem;
    private readonly ToolStripMenuItem _openCurrentItem;
    private readonly CancellationTokenSource _shutdown = new();
    private SettingsForm? _settingsForm;
    private bool _paused;
    private bool _scanning;
    private bool _rescanQueued;
    private string? _conversionStatus;
    private IReadOnlyList<string> _missingFolders = Array.Empty<string>();

    public TrayApplicationContext(AppServices services)
    {
        _services = services;

        _pauseItem = new ToolStripMenuItem("Pause", null, (_, _) => TogglePause());
        _rescanItem = new ToolStripMenuItem("Rescan folders", null, async (_, _) => await RescanAsync(showResult: true));
        _openCurrentItem = new ToolStripMenuItem("Show current photo in folder", null, (_, _) => RevealCurrent());

        var menu = new ContextMenuStrip();
        menu.Items.Add(new ToolStripMenuItem("Next wallpaper", null, (_, _) => ShowNextWallpaper(restartTimer: true)));
        menu.Items.Add(_pauseItem);
        menu.Items.Add(_rescanItem);
        menu.Items.Add(_openCurrentItem);
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(new ToolStripMenuItem("Settings...", null, (_, _) => ShowSettings()) { Font = new Font(menu.Font, FontStyle.Bold) });
        menu.Items.Add(new ToolStripMenuItem("Exit", null, (_, _) => ExitThread()));
        menu.Opening += (_, _) => _openCurrentItem.Enabled = _services.Planner.Current != null;

        _icon = new NotifyIcon
        {
            Icon = SystemIcons.Application,
            Text = "Photo Wallpaper",
            ContextMenuStrip = menu,
            Visible = true,
        };
        _icon.DoubleClick += (_, _) => ShowSettings();

        _rotationTimer.Tick += (_, _) => ShowNextWallpaper(restartTimer: false);
        _rescanTimer.Tick += async (_, _) => await RescanAsync(showResult: false);

        _ = StartAsync();
    }

    private async Task StartAsync()
    {
        ApplySchedule();
        await RescanAsync(showResult: false);

        if (_services.Planner.Count == 0)
        {
            Notify("Photo Wallpaper", "No photos found. Double-click this icon to choose your photo folders.", ToolTipIcon.Info);
            ShowSettings();
        }
    }

    /// <summary>Called after settings change: re-applies timers and rescans the folders.</summary>
    public void OnSettingsSaved()
    {
        StartupRegistration.Apply(_services.Settings.StartWithWindows);
        ApplySchedule();
        _ = RescanAsync(showResult: true);
    }

    private void ApplySchedule()
    {
        var settings = _services.Settings;

        _rotationTimer.Stop();
        _rotationTimer.Interval = (int)settings.Interval.TotalMilliseconds;
        if (!_paused) _rotationTimer.Start();

        _rescanTimer.Stop();
        if (settings.RescanMinutes > 0)
        {
            _rescanTimer.Interval = (int)TimeSpan.FromMinutes(Math.Min(settings.RescanMinutes, 24 * 60 * 7)).TotalMilliseconds;
            _rescanTimer.Start();
        }

        UpdateTooltip();
    }

    /// <summary>Scans the configured folders on a background thread and updates the photo set.</summary>
    private async Task RescanAsync(bool showResult)
    {
        if (_scanning)
        {
            // Settings changed mid-scan: run once more when the current scan ends.
            _rescanQueued = true;
            return;
        }

        _scanning = true;
        _rescanItem.Enabled = false;
        try
        {
            do
            {
                _rescanQueued = false;
                var settings = _services.Settings;
                var result = await Task.Run(
                    () => PhotoScanner.Scan(settings.Folders, settings.ConvertHeicToJpg, _shutdown.Token), _shutdown.Token);

                _missingFolders = result.MissingFolders;
                UsePhotos(result.Files);

                // At the end of the scan, convert HEIC photos that have no JPG yet, then add the new JPGs.
                var converted = 0;
                if (settings.ConvertHeicToJpg && result.HeicWithoutJpg.Count > 0)
                {
                    converted = await ConvertHeicAsync(result.HeicWithoutJpg, result.Files, settings.HeicJpegQuality);
                }

                if (showResult && !_rescanQueued)
                {
                    var text = $"Found {result.Files.Count + converted} photo(s) in {settings.Folders.Count} folder(s).";
                    if (converted > 0) text += $" Converted {converted} HEIC photo(s) to JPG.";
                    if (result.MissingFolders.Count > 0) text += $" Not found: {string.Join(", ", result.MissingFolders)}";
                    Notify("Photo Wallpaper", text, result.MissingFolders.Count > 0 ? ToolTipIcon.Warning : ToolTipIcon.Info);
                }
            }
            while (_rescanQueued);
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception ex)
        {
            Debug.WriteLine(ex);
            if (showResult) Notify("Rescan failed", ex.Message, ToolTipIcon.Error);
        }
        finally
        {
            _scanning = false;
            _rescanItem.Enabled = true;
            UpdateTooltip();
        }
    }

    /// <summary>Hands a new photo set to the rotation, changing the wallpaper if the current one is gone.</summary>
    private void UsePhotos(IReadOnlyList<string> files)
    {
        var hadPhotos = _services.Planner.Count > 0;
        _services.Planner.SetFiles(files, _services.Settings.Shuffle);

        var current = _services.Planner.Current;
        if (!hadPhotos || current == null || !File.Exists(current) || !files.Contains(current, StringComparer.OrdinalIgnoreCase))
        {
            ShowNextWallpaper(restartTimer: true);
        }
    }

    /// <summary>Converts HEIC photos on a background thread and adds the resulting JPGs to the rotation.</summary>
    /// <returns>How many JPGs were added.</returns>
    private async Task<int> ConvertHeicAsync(IReadOnlyList<string> heicFiles, IReadOnlyList<string> scannedFiles, int quality)
    {
        var progress = new Progress<(int Done, int Total)>(p =>
        {
            _conversionStatus = $"converting HEIC {p.Done}/{p.Total}";
            UpdateTooltip();
        });

        try
        {
            var conversion = await Task.Run(
                () => _services.HeicConverter.Convert(heicFiles, quality, progress, _shutdown.Token), _shutdown.Token);

            if (conversion.Failed.Count > 0)
            {
                foreach (var (path, error) in conversion.Failed) Debug.WriteLine($"HEIC conversion failed for '{path}': {error}");
                var first = conversion.Failed[0];
                Notify(
                    "Some HEIC photos could not be converted",
                    $"{conversion.Failed.Count} failed, e.g. {Path.GetFileName(first.Path)}: {first.Error}",
                    ToolTipIcon.Warning);
            }

            var newFiles = conversion.Created.Except(scannedFiles, StringComparer.OrdinalIgnoreCase).ToList();
            if (newFiles.Count > 0)
            {
                UsePhotos(scannedFiles.Concat(newFiles).OrderBy(f => f, StringComparer.OrdinalIgnoreCase).ToList());
            }

            return newFiles.Count;
        }
        finally
        {
            _conversionStatus = null;
            UpdateTooltip();
        }
    }

    private void ShowNextWallpaper(bool restartTimer)
    {
        if (restartTimer && !_paused)
        {
            _rotationTimer.Stop();
            _rotationTimer.Start();
        }

        // Skip files that were deleted or can't be used since the last scan, rather than failing.
        for (var attempt = 0; attempt < Math.Max(1, _services.Planner.Count); attempt++)
        {
            var next = _services.Planner.Next();
            if (next == null) break;
            if (!File.Exists(next)) continue;

            try
            {
                WallpaperSetter.Apply(next, _services.Settings.WallpaperStyle);
                UpdateTooltip();
                return;
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"Failed to set wallpaper '{next}': {ex}");
            }
        }

        UpdateTooltip();
    }

    private void TogglePause()
    {
        _paused = !_paused;
        _pauseItem.Text = _paused ? "Resume" : "Pause";
        if (_paused) _rotationTimer.Stop();
        else _rotationTimer.Start();
        UpdateTooltip();
    }

    private void RevealCurrent()
    {
        var current = _services.Planner.Current;
        if (current == null || !File.Exists(current)) return;
        Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{current}\"") { UseShellExecute = true });
    }

    private void ShowSettings()
    {
        if (_settingsForm is { IsDisposed: false })
        {
            _settingsForm.Activate();
            return;
        }

        _settingsForm = new SettingsForm(_services, OnSettingsSaved);
        _settingsForm.FormClosed += (_, _) => _settingsForm = null;
        _settingsForm.Show();
        _settingsForm.Activate();
    }

    private void UpdateTooltip()
    {
        var count = _services.Planner.Count;
        var state = _paused ? "paused" : $"every {Describe(_services.Settings.Interval)}";
        var text = _scanning && count == 0
            ? "Photo Wallpaper - scanning folders..."
            : count == 0
                ? "Photo Wallpaper - no photos found"
                : $"Photo Wallpaper - {count} photos, {state}";
        if (_conversionStatus != null) text += $" ({_conversionStatus})";
        if (_missingFolders.Count > 0) text += $" ({_missingFolders.Count} folder(s) missing)";

        // NotifyIcon.Text is limited to 127 characters.
        _icon.Text = text.Length > 127 ? text[..127] : text;
    }

    internal static string Describe(TimeSpan span) => span switch
    {
        { TotalDays: >= 1 } when span.TotalDays % 1 == 0 => $"{span.TotalDays:0} day(s)",
        { TotalHours: >= 1 } when span.TotalHours % 1 == 0 => $"{span.TotalHours:0} hour(s)",
        { TotalMinutes: >= 1 } when span.TotalMinutes % 1 == 0 => $"{span.TotalMinutes:0} minute(s)",
        _ => $"{span.TotalSeconds:0} second(s)",
    };

    private void Notify(string title, string text, ToolTipIcon icon) => _icon.ShowBalloonTip(5000, title, text, icon);

    protected override void ExitThreadCore()
    {
        _shutdown.Cancel();
        _rotationTimer.Stop();
        _rescanTimer.Stop();
        _settingsForm?.Close();
        _icon.Visible = false;
        base.ExitThreadCore();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _icon.Dispose();
            _rotationTimer.Dispose();
            _rescanTimer.Dispose();
            _shutdown.Dispose();
        }

        base.Dispose(disposing);
    }
}
