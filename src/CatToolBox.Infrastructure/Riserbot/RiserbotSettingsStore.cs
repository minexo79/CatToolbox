using CatToolBox.Core.Abstractions;
using CatToolBox.Core.Riserbot;

namespace CatToolBox.Infrastructure.Riserbot;

/// <summary>
/// The settings are the <c>Riserbot</c> section of settings.json; only the token is kept apart, in
/// secrets\riserbot-token (DPAPI, current user, Base64). A token that cannot be decrypted reads as empty.
/// </summary>
public sealed class RiserbotSettingsStore : IRiserbotSettingsStore
{
    private const string TokenName = "riserbot-token";

    private readonly ISettingsService _app;
    private readonly ISecretStore _secrets;

    public RiserbotSettingsStore(ISettingsService app, ISecretStore secrets)
    {
        _app = app;
        _secrets = secrets;
        Token = secrets.Get(TokenName);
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
        _secrets.Set(TokenName, token);
        Changed?.Invoke(this, EventArgs.Empty);
        return true;
    }
}
