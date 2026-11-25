namespace GooglePhotosWallpaper.Core.Google;

public static class GooglePhotosScopes
{
    /// <summary>Read albums and media that this app created (Photos Library API).</summary>
    public const string LibraryAppCreatedReadOnly = "https://www.googleapis.com/auth/photoslibrary.readonly.appcreateddata";

    /// <summary>Read the photos a user picks in the Google Photos Picker.</summary>
    public const string PickerReadOnly = "https://www.googleapis.com/auth/photospicker.mediaitems.readonly";

    public static readonly string[] All = { LibraryAppCreatedReadOnly, PickerReadOnly };
}
