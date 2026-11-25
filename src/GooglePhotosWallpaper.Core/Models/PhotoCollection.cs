namespace GooglePhotosWallpaper.Core.Models;

/// <summary>Where a collection's photos come from.</summary>
public enum CollectionSource
{
    /// <summary>An album created by this app, read through the Photos Library API.</summary>
    AppAlbum,

    /// <summary>A set of photos the user chose in the Google Photos Picker.</summary>
    PickerSelection,
}

/// <summary>A named group of photos the wallpaper can rotate through.</summary>
public sealed class PhotoCollection
{
    /// <summary>Stable id. For app albums this is the Google album id; for picker sets it is generated locally.</summary>
    public string Id { get; set; } = "";

    public string Title { get; set; } = "";

    public CollectionSource Source { get; set; }

    /// <summary>Item count reported by Google (app albums only).</summary>
    public int? RemoteItemCount { get; set; }

    /// <summary>Photos downloaded to the local cache.</summary>
    public List<CachedPhoto> Photos { get; set; } = new();

    public DateTimeOffset? LastSynced { get; set; }

    public override string ToString() => Title;
}

/// <summary>A photo stored in the local cache.</summary>
public sealed class CachedPhoto
{
    public string MediaItemId { get; set; } = "";

    /// <summary>File name relative to the collection's cache folder.</summary>
    public string LocalFileName { get; set; } = "";

    public string? OriginalFileName { get; set; }
}
