using System.Diagnostics;
using PhotoWallpaper.Core.Conversion;
using PhotoWallpaper.Core.OneDrive;
using PhotoWallpaper.Core.Scanning;
using PhotoWallpaper.Core.Theming;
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
    private readonly ContextMenuStrip _menu = new();
    private readonly ThemeWatcher _themeWatcher = new();

    // Windows won't start the screen saver during a Miracast session; this starts it instead.
    private readonly IdleScreenSaverStarter _screenSaverStarter = new();

    // Windows reports every background change, ours included; wait for it to settle before comparing.
    private readonly Timer _desktopChangedDebounce = new() { Interval = 1500 };

    // A display scale change resizes the taskbar without always telling us; check the layout now and then.
    private readonly Timer _layoutCheck = new() { Interval = 30_000 };

    /// <summary>
    /// The photo on each monitor, left to right. One entry when the same photo is on all monitors.
    /// A local file path, or a OneDrive photo key (see <see cref="OneDrivePhotoKey"/>).
    /// </summary>
    private IReadOnlyList<string> _currentPhotos = Array.Empty<string>();

    /// <summary>Photos from the local folders (including converted HEIC JPGs).</summary>
    private IReadOnlyList<string> _localPhotos = Array.Empty<string>();

    /// <summary>Photos from OneDrive, as keys; each is downloaded only when it's about to be shown.</summary>
    private IReadOnlyList<string> _oneDrivePhotos = Array.Empty<string>();

    /// <summary>What OneDrive is doing right now (listing, downloading), for the tooltip.</summary>
    private string? _oneDriveStatus;

    /// <summary>The "sign in to OneDrive again" balloon is shown once per run, not on every change.</summary>
    private bool _oneDriveSignInNotified;

    /// <summary>
    /// The files actually handed to Windows. With the date/place turned on these are the captioned copies
    /// in the cache folder, not the photos, so both count as "ours" when checking whether Windows took over.
    /// </summary>
    private IReadOnlyList<string> _currentWallpaperFiles = Array.Empty<string>();

    private readonly WallpaperComposer _composer;
    private int _applyVersion;

    /// <summary>The monitor and taskbar layout the current captions were placed for.</summary>
    private IReadOnlyList<MonitorArea> _screenLayout = Array.Empty<MonitorArea>();

    /// <summary>The settings that change how the current photos look; a change means redrawing them.</summary>
    private (Core.Settings.WallpaperStyle Style, bool ShowDate, bool ShowLocation) _appearance;
    private SettingsEditorForm? _settingsForm;
    private bool _paused;

    /// <summary>Why the rotation paused itself (a Windows theme or slideshow took over); null if it didn't.</summary>
    private string? _pausedBecause;
    private int _accentRequest;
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

        var menu = _menu;
        menu.Items.Add(new ToolStripMenuItem("Next wallpaper", null, (_, _) =>
        {
            // Asking for the next photo means taking the desktop back from a theme or slideshow.
            if (_pausedBecause != null) TogglePause();
            ShowNextWallpaper(restartTimer: true);
        }));
        menu.Items.Add(_pauseItem);
        menu.Items.Add(_rescanItem);
        menu.Items.Add(_openCurrentItem);
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(new ToolStripMenuItem("Settings...", null, (_, _) => ShowSettings()) { Font = new Font(menu.Font, FontStyle.Bold) });
        menu.Items.Add(new ToolStripMenuItem("About...", null, (_, _) => ShowSettings(SettingsPage.About)));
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

        _rotationTimer.Tick += (_, _) =>
        {
            // Catch a theme applied while no change notification arrived, before overwriting its background.
            if (CheckDesktopTakenOver()) return;
            ShowNextWallpaper(restartTimer: false);
        };

        // Windows theme integration: menu colors follow light/dark and the accent, and a theme or
        // slideshow that replaces the background pauses the rotation instead of being overwritten.
        ApplyMenuTheme();
        _themeWatcher.ColorsChanged += (_, _) => ApplyMenuTheme();
        // Moving, resizing or auto-hiding the taskbar also arrives as a desktop change (SPI_SETWORKAREA);
        // a monitor being added, removed or resized arrives as a display change.
        _themeWatcher.DesktopChanged += (_, _) => RestartDesktopDebounce();
        Microsoft.Win32.SystemEvents.DisplaySettingsChanged += OnDisplaySettingsChanged;
        _desktopChangedDebounce.Tick += (_, _) =>
        {
            _desktopChangedDebounce.Stop();
            if (!CheckDesktopTakenOver()) RedrawIfScreenLayoutChanged();
        };
        _layoutCheck.Tick += (_, _) =>
        {
            if (_pausedBecause == null) RedrawIfScreenLayoutChanged();
        };
        _layoutCheck.Start();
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

        _screenSaverStarter.Start();
        _ = StartAsync();
    }

    private async Task StartAsync()
    {
        // Start with the saved OneDrive list so its photos are available straight away (it's refreshed in the scan).
        _oneDrivePhotos = _services.OneDrive.LoadSavedList().Select(p => p.Key).ToList();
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
        ApplyMenuTheme();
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

    private void OnDisplaySettingsChanged(object? sender, EventArgs e) => RestartDesktopDebounce();

    private void RestartDesktopDebounce()
    {
        _desktopChangedDebounce.Stop();
        _desktopChangedDebounce.Start();
    }

    /// <summary>
    /// Redraws the current photos when the taskbar or a monitor moved since they were drawn, so the
    /// date and place stay above the taskbar. Our own wallpaper changes don't change the layout, so
    /// this doesn't loop.
    /// </summary>
    private void RedrawIfScreenLayoutChanged()
    {
        var settings = _services.Settings;
        if (!settings.ShowDate && !settings.ShowLocation) return;
        if (_currentPhotos.Count == 0) return;
        if (WallpaperComposer.CurrentScreenLayout().SequenceEqual(_screenLayout)) return;
        RedrawCurrentWallpaper();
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

                var missing = result.MissingFolders.ToList();
                _missingFolders = missing;
                UsePhotos(result.Files);

                // At the end of the scan, convert HEIC photos that have no JPG yet, then add the new JPGs.
                var converted = 0;
                if (settings.ConvertHeicToJpg && result.HeicWithoutJpg.Count > 0)
                {
                    // In the Temp folder option, JPGs already converted there are reused and join the rotation.
                    converted = await ConvertHeicAsync(
                        result.HeicWithoutJpg,
                        result.Files,
                        settings.HeicJpegQuality,
                        settings.HeicConvertToTempFolder ? HeicOutput.DefaultTempFolder : null);
                }

                // Then list the OneDrive folders: names and dates only, no photos are downloaded here.
                var oneDrive = await ScanOneDriveAsync();
                missing.AddRange(oneDrive.MissingFolders.Select(f => "OneDrive " + f));
                _missingFolders = missing;

                if (showResult && !_rescanQueued)
                {
                    var text = $"Found {result.Files.Count + converted} photo(s) in {settings.Folders.Count} folder(s).";
                    if (converted > 0) text += $" Added {converted} HEIC photo(s) as JPG.";
                    if (settings.OneDrive.IsConfigured) text += $" OneDrive: {oneDrive.Photos.Count} photo(s).";
                    if (oneDrive.Problem != null) text += " " + oneDrive.Problem;
                    if (missing.Count > 0) text += $" Not found: {string.Join(", ", missing)}";
                    var warn = missing.Count > 0 || oneDrive.Problem != null;
                    Notify("Photo Wallpaper", text, warn ? ToolTipIcon.Warning : ToolTipIcon.Info);
                }

                // Last, read the dates of new local photos for "on this day" (only those not read before).
                await UpdatePhotoDatesAsync();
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

    /// <summary>
    /// Hands a new set of local photos to the rotation, together with the OneDrive photos, changing the
    /// wallpaper if a current photo is gone.
    /// </summary>
    private void UsePhotos(IReadOnlyList<string> localFiles)
    {
        _localPhotos = localFiles;
        var all = localFiles.Concat(_oneDrivePhotos).ToList();
        var hadPhotos = _services.Planner.Count > 0;
        _services.Planner.SetFiles(all, _services.Settings.Shuffle, _services.Settings.OneDrive.AlternateWithLocal);

        // While a Windows theme or slideshow owns the desktop, leave its background alone.
        if (_pausedBecause != null) return;

        var available = new HashSet<string>(all, StringComparer.OrdinalIgnoreCase);
        if (!hadPhotos || _currentPhotos.Count == 0 || _currentPhotos.Any(p => !available.Contains(p) || !IsAvailable(p)))
        {
            ShowNextWallpaper(restartTimer: true);
        }
    }

    private bool IsAvailable(string photo) => _services.OneDrive.IsAvailable(photo);

    /// <summary>
    /// Reads the EXIF date of each local photo not read before (the first time, every photo, which can take a
    /// while), saves the dates, and lets "on this day" find its photos again. OneDrive dates come with the list.
    /// </summary>
    private async Task UpdatePhotoDatesAsync()
    {
        var photos = _localPhotos;
        var dates = _services.PhotoDates;
        try
        {
            var read = await Task.Run(() => dates.Update(photos, _shutdown.Token), _shutdown.Token);
            if (read > 0) await Task.Run(() => dates.Save(_services.Paths.PhotoDatesFile));
        }
        catch (OperationCanceledException)
        {
            dates.Save(_services.Paths.PhotoDatesFile);
            throw;
        }

        _services.Planner.RefreshPhotoDates();
    }

    /// <summary>
    /// Lists the OneDrive folders again and updates the rotation. If OneDrive can't be reached or the sign-in
    /// expired, the saved list is kept, so photos already downloaded keep showing.
    /// </summary>
    private async Task<OneDriveScanResult> ScanOneDriveAsync()
    {
        if (!_services.Settings.OneDrive.IsConfigured && _oneDrivePhotos.Count == 0) return OneDriveScanResult.NotConfigured;

        var progress = new Progress<int>(count =>
        {
            _oneDriveStatus = $"listing OneDrive: {count} photos";
            UpdateTooltip();
        });

        try
        {
            var result = await _services.OneDrive.ScanAsync(progress, _shutdown.Token);
            _oneDrivePhotos = result.Photos.Select(p => p.Key).ToList();
            UsePhotos(_localPhotos);

            if (result.SignInRequired && !_oneDriveSignInNotified)
            {
                _oneDriveSignInNotified = true;
                Notify("OneDrive sign-in needed",
                    (result.Problem ?? "Sign in to OneDrive again.") + " OneDrive photos already downloaded still show.",
                    ToolTipIcon.Warning);
            }

            return result;
        }
        finally
        {
            _oneDriveStatus = null;
            UpdateTooltip();
        }
    }

    /// <summary>Converts HEIC photos on a background thread and adds the resulting JPGs to the rotation.</summary>
    /// <returns>How many JPGs were added.</returns>
    /// <param name="outputFolder">Null to save each JPG next to its HEIC; otherwise the Temp folder to use.</param>
    private async Task<int> ConvertHeicAsync(
        IReadOnlyList<string> heicFiles, IReadOnlyList<string> scannedFiles, int quality, string? outputFolder)
    {
        var progress = new Progress<(int Done, int Total)>(p =>
        {
            _conversionStatus = $"converting HEIC {p.Done}/{p.Total}";
            UpdateTooltip();
        });

        try
        {
            var conversion = await Task.Run(
                () => _services.HeicConverter.Convert(heicFiles, quality, progress, _shutdown.Token, outputFolder), _shutdown.Token);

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
        var monitors = DesktopWallpaper.GetMonitors();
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
        // While a Windows theme or slideshow owns the desktop, leave its background alone.
        if (_pausedBecause != null) return;

        var monitors = DesktopWallpaper.GetMonitors();
        if (_currentPhotos.Count == PhotosNeeded(monitors) && _currentPhotos.All(IsAvailable))
        {
            _ = ApplyWallpaperAsync(_currentPhotos, monitors);
        }
        else
        {
            ShowNextWallpaper(restartTimer: false);
        }
    }

    /// <summary>
    /// Gets each photo as a local file (downloading OneDrive photos that aren't cached yet), draws the date and
    /// place onto each monitor's picture (on a background thread), then hands the images to Windows.
    /// If a newer change starts meanwhile, this one is dropped.
    /// </summary>
    private async Task ApplyWallpaperAsync(IReadOnlyList<string> photos, IReadOnlyList<WallpaperMonitor> monitors)
    {
        var version = ++_applyVersion;
        var settings = _services.Settings;
        var primary = Screen.PrimaryScreen?.Bounds ?? new Rectangle(0, 0, 1920, 1080);
        var layout = WallpaperComposer.CurrentScreenLayout();

        var shown = new List<string>();
        var files = new List<string>();
        foreach (var photo in photos)
        {
            if (await GetLocalFileAsync(photo, shown) is { } resolved)
            {
                shown.Add(resolved.Photo);
                files.Add(resolved.File);
            }
        }

        if (version != _applyVersion || _pausedBecause != null || files.Count == 0)
        {
            UpdateTooltip();
            return;
        }

        ComposedWallpaper composed;
        try
        {
            composed = await Task.Run(() => _composer.Compose(files, monitors, settings, primary));
        }
        catch (Exception ex)
        {
            // A photo GDI+ can't draw still makes a good wallpaper without the caption.
            Debug.WriteLine($"Could not add the caption: {ex}");
            composed = new ComposedWallpaper(files, settings.WallpaperStyle);
        }

        // A newer change started, or Windows took over the desktop while the pictures were being drawn.
        if (version != _applyVersion || _pausedBecause != null) return;

        try
        {
            DesktopWallpaper.Apply(composed.Images, composed.Style, monitors);
            _currentPhotos = shown;
            _currentWallpaperFiles = composed.Images.Concat(files).ToList();
            _screenLayout = layout;
            if (settings.WindowsTheme.AccentFromPhoto) UpdateAccentColor(PhotoOnPrimaryMonitor(files, monitors));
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
    /// The local file for a photo: a local photo as it is, or a OneDrive photo from the cache, downloaded now if
    /// needed. If it can't be had (offline, sign-in expired, deleted), another photo that's ready without a
    /// download is used instead. Returns null if there's none.
    /// </summary>
    private async Task<(string Photo, string File)?> GetLocalFileAsync(string photo, IReadOnlyCollection<string> alreadyChosen)
    {
        var candidate = photo;
        for (var attempt = 0; attempt < 3; attempt++)
        {
            var downloading = OneDrivePhotoKey.IsOneDrive(candidate) &&
                              _services.OneDrive.Find(candidate) is { } item && !_services.OneDrive.Cache.IsCached(item);
            try
            {
                if (downloading)
                {
                    _oneDriveStatus = "downloading from OneDrive";
                    UpdateTooltip();
                }

                return (candidate, await _services.OneDrive.GetLocalFileAsync(candidate, _shutdown.Token));
            }
            catch (OperationCanceledException) when (_shutdown.IsCancellationRequested)
            {
                return null;
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"Could not get '{OneDrivePhotoKey.FileNameOf(candidate)}': {ex.Message}");
                if (ex is OneDriveSignInRequiredException && !_oneDriveSignInNotified)
                {
                    _oneDriveSignInNotified = true;
                    Notify("OneDrive sign-in needed", ex.Message + " OneDrive photos already downloaded still show.", ToolTipIcon.Warning);
                }
            }
            finally
            {
                if (downloading) _oneDriveStatus = null;
            }

            // Fall back to a photo that doesn't need downloading.
            var replacement = NextReadyPhoto(alreadyChosen);
            if (replacement == null) return null;
            candidate = replacement;
        }

        return null;
    }

    /// <summary>The next photo in the rotation that can be shown without a download: local, or already cached.</summary>
    private string? NextReadyPhoto(IReadOnlyCollection<string> exclude)
    {
        for (var i = 0; i < _services.Planner.Count; i++)
        {
            var next = _services.Planner.Next();
            if (next == null) return null;
            if (exclude.Contains(next, StringComparer.OrdinalIgnoreCase)) continue;

            var ready = OneDrivePhotoKey.IsOneDrive(next)
                ? _services.OneDrive.Find(next) is { } item && _services.OneDrive.Cache.IsCached(item)
                : File.Exists(next);
            if (ready) return next;
        }

        return null;
    }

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
                if (!IsAvailable(photo)) continue;
                if (canBeDistinct && photos.Contains(photo, StringComparer.OrdinalIgnoreCase)) continue;
                photos.Add(photo);
            }
        }

        return photos;
    }

    private void TogglePause()
    {
        _paused = !_paused;
        _pausedBecause = null;
        _pauseItem.Text = _paused ? "Resume" : "Pause";
        if (_paused) _rotationTimer.Stop();
        else _rotationTimer.Start();
        UpdateTooltip();
    }

    // ---------------------------------------------------------------- Windows theme integration

    /// <summary>Draws the tray menu in the chosen appearance and the Windows accent color.</summary>
    private void ApplyMenuTheme()
    {
        _menu.Renderer = ThemeApplier.MenuRenderer(WindowsColors.PaletteFor(_services.Settings.WindowsTheme.Appearance));
    }

    /// <summary>
    /// If a Windows theme or slideshow has replaced the background and the user wants the app to step aside,
    /// pauses the rotation and says so. Returns true when the rotation is (now) paused for that reason.
    /// </summary>
    private bool CheckDesktopTakenOver()
    {
        if (_pausedBecause != null) return true;
        if (_paused || !_services.Settings.WindowsTheme.PauseWhenWindowsChangesWallpaper) return false;

        var state = DesktopWallpaper.GetState();
        if (state == null) return false;

        var change = WallpaperOwnership.Detect(_currentPhotos.Concat(_currentWallpaperFiles), state.PerMonitor, state.SlideshowConfigured);
        if (change == WallpaperChange.None) return false;

        _paused = true;
        _pausedBecause = change == WallpaperChange.WindowsSlideshow ? "Windows slideshow is on" : "Windows theme changed the background";
        _pauseItem.Text = "Resume (take back the desktop)";
        _rotationTimer.Stop();
        UpdateTooltip();
        Notify(
            "Photo Wallpaper paused",
            change == WallpaperChange.WindowsSlideshow
                ? "Windows' own slideshow is now changing the background. Choose Resume to use your photo folders again."
                : "A Windows theme or another app changed the background. Choose Resume to use your photo folders again.",
            ToolTipIcon.Info);
        return true;
    }

    /// <summary>The photo shown on the main monitor (where the taskbar and Start are).</summary>
    private static string PhotoOnPrimaryMonitor(IReadOnlyList<string> photos, IReadOnlyList<WallpaperMonitor> monitors)
    {
        var primary = Screen.PrimaryScreen?.Bounds;
        for (var i = 0; i < monitors.Count && photos.Count > 1; i++)
        {
            if (monitors[i].Bounds == primary) return photos[i % photos.Count];
        }

        return photos[0];
    }

    /// <summary>Sets the Windows accent color from <paramref name="photo"/>, off the UI thread.</summary>
    private void UpdateAccentColor(string photo)
    {
        var request = Interlocked.Increment(ref _accentRequest);
        _ = Task.Run(() =>
        {
            try
            {
                var accent = WindowsColors.PickAccentFromPhoto(photo);

                // A newer wallpaper change wins; a gray photo leaves the accent as it is.
                if (accent is { } color && request == Volatile.Read(ref _accentRequest)) WindowsColors.SetAccentColor(color);
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"Could not set the accent color from '{photo}': {ex.Message}");
            }
        });
    }

    /// <summary>Lists the photo on each monitor so it can be found in Explorer.</summary>
    private void BuildCurrentPhotosMenu()
    {
        _openCurrentItem.DropDownItems.Clear();
        var photos = _currentPhotos.Where(IsAvailable).ToList();
        _openCurrentItem.Enabled = photos.Count > 0;
        _openCurrentItem.Text = photos.Count > 1 ? "Show current photos in folder" : "Show current photo in folder";
        for (var i = 0; i < photos.Count; i++)
        {
            var photo = photos[i];
            var name = OneDrivePhotoKey.FileNameOf(photo) + (OneDrivePhotoKey.IsOneDrive(photo) ? " (OneDrive)" : "");
            var label = photos.Count > 1 ? $"Monitor {i + 1}: {name}" : name;
            _openCurrentItem.DropDownItems.Add(label, null, (_, _) => Reveal(photo));
        }
    }

    /// <summary>Shows a local photo in Explorer, or opens a OneDrive photo in OneDrive in the browser.</summary>
    private void Reveal(string photo)
    {
        try
        {
            if (OneDrivePhotoKey.IsOneDrive(photo))
            {
                if (_services.OneDrive.WebUrlOf(photo) is { } url) Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
                return;
            }

            if (!File.Exists(photo)) return;
            Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{photo}\"") { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"Could not show '{photo}': {ex.Message}");
        }
    }

    private void ShowSettings(SettingsPage? page = null)
    {
        if (_settingsForm is { IsDisposed: false })
        {
            if (page.HasValue) _settingsForm.ShowPage(page.Value);
            _settingsForm.Activate();
            return;
        }

        // The window saves to the shared file; the file watcher would notice too, but reacting
        // straight away makes Save feel immediate (and shows the "found N photos" balloon).
        _settingsForm = new SettingsEditorForm(
            _services.Store,
            page ?? (_services.Planner.Count == 0 ? SettingsPage.Folders : SettingsPage.Wallpaper),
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
        var state = _paused
            ? _pausedBecause != null ? $"paused ({_pausedBecause})" : "paused"
            : $"every {Describe(_services.Settings.Interval)}";
        var text = _scanning && count == 0
            ? "Photo Wallpaper - scanning folders..."
            : count == 0
                ? "Photo Wallpaper - no photos found"
                : $"Photo Wallpaper - {count} photos, {state}";
        if (_conversionStatus != null) text += $" ({_conversionStatus})";
        if (_oneDriveStatus != null) text += $" ({_oneDriveStatus})";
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
        _desktopChangedDebounce.Stop();
        _layoutCheck.Stop();
        _screenSaverStarter.Stop();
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
            _desktopChangedDebounce.Dispose();
            _layoutCheck.Dispose();
            _themeWatcher.Dispose();
            _screenSaverStarter.Dispose();
            Microsoft.Win32.SystemEvents.DisplaySettingsChanged -= OnDisplaySettingsChanged;
            _menu.Dispose();
            _settingsWatcher?.Dispose();
            _shutdown.Dispose();
        }

        base.Dispose(disposing);
    }
}
