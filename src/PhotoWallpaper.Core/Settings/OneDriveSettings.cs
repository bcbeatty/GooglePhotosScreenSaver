using System.Text.Json.Serialization;

namespace PhotoWallpaper.Core.Settings;

/// <summary>
/// Photos from OneDrive. They're listed (names and dates only) when the folders are scanned, and each photo
/// is downloaded only when it's about to be shown, into a size-limited cache.
/// </summary>
public sealed class OneDriveSettings
{
    public const int MinimumCacheSizeMB = 100;
    public const int MaximumCacheSizeMB = 100_000;

    /// <summary>
    /// The "Application (client) ID" of the app registration in Microsoft Entra that this app signs in with.
    /// Microsoft requires one; see the README for the one-time steps.
    /// </summary>
    public string? ClientId { get; set; }

    /// <summary>
    /// Which accounts can sign in: "common" (personal Microsoft accounts and work/school accounts, the default),
    /// "consumers" (personal only), "organizations" (work/school only), or a tenant ID. Must match how the app
    /// registration was set up.
    /// </summary>
    public string Tenant { get; set; } = "common";

    /// <summary>OneDrive folders to use, e.g. "/Pictures/Camera Roll". Subfolders are included.</summary>
    public List<string> Folders { get; set; } = new();

    /// <summary>
    /// When there are both local and OneDrive photos, show them in turn, 1:1 (one local, one OneDrive, ...), in the
    /// wallpaper and the screen saver. Each source still has its own cycle, shuffled or in order. When false,
    /// all photos are mixed into one cycle, so the source with more photos shows up more often.
    /// </summary>
    public bool AlternateWithLocal { get; set; } = true;

    /// <summary>Most disk space downloaded OneDrive photos may use; the least recently shown are removed first.</summary>
    public int CacheSizeMB { get; set; } = 1024;

    /// <summary>True when there's something to sign in with and somewhere to look.</summary>
    [JsonIgnore]
    public bool IsConfigured => !string.IsNullOrWhiteSpace(ClientId) && Folders.Any(f => !string.IsNullOrWhiteSpace(f));

    [JsonIgnore]
    public long CacheSizeBytes => Math.Clamp(CacheSizeMB, MinimumCacheSizeMB, MaximumCacheSizeMB) * 1024L * 1024L;
}
