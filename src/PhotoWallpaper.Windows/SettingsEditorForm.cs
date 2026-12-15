using System.Diagnostics;
using PhotoWallpaper.Core.Conversion;
using PhotoWallpaper.Core.Settings;
using PhotoWallpaper.Core.Theming;

namespace PhotoWallpaper.Windows;

/// <summary>Which page the settings window opens on.</summary>
public enum SettingsPage
{
    Folders,
    OneDrive,
    Wallpaper,
    Heic,
    ScreenSaver,
    OnThisDay,
    Theme,
    About,
}

/// <summary>
/// One window for every setting in settings.json: photo folders, wallpaper, HEIC conversion, the screen
/// saver and Windows theme integration. Used by the standalone settings app, the tray app and the screen
/// saver's "Settings...". It follows the Windows light/dark mode and accent color (or the chosen appearance).
/// </summary>
public sealed partial class SettingsEditorForm : Form
{
    private readonly SettingsStore _store;
    private readonly Action<AppSettings>? _onSaved;
    private readonly string? _wallpaperExePath;
    private readonly ThemeWatcher _themeWatcher = new();

    /// <summary>The settings as they were when loaded (or last saved); used to find what the user changed.</summary>
    private AppSettings _original;
    private bool _loading;
    private ThemePalette _palette;

    // Page list on the left, the selected page on the right. (A TabControl can't be drawn dark.)
    private readonly ListBox _nav = new()
    {
        Dock = DockStyle.Left,
        Width = 180,
        BorderStyle = BorderStyle.None,
        DrawMode = DrawMode.OwnerDrawFixed,
        IntegralHeight = false,
    };

    private readonly Panel _content = new() { Dock = DockStyle.Fill, Padding = new Padding(16, 4, 4, 4) };
    private readonly List<Control> _pages = new();

    // Folders
    private readonly FolderListEditor _folders = new() { Dock = DockStyle.Fill, IncludeHeicInCount = () => true };

