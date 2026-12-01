using System.Diagnostics;
using PhotoWallpaper.Core.Settings;

namespace PhotoWallpaper.ScreenSaver;

/// <summary>
/// Shows photos on one monitor (full screen), or inside the preview box of Screen Saver Settings.
/// </summary>
internal sealed class PhotoWindow : Form
{
    private readonly ScreenSaverSettings _settings;
    private readonly Rectangle _screenBounds;
    private readonly IntPtr _previewParent;
    private Bitmap? _photo;
    private string? _photoPath;
    private string? _message;
    private int _requestVersion;

    private PhotoWindow(ScreenSaverSettings settings, Rectangle screenBounds, IntPtr previewParent)
    {
        _settings = settings;
        _screenBounds = screenBounds;
        _previewParent = previewParent;

        AutoScaleMode = AutoScaleMode.None;
        FormBorderStyle = FormBorderStyle.None;
        BackColor = Color.Black;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.Manual;
        DoubleBuffered = true;
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.Opaque, true);

        if (IsPreview)
        {
            NativeMethods.GetClientRect(previewParent, out var rect);
            Bounds = new Rectangle(0, 0, rect.Right - rect.Left, rect.Bottom - rect.Top);
        }
        else
        {
            Bounds = screenBounds;
            TopMost = true;
        }
    }

    public bool IsPreview => _previewParent != IntPtr.Zero;

    /// <summary>
    /// Raised on input in a full-screen window. The argument is true for a mouse move
    /// (which only counts past a threshold) and false for a key press or click (which always counts).
    /// </summary>
    public event Action<bool>? UserActivity;

    public static PhotoWindow ForScreen(Screen screen, ScreenSaverSettings settings) => new(settings, screen.Bounds, IntPtr.Zero);

    public static PhotoWindow ForPreview(IntPtr parent, ScreenSaverSettings settings) => new(settings, Rectangle.Empty, parent);

    protected override CreateParams CreateParams
    {
        get
        {
            var cp = base.CreateParams;
            if (_previewParent != IntPtr.Zero)
            {
                // Become a child of Windows' preview box instead of a top-level window.
                cp.Style = NativeMethods.WsChild | NativeMethods.WsVisible | NativeMethods.WsClipChildren;
                cp.Parent = _previewParent;
                cp.ExStyle = 0;
            }

            return cp;
        }
    }

    /// <summary>
    /// Loads and shows a photo. Returns false if it couldn't be read, so the caller can try another.
    /// A slow photo that is overtaken by a newer request is dropped.
    /// </summary>
    public async Task<bool> ShowPhotoAsync(string path)
    {
        var version = ++_requestVersion;
        var size = ClientSize;
        Bitmap? rendered;
        try
        {
            rendered = await Task.Run(() => PhotoRenderer.Render(path, size, _settings.Fit));
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"Cannot show '{path}': {ex.Message}");
            return false;
        }

        if (IsDisposed || version != _requestVersion)
        {
            rendered.Dispose();
            return true;
        }

        var old = _photo;
        _photo = rendered;
        _photoPath = path;
        _message = null;
        old?.Dispose();
        Invalidate();
        return true;
    }

    public void ShowMessage(string message)
    {
        _message = message;
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        if (_photo != null)
        {
            g.DrawImageUnscaled(_photo, 0, 0);
        }
        else
        {
            g.Clear(Color.Black);
        }

        if (_message != null)
        {
            TextRenderer.DrawText(g, _message, Font, ClientRectangle, Color.Gainsboro,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.WordBreak);
        }
        else if (_settings.ShowFileName && _photoPath != null && !IsPreview)
        {
            DrawCaption(g, Path.GetFileName(_photoPath));
        }
    }

    private void DrawCaption(Graphics g, string text)
    {
        using var font = new Font(FontFamily.GenericSansSerif, Math.Max(10, ClientSize.Height / 70f), FontStyle.Regular, GraphicsUnit.Pixel);
        var size = TextRenderer.MeasureText(g, text, font);
        var margin = (int)font.Size;
        var location = new Point(margin, ClientSize.Height - size.Height - margin);

        // Shadow so the text stays readable on light photos.
        TextRenderer.DrawText(g, text, font, location with { X = location.X + 2, Y = location.Y + 2 }, Color.Black);
        TextRenderer.DrawText(g, text, font, location, Color.WhiteSmoke);
    }

    protected override void OnDpiChanged(DpiChangedEventArgs e)
    {
        // A full-screen window must keep covering exactly its own monitor, whatever the DPI.
        if (!IsPreview)
        {
            e.Cancel = true;
            Bounds = _screenBounds;
        }

        base.OnDpiChanged(e);
    }

    protected override void OnShown(EventArgs e)
    {
        base.OnShown(e);
        if (!IsPreview) Bounds = _screenBounds;
    }

    // ---- Input: any real activity ends a full-screen screen saver. ----

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (!IsPreview) UserActivity?.Invoke(false);
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (!IsPreview) UserActivity?.Invoke(false);
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (!IsPreview) UserActivity?.Invoke(true);
    }

    /// <summary>Keys like Alt and the Windows key arrive as system keys; they must end the screen saver too.</summary>
    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if (!IsPreview) UserActivity?.Invoke(false);
        return base.ProcessCmdKey(ref msg, keyData);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) _photo?.Dispose();
        base.Dispose(disposing);
    }
}
