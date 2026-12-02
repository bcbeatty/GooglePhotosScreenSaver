using System.Diagnostics;
using PhotoWallpaper.Core.Settings;

namespace PhotoWallpaper.Windows;

/// <summary>Which page the settings window opens on.</summary>
public enum SettingsPage
{
    Folders,
    Wallpaper,
    Heic,
    ScreenSaver,
}

/// <summary>
/// One window for every setting in settings.json: photo folders, wallpaper, HEIC conversion and the
/// screen saver. Used by the standalone settings app, the tray app and the screen saver's "Settings...".
/// </summary>
public sealed class SettingsEditorForm : Form
{
    private readonly SettingsStore _store;
    private readonly Action<AppSettings>? _onSaved;
    private readonly string? _wallpaperExePath;

    /// <summary>The settings as they were when loaded (or last saved); used to find what the user changed.</summary>
    private AppSettings _original;
    private bool _loading;

    private readonly TabControl _tabs = new() { Dock = DockStyle.Fill };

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

    private readonly Label _status = new() { AutoSize = true, Dock = DockStyle.Fill, ForeColor = SystemColors.GrayText, Padding = new Padding(0, 6, 0, 0) };
    private readonly Button _ok = new() { Text = "OK", AutoSize = true, MinimumSize = new Size(80, 0) };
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

        Text = "Photo Wallpaper - Settings";
        StartPosition = FormStartPosition.CenterScreen;
        MinimumSize = new Size(640, 560);
        Size = new Size(720, 600);
        Icon = SystemIcons.Application;
        Padding = new Padding(10);
        AutoScaleMode = AutoScaleMode.Dpi;

        BuildLayout();
        LoadValues(_original);
        WireChangeTracking();
        _tabs.SelectedIndex = (int)initialPage;
    }

    // ---------------------------------------------------------------- layout

    private void BuildLayout()
    {
        _tabs.TabPages.Add(BuildFoldersPage());
        _tabs.TabPages.Add(BuildWallpaperPage());
        _tabs.TabPages.Add(BuildHeicPage());
        _tabs.TabPages.Add(BuildScreenSaverPage());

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

        Controls.Add(_tabs);
        Controls.Add(footer);
    }

    private TabPage BuildFoldersPage()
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

    private TabPage BuildWallpaperPage()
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

    private TabPage BuildHeicPage()
    {
        var page = NewPage("HEIC photos");
        var grid = NewGrid();
        AddRow(grid, "", Note(
            "Windows can't use HEIC/HEIF photos (the iPhone's format) as wallpaper. When this is on, the wallpaper app " +
            "converts each HEIC photo that has no JPG of the same name into a JPG saved next to it, e.g. " +
            "IMG_0001.HEIC → IMG_0001.jpg. The original is never changed and existing JPGs are never overwritten."));
        AddRow(grid, "", _convertHeic);
        AddRow(grid, "JPG quality:", Flow(_heicQuality, Hint("1-100; higher is better quality and larger files")));
        AddRow(grid, "", Note("The screen saver shows HEIC photos directly, whether or not this is on."));
        page.Controls.Add(grid);
        return page;
    }

    private TabPage BuildScreenSaverPage()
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

    private static TabPage NewPage(string text) => new(text) { Padding = new Padding(10), UseVisualStyleBackColor = true };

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
        ForeColor = SystemColors.GrayText,
    };

    private static Label Note(string text) => new()
    {
        Text = text,
        AutoSize = true,
        MaximumSize = new Size(560, 0),
        ForeColor = SystemColors.GrayText,
        Margin = new Padding(3, 4, 3, 8),
    };

    // ---------------------------------------------------------------- values

    private void LoadValues(AppSettings s)
    {
        _loading = true;
        try
        {
            _folders.Folders = s.Folders;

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

            var ss = s.ScreenSaver;
            _ssSeconds.Value = Math.Clamp(ss.IntervalSeconds, ScreenSaverSettings.MinimumSeconds, ScreenSaverSettings.MaximumSeconds);
            _ssFit.SelectedIndex = ss.Fit == ScreenSaverFit.Fill ? 1 : 0;
            _ssShuffle.Checked = ss.Shuffle;
            _ssShowDate.Checked = ss.ShowDate;
            _ssShowLocation.Checked = ss.ShowLocation;
            _ssShowFileName.Checked = ss.ShowFileName;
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

        s.ScreenSaver.IntervalSeconds = (int)_ssSeconds.Value;
        s.ScreenSaver.Fit = _ssFit.SelectedIndex == 1 ? ScreenSaverFit.Fill : ScreenSaverFit.Fit;
        s.ScreenSaver.Shuffle = _ssShuffle.Checked;
        s.ScreenSaver.ShowDate = _ssShowDate.Checked;
        s.ScreenSaver.ShowLocation = _ssShowLocation.Checked;
        s.ScreenSaver.ShowFileName = _ssShowFileName.Checked;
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

        foreach (var combo in new[] { _unit, _style, _ssFit })
        {
            combo.SelectedIndexChanged += changed;
        }

        foreach (var check in new[] { _shuffle, _startWithWindows, _showDate, _showLocation, _convertHeic, _ssShuffle, _ssShowDate, _ssShowLocation, _ssShowFileName })
        {
            check.CheckedChanged += changed;
        }

        _folders.FoldersChanged += changed;
    }

    private void UpdateState()
    {
        _heicQuality.Enabled = _convertHeic.Checked;
        var dirty = IsDirty;
        _apply.Enabled = dirty;
        Text = dirty ? "Photo Wallpaper - Settings *" : "Photo Wallpaper - Settings";

        var warnings = SettingsEditing.Validate(ReadValues());
        _status.ForeColor = warnings.Count > 0 ? Color.DarkOrange : SystemColors.GrayText;
        _status.Text = warnings.Count > 0
            ? "⚠ " + string.Join("   ⚠ ", warnings)
            : dirty ? "You have unsaved changes." : "";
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
        _status.ForeColor = SystemColors.GrayText;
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
