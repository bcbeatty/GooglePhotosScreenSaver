using System.Runtime.InteropServices;
using PhotoWallpaper.Core.Theming;

namespace PhotoWallpaper.Windows;

/// <summary>Marks a control that needs a color other than the normal text color.</summary>
public enum ThemeRole
{
    /// <summary>Secondary text such as hints and notes.</summary>
    Muted,

    /// <summary>The window's default button, outlined in the accent color.</summary>
    Primary,
}

/// <summary>Paints WinForms windows, controls and menus with a <see cref="ThemePalette"/>.</summary>
public static class ThemeApplier
{
    /// <summary>Colors <paramref name="root"/> and everything inside it, and darkens the title bar if needed.</summary>
    public static void Apply(Control root, ThemePalette palette)
    {
        if (root is Form form) SetDarkTitleBar(form, palette.IsDark);
        ApplyTo(root, palette);
        root.Invalidate(invalidateChildren: true);
    }

    /// <summary>
    /// Asks Windows for a dark title bar (Windows 10 2004 and later; earlier versions ignore it).
    /// Call again from OnHandleCreated, since a new window handle starts light.
    /// </summary>
    public static void SetDarkTitleBar(Form form, bool dark)
    {
        if (!form.IsHandleCreated) return;
        const int DwmwaUseImmersiveDarkMode = 20;
        var value = dark ? 1 : 0;
        _ = DwmSetWindowAttribute(form.Handle, DwmwaUseImmersiveDarkMode, ref value, sizeof(int));
    }

    /// <summary>A renderer that draws menus (such as the tray menu) in the palette's colors.</summary>
    public static ToolStripRenderer MenuRenderer(ThemePalette palette) => new PaletteMenuRenderer(palette);

    private static void ApplyTo(Control control, ThemePalette palette)
    {
        switch (control)
        {
            case Button button:
                button.FlatStyle = FlatStyle.Flat;
                button.BackColor = palette.Surface;
                button.ForeColor = palette.Text;
                button.FlatAppearance.BorderColor = Equals(button.Tag, ThemeRole.Primary) ? palette.Accent : palette.Border;
                button.FlatAppearance.BorderSize = Equals(button.Tag, ThemeRole.Primary) ? 2 : 1;
                button.FlatAppearance.MouseOverBackColor = palette.Hover;
                button.FlatAppearance.MouseDownBackColor = palette.Border;
                break;

            case CheckBox check:
                check.FlatStyle = FlatStyle.Flat;
                check.BackColor = palette.Background;
                check.ForeColor = palette.Text;
                check.FlatAppearance.BorderColor = palette.MutedText;
                check.FlatAppearance.CheckedBackColor = palette.Surface;
                check.FlatAppearance.MouseOverBackColor = palette.Hover;
                break;

            case ComboBox combo:
                combo.FlatStyle = FlatStyle.Flat;
                combo.BackColor = palette.Surface;
                combo.ForeColor = palette.Text;
                SetControlTheme(combo, palette.IsDark ? "DarkMode_CFD" : "CFD");
                break;

            case ListBox or TextBoxBase or NumericUpDown:
                control.BackColor = palette.Surface;
                control.ForeColor = palette.Text;
                SetControlTheme(control, palette.IsDark ? "DarkMode_Explorer" : "Explorer");
                break;

            case LinkLabel link:
                link.BackColor = Color.Transparent;
                link.LinkColor = palette.AccentText;
                link.ActiveLinkColor = palette.AccentText;
                link.VisitedLinkColor = palette.AccentText;
                link.ForeColor = palette.MutedText;
                break;

            case Label label:
                label.BackColor = Color.Transparent;
                label.ForeColor = Equals(label.Tag, ThemeRole.Muted) ? palette.MutedText : palette.Text;
                break;

            default:
                control.BackColor = palette.Background;
                control.ForeColor = palette.Text;
                break;
        }

        foreach (Control child in control.Controls) ApplyTo(child, palette);
    }

    /// <summary>Gives native parts (scroll bars, spin buttons, drop-downs) Windows' own dark or light look.</summary>
    private static void SetControlTheme(Control control, string theme)
    {
        void Set(Control target)
        {
            if (target.IsHandleCreated) _ = SetWindowTheme(target.Handle, theme, null);
        }

        Set(control);
        foreach (Control child in control.Controls) Set(child);

        // A handle created later (e.g. when the window first shows) starts with the default look.
        control.HandleCreated -= OnHandleCreated;
        control.HandleCreated += OnHandleCreated;
        ControlThemes.AddOrUpdate(control, theme);
    }

    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Control, string> ControlThemes = new();

    private static void OnHandleCreated(object? sender, EventArgs e)
    {
        if (sender is Control control && ControlThemes.TryGetValue(control, out var theme))
        {
            _ = SetWindowTheme(control.Handle, theme, null);
        }
    }

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);

    [DllImport("uxtheme.dll", CharSet = CharSet.Unicode)]
    private static extern int SetWindowTheme(IntPtr hwnd, string? subAppName, string? subIdList);

    private sealed class PaletteMenuRenderer : ToolStripProfessionalRenderer
    {
        private readonly ThemePalette _palette;

        public PaletteMenuRenderer(ThemePalette palette)
            : base(new PaletteColorTable(palette))
        {
            _palette = palette;
            RoundedEdges = false;
        }

        protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
        {
            e.TextColor = e.Item.Enabled ? _palette.Text : _palette.MutedText;
            base.OnRenderItemText(e);
        }

        protected override void OnRenderArrow(ToolStripArrowRenderEventArgs e)
        {
            e.ArrowColor = _palette.Text;
            base.OnRenderArrow(e);
        }
    }

    private sealed class PaletteColorTable : ProfessionalColorTable
    {
        private readonly ThemePalette _p;

        public PaletteColorTable(ThemePalette palette)
        {
            _p = palette;
            UseSystemColors = false;
        }

        public override Color ToolStripDropDownBackground => _p.Surface;
        public override Color MenuBorder => _p.Border;
        public override Color MenuItemBorder => _p.Hover;
        public override Color MenuItemSelected => _p.Hover;
        public override Color MenuItemSelectedGradientBegin => _p.Hover;
        public override Color MenuItemSelectedGradientEnd => _p.Hover;
        public override Color MenuItemPressedGradientBegin => _p.Hover;
        public override Color MenuItemPressedGradientEnd => _p.Hover;
        public override Color ImageMarginGradientBegin => _p.Surface;
        public override Color ImageMarginGradientMiddle => _p.Surface;
        public override Color ImageMarginGradientEnd => _p.Surface;
        public override Color SeparatorDark => _p.Border;
        public override Color SeparatorLight => _p.Surface;
        public override Color CheckBackground => _p.Hover;
        public override Color CheckSelectedBackground => _p.Hover;
        public override Color CheckPressedBackground => _p.Hover;
    }
}
