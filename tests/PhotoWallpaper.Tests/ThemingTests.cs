using System.Drawing;
using PhotoWallpaper.Core.Settings;
using PhotoWallpaper.Core.Theming;

namespace PhotoWallpaper.Tests;

public class ThemingTests
{
    [Fact]
    public void Abgr_round_trips_and_puts_red_in_the_low_byte()
    {
        var color = Color.FromArgb(0x12, 0x34, 0x56);
        Assert.Equal(0xFF563412u, ColorMath.ToAbgr(color));
        Assert.Equal(color.ToArgb(), ColorMath.FromAbgr(0xFF563412u).ToArgb());
        Assert.Equal(0xC4123456u, ColorMath.ToArgb(color, 0xC4));
    }

    [Theory]
    [InlineData(255, 0, 0)]
    [InlineData(0, 120, 212)]
    [InlineData(30, 200, 90)]
    [InlineData(128, 128, 128)]
    public void Hsl_round_trips(int r, int g, int b)
    {
        var color = Color.FromArgb(r, g, b);
        var (h, s, l) = ColorMath.ToHsl(color);
        var back = ColorMath.FromHsl(h, s, l);
        Assert.InRange(Math.Abs(back.R - r), 0, 1);
        Assert.InRange(Math.Abs(back.G - g), 0, 1);
        Assert.InRange(Math.Abs(back.B - b), 0, 1);
    }

    [Fact]
    public void Contrast_ratio_matches_wcag_extremes()
    {
        Assert.Equal(21, ColorMath.ContrastRatio(Color.Black, Color.White), 1);
        Assert.Equal(1, ColorMath.ContrastRatio(Color.Red, Color.Red), 3);
    }

    [Theory]
    [InlineData(true, 0x00, 0x78, 0xD4)]
    [InlineData(false, 0x00, 0x78, 0xD4)]
    [InlineData(true, 0x10, 0x10, 0x60)] // dark navy accent on a dark window
    [InlineData(false, 0xFF, 0xE0, 0x40)] // pale yellow accent on a light window
    public void Palette_text_and_links_are_readable(bool dark, int r, int g, int b)
    {
        var palette = ThemePalette.Create(dark, Color.FromArgb(r, g, b));
        Assert.True(ColorMath.ContrastRatio(palette.Text, palette.Background) >= 4.5);
        Assert.True(ColorMath.ContrastRatio(palette.MutedText, palette.Background) >= 4.5);
        Assert.True(ColorMath.ContrastRatio(palette.AccentText, palette.Background) >= 4.5);
        Assert.True(ColorMath.ContrastRatio(palette.AccentText, palette.Surface) >= 4.5);
        Assert.True(ColorMath.ContrastRatio(palette.TextOnAccent, palette.Accent) >= 3);
        Assert.True(ColorMath.ContrastRatio(palette.WarningText, palette.Background) >= 4.5);
        Assert.Equal(dark, palette.IsDark);
    }

    [Fact]
    public void Accent_from_a_red_photo_is_red()
    {
        var accent = AccentColors.PickFromPhoto(Enumerable.Repeat(Color.FromArgb(200, 30, 30), 100));
        Assert.NotNull(accent);
        var (h, s, l) = ColorMath.ToHsl(accent.Value);
        Assert.True(h < 10 || h > 350, $"hue {h}");
        Assert.InRange(s, 0.45, 0.85);
        Assert.InRange(l, 0.38, 0.55);
    }

    [Fact]
    public void Accent_ignores_gray_and_picks_the_dominant_color()
    {
        var pixels = Enumerable.Repeat(Color.FromArgb(120, 120, 120), 500)
            .Concat(Enumerable.Repeat(Color.FromArgb(40, 160, 60), 120)) // green
            .Concat(Enumerable.Repeat(Color.FromArgb(40, 60, 200), 60)); // blue
        var accent = AccentColors.PickFromPhoto(pixels);
        Assert.NotNull(accent);
        var (h, _, _) = ColorMath.ToHsl(accent.Value);
        Assert.InRange(h, 100, 160);
    }

    [Fact]
    public void Accent_is_null_for_a_black_and_white_photo()
    {
        var pixels = Enumerable.Range(0, 256).Select(i => Color.FromArgb(i, i, i));
        Assert.Null(AccentColors.PickFromPhoto(pixels));
        Assert.Null(AccentColors.PickFromPhoto(Array.Empty<Color>()));
    }

    [Fact]
    public void Accent_shades_run_light_to_dark_around_the_accent()
    {
        var accent = Color.FromArgb(0, 120, 212);
        var shades = AccentColors.Shades(accent);
        Assert.Equal(8, shades.Count);
        Assert.Equal(accent.ToArgb(), shades[3].ToArgb());
        for (var i = 1; i < 7; i++)
        {
            Assert.True(ColorMath.RelativeLuminance(shades[i - 1]) >= ColorMath.RelativeLuminance(shades[i]));
        }

        var bytes = AccentColors.ToAccentPaletteBytes(shades);
        Assert.Equal(32, bytes.Length);
        Assert.Equal(new byte[] { 0, 120, 212, 0 }, bytes[12..16]);
    }

