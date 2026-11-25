using System.Diagnostics;
using GooglePhotosWallpaper.Core.Models;
using GooglePhotosWallpaper.Core.Settings;

namespace GooglePhotosWallpaper;

/// <summary>Sign in, choose collections, and configure the change interval.</summary>
internal sealed class SettingsForm : Form
{
    private readonly AppServices _services;
    private readonly Action _onSaved;
    private readonly HashSet<string> _checkedIds;
    private CancellationTokenSource? _operation;

    private readonly Label _accountStatus = new() { AutoSize = true, Anchor = AnchorStyles.Left };
    private readonly TextBox _secretsPath = new() { Width = 360, Anchor = AnchorStyles.Left | AnchorStyles.Right };
    private readonly Button _browseSecrets = new() { Text = "Browse...", AutoSize = true };
    private readonly Button _signIn = new() { Text = "Sign in", AutoSize = true };
    private readonly Button _signOut = new() { Text = "Sign out", AutoSize = true };

    private readonly CheckedListBox _collections = new() { Dock = DockStyle.Fill, CheckOnClick = true, IntegralHeight = false };
    private readonly Button _refresh = new() { Text = "Refresh albums from Google", AutoSize = true };
    private readonly Button _pick = new() { Text = "Pick photos from Google Photos...", AutoSize = true };
    private readonly Button _remove = new() { Text = "Remove", AutoSize = true };
    private readonly Button _cancelOperation = new() { Text = "Cancel", AutoSize = true, Enabled = false };
    private readonly Label _status = new() { AutoSize = true, Dock = DockStyle.Fill, ForeColor = SystemColors.GrayText };

