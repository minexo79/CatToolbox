namespace CatToolBox.Core.Riserbot;

/// <summary>The RiserBot settings plus the encrypted token.</summary>
public interface IRiserbotSettingsStore
{
    RiserbotSettings Current { get; }
    string Token { get; }
    event EventHandler? Changed;
    void Update(RiserbotSettings settings);

    /// <summary>Stores the token; empty deletes it. Returns false (nothing stored) when it is not a valid token.</summary>
    bool SetToken(string token);
}