    [Fact]
    public void Theme_file_has_wallpaper_screen_saver_and_colors()
    {
        var text = ThemeFile.Create(new ThemeFileOptions
        {
            DisplayName = "Photo Wallpaper",
            WallpaperPath = @"C:\Photos\a.jpg",
            WallpaperStyle = WallpaperStyle.Fit,
            ScreenSaverPath = @"C:\Apps\PhotoScreenSaver.scr",
            AccentColor = Color.FromArgb(0x00, 0x78, 0xD4),
            DarkSystemMode = true,
            DarkAppMode = false,
        });

        Assert.Contains("[Theme]" + Environment.NewLine + "DisplayName=Photo Wallpaper", text);
        Assert.Contains(@"Wallpaper=C:\Photos\a.jpg", text);
        Assert.Contains("WallpaperStyle=6", text);
        Assert.Contains("TileWallpaper=0", text);
        Assert.Contains("[boot]", text);
        Assert.Contains(@"SCRNSAVE.EXE=C:\Apps\PhotoScreenSaver.scr", text);
        Assert.Contains("AutoColorization=0", text);
        Assert.Contains("ColorizationColor=0XC40078D4", text);
        Assert.Contains("SystemMode=Dark", text);
        Assert.Contains("AppMode=Light", text);
        Assert.Contains("[MasterThemeSelector]", text);
        Assert.DoesNotContain("[Slideshow]", text);
    }

    [Fact]
    public void Theme_file_slideshow_and_automatic_accent()
    {
        var text = ThemeFile.Create(new ThemeFileOptions
        {
            DisplayName = "Photos",
            SlideshowFolder = @"D:\Holidays",
            SlideshowInterval = TimeSpan.FromMinutes(10),
            SlideshowShuffle = false,
        });

        Assert.Contains("[Slideshow]", text);
        Assert.Contains("Interval=600000", text);
        Assert.Contains("Shuffle=0", text);
        Assert.Contains(@"ImagesRootPath=D:\Holidays", text);
        Assert.Contains("AutoColorization=1", text);
        Assert.DoesNotContain("SystemMode", text);
        Assert.DoesNotContain("[boot]", text);
    }

    [Fact]
    public void Theme_file_rejects_line_breaks_in_values()
    {
        Assert.Throws<ArgumentException>(() => ThemeFile.Create(new ThemeFileOptions
        {
            DisplayName = "Evil\r\n[boot]\r\nSCRNSAVE.EXE=C:\\x.scr",
        }));
    }

    [Fact]
    public void Ownership_detects_a_theme_or_slideshow_taking_over()
    {
        var ours = new[] { @"C:\Photos\a.jpg", @"C:\Photos\b.jpg" };

        Assert.Equal(WallpaperChange.None, WallpaperOwnership.Detect(ours, new[] { @"c:\photos\A.JPG", @"C:\Photos\b.jpg" }, false));
        Assert.Equal(WallpaperChange.ChangedByOther, WallpaperOwnership.Detect(ours, new[] { @"C:\Photos\a.jpg", @"C:\Windows\Web\Wallpaper\Windows\img0.jpg" }, false));
        Assert.Equal(WallpaperChange.ChangedByOther, WallpaperOwnership.Detect(ours, new[] { "" }, false)); // solid color
        Assert.Equal(WallpaperChange.WindowsSlideshow, WallpaperOwnership.Detect(ours, new[] { @"C:\Users\me\Pictures\x.jpg" }, true));

        // Windows may still report a slideshow as configured after the app took over; that alone isn't a change.
        Assert.Equal(WallpaperChange.None, WallpaperOwnership.Detect(ours, new[] { @"C:\Photos\a.jpg" }, true));
        Assert.Equal(WallpaperChange.None, WallpaperOwnership.Detect(Array.Empty<string>(), new[] { @"C:\x.jpg" }, false));
        Assert.Equal(WallpaperChange.None, WallpaperOwnership.Detect(ours, Array.Empty<string?>(), false));
    }

    [Fact]
    public void Theme_settings_round_trip_and_merge_only_changed_fields()
    {
        using var dir = new TempDir();
        var store = new SettingsStore(new AppPaths(dir.Path));
        store.Save(new AppSettings());
        Assert.Equal(AppearanceMode.System, store.Load().WindowsTheme.Appearance);
        Assert.True(store.Load().WindowsTheme.PauseWhenWindowsChangesWallpaper);

        // The settings window changes the appearance while another app turns on the accent option.
        var original = store.Load();
        var edited = SettingsEditing.Clone(original);
        edited.WindowsTheme.Appearance = AppearanceMode.Dark;
        store.Update(s => s.WindowsTheme.AccentFromPhoto = true);
        store.Update(current => SettingsEditing.ApplyChanges(current, original, edited));

        var final = store.Load();
        Assert.Equal(AppearanceMode.Dark, final.WindowsTheme.Appearance);
        Assert.True(final.WindowsTheme.AccentFromPhoto);
        Assert.Contains("\"windowsTheme\"", File.ReadAllText(store.FilePath));
    }
}
