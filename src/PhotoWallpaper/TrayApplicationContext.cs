using System.Diagnostics;
using PhotoWallpaper.Core.Scanning;
using PhotoWallpaper.Windows;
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
    private readonly SynchronizationContext _ui;
    private readonly FileSystemWatcher? _settingsWatcher;
    private readonly Timer _settingsChangedDebounce = new() { Interval = 750 };

    /// <summary>The photo on each monitor, left to right. One entry when the same photo is on all monitors.</summary>
    private IReadOnlyList<string> _currentPhotos = Array.Empty<string>();

    private readonly WallpaperComposer _composer;
    private int _applyVersion;

    /// <summary>The settings that change how the current photos look; a change means redrawing them.</summary>
    private (Core.Settings.WallpaperStyle Style, bool ShowDate, bool ShowLocation) _appearance;
    private SettingsEditorForm? _settingsForm;
    private bool _paused;
    private bool _scanning;
    private bool _rescanQueued;
    private string? _conversionStatus;
    private IReadOnlyList<string> _missingFolders = Array.Empty<string>();

    public TrayApplicationContext(AppServices services)
    {
        _services = services;
        _composer = new WallpaperComposer(services.Paths.WallpaperImageDirectory);
        _appearance = AppearanceOf(services.Settings);

        _pauseItem = new ToolStripMenuItem("Pause", null, (_, _) => TogglePause());
        _rescanItem = new ToolStripMenuItem("Rescan folders", null, async (_, _) => await RescanAsync(showResult: true));
        _openCurrentItem = new ToolStripMenuItem("Show current photo in folder");

        var menu = new ContextMenuStrip();
        menu.Items.Add(new ToolStripMenuItem("Next wallpaper", null, (_, _) => ShowNextWallpaper(restartTimer: true)));
        menu.Items.Add(_pauseItem);
        menu.Items.Add(_rescanItem);
        menu.Items.Add(_openCurrentItem);
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(new ToolStripMenuItem("Settings...", null, (_, _) => ShowSettings()) { Font = new Font(menu.Font, FontStyle.Bold) });
        menu.Items.Add(new ToolStripMenuItem("Exit", null, (_, _) => ExitThread()));
        menu.Opening += (_, _) => BuildCurrentPhotosMenu();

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

        // The screen saver's settings dialog edits the same folder list; pick up its changes.
        _ui = SynchronizationContext.Current ?? new WindowsFormsSynchronizationContext();
        _settingsChangedDebounce.Tick += (_, _) =>
        {
            _settingsChangedDebounce.Stop();
            if (_services.ReloadSettings()) ApplySettings(showResult: false);
        };
        try
        {
            _settingsWatcher = new FileSystemWatcher(_services.Paths.DataDirectory, Path.GetFileName(_services.Store.FilePath))
            {
                NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.FileName | NotifyFilters.Size,
            };
            FileSystemEventHandler onChange = (_, _) => _ui.Post(_ => RestartDebounce(), null);
            _settingsWatcher.Changed += onChange;
            _settingsWatcher.Created += onChange;
            _settingsWatcher.Renamed += (_, _) => _ui.Post(_ => RestartDebounce(), null);
            _settingsWatcher.EnableRaisingEvents = true;
        }
        catch (Exception ex) when (ex is IOException or ArgumentException)
        {
            Debug.WriteLine($"Cannot watch settings file: {ex.Message}");
        }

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

    /// <summary>Called after the settings window saves: re-applies timers and rescans the folders.</summary>
    public void OnSettingsSaved() => ApplySettings(showResult: true);

    private void ApplySettings(bool showResult)
    {
        StartupRegistration.Apply(_services.Settings.StartWithWindows, Environment.ProcessPath ?? Application.ExecutablePath);
        ApplySchedule();

        // Turning the date/place on or off, or changing the position, redraws what's on screen now.
        var appearance = AppearanceOf(_services.Settings);
        if (appearance != _appearance)
        {
            _appearance = appearance;
            RedrawCurrentWallpaper();
        }

        _ = RescanAsync(showResult);
    }

    private void RestartDebounce()
    {
        _settingsChangedDebounce.Stop();
        _settingsChangedDebounce.Start();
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

    /// <summary>Hands a new photo set to the rotation, changing the wallpaper if a current photo is gone.</summary>
    private void UsePhotos(IReadOnlyList<string> files)
    {
        var hadPhotos = _services.Planner.Count > 0;
        _services.Planner.SetFiles(files, _services.Settings.Shuffle);

        var available = new HashSet<string>(files, StringComparer.OrdinalIgnoreCase);
        if (!hadPhotos || _currentPhotos.Count == 0 || _currentPhotos.Any(p => !available.Contains(p) || !File.Exists(p)))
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

        // Monitors can be plugged in or out at any time, so look them up on every change.
        var monitors = WallpaperSetter.GetMonitors();
        var photos = PickExistingPhotos(PhotosNeeded(monitors));
        if (photos.Count > 0)
        {
            _ = ApplyWallpaperAsync(photos, monitors);
        }

        UpdateTooltip();
    }

    private int PhotosNeeded(IReadOnlyList<WallpaperMonitor> monitors) =>
        _services.Settings.WallpaperStyle == Core.Settings.WallpaperStyle.Span || monitors.Count <= 1 ? 1 : monitors.Count;

    /// <summary>Shows the current photos again with the latest settings, or new ones if the monitor count changed.</summary>
    private void RedrawCurrentWallpaper()
    {
        var monitors = WallpaperSetter.GetMonitors();
        if (_currentPhotos.Count == PhotosNeeded(monitors) && _currentPhotos.All(File.Exists))
        {
            _ = ApplyWallpaperAsync(_currentPhotos, monitors);
        }
        else
        {
            ShowNextWallpaper(restartTimer: false);
        }
    }

    /// <summary>
    /// Draws the date and place onto each monitor's picture (on a background thread), then hands the
    /// images to Windows. If a newer change starts meanwhile, this one is dropped.
    /// </summary>
    private async Task ApplyWallpaperAsync(IReadOnlyList<string> photos, IReadOnlyList<WallpaperMonitor> monitors)
    {
        var version = ++_applyVersion;
        var settings = _services.Settings;
        var primary = Screen.PrimaryScreen?.Bounds ?? new Rectangle(0, 0, 1920, 1080);

        ComposedWallpaper composed;
        try
        {
            composed = await Task.Run(() => _composer.Compose(photos, monitors, settings, primary));
        }
        catch (Exception ex)
        {
            // A photo GDI+ can't draw still makes a good wallpaper without the caption.
            Debug.WriteLine($"Could not add the caption: {ex}");
            composed = new ComposedWallpaper(photos, settings.WallpaperStyle);
        }

        if (version != _applyVersion) return;

        try
        {
            WallpaperSetter.Apply(composed.Images, composed.Style, monitors);
            _currentPhotos = photos;
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"Failed to set wallpaper: {ex}");
        }

        UpdateTooltip();
    }

    private static (Core.Settings.WallpaperStyle, bool, bool) AppearanceOf(Core.Settings.AppSettings settings) =>
        (settings.WallpaperStyle, settings.ShowDate, settings.ShowLocation);

    /// <summary>
    /// Picks one different photo per monitor, skipping files deleted since the last scan.
    /// </summary>
    private List<string> PickExistingPhotos(int count)
    {
        var photos = new List<string>();
        var canBeDistinct = _services.Planner.Count >= count;
        for (var attempt = 0; attempt < 5 && photos.Count < count; attempt++)
        {
            var batch = _services.Planner.NextBatch(count - photos.Count);
            if (batch.Count == 0) break;
            foreach (var photo in batch)
            {
                if (!File.Exists(photo)) continue;
                if (canBeDistinct && photos.Contains(photo, StringComparer.OrdinalIgnoreCase)) continue;
                photos.Add(photo);
            }
        }

        return photos;
    }

    private void TogglePause()
    {
        _paused = !_paused;
        _pauseItem.Text = _paused ? "Resume" : "Pause";
        if (_paused) _rotationTimer.Stop();
        else _rotationTimer.Start();
        UpdateTooltip();
    }

    /// <summary>Lists the photo on each monitor so it can be found in Explorer.</summary>
    private void BuildCurrentPhotosMenu()
    {
        _openCurrentItem.DropDownItems.Clear();
        var photos = _currentPhotos.Where(File.Exists).ToList();
        _openCurrentItem.Enabled = photos.Count > 0;
        _openCurrentItem.Text = photos.Count > 1 ? "Show current photos in folder" : "Show current photo in folder";
        for (var i = 0; i < photos.Count; i++)
        {
            var photo = photos[i];
            var label = photos.Count > 1 ? $"Monitor {i + 1}: {Path.GetFileName(photo)}" : Path.GetFileName(photo);
            _openCurrentItem.DropDownItems.Add(label, null, (_, _) => Reveal(photo));
        }
    }

    private static void Reveal(string path)
    {
        if (!File.Exists(path)) return;
        Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{path}\"") { UseShellExecute = true });
    }

    private void ShowSettings()
    {
        if (_settingsForm is { IsDisposed: false })
        {
            _settingsForm.Activate();
            return;
        }

        // The window saves to the shared file; the file watcher would notice too, but reacting
        // straight away makes Save feel immediate (and shows the "found N photos" balloon).
        _settingsForm = new SettingsEditorForm(
            _services.Store,
            _services.Planner.Count == 0 ? SettingsPage.Folders : SettingsPage.Wallpaper,
            onSaved: _ =>
            {
                _services.ReloadSettings();
                OnSettingsSaved();
            },
            wallpaperExePath: Environment.ProcessPath ?? Application.ExecutablePath);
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
        _settingsChangedDebounce.Stop();
        if (_settingsWatcher != null) _settingsWatcher.EnableRaisingEvents = false;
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
            _settingsChangedDebounce.Dispose();
            _settingsWatcher?.Dispose();
            _shutdown.Dispose();
        }

        base.Dispose(disposing);
    }
}
