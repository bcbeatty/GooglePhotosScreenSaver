using System.Diagnostics;
using Microsoft.Identity.Client;
using Microsoft.Identity.Client.Extensions.Msal;

namespace PhotoWallpaper.Core.OneDrive;

/// <summary>
/// Signs in to a Microsoft account with MSAL, in the system browser, and keeps the sign-in in a token cache
/// that Windows encrypts for the current user (DPAPI). Only the settings window signs in interactively; the
/// wallpaper app and the screen saver use the cached sign-in silently.
/// </summary>
public sealed class OneDriveAuth : IOneDriveTokenSource
{
    /// <summary>Read-only access to the user's own files. Nothing is ever changed in OneDrive.</summary>
    public static readonly string[] Scopes = { "Files.Read" };

    public const string TokenCacheFileName = "onedrive-token-cache.bin";

    private readonly string _clientId;
    private readonly string _tenant;
    private readonly string _cacheDirectory;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private IPublicClientApplication? _app;

    public OneDriveAuth(string clientId, string tenant, string cacheDirectory)
    {
        _clientId = clientId.Trim();
        _tenant = string.IsNullOrWhiteSpace(tenant) ? "common" : tenant.Trim();
        _cacheDirectory = cacheDirectory;
    }

    public string ClientId => _clientId;

    public string Tenant => _tenant;

    /// <summary>The signed-in account's name (usually the email address), or null if nobody is signed in.</summary>
    public async Task<string?> GetAccountNameAsync()
    {
        var app = await GetAppAsync().ConfigureAwait(false);
        var account = (await app.GetAccountsAsync().ConfigureAwait(false)).FirstOrDefault();
        return account?.Username;
    }

    /// <summary>Opens the browser to sign in. Returns the account name.</summary>
    public async Task<string> SignInAsync(CancellationToken cancellationToken)
    {
        var app = await GetAppAsync().ConfigureAwait(false);
        var result = await app.AcquireTokenInteractive(Scopes)
            .WithUseEmbeddedWebView(false)
            .WithPrompt(Prompt.SelectAccount)
            .ExecuteAsync(cancellationToken)
            .ConfigureAwait(false);
        return result.Account?.Username ?? "";
    }

    public async Task SignOutAsync()
    {
        var app = await GetAppAsync().ConfigureAwait(false);
        foreach (var account in await app.GetAccountsAsync().ConfigureAwait(false))
        {
            await app.RemoveAsync(account).ConfigureAwait(false);
        }
    }

    /// <summary>A current access token from the cached sign-in, refreshed as needed. Never shows any UI.</summary>
    public async Task<string> GetAccessTokenAsync(CancellationToken cancellationToken)
    {
        var app = await GetAppAsync().ConfigureAwait(false);
        var account = (await app.GetAccountsAsync().ConfigureAwait(false)).FirstOrDefault()
            ?? throw new OneDriveSignInRequiredException("Not signed in to OneDrive. Sign in on the OneDrive page in Settings.");
        try
        {
            var result = await app.AcquireTokenSilent(Scopes, account).ExecuteAsync(cancellationToken).ConfigureAwait(false);
            return result.AccessToken;
        }
        catch (MsalUiRequiredException ex)
        {
            throw new OneDriveSignInRequiredException("The OneDrive sign-in has expired. Sign in again on the OneDrive page in Settings.", ex);
        }
    }

    private async Task<IPublicClientApplication> GetAppAsync()
    {
        if (_app != null) return _app;
        await _gate.WaitAsync().ConfigureAwait(false);
        try
        {
            if (_app != null) return _app;
            if (string.IsNullOrWhiteSpace(_clientId))
            {
                throw new OneDriveSignInRequiredException("No OneDrive client ID is set. See the OneDrive page in Settings.");
            }

            // "http://localhost" lets MSAL receive the browser's answer on a local port; it must be listed in the
            // app registration as a "Mobile and desktop applications" redirect URI.
            var app = PublicClientApplicationBuilder.Create(_clientId)
                .WithAuthority(AzureCloudInstance.AzurePublic, _tenant)
                .WithRedirectUri("http://localhost")
                .Build();

            // The persistent cache is encrypted with Windows' per-user data protection (DPAPI). The apps only run on
            // Windows; elsewhere (e.g. tests) the sign-in just lasts while the program runs.
            try
            {
                if (OperatingSystem.IsWindows())
                {
                    Directory.CreateDirectory(_cacheDirectory);
                    var storage = new StorageCreationPropertiesBuilder(TokenCacheFileName, _cacheDirectory).Build();
                    var helper = await MsalCacheHelper.CreateAsync(storage).ConfigureAwait(false);
                    helper.RegisterCache(app.UserTokenCache);
                }
            }
            catch (Exception ex) when (ex is MsalCachePersistenceException or PlatformNotSupportedException or IOException or UnauthorizedAccessException)
            {
                // Without a persistent cache the sign-in only lasts while this program runs.
                Debug.WriteLine($"OneDrive token cache unavailable: {ex.Message}");
            }

            _app = app;
            return app;
        }
        finally
        {
            _gate.Release();
        }
    }
}
