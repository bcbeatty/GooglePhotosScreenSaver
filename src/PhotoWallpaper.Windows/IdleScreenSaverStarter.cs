using System.Diagnostics;
using System.Runtime.InteropServices;
using Microsoft.Win32;
using PhotoWallpaper.Core.ScreenSaver;
using Timer = System.Windows.Forms.Timer;

namespace PhotoWallpaper.Windows;

/// <summary>
/// Starts the Windows screen saver when Windows won't because a Miracast session keeps the display on.
/// Uses the screen saver and wait time chosen in Windows' Screen Saver Settings. Best-effort: any failure
/// is logged and ignored.
/// </summary>
public sealed class IdleScreenSaverStarter : IDisposable
{
    private const int SpiGetScreenSaveTimeout = 0x000E;
    private const int SpiGetScreenSaveActive = 0x0010;
    private const int SpiGetScreenSaverRunning = 0x0072;
    private const int SpiGetScreenSaveSecure = 0x0076;

    private readonly Timer _timer = new() { Interval = 5000 };
    private Process? _started;
    private uint? _startedForInputTick;

    public IdleScreenSaverStarter()
    {
        _timer.Tick += (_, _) => Check();
    }

    public void Start() => _timer.Start();

    public void Stop() => _timer.Stop();

    private void Check()
    {
        try
        {
            var (idle, lastInputTick) = IdleTime();
            var timeout = TimeSpan.FromSeconds(GetInt(SpiGetScreenSaveTimeout));

            // The usual case: someone is using the computer. Skip the rest of the checks.
            if (!ScreenSaverFallback.IdleLongEnough(idle, timeout)) return;

            var path = ConfiguredScreenSaver();
            var snapshot = new IdleSnapshot(
                idle,
                lastInputTick,
                ScreenSaverEnabled: GetInt(SpiGetScreenSaveActive) != 0,
                timeout,
                ScreenSaverConfigured: path != null,
                WindowsScreenSaverRunning: GetInt(SpiGetScreenSaverRunning) != 0,
                UserBusy: UserBusy(),
                MiracastSessionActive: MiracastSessionActive());

            var running = _started is { HasExited: false };
            if (!ScreenSaverFallback.ShouldStart(snapshot, _startedForInputTick, running)) return;

            _startedForInputTick = lastInputTick;
            StartScreenSaver(path!, lockWhenDone: GetInt(SpiGetScreenSaveSecure) != 0);
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"Idle screen saver check failed: {ex.Message}");
        }
    }

    private void StartScreenSaver(string path, bool lockWhenDone)
    {
        _started?.Dispose();
        _started = Process.Start(new ProcessStartInfo(path, "/s") { UseShellExecute = false });
        if (_started == null || !lockWhenDone) return;

        // "On resume, display logon screen" only works when Windows starts the screen saver; do it here instead.
        _started.EnableRaisingEvents = true;
        _started.Exited += (_, _) =>
        {
            if (!LockWorkStation()) Debug.WriteLine("LockWorkStation failed.");
        };
    }

    /// <summary>The screen saver chosen in Windows, or null if none is chosen or the file is gone.</summary>
    private static string? ConfiguredScreenSaver()
    {
        using var key = Registry.CurrentUser.OpenSubKey(@"Control Panel\Desktop");
        if (key?.GetValue("SCRNSAVE.EXE") is not string value || string.IsNullOrWhiteSpace(value)) return null;
        var path = Environment.ExpandEnvironmentVariables(value);
        return File.Exists(path) ? path : null;
    }

    /// <summary>
    /// Windows runs MiracastPowerManager.exe while a Miracast session is open; it is what holds the
    /// "display required" request that stops the screen saver.
    /// </summary>
    private static bool MiracastSessionActive()
    {
        var processes = Process.GetProcessesByName("MiracastPowerManager");
        foreach (var process in processes) process.Dispose();
        return processes.Length > 0;
    }

    /// <summary>A full-screen app, game or presentation is running, or the session is locked.</summary>
    private static bool UserBusy()
    {
        if (SHQueryUserNotificationState(out var state) != 0) return false;

        // QUNS_NOT_PRESENT (1), QUNS_BUSY (2), QUNS_RUNNING_D3D_FULL_SCREEN (3), QUNS_PRESENTATION_MODE (4).
        return state is >= 1 and <= 4;
    }

    private static (TimeSpan Idle, uint LastInputTick) IdleTime()
    {
        var info = new LastInputInfo { Size = (uint)Marshal.SizeOf<LastInputInfo>() };
        if (!GetLastInputInfo(ref info)) return (TimeSpan.Zero, 0);
        var idleMs = unchecked((uint)Environment.TickCount - info.Time);
        return (TimeSpan.FromMilliseconds(idleMs), info.Time);
    }

    private static int GetInt(int action)
    {
        var value = 0;
        return SystemParametersInfo(action, 0, ref value, 0) ? value : 0;
    }

    public void Dispose()
    {
        _timer.Dispose();
        _started?.Dispose();
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct LastInputInfo
    {
        public uint Size;
        public uint Time;
    }

    [DllImport("user32.dll")]
    private static extern bool GetLastInputInfo(ref LastInputInfo info);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool SystemParametersInfo(int uiAction, int uiParam, ref int pvParam, int fWinIni);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool LockWorkStation();

    [DllImport("shell32.dll")]
    private static extern int SHQueryUserNotificationState(out int state);
}
