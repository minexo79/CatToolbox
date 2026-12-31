using CatToolBox.Core.Abstractions;
using CatToolBox.Core.Apify;

namespace CatToolBox.Infrastructure.Apify;

/// <summary>
/// The post-alert settings are the <c>Apify</c> section of settings.json (see <see cref="Settings.JsonSettingsService"/>);
/// only the token is kept apart, in secrets\apify-token (DPAPI, current user, Base64).
/// A token that cannot be decrypted reads as empty; the file is kept.
/// </summary>
public sealed class ApifySettingsStore : IApifySettingsStore
{
    private const string TokenName = "apify-token";

    private readonly ISettingsService _app;
    private readonly ISecretStore _secrets;

    public ApifySettingsStore(ISettingsService app, ISecretStore secrets)
    {
        _app = app;
        _secrets = secrets;
        Token = secrets.Get(TokenName);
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
        _secrets.Set(TokenName, Token);
        Changed?.Invoke(this, EventArgs.Empty);
    }
}
