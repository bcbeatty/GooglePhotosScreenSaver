using System.Diagnostics;
using PhotoWallpaper.Core.OneDrive;
using PhotoWallpaper.Core.Settings;

namespace PhotoWallpaper.Windows;

/// <summary>The OneDrive page: client ID, sign-in, OneDrive folders and the download cache.</summary>
public sealed partial class SettingsEditorForm
{
    /// <summary>README section with the one-time app registration steps.</summary>
    private const string OneDriveHelpUrl = "https://github.com/bcbeatty/GooglePhotosScreenSaver#onedrive";

    private static readonly HttpClient OneDriveHttp = new() { Timeout = TimeSpan.FromMinutes(2) };

    private readonly AppPaths _paths = AppPaths.CreateDefault();
    private readonly TextBox _odClientId = new() { Width = 320 };
    private readonly Label _odAccount = new() { AutoSize = true, Anchor = AnchorStyles.Left, Padding = new Padding(0, 6, 0, 0) };
    private readonly Button _odSignIn = new() { Text = "Sign in...", AutoSize = true };
    private readonly Button _odSignOut = new() { Text = "Sign out", AutoSize = true };
    private readonly ListBox _odFolders = new() { Width = 420, Height = 140, IntegralHeight = false, HorizontalScrollbar = true };
    private readonly Button _odBrowse = new() { Text = "Add folder...", AutoSize = true };
    private readonly TextBox _odPath = new() { Width = 220, PlaceholderText = "/Pictures/Camera Roll" };
    private readonly Button _odAddPath = new() { Text = "Add path", AutoSize = true };
    private readonly Button _odRemove = new() { Text = "Remove", AutoSize = true };
    private readonly NumericUpDown _odCacheMB = new()
    {
        Minimum = OneDriveSettings.MinimumCacheSizeMB,
        Maximum = OneDriveSettings.MaximumCacheSizeMB,
        Increment = 100,
        Width = 90,
    };
    private readonly Label _odCacheUsed = new() { AutoSize = true, Anchor = AnchorStyles.Left, Padding = new Padding(0, 6, 0, 0), Tag = ThemeRole.Muted };
    private readonly Button _odClearCache = new() { Text = "Clear", AutoSize = true };
    private readonly CheckBox _odAlternate = new() { Text = "Alternate 1:1 with photos from the folders on your PC", AutoSize = true };

    private OneDriveAuth? _odAuth;

    private Control BuildOneDrivePage()
    {
        var help = new LinkLabel { Text = "How to get a client ID", AutoSize = true, Anchor = AnchorStyles.Left, Padding = new Padding(0, 6, 0, 0) };
        help.LinkClicked += (_, _) => Try(() => Process.Start(new ProcessStartInfo(OneDriveHelpUrl) { UseShellExecute = true }));

        var page = NewPage("OneDrive");
        var grid = NewGrid();
        AddRow(grid, "", Note(
            "Show photos from OneDrive as well as from the folders on your PC. Only the list of photos is read when " +
            "the folders are scanned; each photo is downloaded just before it's shown, and kept in a cache. " +
            "Access is read-only: nothing in OneDrive is ever changed."));
        AddRow(grid, "Client ID:", Flow(_odClientId, help));
        AddRow(grid, "", Note(
            "Microsoft requires an app registration for OneDrive sign-in. Create one once (free), then paste its " +
            "\"Application (client) ID\" here."));
        AddRow(grid, "Account:", Flow(_odAccount, _odSignIn, _odSignOut));
        AddRow(grid, "OneDrive folders:", _odFolders);
        AddRow(grid, "", Flow(_odBrowse, _odPath, _odAddPath, _odRemove));
        AddRow(grid, "", Note("Subfolders are included, as with the folders on your PC."));
        AddRow(grid, "Mixing:", _odAlternate);
        AddRow(grid, "", Note(
            "When there are photos in both places, the wallpaper and the screen saver show one from your PC, then one " +
            "from OneDrive, and so on, however many photos each has. Turn this off to mix them all into one rotation."));
        AddRow(grid, "Cache size:", Flow(_odCacheMB, Hint("MB"), _odClearCache, _odCacheUsed));
        AddRow(grid, "", Note("When the cache is full, the photos shown least recently are removed. They're downloaded again if needed."));
        page.Controls.Add(grid);

        _odSignIn.Click += async (_, _) => await SignInToOneDriveAsync();
        _odSignOut.Click += async (_, _) => await SignOutOfOneDriveAsync();
        _odBrowse.Click += (_, _) => BrowseOneDrive();
        _odAddPath.Click += (_, _) => AddOneDriveFolder(_odPath.Text);
        _odPath.KeyDown += (_, e) =>
        {
            if (e.KeyCode != Keys.Enter) return;
            e.SuppressKeyPress = true;
            AddOneDriveFolder(_odPath.Text);
        };
        _odRemove.Click += (_, _) => RemoveOneDriveFolder();
        _odFolders.SelectedIndexChanged += (_, _) => UpdateOneDriveButtons();
        _odClientId.TextChanged += (_, _) =>
        {
            // A different client ID is a different app registration, with its own sign-in.
            _odAuth = null;
            if (!_loading) _ = RefreshOneDriveAccountAsync();
        };
        _odClearCache.Click += (_, _) =>
        {
            Try(() => new OneDrivePhotoCache(_paths.OneDrivePhotoDirectory, () => 0).Clear());
            UpdateOneDriveCacheUsage();
        };

        return page;
    }

