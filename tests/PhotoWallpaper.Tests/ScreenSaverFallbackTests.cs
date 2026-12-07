using PhotoWallpaper.Core.ScreenSaver;

namespace PhotoWallpaper.Tests;

public class ScreenSaverFallbackTests
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(60);

    /// <summary>Idle past the timeout during a Miracast session, nothing else in the way.</summary>
    private static IdleSnapshot Ready(TimeSpan? idle = null) => new(
        Idle: idle ?? Timeout + ScreenSaverFallback.Grace,
        LastInputTick: 1000,
        ScreenSaverEnabled: true,
        Timeout: Timeout,
        ScreenSaverConfigured: true,
        WindowsScreenSaverRunning: false,
        UserBusy: false,
        MiracastSessionActive: true);

    [Fact]
    public void Starts_when_idle_past_the_timeout_during_a_Miracast_session()
    {
        Assert.True(ScreenSaverFallback.ShouldStart(Ready(), startedForInputTick: null, startedStillRunning: false));
    }

    [Fact]
    public void Gives_Windows_a_few_seconds_first()
    {
        Assert.False(ScreenSaverFallback.ShouldStart(Ready(Timeout), null, false));
        Assert.False(ScreenSaverFallback.ShouldStart(Ready(Timeout + ScreenSaverFallback.Grace - TimeSpan.FromMilliseconds(1)), null, false));
    }

    [Fact]
    public void Leaves_it_to_Windows_without_a_Miracast_session()
    {
        Assert.False(ScreenSaverFallback.ShouldStart(Ready() with { MiracastSessionActive = false }, null, false));
    }

    [Fact]
    public void Respects_the_Windows_screen_saver_settings()
    {
        Assert.False(ScreenSaverFallback.ShouldStart(Ready() with { ScreenSaverEnabled = false }, null, false));
        Assert.False(ScreenSaverFallback.ShouldStart(Ready() with { ScreenSaverConfigured = false }, null, false));
        Assert.False(ScreenSaverFallback.ShouldStart(Ready() with { Timeout = TimeSpan.Zero, Idle = TimeSpan.FromHours(1) }, null, false));
    }

    [Fact]
    public void Does_not_interrupt_full_screen_apps_or_a_locked_session()
    {
        Assert.False(ScreenSaverFallback.ShouldStart(Ready() with { UserBusy = true }, null, false));
    }

    [Fact]
    public void Does_not_start_a_second_copy()
    {
        Assert.False(ScreenSaverFallback.ShouldStart(Ready() with { WindowsScreenSaverRunning = true }, null, false));
        Assert.False(ScreenSaverFallback.ShouldStart(Ready(), startedForInputTick: 1000, startedStillRunning: true));
    }

    [Fact]
    public void Starts_once_per_idle_stretch()
    {
        var snapshot = Ready(TimeSpan.FromMinutes(10));
        Assert.False(ScreenSaverFallback.ShouldStart(snapshot, startedForInputTick: 1000, startedStillRunning: false));
        Assert.True(ScreenSaverFallback.ShouldStart(snapshot with { LastInputTick = 2000 }, startedForInputTick: 1000, startedStillRunning: false));
    }
}
