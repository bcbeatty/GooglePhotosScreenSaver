using System.Diagnostics;
using PhotoWallpaper.Core.Settings;
using PhotoWallpaper.Windows;

namespace PhotoWallpaper;

/// <summary>Choose photo folders and configure the wallpaper.</summary>
internal sealed class SettingsForm : Form
{
    private readonly AppServices _services;
    private readonly Action _onSaved;

    private readonly FolderListEditor _folders = new() { Dock = DockStyle.Fill };
    private readonly NumericUpDown _interval = new() { Minimum = 1, Maximum = 10_000, Width = 80 };
    private readonly ComboBox _unit = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 100 };
    private readonly ComboBox _style = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 100 };
    private readonly CheckBox _shuffle = new() { Text = "Shuffle", AutoSize = true };
    private readonly CheckBox _startWithWindows = new() { Text = "Start with Windows", AutoSize = true };
    private readonly NumericUpDown _rescanMinutes = new() { Minimum = 0, Maximum = 10_080, Width = 80 };
    private readonly CheckBox _convertHeic = new() { Text = "Convert HEIC photos to JPG (saved next to the original, only if no JPG of the same name exists)", AutoSize = true };
    private readonly NumericUpDown _heicQuality = new() { Minimum = 1, Maximum = 100, Width = 80 };

    public SettingsForm(AppServices services, Action onSaved)
    {
        _services = services;
        _onSaved = onSaved;

        Text = "Photo Wallpaper - Settings";
        StartPosition = FormStartPosition.CenterScreen;
        MinimumSize = new Size(640, 600);
        Size = new Size(720, 640);
        Icon = SystemIcons.Application;
        Padding = new Padding(10);

        BuildLayout();
        LoadValues();
        _folders.IncludeHeicInCount = () => _convertHeic.Checked;
        _convertHeic.CheckedChanged += (_, _) => _heicQuality.Enabled = _convertHeic.Checked;
    }

    private void BuildLayout()
    {
        var folders = new GroupBox
        {
            Text = "Photo folders (subfolders are included; shared with the screen saver)",
            Dock = DockStyle.Fill,
            Padding = new Padding(8),
        };
        folders.Controls.Add(_folders);

        var wallpaper = new GroupBox { Text = "Wallpaper", Dock = DockStyle.Bottom, AutoSize = true, Padding = new Padding(8) };
        var grid = new TableLayoutPanel { ColumnCount = 2, Dock = DockStyle.Fill, AutoSize = true };
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));

        var row = 0;
        void AddRow(string label, Control control)
        {
            if (label.Length > 0) grid.Controls.Add(new Label { Text = label, AutoSize = true, Anchor = AnchorStyles.Left }, 0, row);
            grid.Controls.Add(control, 1, row);
            row++;
        }

        FlowLayoutPanel Flow(params Control[] controls)
        {
            var flow = new FlowLayoutPanel { AutoSize = true, Margin = Padding.Empty };
            flow.Controls.AddRange(controls);
            return flow;
        }

        Label Hint(string text) => new() { Text = text, AutoSize = true, Anchor = AnchorStyles.Left, Padding = new Padding(0, 6, 0, 0), ForeColor = SystemColors.GrayText };

        AddRow("Change every:", Flow(_interval, _unit));
        AddRow("Picture position:", Flow(_style, Hint("Each monitor gets its own photo, except with Span (one photo across all monitors).")));
        AddRow("Rescan folders every:", Flow(_rescanMinutes, Hint("minutes (0 = never)")));
        AddRow("", Flow(_shuffle, _startWithWindows));
        AddRow("HEIC photos:", _convertHeic);
        AddRow("JPG quality:", Flow(_heicQuality, Hint("(1-100, higher is better quality and larger files)")));

        var screenSaver = new LinkLabel { Text = "Screen saver settings...", AutoSize = true, Anchor = AnchorStyles.Left };
        screenSaver.LinkClicked += (_, _) => OpenScreenSaverSettings();
        AddRow("", screenSaver);

        var settingsFile = new Label { AutoSize = true, ForeColor = SystemColors.GrayText, Text = "Settings file: " + _services.Store.FilePath };
        grid.Controls.Add(settingsFile, 0, row);
        grid.SetColumnSpan(settingsFile, 2);
        wallpaper.Controls.Add(grid);

        var buttons = new FlowLayoutPanel { FlowDirection = FlowDirection.RightToLeft, Dock = DockStyle.Bottom, AutoSize = true, Padding = new Padding(0, 8, 0, 0) };
        var save = new Button { Text = "Save", AutoSize = true };
        var close = new Button { Text = "Close", AutoSize = true, DialogResult = DialogResult.Cancel };
        save.Click += (_, _) => Save();
        close.Click += (_, _) => Close();
        buttons.Controls.Add(close);
        buttons.Controls.Add(save);
        AcceptButton = save;
        CancelButton = close;

        // Dock order: Fill must be added first so it takes the remaining space.
        Controls.Add(folders);
        Controls.Add(wallpaper);
        Controls.Add(buttons);
    }

    private void LoadValues()
    {
        var s = _services.Settings;
        _folders.Folders = s.Folders;
        _unit.Items.AddRange(Enum.GetNames<IntervalUnit>());
        _unit.SelectedItem = s.IntervalUnit.ToString();
        _interval.Value = Math.Clamp(s.IntervalValue, (int)_interval.Minimum, (int)_interval.Maximum);
        _style.Items.AddRange(Enum.GetNames<WallpaperStyle>());
        _style.SelectedItem = s.WallpaperStyle.ToString();
        _shuffle.Checked = s.Shuffle;
        _startWithWindows.Checked = s.StartWithWindows;
        _rescanMinutes.Value = Math.Clamp(s.RescanMinutes, 0, (int)_rescanMinutes.Maximum);
        _convertHeic.Checked = s.ConvertHeicToJpg;
        _heicQuality.Value = Math.Clamp(s.HeicJpegQuality, 1, 100);
        _heicQuality.Enabled = s.ConvertHeicToJpg;
    }

    private void Save()
    {
        var folders = _folders.Folders.ToList();
        var intervalValue = (int)_interval.Value;
        var intervalUnit = Enum.Parse<IntervalUnit>((string)_unit.SelectedItem!);
        var style = Enum.Parse<WallpaperStyle>((string)_style.SelectedItem!);

        try
        {
            // Only the wallpaper's settings and the shared folder list change; the screen saver's section is kept.
            _services.UpdateSettings(s =>
            {
                s.Folders = folders;
                s.IntervalValue = intervalValue;
                s.IntervalUnit = intervalUnit;
                s.WallpaperStyle = style;
                s.Shuffle = _shuffle.Checked;
                s.StartWithWindows = _startWithWindows.Checked;
                s.RescanMinutes = (int)_rescanMinutes.Value;
                s.ConvertHeicToJpg = _convertHeic.Checked;
                s.HeicJpegQuality = (int)_heicQuality.Value;
            });
            _onSaved();
            _folders.SetStatus($"Saved. Wallpaper changes every {TrayApplicationContext.Describe(_services.Settings.Interval)}.");
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, ex.Message, "Could not save settings", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }

    /// <summary>Opens Windows' Screen Saver Settings, where Photo Screen Saver can be chosen and configured.</summary>
    private static void OpenScreenSaverSettings()
    {
        try
        {
            Process.Start(new ProcessStartInfo("control.exe", "desk.cpl,,@screensaver") { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            Debug.WriteLine(ex);
        }
    }
}
