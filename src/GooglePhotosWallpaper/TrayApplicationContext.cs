using System.Diagnostics;
using GooglePhotosWallpaper.Core.Models;
using Timer = System.Windows.Forms.Timer;

namespace GooglePhotosWallpaper;

/// <summary>
/// Runs in the notification area: changes the wallpaper on a timer and re-syncs albums periodically.
/// </summary>
internal sealed class TrayApplicationContext : ApplicationContext
{
    private readonly AppServices _services;
    private readonly NotifyIcon _icon;
    private readonly Timer _rotationTimer = new();
    private readonly Timer _syncTimer = new();
    private readonly ToolStripMenuItem _pauseItem;
    private readonly ToolStripMenuItem _syncItem;
    private readonly CancellationTokenSource _shutdown = new();
    private SettingsForm? _settingsForm;
    private bool _paused;
    private bool _syncing;

    public TrayApplicationContext(AppServices services)
    {
        _services = services;

        _pauseItem = new ToolStripMenuItem("Pause", null, (_, _) => TogglePause());
        _syncItem = new ToolStripMenuItem("Sync now", null, async (_, _) => await SyncAsync(refreshAlbumList: true, showErrors: true));

        var menu = new ContextMenuStrip();
        menu.Items.Add(new ToolStripMenuItem("Next wallpaper", null, (_, _) => ShowNextWallpaper(restartTimer: true)));
        menu.Items.Add(_pauseItem);
        menu.Items.Add(_syncItem);
        menu.Items.Add(new ToolStripMenuItem("Open photo cache folder", null, (_, _) => OpenFolder(_services.Paths.CacheDirectory)));
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(new ToolStripMenuItem("Settings...", null, (_, _) => ShowSettings()) { Font = new Font(menu.Font, FontStyle.Bold) });
        menu.Items.Add(new ToolStripMenuItem("Exit", null, (_, _) => ExitThread()));

        _icon = new NotifyIcon
        {
            Icon = SystemIcons.Application,
            Text = "Google Photos Wallpaper",
            ContextMenuStrip = menu,
            Visible = true,
        };
        _icon.DoubleClick += (_, _) => ShowSettings();

        _rotationTimer.Tick += (_, _) => ShowNextWallpaper(restartTimer: false);
        _syncTimer.Tick += async (_, _) => await SyncAsync(refreshAlbumList: true, showErrors: false);

        _ = StartAsync();
    }

    private async Task StartAsync()
    {
        ApplySchedule();
        ReloadPhotos();
        ShowNextWallpaper(restartTimer: true);

        var secrets = _services.ResolveClientSecretsPath();
        if (secrets != null && await _services.Auth.HasStoredTokenAsync())
        {
            try
            {
                await _services.Auth.SignInAsync(secrets, _shutdown.Token);
                await SyncAsync(refreshAlbumList: true, showErrors: false);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                Notify("Could not sign in to Google Photos", ex.Message, ToolTipIcon.Warning);
            }
        }
        else if (_services.Collections.GetAll().Count == 0)
        {
            Notify("Google Photos Wallpaper", "Double-click this icon to sign in and choose your collections.", ToolTipIcon.Info);
            ShowSettings();
        }
    }

    /// <summary>Called after settings change: re-applies timers and the photo set.</summary>
    public void OnSettingsSaved()
    {
        StartupRegistration.Apply(_services.Settings.StartWithWindows);
        ApplySchedule();
        ReloadPhotos();
        if (_services.Planner.Current == null || !File.Exists(_services.Planner.Current))
        {
            ShowNextWallpaper(restartTimer: true);
        }

        // Download anything newly selected.
        _ = SyncAsync(refreshAlbumList: false, showErrors: true);
    }

    private void ApplySchedule()
    {
        var settings = _services.Settings;

        _rotationTimer.Stop();
        _rotationTimer.Interval = (int)settings.Interval.TotalMilliseconds;
        if (!_paused) _rotationTimer.Start();

        _syncTimer.Stop();
        if (settings.AlbumSyncHours > 0)
        {
            _syncTimer.Interval = (int)TimeSpan.FromHours(Math.Min(settings.AlbumSyncHours, 24 * 7)).TotalMilliseconds;
            _syncTimer.Start();
        }

        UpdateTooltip();
    }

    private void ReloadPhotos()
    {
        var settings = _services.Settings;
        var files = _services.Collections.GetPhotoFiles(settings.SelectedCollectionIds);
        _services.Planner.SetFiles(files, settings.Shuffle);
        UpdateTooltip();
    }

    private void ShowNextWallpaper(bool restartTimer)
    {
        if (restartTimer && !_paused)
        {
            _rotationTimer.Stop();
            _rotationTimer.Start();
        }

        // Skip files that disappeared (e.g. removed by a sync) rather than failing.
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

    private async Task SyncAsync(bool refreshAlbumList, bool showErrors)
    {
        if (_syncing || !_services.Auth.IsSignedIn) return;
        _syncing = true;
        _syncItem.Enabled = false;
        try
        {
            if (refreshAlbumList)
            {
                await _services.Sync.RefreshAlbumListAsync(_shutdown.Token);
            }

            var albumIds = _services.Collections.GetAll()
                .Where(c => c.Source == CollectionSource.AppAlbum && _services.Settings.SelectedCollectionIds.Contains(c.Id))
                .Select(c => c.Id);
            await _services.Sync.SyncCollectionsAsync(albumIds, null, _shutdown.Token);

            var hadPhotos = _services.Planner.Count > 0;
            ReloadPhotos();
            if (!hadPhotos) ShowNextWallpaper(restartTimer: true);
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception ex)
        {
            if (showErrors) Notify("Sync failed", ex.Message, ToolTipIcon.Error);
            Debug.WriteLine(ex);
        }
        finally
        {
            _syncing = false;
            _syncItem.Enabled = true;
        }
    }

    private void TogglePause()
    {
        _paused = !_paused;
        _pauseItem.Text = _paused ? "Resume" : "Pause";
        if (_paused) _rotationTimer.Stop();
        else _rotationTimer.Start();
        UpdateTooltip();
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
        var text = count == 0 ? "Google Photos Wallpaper - no photos selected" : $"Google Photos Wallpaper - {count} photos, {state}";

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

    private static void OpenFolder(string path)
    {
        Directory.CreateDirectory(path);
        Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
    }

    protected override void ExitThreadCore()
    {
        _shutdown.Cancel();
        _rotationTimer.Stop();
        _syncTimer.Stop();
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
            _syncTimer.Dispose();
            _shutdown.Dispose();
            _services.Dispose();
        }

        base.Dispose(disposing);
    }
}
