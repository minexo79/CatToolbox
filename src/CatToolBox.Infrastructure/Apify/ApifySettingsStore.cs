using System.Security.Cryptography;
using System.Text;
using CatToolBox.Core.Abstractions;
using CatToolBox.Core.Apify;
using Microsoft.Extensions.Logging;

namespace CatToolBox.Infrastructure.Apify;

/// <summary>
/// The post-alert settings are the <c>Apify</c> section of settings.json (see <see cref="Settings.JsonSettingsService"/>);
/// only the token is kept apart, in secrets\apify-token (DPAPI, current user, Base64).
/// A token that cannot be decrypted reads as empty; the file is kept.
/// </summary>
public sealed class ApifySettingsStore : IApifySettingsStore
{
    private readonly ISettingsService _app;
    private readonly ILogger<ApifySettingsStore> _logger;
    private readonly string _tokenPath;

    public ApifySettingsStore(ISettingsService app, IAppPaths paths, ILogger<ApifySettingsStore> logger)
    {
        _app = app;
        _logger = logger;
        _tokenPath = Path.Combine(paths.SecretsDirectory, "apify-token");
        Token = ReadToken();
    }

    public ApifySettings Current => _app.Current.Apify;
    public string Token { get; private set; }
    public event EventHandler? Changed;

    public void Update(ApifySettings settings)
    {
        _app.Update(_app.Current with { Apify = settings });
        Changed?.Invoke(this, EventArgs.Empty);
    }

    public void SetToken(string token)
    {
        Token = token.Trim();
        if (Token.Length == 0)
            File.Delete(_tokenPath);
        else
            JsonFile.WriteText(_tokenPath,
                Convert.ToBase64String(ProtectedData.Protect(Encoding.UTF8.GetBytes(Token), null, DataProtectionScope.CurrentUser)), _logger);
        Changed?.Invoke(this, EventArgs.Empty);
    }

    private string ReadToken()
    {
        try
        {
            return File.Exists(_tokenPath)
                ? Encoding.UTF8.GetString(ProtectedData.Unprotect(
                    Convert.FromBase64String(File.ReadAllText(_tokenPath)), null, DataProtectionScope.CurrentUser))
                : "";
        }
        catch (Exception ex) when (ex is CryptographicException or FormatException or IOException or UnauthorizedAccessException)
        {
            _logger.LogWarning("The stored Apify token could not be decrypted; it has to be entered again ({Error})", ex.GetType().Name);
            return "";
        }
    }
}
