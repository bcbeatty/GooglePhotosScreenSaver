using PhotoWallpaper.Core.Scanning;
using PhotoWallpaper.Core.Settings;

namespace PhotoWallpaper;

/// <summary>Choose photo folders and configure the change interval.</summary>
internal sealed class SettingsForm : Form
{
    private readonly AppServices _services;
    private readonly Action _onSaved;

    private readonly ListBox _folders = new() { Dock = DockStyle.Fill, IntegralHeight = false, HorizontalScrollbar = true };
    private readonly Button _addFolder = new() { Text = "Add folder...", AutoSize = true };
    private readonly Button _removeFolder = new() { Text = "Remove", AutoSize = true };
    private readonly Button _countPhotos = new() { Text = "Count photos", AutoSize = true };
    private readonly Label _status = new() { AutoSize = true, Dock = DockStyle.Fill, ForeColor = SystemColors.GrayText };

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
        MinimumSize = new Size(640, 560);
        Size = new Size(700, 600);
        Icon = SystemIcons.Application;
        Padding = new Padding(10);

        BuildLayout();
        LoadValues();
        WireEvents();
    }

    private void BuildLayout()
    {
        // Folders
        var folders = new GroupBox { Text = "Photo folders (subfolders are included)", Dock = DockStyle.Fill, Padding = new Padding(8) };
        var foldersGrid = new TableLayoutPanel { ColumnCount = 1, RowCount = 3, Dock = DockStyle.Fill };
        foldersGrid.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        foldersGrid.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        foldersGrid.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        foldersGrid.Controls.Add(_folders, 0, 0);
        var folderButtons = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Fill };
        folderButtons.Controls.AddRange(new Control[] { _addFolder, _removeFolder, _countPhotos });
        foldersGrid.Controls.Add(folderButtons, 0, 1);
        foldersGrid.Controls.Add(_status, 0, 2);
        folders.Controls.Add(foldersGrid);

        // Wallpaper options
        var rotation = new GroupBox { Text = "Wallpaper", Dock = DockStyle.Bottom, AutoSize = true, Padding = new Padding(8) };
        var rotationGrid = new TableLayoutPanel { ColumnCount = 2, Dock = DockStyle.Fill, AutoSize = true };
        rotationGrid.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        rotationGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        var intervalRow = new FlowLayoutPanel { AutoSize = true, Margin = Padding.Empty };
        intervalRow.Controls.Add(_interval);
        intervalRow.Controls.Add(_unit);
        rotationGrid.Controls.Add(new Label { Text = "Change every:", AutoSize = true, Anchor = AnchorStyles.Left }, 0, 0);
        rotationGrid.Controls.Add(intervalRow, 1, 0);
        rotationGrid.Controls.Add(new Label { Text = "Picture position:", AutoSize = true, Anchor = AnchorStyles.Left }, 0, 1);
        rotationGrid.Controls.Add(_style, 1, 1);
        var rescanRow = new FlowLayoutPanel { AutoSize = true, Margin = Padding.Empty };
        rescanRow.Controls.Add(_rescanMinutes);
        rescanRow.Controls.Add(new Label { Text = "minutes (0 = never)", AutoSize = true, Anchor = AnchorStyles.Left, Padding = new Padding(0, 6, 0, 0) });
        rotationGrid.Controls.Add(new Label { Text = "Rescan folders every:", AutoSize = true, Anchor = AnchorStyles.Left }, 0, 2);
        rotationGrid.Controls.Add(rescanRow, 1, 2);
        var options = new FlowLayoutPanel { AutoSize = true, Margin = Padding.Empty };
        options.Controls.Add(_shuffle);
        options.Controls.Add(_startWithWindows);
        rotationGrid.Controls.Add(options, 1, 3);
        rotationGrid.Controls.Add(new Label { Text = "HEIC photos:", AutoSize = true, Anchor = AnchorStyles.Left }, 0, 4);
        rotationGrid.Controls.Add(_convertHeic, 1, 4);
        var qualityRow = new FlowLayoutPanel { AutoSize = true, Margin = Padding.Empty };
        qualityRow.Controls.Add(_heicQuality);
        qualityRow.Controls.Add(new Label { Text = "(1-100, higher is better quality and larger files)", AutoSize = true, Anchor = AnchorStyles.Left, Padding = new Padding(0, 6, 0, 0) });
        rotationGrid.Controls.Add(new Label { Text = "JPG quality:", AutoSize = true, Anchor = AnchorStyles.Left }, 0, 5);
        rotationGrid.Controls.Add(qualityRow, 1, 5);
        var settingsFile = new Label
        {
            AutoSize = true,
            ForeColor = SystemColors.GrayText,
            Text = "Settings file: " + _services.Paths.SettingsFile,
        };
        rotationGrid.Controls.Add(settingsFile, 0, 6);
        rotationGrid.SetColumnSpan(settingsFile, 2);
        rotation.Controls.Add(rotationGrid);

        // Dialog buttons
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
        Controls.Add(rotation);
        Controls.Add(buttons);
    }

    private void LoadValues()
    {
        var s = _services.Settings;
        foreach (var folder in s.Folders) _folders.Items.Add(folder);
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
        UpdateButtons();
    }

    private void WireEvents()
    {
        _addFolder.Click += (_, _) => AddFolder();
        _removeFolder.Click += (_, _) => RemoveFolder();
        _countPhotos.Click += async (_, _) => await CountPhotosAsync();
        _folders.SelectedIndexChanged += (_, _) => UpdateButtons();
        _convertHeic.CheckedChanged += (_, _) => UpdateButtons();
        _folders.KeyDown += (_, e) =>
        {
            if (e.KeyCode == Keys.Delete) RemoveFolder();
        };
    }

    private void AddFolder()
    {
        using var dialog = new FolderBrowserDialog
        {
            Description = "Choose a folder of photos. Its subfolders are included.",
            UseDescriptionForTitle = true,
            ShowNewFolderButton = false,
        };
        if (dialog.ShowDialog(this) != DialogResult.OK) return;

        var path = dialog.SelectedPath;
        if (_folders.Items.Cast<string>().Any(f => string.Equals(f, path, StringComparison.OrdinalIgnoreCase)))
        {
            SetStatus("That folder is already in the list.");
            return;
        }

        _folders.Items.Add(path);
        _folders.SelectedItem = path;
        SetStatus("Folder added. Click Save to use it.");
    }

    private void RemoveFolder()
    {
        if (_folders.SelectedIndex < 0) return;
        var index = _folders.SelectedIndex;
        _folders.Items.RemoveAt(index);
        if (_folders.Items.Count > 0) _folders.SelectedIndex = Math.Min(index, _folders.Items.Count - 1);
        UpdateButtons();
        SetStatus("Folder removed. Click Save to apply.");
    }

    private async Task CountPhotosAsync()
    {
        var folders = _folders.Items.Cast<string>().ToList();
        var findHeic = _convertHeic.Checked;
        _countPhotos.Enabled = false;
        SetStatus("Counting photos...");
        try
        {
            var result = await Task.Run(() => PhotoScanner.Scan(folders, findHeic));
            var text = $"{result.Files.Count} photo(s) found.";
            if (result.HeicWithoutJpg.Count > 0) text += $" {result.HeicWithoutJpg.Count} HEIC photo(s) will be converted to JPG after Save.";
            if (result.MissingFolders.Count > 0) text += " Not found or unreadable: " + string.Join(", ", result.MissingFolders);
            SetStatus(text);
        }
        catch (Exception ex)
        {
            SetStatus("Could not scan: " + ex.Message);
        }
        finally
        {
            if (!IsDisposed) _countPhotos.Enabled = true;
        }
    }

    private void Save()
    {
        var settings = new AppSettings
        {
            IntervalValue = (int)_interval.Value,
            IntervalUnit = Enum.Parse<IntervalUnit>((string)_unit.SelectedItem!),
            WallpaperStyle = Enum.Parse<WallpaperStyle>((string)_style.SelectedItem!),
            Shuffle = _shuffle.Checked,
            StartWithWindows = _startWithWindows.Checked,
            RescanMinutes = (int)_rescanMinutes.Value,
            Folders = _folders.Items.Cast<string>().ToList(),
            ConvertHeicToJpg = _convertHeic.Checked,
            HeicJpegQuality = (int)_heicQuality.Value,
        };

        _services.SaveSettings(settings);
        try
        {
            _onSaved();
            SetStatus($"Saved. Wallpaper changes every {TrayApplicationContext.Describe(settings.Interval)}.");
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, ex.Message, "Could not apply settings", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }

    private void UpdateButtons()
    {
        _removeFolder.Enabled = _folders.SelectedIndex >= 0;
        _countPhotos.Enabled = _folders.Items.Count > 0;
        _heicQuality.Enabled = _convertHeic.Checked;
    }

    private void SetStatus(string text)
    {
        if (!IsDisposed) _status.Text = text;
    }
}
