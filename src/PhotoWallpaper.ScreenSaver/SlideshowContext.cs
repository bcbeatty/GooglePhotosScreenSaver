using System.Diagnostics;
using PhotoWallpaper.Core.Conversion;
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

    private readonly AppSettings _settings;
    private readonly IReadOnlyList<PhotoWindow> _windows;
    private readonly RotationPlanner _planner = new();
    private readonly Timer _timer = new();
    private readonly Timer _parentCheck = new() { Interval = 1000 };
    private readonly CancellationTokenSource _shutdown = new();
    private readonly Point _startCursor = Cursor.Position;
    private readonly IntPtr _previewParent;
    private bool _exiting;

    public SlideshowContext(AppSettings settings, IReadOnlyList<PhotoWindow> windows, IntPtr previewParent = default)
    {
        _settings = settings;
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
        var files = result.Files.Concat(heics).OrderBy(f => f, StringComparer.OrdinalIgnoreCase).ToList();
        _planner.SetFiles(files, _settings.ScreenSaver.Shuffle);

        if (files.Count == 0)
        {
            foreach (var window in _windows)
            {
                window.ShowMessage(window.IsPreview
                    ? "No photos"
                    : "No photos found.\nChoose photo folders in the screen saver's Settings.");
            }

            return;
        }

        ShowNext();
        _timer.Start();
    }

    private void ShowNext()
    {
        var batch = _planner.NextBatch(_windows.Count);
        for (var i = 0; i < _windows.Count && i < batch.Count; i++)
        {
            _ = ShowOnWindowAsync(_windows[i], batch[i]);
        }
    }

    /// <summary>Shows a photo, moving on to another one if it can't be read.</summary>
    private async Task ShowOnWindowAsync(PhotoWindow window, string path)
    {
        for (var attempt = 0; attempt < 3 && !_exiting; attempt++)
        {
            if (await window.ShowPhotoAsync(path)) return;
            path = _planner.Next() ?? path;
        }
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
