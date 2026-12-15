using System.Diagnostics;
using PhotoWallpaper.Core.Captions;
using PhotoWallpaper.Core.Conversion;
using PhotoWallpaper.Core.OneDrive;
using PhotoWallpaper.Core.Rotation;
using PhotoWallpaper.Core.Scanning;
using PhotoWallpaper.Core.Settings;
using Timer = System.Windows.Forms.Timer;

namespace PhotoWallpaper.ScreenSaver;

/// <summary>
/// Runs the slideshow across all monitor windows: one shared rotation, a different photo on each monitor.
/// </summary>
internal sealed class SlideshowContext : ApplicationContext
{
    /// <summary>How far the mouse must move before the screen saver closes (ignores tiny jitters).</summary>
    private const int MouseMoveThreshold = 10;

    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromMinutes(2) };

    private readonly AppSettings _settings;
    private readonly OneDriveService _oneDrive;
    private IReadOnlyList<string> _localPhotos = Array.Empty<string>();
    private readonly IReadOnlyList<PhotoWindow> _windows;
    private readonly RotationPlanner _planner = new();
    private readonly Timer _timer = new();
    private readonly Timer _parentCheck = new() { Interval = 1000 };
    private readonly CancellationTokenSource _shutdown = new();
    private readonly Point _startCursor = Cursor.Position;
    private readonly IntPtr _previewParent;
    private readonly AppPaths _paths;
    private PhotoDateIndex _photoDates = new();
    private bool _exiting;

    public SlideshowContext(AppSettings settings, AppPaths paths, IReadOnlyList<PhotoWindow> windows, IntPtr previewParent = default)
    {
        _settings = settings;
        _paths = paths;
        _oneDrive = new OneDriveService(paths, () => settings.OneDrive, Http);
        _windows = windows;
        _previewParent = previewParent;

        foreach (var window in windows)
        {
            window.UserActivity += OnUserActivity;
            window.FormClosed += (_, _) => Exit();
            window.Show();
        }

        if (previewParent == IntPtr.Zero)
        {
            Cursor.Hide();
            _windows[0].Activate();
        }
        else
        {
            // Windows doesn't always end the preview process; stop when the preview box goes away.
            _parentCheck.Tick += (_, _) =>
            {
                if (!NativeMethods.IsWindow(_previewParent)) Exit();
            };
            _parentCheck.Start();
        }

        _timer.Interval = (int)settings.ScreenSaver.Interval.TotalMilliseconds;
        _timer.Tick += (_, _) => ShowNext();
        _ = StartAsync();
    }

    private async Task StartAsync()
    {
        foreach (var window in _windows) window.ShowMessage(window.IsPreview ? "" : "Loading photos...");

        ScanResult result;
        try
        {
            // findHeicWithoutJpg: HEIC photos with no JPG are shown directly (decoded in memory).
            result = await Task.Run(() => PhotoScanner.Scan(_settings.Folders, findHeicWithoutJpg: true, _shutdown.Token));

            // "On this day" and spotting copies of a photo start with the photo dates already read (mostly by the
            // wallpaper app).
            _photoDates = await Task.Run(() => PhotoDateIndex.Load(_paths.PhotoDatesFile));
            _planner.SkipDuplicates(DuplicatePhotos.IdentitySource(_photoDates, _oneDrive));
            if (_settings.OnThisDay.IsActive)
            {
                _planner.UseOnThisDay(OnThisDay.DateSource(_photoDates, _oneDrive), () => _settings.OnThisDay);
            }
        }
        catch (OperationCanceledException)
        {
            return;
        }

        // With the Temp folder option, use the JPGs the wallpaper app already converted there (faster to show);
        // a HEIC not converted yet is still decoded directly. The screen saver itself never converts.
        var heics = _settings.ConvertHeicToJpg && _settings.HeicConvertToTempFolder
            ? HeicOutput.PreferConverted(result.HeicWithoutJpg, HeicOutput.DefaultTempFolder)
            : result.HeicWithoutJpg;
        _localPhotos = result.Files.Concat(heics).OrderBy(f => f, StringComparer.OrdinalIgnoreCase).ToList();

        // OneDrive: start from the saved list (made by the wallpaper app or an earlier run) so photos show
        // straight away. With no saved list yet, list OneDrive first. Either way nothing is downloaded until shown.
        var oneDrive = _oneDrive.LoadSavedList();
        if (oneDrive.Count == 0 && _settings.OneDrive.IsConfigured && !IsPreview)
        {
            oneDrive = (await _oneDrive.ScanAsync(cancellationToken: _shutdown.Token)).Photos;
        }
        else if (_settings.OneDrive.IsConfigured && !IsPreview)
        {
            _ = RefreshOneDriveAsync();
        }

        var files = UsePhotos(oneDrive);
        if (files.Count == 0)
        {
            foreach (var window in _windows)
            {
                window.ShowMessage(window.IsPreview
                    ? "No photos"
                    : "No photos found.\nChoose photo folders or OneDrive folders in the screen saver's Settings.");
            }

            return;
        }

        ShowNext();
        _timer.Start();
        if (_settings.OnThisDay.IsActive && !IsPreview) _ = UpdatePhotoDatesAsync();
    }

    /// <summary>Reads the dates of photos not read before, in the background, so they can join "on this day".</summary>
    private async Task UpdatePhotoDatesAsync()
    {
        var photos = _localPhotos;
        try
        {
            var read = await Task.Run(() => _photoDates.Update(photos, _shutdown.Token));
            if (read == 0 || _exiting) return;
            _planner.RefreshPhotoDates();
            await Task.Run(() => _photoDates.Save(_paths.PhotoDatesFile));
        }
        catch (OperationCanceledException)
        {
        }
    }

    private bool IsPreview => _previewParent != IntPtr.Zero;

    private List<string> UsePhotos(IReadOnlyList<OneDrivePhoto> oneDrive)
    {
        var files = _localPhotos.Concat(oneDrive.Select(p => p.Key)).ToList();
        _planner.SetFiles(files, _settings.ScreenSaver.Shuffle, _settings.OneDrive.AlternateWithLocal);
        return files;
    }

    /// <summary>Lists OneDrive again in the background, so photos added since the saved list join the slideshow.</summary>
    private async Task RefreshOneDriveAsync()
    {
        try
        {
            var result = await _oneDrive.ScanAsync(cancellationToken: _shutdown.Token);
            if (!_exiting && result.Problem == null) UsePhotos(result.Photos);
        }
        catch (OperationCanceledException)
        {
        }
    }

    private void ShowNext()
    {
        var batch = _planner.NextBatch(_windows.Count);
        for (var i = 0; i < _windows.Count && i < batch.Count; i++)
        {
            _ = ShowOnWindowAsync(_windows[i], batch[i]);
        }
    }

    /// <summary>
    /// Shows a photo, downloading it first if it's a OneDrive photo that isn't cached yet. Moves on to another
    /// photo if it can't be downloaded or read; after a failed download, prefers photos that need no download.
    /// </summary>
    private async Task ShowOnWindowAsync(PhotoWindow window, string photo)
    {
        var needReady = IsPreview;
        for (var attempt = 0; attempt < 3 && !_exiting; attempt++)
        {
            if (!needReady || IsReady(photo))
            {
                try
                {
                    var file = await _oneDrive.GetLocalFileAsync(photo, _shutdown.Token);
                    if (_exiting) return;
                    if (await window.ShowPhotoAsync(file)) return;
                }
                catch (OperationCanceledException) when (_shutdown.IsCancellationRequested)
                {
                    return;
                }
                catch (Exception ex)
                {
                    Debug.WriteLine($"Could not get '{OneDrivePhotoKey.FileNameOf(photo)}': {ex.Message}");
                    needReady = true;
                }
            }

            photo = NextReady(needReady) ?? photo;
        }
    }

    /// <summary>Local, or a OneDrive photo that's already downloaded.</summary>
    private bool IsReady(string photo) =>
        !OneDrivePhotoKey.IsOneDrive(photo) || (_oneDrive.Find(photo) is { } item && _oneDrive.Cache.IsCached(item));

    private string? NextReady(bool readyOnly)
    {
        for (var i = 0; i < Math.Max(1, _planner.Count); i++)
        {
            var next = _planner.Next();
            if (next == null || !readyOnly || IsReady(next)) return next;
        }

        return null;
    }

    private void OnUserActivity(bool isMouseMove)
    {
        if (isMouseMove)
        {
            // Windows sends a mouse move when a window appears under a still cursor, and mice jitter;
            // only a real move away from where the cursor started counts.
            var position = Cursor.Position;
            if (Math.Abs(position.X - _startCursor.X) <= MouseMoveThreshold &&
                Math.Abs(position.Y - _startCursor.Y) <= MouseMoveThreshold)
            {
                return;
            }
        }

        Exit();
    }

    private void Exit()
    {
        if (_exiting) return;
        _exiting = true;
        _timer.Stop();
        _parentCheck.Stop();
        _shutdown.Cancel();
        if (_previewParent == IntPtr.Zero) Cursor.Show();
        ExitThread();
    }

    protected override void ExitThreadCore()
    {
        foreach (var window in _windows)
        {
            if (!window.IsDisposed) window.Close();
        }

        base.ExitThreadCore();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _timer.Dispose();
            _parentCheck.Dispose();
            _shutdown.Dispose();
            foreach (var window in _windows) window.Dispose();
        }

        base.Dispose(disposing);
    }
}
