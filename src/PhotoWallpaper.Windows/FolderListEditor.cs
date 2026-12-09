using System.ComponentModel;
using PhotoWallpaper.Core.Scanning;

namespace PhotoWallpaper.Windows;

/// <summary>
/// Edits the list of photo folders (each folder includes its subfolders).
/// The wallpaper app and the screen saver both use this, and they share the same list.
/// </summary>
public sealed class FolderListEditor : UserControl
{
    private readonly ListBox _folders = new() { Dock = DockStyle.Fill, IntegralHeight = false, HorizontalScrollbar = true };
    private readonly Button _add = new() { Text = "Add folder...", AutoSize = true };
    private readonly Button _remove = new() { Text = "Remove", AutoSize = true };
    private readonly Button _count = new() { Text = "Count photos", AutoSize = true };
    private readonly Label _status = new() { AutoSize = true, Dock = DockStyle.Fill, Tag = ThemeRole.Muted };

    public FolderListEditor()
    {
        var grid = new TableLayoutPanel { ColumnCount = 1, RowCount = 3, Dock = DockStyle.Fill };
        grid.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        grid.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        grid.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        grid.Controls.Add(_folders, 0, 0);
        var buttons = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Fill };
        buttons.Controls.AddRange(new Control[] { _add, _remove, _count });
        grid.Controls.Add(buttons, 0, 1);
        grid.Controls.Add(_status, 0, 2);
        Controls.Add(grid);

        _add.Click += (_, _) => AddFolder();
        _remove.Click += (_, _) => RemoveFolder();
        _count.Click += async (_, _) => await CountAsync();
        _folders.SelectedIndexChanged += (_, _) => UpdateButtons();
        _folders.KeyDown += (_, e) =>
        {
            if (e.KeyCode == Keys.Delete) RemoveFolder();
        };
        UpdateButtons();
    }

    /// <summary>Raised when a folder is added or removed.</summary>
    public event EventHandler? FoldersChanged;

    /// <summary>When it returns true, "Count photos" also counts HEIC photos that have no JPG.</summary>
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public Func<bool>? IncludeHeicInCount { get; set; }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public IReadOnlyList<string> Folders
    {
        get => _folders.Items.Cast<FolderItem>().Select(f => f.Path).ToList();
        set
        {
            _folders.BeginUpdate();
            _folders.Items.Clear();
            foreach (var folder in value) _folders.Items.Add(new FolderItem(folder));
            _folders.EndUpdate();
            UpdateButtons();
        }
    }

    public void SetStatus(string text)
    {
        if (!IsDisposed) _status.Text = text;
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
        if (Folders.Any(f => string.Equals(f, path, StringComparison.OrdinalIgnoreCase)))
        {
            SetStatus("That folder is already in the list.");
            return;
        }

        var item = new FolderItem(path);
        _folders.Items.Add(item);
        _folders.SelectedItem = item;
        SetStatus("Folder added. Save to use it.");
        UpdateButtons();
        FoldersChanged?.Invoke(this, EventArgs.Empty);
    }

    private void RemoveFolder()
    {
        if (_folders.SelectedIndex < 0) return;
        var index = _folders.SelectedIndex;
        _folders.Items.RemoveAt(index);
        if (_folders.Items.Count > 0) _folders.SelectedIndex = Math.Min(index, _folders.Items.Count - 1);
        SetStatus("Folder removed. Save to apply.");
        UpdateButtons();
        FoldersChanged?.Invoke(this, EventArgs.Empty);
    }

    private async Task CountAsync()
    {
        var folders = Folders;
        var findHeic = IncludeHeicInCount?.Invoke() ?? false;
        _count.Enabled = false;
        SetStatus("Counting photos...");
        try
        {
            var result = await Task.Run(() => PhotoScanner.Scan(folders, findHeic));
            var text = $"{result.Files.Count} photo(s) found.";
            if (result.HeicWithoutJpg.Count > 0) text += $" Plus {result.HeicWithoutJpg.Count} HEIC photo(s) with no JPG.";
            if (result.MissingFolders.Count > 0) text += " Not found or unreadable: " + string.Join(", ", result.MissingFolders);
            SetStatus(text);
        }
        catch (Exception ex)
        {
            SetStatus("Could not scan: " + ex.Message);
        }
        finally
        {
            if (!IsDisposed) UpdateButtons();
        }
    }

    /// <summary>A list entry; folders that don't exist are marked so they're easy to spot.</summary>
    private sealed class FolderItem
    {
        public FolderItem(string path) => Path = path;

        public string Path { get; }

        public override string ToString() =>
            Directory.Exists(Environment.ExpandEnvironmentVariables(Path)) ? Path : $"{Path}    (not found)";
    }

    private void UpdateButtons()
    {
        _remove.Enabled = _folders.SelectedIndex >= 0;
        _count.Enabled = _folders.Items.Count > 0;
    }
}
