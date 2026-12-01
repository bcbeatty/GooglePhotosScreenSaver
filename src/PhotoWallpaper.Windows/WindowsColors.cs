using System.Diagnostics;
using System.Runtime.InteropServices;
using Microsoft.Win32;
using PhotoWallpaper.Core.Settings;
using PhotoWallpaper.Core.Theming;

namespace PhotoWallpaper.Windows;

/// <summary>
/// Reads the Windows color settings (Settings > Personalization > Colors), and sets the accent color.
/// </summary>
public static class WindowsColors
{
    private const string PersonalizeKey = @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize";
    private const string DwmKey = @"Software\Microsoft\Windows\DWM";
    private const string AccentKey = @"Software\Microsoft\Windows\CurrentVersion\Explorer\Accent";

    /// <summary>"Choose your default app mode" is Dark.</summary>
    public static bool AppsUseDarkMode => ReadDword(PersonalizeKey, "AppsUseLightTheme") == 0;

    /// <summary>"Choose your default Windows mode" (taskbar, Start) is Dark.</summary>
    public static bool SystemUsesDarkMode => ReadDword(PersonalizeKey, "SystemUsesLightTheme") == 0;

    /// <summary>The Windows accent color, or Windows' default blue if it can't be read.</summary>
    public static Color AccentColor
    {
        get
        {
            if (ReadDword(DwmKey, "AccentColor") is { } abgr) return ColorMath.FromAbgr(abgr);
            if (ReadDword(DwmKey, "ColorizationColor") is { } argb) return Color.FromArgb((int)(argb | 0xFF000000));
            return ThemePalette.DefaultAccent;
        }
    }

    /// <summary>Whether the apps should be dark for <paramref name="mode"/>.</summary>
    public static bool IsDark(AppearanceMode mode) => mode switch
    {
        AppearanceMode.Dark => true,
        AppearanceMode.Light => false,
        _ => AppsUseDarkMode,
    };

    public static ThemePalette PaletteFor(AppearanceMode mode) => ThemePalette.Create(IsDark(mode), AccentColor);

    /// <summary>
    /// Makes <paramref name="accent"/> the Windows accent color, as if chosen under Personalization > Colors,
    /// and turns off Windows' own "Automatically" choice so it isn't replaced straight away.
    /// Returns false when the accent was already this color.
    /// </summary>
    /// <remarks>
    /// Windows has no public API for this. It writes the same registry values the Settings app writes and
    /// broadcasts the "ImmersiveColorSet" change that Explorer and apps listen for.
    /// </remarks>
    public static bool SetAccentColor(Color accent)
    {
        accent = Color.FromArgb(accent.R, accent.G, accent.B);
        var abgr = ColorMath.ToAbgr(accent);
        if (ReadDword(DwmKey, "AccentColor") == abgr && ReadDword(@"Control Panel\Desktop", "AutoColorization") == 0) return false;

        var shades = AccentColors.Shades(accent);
        using (var key = Registry.CurrentUser.CreateSubKey(AccentKey))
        {
            key.SetValue("AccentPalette", AccentColors.ToAccentPaletteBytes(shades), RegistryValueKind.Binary);
            key.SetValue("AccentColorMenu", unchecked((int)abgr), RegistryValueKind.DWord);
            key.SetValue("StartColorMenu", unchecked((int)ColorMath.ToAbgr(shades[4])), RegistryValueKind.DWord);
        }

        using (var key = Registry.CurrentUser.CreateSubKey(DwmKey))
        {
            var argb = unchecked((int)ColorMath.ToArgb(accent, 0xC4));
            key.SetValue("AccentColor", unchecked((int)abgr), RegistryValueKind.DWord);
            key.SetValue("ColorizationColor", argb, RegistryValueKind.DWord);
            key.SetValue("ColorizationAfterglow", argb, RegistryValueKind.DWord);
        }

        using (var key = Registry.CurrentUser.OpenSubKey(@"Control Panel\Desktop", writable: true))
        {
            key?.SetValue("AutoColorization", 0, RegistryValueKind.DWord);
        }

        BroadcastSettingChange("ImmersiveColorSet");
        return true;
    }

    /// <summary>Samples a photo and returns its accent color (see <see cref="AccentColors.PickFromPhoto"/>).</summary>
    public static Color? PickAccentFromPhoto(string path)
    {
        using var stream = File.OpenRead(path);
        using var image = Image.FromStream(stream, useEmbeddedColorManagement: false, validateImageData: false);
        using var thumbnail = new Bitmap(64, 64);
        using (var graphics = Graphics.FromImage(thumbnail))
        {
            graphics.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.Bilinear;
            graphics.DrawImage(image, 0, 0, 64, 64);
        }

        var pixels = new List<Color>(64 * 64);
        for (var y = 0; y < 64; y++)
        {
            for (var x = 0; x < 64; x++) pixels.Add(thumbnail.GetPixel(x, y));
        }

        return AccentColors.PickFromPhoto(pixels);
    }

    private static uint? ReadDword(string subKey, string name)
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(subKey);
            return key?.GetValue(name) is int value ? unchecked((uint)value) : null;
        }
        catch (Exception ex) when (ex is System.Security.SecurityException or UnauthorizedAccessException or IOException)
        {
            Debug.WriteLine($"Cannot read HKCU\\{subKey}\\{name}: {ex.Message}");
            return null;
        }
    }

    private static void BroadcastSettingChange(string area)
    {
        const int WmSettingChange = 0x001A;
        const int SmtoAbortIfHung = 0x0002;
        SendMessageTimeout(new IntPtr(0xFFFF), WmSettingChange, IntPtr.Zero, area, SmtoAbortIfHung, 1000, out _);
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr SendMessageTimeout(
        IntPtr hWnd, int msg, IntPtr wParam, string lParam, int flags, int timeout, out IntPtr result);
}
