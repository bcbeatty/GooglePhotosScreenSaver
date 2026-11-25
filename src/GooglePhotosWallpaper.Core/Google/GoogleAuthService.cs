using Google.Apis.Auth.OAuth2;
using Google.Apis.Util.Store;

namespace GooglePhotosWallpaper.Core.Google;

/// <summary>
/// Signs the user in with the installed-app OAuth flow (opens the browser, listens on a loopback port)
/// and caches the refresh token on disk so later starts are silent.
/// </summary>
public sealed class GoogleAuthService : IAccessTokenProvider
{
    private const string UserKey = "user";

    private readonly string _tokenDirectory;
    private readonly SemaphoreSlim _lock = new(1, 1);
    private UserCredential? _credential;

    public GoogleAuthService(string tokenDirectory) => _tokenDirectory = tokenDirectory;

    public bool IsSignedIn => _credential != null;

    /// <summary>True when a refresh token from an earlier sign-in is on disk.</summary>
    public async Task<bool> HasStoredTokenAsync()
    {
        var store = new FileDataStore(_tokenDirectory, fullPath: true);
        var token = await store.GetAsync<global::Google.Apis.Auth.OAuth2.Responses.TokenResponse>(UserKey).ConfigureAwait(false);
        return token != null;
    }

    /// <summary>Signs in, opening the browser only if no valid stored token exists.</summary>
    public async Task SignInAsync(string clientSecretsPath, CancellationToken cancellationToken)
    {
        if (!File.Exists(clientSecretsPath))
        {
            throw new FileNotFoundException(
                "OAuth client secrets file not found. Download it from Google Cloud Console (OAuth client of type 'Desktop app').",
                clientSecretsPath);
        }

        await _lock.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            await using var stream = File.OpenRead(clientSecretsPath);
            var secrets = (await GoogleClientSecrets.FromStreamAsync(stream, cancellationToken).ConfigureAwait(false)).Secrets;
            _credential = await GoogleWebAuthorizationBroker.AuthorizeAsync(
                secrets,
                GooglePhotosScopes.All,
                UserKey,
                cancellationToken,
                new FileDataStore(_tokenDirectory, fullPath: true)).ConfigureAwait(false);
        }
        finally
        {
            _lock.Release();
        }
    }

    /// <summary>Revokes the token with Google (best effort) and deletes it locally.</summary>
    public async Task SignOutAsync(CancellationToken cancellationToken)
    {
        await _lock.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (_credential != null)
            {
                try
                {
                    await _credential.RevokeTokenAsync(cancellationToken).ConfigureAwait(false);
                }
                catch (Exception)
                {
                    // Revocation is best effort; the local token is removed regardless.
                }
            }

            _credential = null;
            await new FileDataStore(_tokenDirectory, fullPath: true).ClearAsync().ConfigureAwait(false);
        }
        finally
        {
            _lock.Release();
        }
    }

    public async Task<string> GetAccessTokenAsync(CancellationToken cancellationToken)
    {
        var credential = _credential ?? throw new InvalidOperationException("Not signed in to Google.");
        return await credential.GetAccessTokenForRequestAsync(cancellationToken: cancellationToken).ConfigureAwait(false);
    }
}