    private void LoadOneDriveValues(AppSettings s)
    {
        _odClientId.Text = s.OneDrive.ClientId ?? "";
        _odFolders.Items.Clear();
        foreach (var folder in s.OneDrive.Folders) _odFolders.Items.Add(folder);
        _odAlternate.Checked = s.OneDrive.AlternateWithLocal;
        _odCacheMB.Value = Math.Clamp(s.OneDrive.CacheSizeMB, OneDriveSettings.MinimumCacheSizeMB, OneDriveSettings.MaximumCacheSizeMB);
        UpdateOneDriveCacheUsage();
        UpdateOneDriveButtons();
        _ = RefreshOneDriveAccountAsync();
    }

    private void ReadOneDriveValues(AppSettings s)
    {
        var clientId = _odClientId.Text.Trim();
        s.OneDrive.ClientId = clientId.Length == 0 ? null : clientId;
        s.OneDrive.Folders = _odFolders.Items.Cast<string>().ToList();
        s.OneDrive.CacheSizeMB = (int)_odCacheMB.Value;
        s.OneDrive.AlternateWithLocal = _odAlternate.Checked;
    }

    private void WireOneDriveChangeTracking(EventHandler changed)
    {
        _odClientId.TextChanged += changed;
        _odCacheMB.ValueChanged += changed;
        _odAlternate.CheckedChanged += changed;
    }

    /// <summary>Sign-in for the client ID currently typed in (it may not be saved yet).</summary>
    private OneDriveAuth? CurrentOneDriveAuth()
    {
        var clientId = _odClientId.Text.Trim();
        if (clientId.Length == 0) return null;
        if (_odAuth == null || _odAuth.ClientId != clientId)
        {
            _odAuth = new OneDriveAuth(clientId, _original.OneDrive.Tenant, _paths.OneDriveDirectory);
        }

        return _odAuth;
    }

    private async Task RefreshOneDriveAccountAsync()
    {
        var auth = CurrentOneDriveAuth();
        string? account = null;
        if (auth != null)
        {
            try
            {
                account = await auth.GetAccountNameAsync();
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"Could not read the OneDrive sign-in: {ex.Message}");
            }
        }

        if (IsDisposed) return;
        _odAccount.Text = auth == null ? "Enter the client ID first" : account == null ? "Not signed in" : $"Signed in as {account}";
        _odSignIn.Enabled = auth != null;
        _odSignOut.Enabled = account != null;
        _odBrowse.Enabled = account != null;
    }

    private async Task SignInToOneDriveAsync()
    {
        var auth = CurrentOneDriveAuth();
        if (auth == null) return;

        _odSignIn.Enabled = false;
        _odAccount.Text = "Finish signing in in your browser...";

        // Give up if the browser is closed without finishing.
        using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(5));
        try
        {
            var account = await auth.SignInAsync(timeout.Token);
            _status.Text = $"Signed in to OneDrive as {account}. Add OneDrive folders, then save.";
        }
        catch (Exception ex)
        {
            if (!IsDisposed)
            {
                MessageBox.Show(this,
                    "OneDrive sign-in didn't complete:\n\n" + ex.Message +
                    "\n\nCheck the client ID and that the app registration has the redirect URI http://localhost " +
                    "(see \"How to get a client ID\").",
                    "OneDrive", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }

        if (!IsDisposed) await RefreshOneDriveAccountAsync();
    }

    private async Task SignOutOfOneDriveAsync()
    {
        var auth = CurrentOneDriveAuth();
        if (auth == null) return;
        try
        {
            await auth.SignOutAsync();
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"OneDrive sign-out failed: {ex.Message}");
        }

        if (!IsDisposed) await RefreshOneDriveAccountAsync();
    }

    private void BrowseOneDrive()
    {
        var auth = CurrentOneDriveAuth();
        if (auth == null) return;

        using var picker = new OneDriveFolderPicker(new OneDriveClient(OneDriveHttp, auth), _palette);
        if (picker.ShowDialog(this) == DialogResult.OK && picker.SelectedPath != null)
        {
            AddOneDriveFolder(picker.SelectedPath);
        }
    }

    private void AddOneDriveFolder(string path)
    {
        if (string.IsNullOrWhiteSpace(path)) return;
        var folder = OneDriveClient.NormalizeFolderPath(path);
        if (!_odFolders.Items.Cast<string>().Contains(folder, StringComparer.OrdinalIgnoreCase))
        {
            _odFolders.Items.Add(folder);
            if (!_loading) UpdateState();
        }

        _odFolders.SelectedItem = _odFolders.Items.Cast<string>().First(f => string.Equals(f, folder, StringComparison.OrdinalIgnoreCase));
        _odPath.Clear();
        UpdateOneDriveButtons();
    }

    private void RemoveOneDriveFolder()
    {
        if (_odFolders.SelectedIndex < 0) return;
        var index = _odFolders.SelectedIndex;
        _odFolders.Items.RemoveAt(index);
        if (_odFolders.Items.Count > 0) _odFolders.SelectedIndex = Math.Min(index, _odFolders.Items.Count - 1);
        UpdateOneDriveButtons();
        if (!_loading) UpdateState();
    }

    private void UpdateOneDriveButtons() => _odRemove.Enabled = _odFolders.SelectedIndex >= 0;

    private void UpdateOneDriveCacheUsage()
    {
        long bytes = 0;
        try
        {
            bytes = new OneDrivePhotoCache(_paths.OneDrivePhotoDirectory, () => long.MaxValue).SizeInBytes();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
        }

        _odCacheUsed.Text = $"{bytes / (1024.0 * 1024.0):0} MB in use";
        _odClearCache.Enabled = bytes > 0;
    }
}
