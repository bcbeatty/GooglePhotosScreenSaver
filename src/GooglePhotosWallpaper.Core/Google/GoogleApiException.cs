using System.Net;

namespace GooglePhotosWallpaper.Core.Google;

public sealed class GoogleApiException : Exception
{
    public GoogleApiException(HttpStatusCode statusCode, string message)
        : base(message) => StatusCode = statusCode;

    public HttpStatusCode StatusCode { get; }
}
