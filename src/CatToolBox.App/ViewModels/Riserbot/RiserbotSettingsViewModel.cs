using CommunityToolkit.Mvvm.ComponentModel;
using CatToolBox.App.Localization;
using CatToolBox.Core.Riserbot;

namespace CatToolBox.App.ViewModels.Riserbot;

/// <summary>
/// The RiserBot section of the settings page; no Save button. A change that is valid is stored at once (which reconnects);
/// an invalid one shows its error and is not stored. The token is write-only: it is never shown again.
/// </summary>
public sealed partial class RiserbotSettingsViewModel : ObservableObject
{
    private readonly IRiserbotSettingsStore _store;
    private bool _loading;

    [ObservableProperty] private bool _enabled;
    [ObservableProperty] private string _host = "";
    [ObservableProperty] private int _port;
    [ObservableProperty] private int _swUpdatePort;
    [ObservableProperty] private bool _hasToken;
    [ObservableProperty] private string? _error;

    public RiserbotSettingsViewModel(IRiserbotSettingsStore store)
    {
        _store = store;
        HasToken = store.Token.Length > 0;
        Show();
    }

    /// <summary>Stores a typed token; blank keeps the stored one.</summary>
    public void SaveToken(string token)
    {
        if (string.IsNullOrWhiteSpace(token))
            return;
        if (!_store.SetToken(token))
        {
            Error = Translator.Instance.Get("Riserbot.Error.Token");
            return;
        }
        Error = null;
        HasToken = true;
    }

    partial void OnEnabledChanged(bool value) => Persist();
    partial void OnHostChanged(string value) => Persist();
    partial void OnPortChanged(int value) => Persist();
    partial void OnSwUpdatePortChanged(int value) => Persist();

    private void Persist()
    {
        if (_loading)
            return;
        var next = new RiserbotSettings { Enabled = Enabled, Host = Host, Port = Port, SwUpdatePort = SwUpdatePort }.Normalize();
        if (next.AgentUri is null)
        {
            Error = Translator.Instance.Get("Riserbot.Error.Host");
            return;
        }
        Error = null;
        _store.Update(next);
        Show();
    }

    private void Show()
    {
        _loading = true;
        var s = _store.Current;
        Enabled = s.Enabled;
        Host = s.Host;
        Port = s.Port;
        SwUpdatePort = s.SwUpdatePort;
        _loading = false;
    }
}
