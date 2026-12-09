using System.Diagnostics;
using PhotoWallpaper.Core.OneDrive;
using PhotoWallpaper.Core.Theming;

namespace PhotoWallpaper.Windows;

/// <summary>Lets the user pick a folder in their OneDrive. Subfolders load when a folder is expanded.</summary>
internal sealed class OneDriveFolderPicker : Form
{
    private const string Placeholder = "\u0001loading";

    private readonly OneDriveClient _client;
    private readonly TreeView _tree = new() { Dock = DockStyle.Fill, HideSelection = false, BorderStyle = BorderStyle.None };
    private readonly Label _status = new() { AutoSize = true, Dock = DockStyle.Fill, Tag = ThemeRole.Muted, Padding = new Padding(0, 6, 0, 0) };
    private readonly Button _ok = new() { Text = "Add folder", AutoSize = true, Tag = ThemeRole.Primary, DialogResult = DialogResult.OK, Enabled = false };
    private readonly CancellationTokenSource _closing = new();

    public OneDriveFolderPicker(OneDriveClient client, ThemePalette palette)
    {
        _client = client;

        Text = "Choose a OneDrive folder";
        StartPosition = FormStartPosition.CenterParent;
        Size = new Size(480, 520);
        MinimumSize = new Size(360, 360);
        MinimizeBox = false;
        ShowInTaskbar = false;
        Padding = new Padding(10);
        AutoScaleMode = AutoScaleMode.Dpi;

        var cancel = new Button { Text = "Cancel", AutoSize = true, DialogResult = DialogResult.Cancel };
        var buttons = new FlowLayoutPanel { FlowDirection = FlowDirection.RightToLeft, Dock = DockStyle.Bottom, AutoSize = true, Padding = new Padding(0, 8, 0, 0) };
        buttons.Controls.Add(cancel);
        buttons.Controls.Add(_ok);
        AcceptButton = _ok;
        CancelButton = cancel;

        Controls.Add(_tree);
        Controls.Add(_status);
        Controls.Add(buttons);
        _status.Dock = DockStyle.Bottom;

        var root = new TreeNode("OneDrive") { Tag = "/" };
        root.Nodes.Add(Placeholder);
        _tree.Nodes.Add(root);
        _tree.BeforeExpand += async (_, e) => await LoadChildrenAsync(e.Node!);
        _tree.AfterSelect += (_, _) => _ok.Enabled = _tree.SelectedNode?.Tag is string;
        _tree.NodeMouseDoubleClick += (_, e) =>
        {
            if (e.Node is { } node && node.Nodes.Count == 0 && node.Tag is string)
            {
                DialogResult = DialogResult.OK;
                Close();
            }
        };

        ThemeApplier.Apply(this, palette);
        Shown += (_, _) =>
        {
            root.Expand();
            _tree.SelectedNode = root;
        };
    }

    /// <summary>The chosen folder, e.g. "/Pictures/Camera Roll".</summary>
    public string? SelectedPath => _tree.SelectedNode?.Tag as string;

    private async Task LoadChildrenAsync(TreeNode node)
    {
        if (node.Nodes.Count != 1 || node.Tag is not string path) return;
        var placeholder = node.Nodes[0];
        if (placeholder is null || placeholder.Text != Placeholder) return;

        placeholder.Text = "Loading...";
        _status.Text = "";
        try
        {
            var folders = await _client.ListFoldersAsync(path, _closing.Token);
            if (IsDisposed) return;

            _tree.BeginUpdate();
            node.Nodes.Clear();
            foreach (var folder in folders)
            {
                var child = new TreeNode(folder.Name) { Tag = folder.Path };
                if (folder.ChildCount > 0) child.Nodes.Add(Placeholder);
                node.Nodes.Add(child);
            }

            _tree.EndUpdate();
            if (folders.Count == 0 && node.Parent == null) _status.Text = "Your OneDrive has no folders.";
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception ex)
        {
            Debug.WriteLine(ex);
            if (IsDisposed) return;
            node.Nodes.Clear();
            node.Nodes.Add(Placeholder);
            node.Collapse();
            _status.Text = ex is OneDriveSignInRequiredException
                ? ex.Message
                : "Couldn't read OneDrive: " + ex.Message;
        }
    }

    protected override void OnFormClosed(FormClosedEventArgs e)
    {
        _closing.Cancel();
        base.OnFormClosed(e);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) _closing.Dispose();
        base.Dispose(disposing);
    }
}
