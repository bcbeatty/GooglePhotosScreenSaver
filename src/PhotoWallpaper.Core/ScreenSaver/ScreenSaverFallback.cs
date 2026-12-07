namespace PhotoWallpaper.Core.ScreenSaver;

/// <summary>What the tray app sees when deciding whether to start the screen saver itself.</summary>
/// <param name="Idle">Time since the last keyboard or mouse input.</param>
/// <param name="LastInputTick">When that input happened (Windows tick count); identifies one idle stretch.</param>
/// <param name="ScreenSaverEnabled">The screen saver is turned on in Windows.</param>
/// <param name="Timeout">The screen saver wait time set in Windows.</param>
/// <param name="ScreenSaverConfigured">Windows has a screen saver file chosen and it exists.</param>
/// <param name="WindowsScreenSaverRunning">Windows has started the screen saver itself.</param>
/// <param name="UserBusy">A full-screen app, game or presentation is running, or the session is locked.</param>
/// <param name="MiracastSessionActive">A Miracast session is open, which stops Windows from starting the screen saver.</param>
public sealed record IdleSnapshot(
    TimeSpan Idle,
    uint LastInputTick,
    bool ScreenSaverEnabled,
    TimeSpan Timeout,
    bool ScreenSaverConfigured,
    bool WindowsScreenSaverRunning,
    bool UserBusy,
    bool MiracastSessionActive);

/// <summary>
/// While a Miracast session is open, Windows keeps the display on and never starts the screen saver.
/// The tray app then starts it itself once the computer has been idle for the Windows wait time.
/// </summary>
public static class ScreenSaverFallback
{
    /// <summary>Extra wait past the Windows timeout, so Windows gets the first chance to start it.</summary>
    public static readonly TimeSpan Grace = TimeSpan.FromSeconds(5);

    /// <summary>True when the idle time is long enough that a check is worth the rest of the snapshot.</summary>
    public static bool IdleLongEnough(TimeSpan idle, TimeSpan timeout) => timeout > TimeSpan.Zero && idle >= timeout + Grace;

    /// <param name="snapshot">The current state.</param>
    /// <param name="startedForInputTick">The <see cref="IdleSnapshot.LastInputTick"/> of the idle stretch it was last started in, if any.</param>
    /// <param name="startedStillRunning">The screen saver this app started is still running.</param>
    public static bool ShouldStart(IdleSnapshot snapshot, uint? startedForInputTick, bool startedStillRunning)
    {
        if (!snapshot.ScreenSaverEnabled || !snapshot.ScreenSaverConfigured) return false;

        // Without a Miracast session Windows starts it on its own; with a video or game full screen it shouldn't start.
        if (!snapshot.MiracastSessionActive || snapshot.UserBusy) return false;
        if (snapshot.WindowsScreenSaverRunning || startedStillRunning) return false;

        // Start it once per idle stretch: if it closed without any input, don't keep reopening it.
        if (startedForInputTick == snapshot.LastInputTick) return false;

        return IdleLongEnough(snapshot.Idle, snapshot.Timeout);
    }
}
