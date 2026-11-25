using PhotoWallpaper.Core.Settings;
using PhotoWallpaper.Windows;

namespace PhotoWallpaper.ScreenSaver;

/// <summary>The screen saver's "Settings..." dialog.</summary>
internal sealed class ScreenSaverSettingsForm : Form
{
    private readonly SettingsStore _store;
    private readonly FolderListEditor _folders = new() { Dock = DockStyle.Fill, IncludeHeicInCount = () => true };
    private readonly NumericUpDown _seconds = new()
    {
        Minimum = ScreenSaverSettings.MinimumSeconds,
        Maximum = ScreenSaverSettings.MaximumSeconds,
        Width = 80,
    };
    private readonly ComboBox _fit = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 220 };
    private readonly CheckBox _shuffle = new() { Text = "Shuffle", AutoSize = true };
    private readonly CheckBox _showFileName = new() { Text = "Show file name", AutoSize = true };

    public ScreenSaverSettingsForm(SettingsStore store)
    {
        _store = store;

        Text = "Photo Screen Saver - Settings";
        StartPosition = FormStartPosition.CenterScreen;
        MinimumSize = new Size(600, 520);
        Size = new Size(660, 560);
        Icon = SystemIcons.Application;
        Padding = new Padding(10);
        ShowInTaskbar = true;

        BuildLayout();
        LoadValues();
    }

    private void BuildLayout()
    {
        var folders = new GroupBox
        {
            Text = "Photo folders (subfolders are included; shared with Photo Wallpaper)",
            Dock = DockStyle.Fill,
            Padding = new Padding(8),
        };
        folders.Controls.Add(_folders);

        var options = new GroupBox { Text = "Screen saver", Dock = DockStyle.Bottom, AutoSize = true, Padding = new Padding(8) };
        var grid = new TableLayoutPanel { ColumnCount = 2, Dock = DockStyle.Fill, AutoSize = true };
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));

        var secondsRow = new FlowLayoutPanel { AutoSize = true, Margin = Padding.Empty };
        secondsRow.Controls.Add(_seconds);
        secondsRow.Controls.Add(new Label { Text = "seconds per photo", AutoSize = true, Padding = new Padding(0, 6, 0, 0) });
        grid.Controls.Add(new Label { Text = "Change every:", AutoSize = true, Anchor = AnchorStyles.Left }, 0, 0);
        grid.Controls.Add(secondsRow, 1, 0);
        grid.Controls.Add(new Label { Text = "Photo size:", AutoSize = true, Anchor = AnchorStyles.Left }, 0, 1);
        grid.Controls.Add(_fit, 1, 1);
        var checks = new FlowLayoutPanel { AutoSize = true, Margin = Padding.Empty };
        checks.Controls.Add(_shuffle);
        checks.Controls.Add(_showFileName);
        grid.Controls.Add(checks, 1, 2);
        var note = new Label
        {
            AutoSize = true,
            ForeColor = SystemColors.GrayText,
            Text = "Each monitor shows a different photo. HEIC photos without a JPG are shown directly.",
        };
        grid.Controls.Add(note, 0, 3);
        grid.SetColumnSpan(note, 2);
        options.Controls.Add(grid);

        var buttons = new FlowLayoutPanel { FlowDirection = FlowDirection.RightToLeft, Dock = DockStyle.Bottom, AutoSize = true, Padding = new Padding(0, 8, 0, 0) };
        var ok = new Button { Text = "OK", AutoSize = true };
        var cancel = new Button { Text = "Cancel", AutoSize = true, DialogResult = DialogResult.Cancel };
        ok.Click += (_, _) =>
        {
            if (Save())
            {
                DialogResult = DialogResult.OK;
                Close();
            }
        };
        buttons.Controls.Add(cancel);
        buttons.Controls.Add(ok);
        AcceptButton = ok;
        CancelButton = cancel;

        Controls.Add(folders);
        Controls.Add(options);
        Controls.Add(buttons);
    }

    private void LoadValues()
    {
        var settings = _store.Load();
        var s = settings.ScreenSaver;
        _folders.Folders = settings.Folders;
        _seconds.Value = Math.Clamp(s.IntervalSeconds, ScreenSaverSettings.MinimumSeconds, ScreenSaverSettings.MaximumSeconds);
        _fit.Items.Add("Fit (show the whole photo)");
        _fit.Items.Add("Fill (fill the screen, crop the edges)");
        _fit.SelectedIndex = s.Fit == ScreenSaverFit.Fill ? 1 : 0;
        _shuffle.Checked = s.Shuffle;
        _showFileName.Checked = s.ShowFileName;
    }

    private bool Save()
    {
        var folders = _folders.Folders.ToList();
        var screenSaver = new ScreenSaverSettings
        {
            IntervalSeconds = (int)_seconds.Value,
            Fit = _fit.SelectedIndex == 1 ? ScreenSaverFit.Fill : ScreenSaverFit.Fit,
            Shuffle = _shuffle.Checked,
            ShowFileName = _showFileName.Checked,
        };

        try
        {
            // Keep the wallpaper's settings; only the folder list and the screen saver section change.
            _store.Update(s =>
            {
                s.Folders = folders;
                s.ScreenSaver = screenSaver;
            });
            return true;
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, ex.Message, "Could not save settings", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return false;
        }
    }
}
