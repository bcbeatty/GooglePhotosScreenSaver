using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;

namespace GooglePhotosWallpaper.Core.Google;

public abstract class GoogleApiClientBase
{
    protected static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private readonly HttpClient _http;
    private readonly IAccessTokenProvider _tokens;

    protected GoogleApiClientBase(HttpClient http, IAccessTokenProvider tokens)
    {
        _http = http;
        _tokens = tokens;
    }

    protected async Task<T> SendAsync<T>(HttpMethod method, string url, object? body, CancellationToken cancellationToken)
    {
        using var response = await SendRawAsync(method, url, body, cancellationToken).ConfigureAwait(false);
        var result = await response.Content.ReadFromJsonAsync<T>(Json, cancellationToken).ConfigureAwait(false);
        return result ?? throw new GoogleApiException(response.StatusCode, $"Empty response from {url}.");
    }

    protected async Task<HttpResponseMessage> SendRawAsync(HttpMethod method, string url, object? body, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(method, url);
        request.Headers.Authorization = new AuthenticationHeaderValue(
            "Bearer", await _tokens.GetAccessTokenAsync(cancellationToken).ConfigureAwait(false));
        if (body != null)
        {
            request.Content = JsonContent.Create(body, options: Json);
        }

        var response = await _http.SendAsync(request, cancellationToken).ConfigureAwait(false);
        if (!response.IsSuccessStatusCode)
        {
            var text = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
            response.Dispose();
            throw new GoogleApiException(response.StatusCode, $"Google API call {method} {url} failed ({(int)response.StatusCode}): {text}");
        }

        return response;
    }
}
