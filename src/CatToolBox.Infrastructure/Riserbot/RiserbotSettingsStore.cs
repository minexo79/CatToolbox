using System.Security.Cryptography;
using CatToolBox.Core.Abstractions;
using CatToolBox.Core.Riserbot;
using CatToolBox.Infrastructure.Secrets;
using Microsoft.Extensions.Logging;

namespace CatToolBox.Infrastructure.Riserbot;

/// <summary>
/// The settings are the <c>Riserbot</c> section of settings.json; only the token is kept apart, in
/// secrets\riserbot-token (encrypted by the platform's <see cref="ISecretProtector"/>, Base64). A token that cannot be decrypted reads as empty.
/// </summary>
public sealed class RiserbotSettingsStore : IRiserbotSettingsStore
{
    private readonly ISettingsService _app;
    private readonly ISecretProtector _protector;
    private readonly ILogger<RiserbotSettingsStore> _logger;
    private readonly string _tokenPath;

    public RiserbotSettingsStore(ISettingsService app, IAppPaths paths, ISecretProtector protector, ILogger<RiserbotSettingsStore> logger)
    {
        _app = app;
        _protector = protector;
        _logger = logger;
        _tokenPath = Path.Combine(paths.SecretsDirectory, "riserbot-token");
        Token = ReadToken();
    }

    public RiserbotSettings Current => _app.Current.Riserbot;
    public string Token { get; private set; }
    public event EventHandler? Changed;

    public void Update(RiserbotSettings settings)
    {
        _app.Update(_app.Current with { Riserbot = settings });
        Changed?.Invoke(this, EventArgs.Empty);
    }

    public bool SetToken(string token)
    {
        token = token.Trim();
        if (token.Length > 0 && !RiserbotSettings.IsValidToken(token))
            return false;
        Token = token;
        if (token.Length == 0)
            File.Delete(_tokenPath);
        else
            SecretFile.Write(_protector, _tokenPath, token, _logger);
        Changed?.Invoke(this, EventArgs.Empty);
        return true;
    }

    private string ReadToken()
    {
        try
        {
            return SecretFile.Read(_protector, _tokenPath) ?? "";
        }
        catch (Exception ex) when (ex is CryptographicException or FormatException or IOException or UnauthorizedAccessException)
        {
            _logger.LogWarning("The stored RiserBot token could not be decrypted; it has to be entered again ({Error})", ex.GetType().Name);
            return "";
        }
    }
}
