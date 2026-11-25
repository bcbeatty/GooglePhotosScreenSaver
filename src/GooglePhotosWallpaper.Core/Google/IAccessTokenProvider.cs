namespace GooglePhotosWallpaper.Core.Google;

/// <summary>Supplies a current OAuth access token, refreshing it when needed.</summary>
public interface IAccessTokenProvider
{
    Task<string> GetAccessTokenAsync(CancellationToken cancellationToken);
}