    // Wallpaper
    private readonly NumericUpDown _interval = new() { Minimum = 1, Maximum = 10_000, Width = 80 };
    private readonly ComboBox _unit = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 110 };
    private readonly ComboBox _style = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 110 };
    private readonly CheckBox _shuffle = new() { Text = "Shuffle (random order, each photo once per cycle)", AutoSize = true };
    private readonly CheckBox _startWithWindows = new() { Text = "Start the wallpaper app when I sign in to Windows", AutoSize = true };
    private readonly NumericUpDown _rescanMinutes = new() { Minimum = 0, Maximum = 10_080, Width = 80 };
    private readonly CheckBox _showDate = new() { Text = DateText, AutoSize = true };
    private readonly CheckBox _showLocation = new() { Text = LocationText, AutoSize = true };

    // HEIC
    private readonly CheckBox _convertHeic = new() { Text = "Convert HEIC photos to JPG", AutoSize = true };
    private readonly NumericUpDown _heicQuality = new() { Minimum = 1, Maximum = 100, Width = 80 };
    private readonly CheckBox _heicToTemp = new() { Text = "Save converted JPGs in a Temp folder instead of next to the original", AutoSize = true };

    // Screen saver
    private readonly NumericUpDown _ssSeconds = new() { Minimum = ScreenSaverSettings.MinimumSeconds, Maximum = ScreenSaverSettings.MaximumSeconds, Width = 80 };
    private readonly ComboBox _ssFit = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 260 };
    private readonly CheckBox _ssShuffle = new() { Text = "Shuffle (random order, each photo once per cycle)", AutoSize = true };
    private readonly CheckBox _ssShowDate = new() { Text = DateText, AutoSize = true };
    private readonly CheckBox _ssShowLocation = new() { Text = LocationText, AutoSize = true };
    private readonly CheckBox _ssShowFileName = new() { Text = "Show the file name (above the date)", AutoSize = true };

    private const string DateText = "Show the date the photo was taken (bottom left), e.g. \"July 4, 2023\"";
    private const string LocationText = "Show where the photo was taken (bottom right), e.g. \"Seattle, Washington\"";
    private const string CaptionNote =
        "The date comes from the photo's EXIF data (or the file date if it has none). The place comes from the photo's " +
        "GPS data and is looked up offline: \"City, State\" in the USA, \"City, Region, Country\" elsewhere.";

    // Windows theme
    private readonly ComboBox _appearance = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 260 };
    private readonly CheckBox _accentFromPhoto = new() { Text = "Set the Windows accent color from the wallpaper photo", AutoSize = true };
    private readonly CheckBox _pauseOnThemeChange = new() { Text = "Pause the wallpaper when a Windows theme or slideshow changes the desktop", AutoSize = true };
    private readonly CheckBox _exportSlideshow = new() { Text = "Let Windows rotate the photos itself (a slideshow of the first folder)", AutoSize = true };

    private readonly Label _status = new() { AutoSize = true, Dock = DockStyle.Fill, Padding = new Padding(0, 6, 0, 0), Tag = ThemeRole.Muted };
    private readonly Button _ok = new() { Text = "OK", AutoSize = true, MinimumSize = new Size(80, 0), Tag = ThemeRole.Primary };
    private readonly Button _cancel = new() { Text = "Cancel", AutoSize = true, MinimumSize = new Size(80, 0) };
    private readonly Button _apply = new() { Text = "Apply", AutoSize = true, MinimumSize = new Size(80, 0), Enabled = false };

    /// <param name="store">Where settings are read from and saved to.</param>
    /// <param name="initialPage">The page to open on.</param>
    /// <param name="onSaved">Called with the saved settings after each successful save.</param>
    /// <param name="wallpaperExePath">
    /// The wallpaper app, used for "Start with Windows". When null, the running wallpaper app applies
    /// that setting itself the next time it reads the settings file.
    /// </param>
    public SettingsEditorForm(
        SettingsStore store,
        SettingsPage initialPage = SettingsPage.Folders,
        Action<AppSettings>? onSaved = null,
        string? wallpaperExePath = null)
    {
        _store = store;
        _onSaved = onSaved;
        _wallpaperExePath = wallpaperExePath;
        _original = store.Load();
        _palette = WindowsColors.PaletteFor(_original.WindowsTheme.Appearance);

        Text = "Photo Wallpaper - Settings";
        StartPosition = FormStartPosition.CenterScreen;
        MinimumSize = new Size(760, 560);
        Size = new Size(860, 620);
        Icon = SystemIcons.Application;
        Padding = new Padding(10);
        AutoScaleMode = AutoScaleMode.Dpi;

        BuildLayout();
        LoadValues(_original);
        WireChangeTracking();
        ApplyTheme();
        ShowPage(initialPage);

        // Follow Windows when the light/dark mode or accent color changes while the window is open.
        _themeWatcher.ColorsChanged += (_, _) =>
        {
            if (IsDisposed) return;
            UpdateAppearanceLabels();
            ApplyTheme();
        };
    }

    // ---------------------------------------------------------------- layout

    private void BuildLayout()
    {
        AddPage("Photo folders", BuildFoldersPage());
        AddPage("OneDrive", BuildOneDrivePage());
        AddPage("Wallpaper", BuildWallpaperPage());
        AddPage("HEIC photos", BuildHeicPage());
        AddPage("Screen saver", BuildScreenSaverPage());
        AddPage("On this day", BuildOnThisDayPage());
        AddPage("Windows theme", BuildThemePage());
        AddPage("About", BuildAboutPage());

        _nav.ItemHeight = Math.Max(_nav.Font.Height * 2, 28);
        _nav.DrawItem += DrawNavItem;
        _nav.SelectedIndexChanged += (_, _) =>
        {
            for (var i = 0; i < _pages.Count; i++) _pages[i].Visible = i == _nav.SelectedIndex;
            _nav.Invalidate();
        };

        var settingsFile = new LinkLabel { Text = "Settings file: " + _store.FilePath, AutoSize = true, Dock = DockStyle.Fill };
        settingsFile.LinkClicked += (_, _) => RevealSettingsFile();

        _ok.Click += (_, _) =>
        {
            if (!IsDirty || Save()) Close();
        };
        _apply.Click += (_, _) => Save();
        _cancel.Click += (_, _) => Close();
        AcceptButton = _ok;
        CancelButton = _cancel;

        var buttons = new FlowLayoutPanel { FlowDirection = FlowDirection.RightToLeft, AutoSize = true, Dock = DockStyle.Fill, WrapContents = false };
        buttons.Controls.Add(_apply);
        buttons.Controls.Add(_cancel);
        buttons.Controls.Add(_ok);

        var footer = new TableLayoutPanel { ColumnCount = 2, RowCount = 2, Dock = DockStyle.Bottom, AutoSize = true, Padding = new Padding(0, 8, 0, 0) };
        footer.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        footer.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        footer.Controls.Add(_status, 0, 0);
        footer.SetColumnSpan(_status, 2);
        footer.Controls.Add(settingsFile, 0, 1);
        footer.Controls.Add(buttons, 1, 1);

        // Fill first, then the docked edges, so the page area takes what's left.
        Controls.Add(_content);
        Controls.Add(_nav);
        Controls.Add(footer);
    }

    /// <summary>Switches to a page, e.g. when the window is already open and About is chosen in the tray menu.</summary>
    public void ShowPage(SettingsPage page) => _nav.SelectedIndex = Math.Clamp((int)page, 0, _pages.Count - 1);

    private void AddPage(string title, Control page)
    {
        page.Dock = DockStyle.Fill;
        page.Visible = false;
        _pages.Add(page);
        _content.Controls.Add(page);
        _nav.Items.Add(title);
    }

    /// <summary>Draws a page name, with an accent bar beside the selected one (like Windows Settings).</summary>
    private void DrawNavItem(object? sender, DrawItemEventArgs e)
    {
        if (e.Index < 0) return;
        var selected = e.Index == _nav.SelectedIndex;
        using (var background = new SolidBrush(selected ? _palette.Hover : _palette.Background))
        {
            e.Graphics.FillRectangle(background, e.Bounds);
        }

        if (selected)
        {
            var bar = new Rectangle(e.Bounds.Left + 2, e.Bounds.Top + e.Bounds.Height / 4, 3, e.Bounds.Height / 2);
            using var accent = new SolidBrush(_palette.Accent);
            e.Graphics.FillRectangle(accent, bar);
        }

        var textBounds = Rectangle.FromLTRB(e.Bounds.Left + 14, e.Bounds.Top, e.Bounds.Right - 4, e.Bounds.Bottom);
        TextRenderer.DrawText(e.Graphics, (string)_nav.Items[e.Index], _nav.Font, textBounds, _palette.Text,
            TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.EndEllipsis);
    }

    private Control BuildFoldersPage()
    {
        var page = NewPage("Photo folders");
        var layout = new TableLayoutPanel { ColumnCount = 1, RowCount = 2, Dock = DockStyle.Fill };
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        layout.Controls.Add(Note(
            "Photos are taken from these folders and all of their subfolders. " +
            "The wallpaper and the screen saver both use this list."), 0, 0);
        layout.Controls.Add(_folders, 0, 1);
        page.Controls.Add(layout);
        return page;
    }

    private Control BuildWallpaperPage()
    {
        _unit.Items.AddRange(Enum.GetNames<IntervalUnit>());
        _style.Items.AddRange(Enum.GetNames<WallpaperStyle>());

        var page = NewPage("Wallpaper");
        var grid = NewGrid();
        AddRow(grid, "Change every:", Flow(_interval, _unit));
        AddRow(grid, "Picture position:", _style);
        AddRow(grid, "", Note("Each monitor shows its own photo, except with Span, which stretches one photo across all monitors."));
        AddRow(grid, "Rescan folders every:", Flow(_rescanMinutes, Hint("minutes (0 = only when you choose Rescan)")));
        AddRow(grid, "", _shuffle);
        AddRow(grid, "", _startWithWindows);
        AddRow(grid, "Text on photos:", _showDate);
        AddRow(grid, "", _showLocation);
        AddRow(grid, "", Note(CaptionNote));
        page.Controls.Add(grid);
        return page;
    }

    private Control BuildHeicPage()
    {
        var page = NewPage("HEIC photos");
        var grid = NewGrid();
        AddRow(grid, "", Note(
            "Windows can't use HEIC/HEIF photos (the iPhone's format) as wallpaper. When this is on, the wallpaper app " +
            "converts each HEIC photo that has no JPG of the same name into a JPG, e.g. IMG_0001.HEIC → IMG_0001.jpg. " +
            "The original is never changed and existing JPGs next to it are never overwritten."));
        AddRow(grid, "", _convertHeic);
        AddRow(grid, "JPG quality:", Flow(_heicQuality, Hint("1-100; higher is better quality and larger files")));
        AddRow(grid, "", _heicToTemp);

        var tempFolder = new LinkLabel { Text = HeicOutput.DefaultTempFolder, AutoSize = true };
        tempFolder.LinkClicked += (_, _) => Try(() =>
        {
            Directory.CreateDirectory(HeicOutput.DefaultTempFolder);
            Process.Start(new ProcessStartInfo("explorer.exe", $"\"{HeicOutput.DefaultTempFolder}\"") { UseShellExecute = true });
        });
        AddRow(grid, "", Note(
            "Nothing is written to your photo folders. JPGs go to the folder below; a photo already converted " +
            "there is reused instead of converted again, and the wallpaper and screen saver show it from there. " +
            "If Windows clears the Temp folder, the photos are simply converted again."));
        AddRow(grid, "", tempFolder);
        AddRow(grid, "", Note("The screen saver shows HEIC photos directly when no JPG is available, whether or not this is on."));
        page.Controls.Add(grid);
        return page;
    }

    private Control BuildScreenSaverPage()
    {
        _ssFit.Items.Add("Fit (show the whole photo)");
        _ssFit.Items.Add("Fill (fill the screen, crop the edges)");

        var preview = new Button { Text = "Preview", AutoSize = true };
        preview.Click += (_, _) => PreviewScreenSaver();
        var windowsSettings = new Button { Text = "Windows Screen Saver Settings...", AutoSize = true };
        windowsSettings.Click += (_, _) => Try(ScreenSaverLauncher.OpenWindowsScreenSaverSettings);

        var page = NewPage("Screen saver");
        var grid = NewGrid();
        AddRow(grid, "Change every:", Flow(_ssSeconds, Hint("seconds per photo (separate from the wallpaper)")));
        AddRow(grid, "Photo size:", _ssFit);
        AddRow(grid, "", _ssShuffle);
        AddRow(grid, "Text on photos:", _ssShowDate);
        AddRow(grid, "", _ssShowLocation);
        AddRow(grid, "", _ssShowFileName);
        AddRow(grid, "", Note("Each monitor shows a different photo."));
        AddRow(grid, "", Flow(preview, windowsSettings));
        AddRow(grid, "", Note("Choose \"PhotoScreenSaver\" and the wait time in Windows Screen Saver Settings."));
        page.Controls.Add(grid);
        return page;
    }

    private Control BuildThemePage()
    {
        _appearance.Items.AddRange(new object[] { "", "Light", "Dark" });
        UpdateAppearanceLabels();

        var export = new Button { Text = "Save as Windows theme...", AutoSize = true };
        export.Click += (_, _) => ExportTheme();
        var personalization = new Button { Text = "Windows Themes settings...", AutoSize = true };
        personalization.Click += (_, _) => Try(() => Process.Start(new ProcessStartInfo("ms-settings:themes") { UseShellExecute = true }));

        var page = NewPage("Windows theme");
        var grid = NewGrid();
        AddRow(grid, "Appearance:", _appearance);
        AddRow(grid, "", Note(
            "Applies to this window and the tray menu. Highlights use your Windows accent color. " +
            "\"Follow Windows\" switches when you change Settings > Personalization > Colors."));
        AddRow(grid, "", _accentFromPhoto);
        AddRow(grid, "", Note(
            "After each wallpaper change, the main color of the photo on your main monitor becomes the accent color " +
            "for all of Windows (Start, taskbar, highlights). Turning this off leaves the last color; choose another " +
            "under Personalization > Colors."));
        AddRow(grid, "", _pauseOnThemeChange);
        AddRow(grid, "", Note(
            "When you apply a Windows theme or turn on Windows' own slideshow, the wallpaper app pauses instead of " +
            "replacing that background at its next change. Choose Resume in its tray menu to take over again."));
        AddRow(grid, "Theme file:", Flow(export, personalization));
        AddRow(grid, "", _exportSlideshow);
        AddRow(grid, "", Note(
            "Saves a .theme file with the current wallpaper photo (or a Windows slideshow), Photo Screen Saver, and " +
            "your current light/dark mode and accent color. Saved in your Themes folder, it is listed under " +
            "Personalization > Themes, where you can switch back to it or share it."));
        page.Controls.Add(grid);
        return page;
    }

    /// <summary>Shows which mode "Follow Windows" means right now.</summary>
    private void UpdateAppearanceLabels()
    {
        var label = $"Follow Windows (now {(WindowsColors.AppsUseDarkMode ? "dark" : "light")})";
        if (_appearance.Items.Count == 0 || Equals(_appearance.Items[0], label)) return;

        // Replacing an item can clear the selection; put it back without counting it as an edit.
        var selected = _appearance.SelectedIndex;
        var wasLoading = _loading;
        _loading = true;
        try
        {
            _appearance.Items[0] = label;
            _appearance.SelectedIndex = selected;
        }
        finally
        {
            _loading = wasLoading;
        }
    }

    private static Panel NewPage(string text) => new() { Name = text, Padding = new Padding(0, 6, 0, 0) };

    private static TableLayoutPanel NewGrid()
    {
        var grid = new TableLayoutPanel { ColumnCount = 2, Dock = DockStyle.Top, AutoSize = true };
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        return grid;
    }

    private static void AddRow(TableLayoutPanel grid, string label, Control control)
    {
        var row = grid.RowCount++;
        grid.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        if (label.Length > 0)
        {
            grid.Controls.Add(new Label { Text = label, AutoSize = true, Anchor = AnchorStyles.Left, Padding = new Padding(0, 4, 8, 0) }, 0, row);
        }

        control.Margin = new Padding(3, 4, 3, 4);
        grid.Controls.Add(control, 1, row);
    }

    private static FlowLayoutPanel Flow(params Control[] controls)
    {
        var flow = new FlowLayoutPanel { AutoSize = true, Margin = Padding.Empty, WrapContents = false };
        flow.Controls.AddRange(controls);
        return flow;
    }

    private static Label Hint(string text) => new()
    {
        Text = text,
        AutoSize = true,
        Anchor = AnchorStyles.Left,
        Padding = new Padding(0, 6, 0, 0),
        Tag = ThemeRole.Muted,
    };

    private static Label Note(string text) => new()
    {
        Text = text,
        AutoSize = true,
        MaximumSize = new Size(560, 0),
        Tag = ThemeRole.Muted,
        Margin = new Padding(3, 4, 3, 8),
    };

    // ---------------------------------------------------------------- values

    private void LoadValues(AppSettings s)
    {
        _loading = true;
        try
        {
            _folders.Folders = s.Folders;
            LoadOneDriveValues(s);

            _interval.Value = Math.Clamp(s.IntervalValue, (int)_interval.Minimum, (int)_interval.Maximum);
            _unit.SelectedItem = s.IntervalUnit.ToString();
            _style.SelectedItem = s.WallpaperStyle.ToString();
            _rescanMinutes.Value = Math.Clamp(s.RescanMinutes, 0, (int)_rescanMinutes.Maximum);
            _shuffle.Checked = s.Shuffle;
            _startWithWindows.Checked = s.StartWithWindows;
            _showDate.Checked = s.ShowDate;
            _showLocation.Checked = s.ShowLocation;

            _convertHeic.Checked = s.ConvertHeicToJpg;
            _heicQuality.Value = Math.Clamp(s.HeicJpegQuality, 1, 100);
            _heicToTemp.Checked = s.HeicConvertToTempFolder;

            var ss = s.ScreenSaver;
            _ssSeconds.Value = Math.Clamp(ss.IntervalSeconds, ScreenSaverSettings.MinimumSeconds, ScreenSaverSettings.MaximumSeconds);
            _ssFit.SelectedIndex = ss.Fit == ScreenSaverFit.Fill ? 1 : 0;
            _ssShuffle.Checked = ss.Shuffle;
            _ssShowDate.Checked = ss.ShowDate;
            _ssShowLocation.Checked = ss.ShowLocation;
            _ssShowFileName.Checked = ss.ShowFileName;

            LoadOnThisDayValues(s);

            var theme = s.WindowsTheme;
            _appearance.SelectedIndex = (int)theme.Appearance;
            _accentFromPhoto.Checked = theme.AccentFromPhoto;
            _pauseOnThemeChange.Checked = theme.PauseWhenWindowsChangesWallpaper;
        }
        finally
        {
            _loading = false;
        }

        UpdateState();
    }

    /// <summary>The settings as currently shown in the window.</summary>
    private AppSettings ReadValues()
    {
        var s = SettingsEditing.Clone(_original);
        s.Folders = _folders.Folders.ToList();
        ReadOneDriveValues(s);

        s.IntervalValue = (int)_interval.Value;
        s.IntervalUnit = Enum.Parse<IntervalUnit>((string)_unit.SelectedItem!);
        s.WallpaperStyle = Enum.Parse<WallpaperStyle>((string)_style.SelectedItem!);
        s.RescanMinutes = (int)_rescanMinutes.Value;
        s.Shuffle = _shuffle.Checked;
        s.StartWithWindows = _startWithWindows.Checked;
        s.ShowDate = _showDate.Checked;
        s.ShowLocation = _showLocation.Checked;

        s.ConvertHeicToJpg = _convertHeic.Checked;
        s.HeicJpegQuality = (int)_heicQuality.Value;
        s.HeicConvertToTempFolder = _heicToTemp.Checked;

        s.ScreenSaver.IntervalSeconds = (int)_ssSeconds.Value;
        s.ScreenSaver.Fit = _ssFit.SelectedIndex == 1 ? ScreenSaverFit.Fill : ScreenSaverFit.Fit;
        s.ScreenSaver.Shuffle = _ssShuffle.Checked;
        s.ScreenSaver.ShowDate = _ssShowDate.Checked;
        s.ScreenSaver.ShowLocation = _ssShowLocation.Checked;
        s.ScreenSaver.ShowFileName = _ssShowFileName.Checked;

        ReadOnThisDayValues(s);

        s.WindowsTheme.Appearance = (AppearanceMode)Math.Max(0, _appearance.SelectedIndex);
        s.WindowsTheme.AccentFromPhoto = _accentFromPhoto.Checked;
        s.WindowsTheme.PauseWhenWindowsChangesWallpaper = _pauseOnThemeChange.Checked;
        return s;
    }

    private bool IsDirty => SettingsEditing.HasChanges(_original, ReadValues());

    private void WireChangeTracking()
    {
        EventHandler changed = (_, _) =>
        {
            if (!_loading) UpdateState();
        };

        foreach (var number in new[] { _interval, _rescanMinutes, _heicQuality, _ssSeconds })
        {
            number.ValueChanged += changed;
        }

        foreach (var combo in new[] { _unit, _style, _ssFit, _appearance })
        {
            combo.SelectedIndexChanged += changed;
        }

        foreach (var check in new[] { _shuffle, _startWithWindows, _showDate, _showLocation, _convertHeic, _heicToTemp, _ssShuffle, _ssShowDate, _ssShowLocation, _ssShowFileName, _accentFromPhoto, _pauseOnThemeChange })
        {
            check.CheckedChanged += changed;
        }

        _folders.FoldersChanged += changed;
        WireOneDriveChangeTracking(changed);
        WireOnThisDayChangeTracking(changed);

        // Preview the appearance straight away; it is saved with the other settings.
        _appearance.SelectedIndexChanged += (_, _) =>
        {
            if (!_loading) ApplyTheme();
        };
    }

    private void UpdateState()
    {
        _heicQuality.Enabled = _convertHeic.Checked;
        _heicToTemp.Enabled = _convertHeic.Checked;
        UpdateOnThisDayState();
        var dirty = IsDirty;
        _apply.Enabled = dirty;
        Text = dirty ? "Photo Wallpaper - Settings *" : "Photo Wallpaper - Settings";

        var warnings = SettingsEditing.Validate(ReadValues());
        _status.ForeColor = warnings.Count > 0 ? _palette.WarningText : _palette.MutedText;
        _status.Text = warnings.Count > 0
            ? "⚠ " + string.Join("   ⚠ ", warnings)
            : dirty ? "You have unsaved changes." : "";
    }

    // ---------------------------------------------------------------- theme

    /// <summary>Colors the window for the appearance currently chosen on the Windows theme page.</summary>
    private void ApplyTheme()
    {
        var mode = (AppearanceMode)Math.Max(0, _appearance.SelectedIndex);
        _palette = WindowsColors.PaletteFor(mode);
        ThemeApplier.Apply(this, _palette);
        _nav.BackColor = _palette.Background;
        _nav.Invalidate();
        UpdateState();
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        ThemeApplier.SetDarkTitleBar(this, _palette.IsDark);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) _themeWatcher.Dispose();
        base.Dispose(disposing);
    }

    // ---------------------------------------------------------------- save

    /// <summary>Saves the user's changes. Returns false if nothing was saved.</summary>
    private bool Save()
    {
        var edited = ReadValues();
        var warnings = SettingsEditing.Validate(edited);
        if (warnings.Count > 0 &&
            MessageBox.Show(this,
                string.Join(Environment.NewLine, warnings) + Environment.NewLine + Environment.NewLine + "Save anyway?",
                "Check your settings", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes)
        {
            return false;
        }

        AppSettings saved;
        try
        {
            // Re-read the file and apply only what changed here, so edits another app made meanwhile survive.
            var original = _original;
            saved = _store.Update(current => SettingsEditing.ApplyChanges(current, original, edited));
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, ex.Message, "Could not save settings", MessageBoxButtons.OK, MessageBoxIcon.Error);
            return false;
        }

        if (_wallpaperExePath != null && saved.StartWithWindows != _original.StartWithWindows)
        {
            Try(() => StartupRegistration.Apply(saved.StartWithWindows, _wallpaperExePath));
        }

        _original = SettingsEditing.Clone(saved);
        LoadValues(saved);
        _status.ForeColor = _palette.MutedText;
        _status.Text = "Saved.";
        _onSaved?.Invoke(saved);
        return true;
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        base.OnFormClosing(e);
        if (e.Cancel || DialogResult == DialogResult.OK || !IsDirty) return;

        switch (MessageBox.Show(this, "Save your changes?", "Photo Wallpaper", MessageBoxButtons.YesNoCancel, MessageBoxIcon.Question))
        {
            case DialogResult.Yes:
                if (!Save()) e.Cancel = true;
                break;
            case DialogResult.Cancel:
                e.Cancel = true;
                break;
        }
    }

    // ---------------------------------------------------------------- actions

    private void PreviewScreenSaver()
    {
        if (IsDirty)
        {
            var answer = MessageBox.Show(this, "The preview uses saved settings. Save your changes first?", "Preview",
                MessageBoxButtons.YesNoCancel, MessageBoxIcon.Question);
            if (answer == DialogResult.Cancel || (answer == DialogResult.Yes && !Save())) return;
        }

        try
        {
            if (!ScreenSaverLauncher.Preview())
            {
                MessageBox.Show(this,
                    $"{ScreenSaverLauncher.ScreenSaverFileName} wasn't found next to this program or installed in Windows.",
                    "Preview", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, ex.Message, "Preview", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }

    /// <summary>Writes a .theme file from the settings shown in the window and offers to apply it.</summary>
    private void ExportTheme()
    {
        var settings = ReadValues();
        var slideshowFolder = _exportSlideshow.Checked
            ? settings.Folders.Select(Environment.ExpandEnvironmentVariables).FirstOrDefault(Directory.Exists)
            : null;
        if (_exportSlideshow.Checked && slideshowFolder == null)
        {
            MessageBox.Show(this, "None of the photo folders exists, so there is nothing for a slideshow to show.",
                "Save as Windows theme", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        var wallpaper = DesktopWallpaper.GetPrimaryPicture();
        var screenSaver = ScreenSaverLauncher.Find();
        ThemeFileOptions options;
        try
        {
            options = new ThemeFileOptions
            {
                DisplayName = "Photo Wallpaper",
                WallpaperPath = wallpaper != null && File.Exists(wallpaper) ? wallpaper : null,
                WallpaperStyle = settings.WallpaperStyle,
                SlideshowFolder = slideshowFolder,
                SlideshowInterval = settings.Interval,
                SlideshowShuffle = settings.Shuffle,
                ScreenSaverPath = screenSaver,

                // With a slideshow, let Windows pick the accent from each photo; otherwise keep the current one.
                AccentColor = slideshowFolder != null ? null : WindowsColors.AccentColor,
                DarkSystemMode = WindowsColors.SystemUsesDarkMode,
                DarkAppMode = WindowsColors.AppsUseDarkMode,
            };
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, ex.Message, "Save as Windows theme", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        using var dialog = new SaveFileDialog
        {
            Title = "Save as Windows theme",
            Filter = "Windows theme (*.theme)|*.theme",
            DefaultExt = "theme",
            FileName = "Photo Wallpaper" + ThemeFile.Extension,
            InitialDirectory = Directory.CreateDirectory(ThemeFile.UserThemesFolder).FullName,
            OverwritePrompt = true,
        };
        if (dialog.ShowDialog(this) != DialogResult.OK) return;

        try
        {
            File.WriteAllText(dialog.FileName, ThemeFile.Create(options));
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, ex.Message, "Could not save the theme", MessageBoxButtons.OK, MessageBoxIcon.Error);
            return;
        }

        var notes = new List<string> { $"Saved {Path.GetFileName(dialog.FileName)}." };
        if (screenSaver == null) notes.Add($"{ScreenSaverLauncher.ScreenSaverFileName} wasn't found, so the theme has no screen saver.");
        if (slideshowFolder != null)
        {
            notes.Add($"Windows will rotate the photos in {slideshowFolder}.");
            if (settings.WindowsTheme.PauseWhenWindowsChangesWallpaper) notes.Add("The wallpaper app will pause while Windows' slideshow runs.");
        }

        notes.Add("");
        notes.Add("Apply this theme now?");
        if (MessageBox.Show(this, string.Join(Environment.NewLine, notes), "Save as Windows theme",
                MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes)
        {
            // Opening a .theme file is how Windows applies it.
            Try(() => Process.Start(new ProcessStartInfo(dialog.FileName) { UseShellExecute = true }));
        }
    }

    private void RevealSettingsFile()
    {
        Try(() =>
        {
            var args = File.Exists(_store.FilePath)
                ? $"/select,\"{_store.FilePath}\""
                : $"\"{Path.GetDirectoryName(_store.FilePath)}\"";
            Process.Start(new ProcessStartInfo("explorer.exe", args) { UseShellExecute = true });
        });
    }

    private void Try(Action action)
    {
        try
        {
            action();
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, ex.Message, "Photo Wallpaper", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }
}
