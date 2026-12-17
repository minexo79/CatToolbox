using System.Security.Cryptography;
using CatToolBox.Core.Abstractions;
using CatToolBox.Core.Apify;
using CatToolBox.Infrastructure.Secrets;
using Microsoft.Extensions.Logging;

namespace CatToolBox.Infrastructure.Apify;

/// <summary>
/// The post-alert settings are the <c>Apify</c> section of settings.json (see <see cref="Settings.JsonSettingsService"/>);
/// only the token is kept apart, in secrets\apify-token (encrypted by the platform's <see cref="ISecretProtector"/>, Base64).
/// A token that cannot be decrypted reads as empty; the file is kept.
/// </summary>
public sealed class ApifySettingsStore : IApifySettingsStore
{
    private readonly ISettingsService _app;
    private readonly ISecretProtector _protector;
    private readonly ILogger<ApifySettingsStore> _logger;
    private readonly string _tokenPath;

    public ApifySettingsStore(ISettingsService app, IAppPaths paths, ISecretProtector protector, ILogger<ApifySettingsStore> logger)
    {
        _app = app;
        _protector = protector;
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
            SecretFile.Write(_protector, _tokenPath, Token, _logger);
        Changed?.Invoke(this, EventArgs.Empty);
    }

    private string ReadToken()
    {
        try
        {
            return SecretFile.Read(_protector, _tokenPath) ?? "";
        }
        catch (Exception ex) when (ex is CryptographicException or FormatException or IOException or UnauthorizedAccessException)
        {
            _logger.LogWarning("The stored Apify token could not be decrypted; it has to be entered again ({Error})", ex.GetType().Name);
            return "";
        }
    }
}