    private readonly NumericUpDown _interval = new() { Minimum = 1, Maximum = 10_000, Width = 80 };
    private readonly ComboBox _unit = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 100 };
    private readonly ComboBox _style = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 100 };
    private readonly CheckBox _shuffle = new() { Text = "Shuffle", AutoSize = true };
    private readonly CheckBox _startWithWindows = new() { Text = "Start with Windows", AutoSize = true };
    private readonly NumericUpDown _syncHours = new() { Minimum = 0, Maximum = 168, Width = 80 };

    public SettingsForm(AppServices services, Action onSaved)
    {
        _services = services;
        _onSaved = onSaved;
        _checkedIds = new HashSet<string>(services.Settings.SelectedCollectionIds);

        Text = "Google Photos Wallpaper - Settings";
        StartPosition = FormStartPosition.CenterScreen;
        MinimumSize = new Size(640, 600);
        Size = new Size(700, 660);
        Icon = SystemIcons.Application;
        Padding = new Padding(10);

        BuildLayout();
        LoadValues();
        WireEvents();
        PopulateCollections();
        _ = UpdateAccountStatusAsync();
    }

    private void BuildLayout()
    {
        // Account
        var account = new GroupBox { Text = "Google account", Dock = DockStyle.Top, AutoSize = true, Padding = new Padding(8) };
        var accountGrid = new TableLayoutPanel { ColumnCount = 3, Dock = DockStyle.Fill, AutoSize = true };
        accountGrid.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        accountGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        accountGrid.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        accountGrid.Controls.Add(new Label { Text = "OAuth client file:", AutoSize = true, Anchor = AnchorStyles.Left }, 0, 0);
        accountGrid.Controls.Add(_secretsPath, 1, 0);
        accountGrid.Controls.Add(_browseSecrets, 2, 0);
        accountGrid.Controls.Add(new Label { Text = "Status:", AutoSize = true, Anchor = AnchorStyles.Left }, 0, 1);
        accountGrid.Controls.Add(_accountStatus, 1, 1);
        var accountButtons = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Fill };
        accountButtons.Controls.Add(_signIn);
        accountButtons.Controls.Add(_signOut);
        accountGrid.Controls.Add(accountButtons, 1, 2);
        account.Controls.Add(accountGrid);

        // Collections
        var collections = new GroupBox { Text = "Collections (checked ones are used for the wallpaper)", Dock = DockStyle.Fill, Padding = new Padding(8) };
        var collectionsGrid = new TableLayoutPanel { ColumnCount = 1, RowCount = 4, Dock = DockStyle.Fill };
        collectionsGrid.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        collectionsGrid.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        collectionsGrid.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        collectionsGrid.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        collectionsGrid.Controls.Add(_collections, 0, 0);
        var collectionButtons = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Fill };
        collectionButtons.Controls.AddRange(new Control[] { _pick, _refresh, _remove, _cancelOperation });
        collectionsGrid.Controls.Add(collectionButtons, 0, 1);
        collectionsGrid.Controls.Add(_status, 0, 2);
        collectionsGrid.Controls.Add(new Label
        {
            AutoSize = true,
            Dock = DockStyle.Fill,
            ForeColor = SystemColors.GrayText,
            Text = "Google only lets apps list albums the app itself created. To use photos from your own albums, " +
                   "choose \"Pick photos\" - Google Photos opens in your browser and you can select from any album.",
            MaximumSize = new Size(620, 0),
        }, 0, 3);
        collections.Controls.Add(collectionsGrid);

        // Rotation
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
        var syncRow = new FlowLayoutPanel { AutoSize = true, Margin = Padding.Empty };
        syncRow.Controls.Add(_syncHours);
        syncRow.Controls.Add(new Label { Text = "hours (0 = never)", AutoSize = true, Anchor = AnchorStyles.Left, Padding = new Padding(0, 6, 0, 0) });
        rotationGrid.Controls.Add(new Label { Text = "Re-sync albums every:", AutoSize = true, Anchor = AnchorStyles.Left }, 0, 2);
        rotationGrid.Controls.Add(syncRow, 1, 2);
        var options = new FlowLayoutPanel { AutoSize = true, Margin = Padding.Empty };
        options.Controls.Add(_shuffle);
        options.Controls.Add(_startWithWindows);
        rotationGrid.Controls.Add(options, 1, 3);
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
        Controls.Add(collections);
        Controls.Add(account);
        Controls.Add(rotation);
        Controls.Add(buttons);
    }

    private void LoadValues()
    {
        var s = _services.Settings;
        _secretsPath.Text = s.ClientSecretsPath ?? _services.ResolveClientSecretsPath() ?? _services.Paths.DefaultClientSecretsFile;
        _unit.Items.AddRange(Enum.GetNames<IntervalUnit>());
        _unit.SelectedItem = s.IntervalUnit.ToString();
        _interval.Value = Math.Clamp(s.IntervalValue, (int)_interval.Minimum, (int)_interval.Maximum);
        _style.Items.AddRange(Enum.GetNames<WallpaperStyle>());
        _style.SelectedItem = s.WallpaperStyle.ToString();
        _shuffle.Checked = s.Shuffle;
        _startWithWindows.Checked = s.StartWithWindows;
        _syncHours.Value = Math.Clamp(s.AlbumSyncHours, 0, 168);
    }

    private void WireEvents()
    {
        _browseSecrets.Click += (_, _) => BrowseSecrets();
        _signIn.Click += async (_, _) => await RunAsync("Signing in (complete the sign-in in your browser)...", SignInAsync);
        _signOut.Click += async (_, _) => await RunAsync("Signing out...", async ct =>
        {
            await _services.Auth.SignOutAsync(ct);
            SetStatus("Signed out.");
        });
        _refresh.Click += async (_, _) => await RunAsync("Getting albums from Google Photos...", async ct =>
        {
            var all = await _services.Sync.RefreshAlbumListAsync(ct);
            var albums = all.Count(c => c.Source == CollectionSource.AppAlbum);
            SetStatus(albums == 0 ? "No app-created albums found. Use \"Pick photos\" to add your own photos." : $"Found {albums} album(s).");
        });
        _pick.Click += async (_, _) => await PickAsync();
        _remove.Click += (_, _) => RemoveSelected();
        _cancelOperation.Click += (_, _) => _operation?.Cancel();
        _collections.ItemCheck += (_, e) =>
        {
            if (_collections.Items[e.Index] is CollectionItem item)
            {
                if (e.NewValue == CheckState.Checked) _checkedIds.Add(item.Collection.Id);
                else _checkedIds.Remove(item.Collection.Id);
            }
        };

        _services.Collections.Changed += OnCollectionsChanged;
        FormClosed += (_, _) =>
        {
            _services.Collections.Changed -= OnCollectionsChanged;
            _operation?.Cancel();
        };
    }

    private void OnCollectionsChanged(object? sender, EventArgs e)
    {
        if (IsDisposed) return;
        if (InvokeRequired) BeginInvoke(PopulateCollections);
        else PopulateCollections();
    }

    private void PopulateCollections()
    {
        var known = _services.Collections.GetAll().Select(c => c.Id).ToHashSet();
        _checkedIds.IntersectWith(known);

        _collections.BeginUpdate();
        _collections.Items.Clear();
        foreach (var collection in _services.Collections.GetAll().OrderBy(c => c.Source).ThenBy(c => c.Title, StringComparer.CurrentCultureIgnoreCase))
        {
            _collections.Items.Add(new CollectionItem(collection), _checkedIds.Contains(collection.Id));
        }

        _collections.EndUpdate();
    }

    private async Task UpdateAccountStatusAsync()
    {
        var signedIn = _services.Auth.IsSignedIn;
        var stored = !signedIn && await _services.Auth.HasStoredTokenAsync();
        _accountStatus.Text = signedIn ? "Signed in" : stored ? "Signed in earlier (will reconnect)" : "Not signed in";
        _signOut.Enabled = signedIn || stored;
        _refresh.Enabled = signedIn && _operation == null;
        _pick.Enabled = signedIn && _operation == null;
    }

    private async Task SignInAsync(CancellationToken ct)
    {
        var path = _secretsPath.Text.Trim();
        if (!File.Exists(path))
        {
            MessageBox.Show(this,
                "Choose the OAuth client JSON file you downloaded from Google Cloud Console " +
                "(Credentials > Create credentials > OAuth client ID > Desktop app). See the README for the full steps.",
                "OAuth client file needed", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        await _services.Auth.SignInAsync(path, ct);

        var settings = CloneSettings();
        settings.ClientSecretsPath = path;
        _services.SaveSettings(settings);

        await _services.Sync.RefreshAlbumListAsync(ct);
        SetStatus("Signed in. Pick photos or check albums, then Save.");
    }

    private async Task PickAsync()
    {
        var title = InputDialog.Show(this, "New collection", "Name for this collection:", $"Picked {DateTime.Now:d}");
        if (title == null) return;

        await RunAsync("Opening Google Photos in your browser...", async ct =>
        {
            var progress = new Progress<string>(SetStatus);
            var collection = await _services.Sync.CreatePickerCollectionAsync(
                title,
                // Called from a background thread; shell-execute from the UI thread.
                url => BeginInvoke(() => Process.Start(new ProcessStartInfo(url) { UseShellExecute = true })),
                progress,
                ct);

            _checkedIds.Add(collection.Id);
            PopulateCollections();
            SetStatus($"Added '{collection.Title}' with {collection.Photos.Count} photo(s). Click Save to use it.");
        });
    }

    private void RemoveSelected()
    {
        if (_collections.SelectedItem is not CollectionItem item) return;
        var message = item.Collection.Source == CollectionSource.AppAlbum
            ? $"Remove the downloaded photos for '{item.Collection.Title}'? The album stays in Google Photos and will reappear on the next refresh."
            : $"Remove '{item.Collection.Title}' and its downloaded photos? Your photos in Google Photos are not affected.";
        if (MessageBox.Show(this, message, "Remove collection", MessageBoxButtons.OKCancel, MessageBoxIcon.Question) != DialogResult.OK) return;

        _checkedIds.Remove(item.Collection.Id);
        _services.Collections.Remove(item.Collection.Id);
    }

    private void BrowseSecrets()
    {
        using var dialog = new OpenFileDialog
        {
            Title = "Choose OAuth client secrets JSON",
            Filter = "JSON files (*.json)|*.json|All files (*.*)|*.*",
        };
        if (dialog.ShowDialog(this) == DialogResult.OK) _secretsPath.Text = dialog.FileName;
    }

    private void Save()
    {
        var settings = CloneSettings();
        settings.IntervalValue = (int)_interval.Value;
        settings.IntervalUnit = Enum.Parse<IntervalUnit>((string)_unit.SelectedItem!);
        settings.WallpaperStyle = Enum.Parse<WallpaperStyle>((string)_style.SelectedItem!);
        settings.Shuffle = _shuffle.Checked;
        settings.StartWithWindows = _startWithWindows.Checked;
        settings.AlbumSyncHours = (int)_syncHours.Value;
        settings.SelectedCollectionIds = new HashSet<string>(_checkedIds);
        var secrets = _secretsPath.Text.Trim();
        settings.ClientSecretsPath = secrets.Length == 0 ? null : secrets;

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

    private AppSettings CloneSettings()
    {
        var s = _services.Settings;
        return new AppSettings
        {
            IntervalValue = s.IntervalValue,
            IntervalUnit = s.IntervalUnit,
            SelectedCollectionIds = new HashSet<string>(s.SelectedCollectionIds),
            WallpaperStyle = s.WallpaperStyle,
            Shuffle = s.Shuffle,
            StartWithWindows = s.StartWithWindows,
            AlbumSyncHours = s.AlbumSyncHours,
            MaxImageWidth = s.MaxImageWidth,
            MaxImageHeight = s.MaxImageHeight,
            ClientSecretsPath = s.ClientSecretsPath,
        };
    }

    /// <summary>Runs a long operation with the buttons disabled and a working Cancel button.</summary>
    private async Task RunAsync(string message, Func<CancellationToken, Task> action)
    {
        if (_operation != null) return;
        _operation = new CancellationTokenSource();
        SetBusy(true);
        SetStatus(message);
        try
        {
            await action(_operation.Token);
        }
        catch (OperationCanceledException)
        {
            SetStatus("Cancelled.");
        }
        catch (Exception ex)
        {
            SetStatus("Failed: " + ex.Message);
            if (!IsDisposed) MessageBox.Show(this, ex.Message, "Google Photos", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
        finally
        {
            _operation.Dispose();
            _operation = null;
            if (!IsDisposed)
            {
                SetBusy(false);
                await UpdateAccountStatusAsync();
            }
        }
    }

    private void SetBusy(bool busy)
    {
        _signIn.Enabled = !busy;
        _signOut.Enabled = !busy;
        _refresh.Enabled = !busy;
        _pick.Enabled = !busy;
        _remove.Enabled = !busy;
        _cancelOperation.Enabled = busy;
        UseWaitCursor = busy;
        _cancelOperation.UseWaitCursor = false;
    }

    private void SetStatus(string text)
    {
        if (!IsDisposed) _status.Text = text;
    }

    private sealed class CollectionItem
    {
        public CollectionItem(PhotoCollection collection) => Collection = collection;

        public PhotoCollection Collection { get; }

        public override string ToString()
        {
            var kind = Collection.Source == CollectionSource.AppAlbum ? "Album" : "Picked";
            var downloaded = Collection.Photos.Count;
            var count = Collection.Source == CollectionSource.AppAlbum && Collection.RemoteItemCount is { } remote && remote != downloaded
                ? $"{downloaded} of {remote} downloaded"
                : $"{downloaded} photos";
            return $"{Collection.Title}  [{kind}, {count}]";
        }
    }
}
