using System.Net;

namespace PhotoWallpaper.Core.OneDrive;

/// <summary>Nobody is signed in to OneDrive, or the sign-in expired and needs the user (in the settings window).</summary>
public sealed class OneDriveSignInRequiredException : Exception
{
    public OneDriveSignInRequiredException(string message, Exception? inner = null)
        : base(message, inner)
    {
    }
}

/// <summary>Microsoft Graph returned an error.</summary>
public sealed class OneDriveException : Exception
{
    public OneDriveException(HttpStatusCode statusCode, string message)
        : base(message) => StatusCode = statusCode;

    public HttpStatusCode StatusCode { get; }
}

/// <summary>Supplies an access token for Microsoft Graph, or throws <see cref="OneDriveSignInRequiredException"/>.</summary>
public interface IOneDriveTokenSource
{
    Task<string> GetAccessTokenAsync(CancellationToken cancellationToken);
}
