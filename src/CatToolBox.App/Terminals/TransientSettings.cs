using CatToolBox.Core.Abstractions;
using CatToolBox.Core.Terminals;

namespace CatToolBox.App.Terminals;

/// <summary>
/// The settings of one serial monitor or text console (a page or an extra window). Connection and view options are not
/// saved: they start from the defaults and are gone when the window or the app closes, and each instance has its own,
/// so picking COM7 in one window leaves the others alone.
/// The two text sizes are the exception: they are set on the Settings page and read from the saved settings.
/// </summary>
public sealed class TransientSettings : ISettingsService, IDisposable
{
    private readonly ISettingsService _saved;
    private AppSettings _own = new AppSettings().Normalize();
    private (int Monitor, int Console) _sizes;

    public TransientSettings(ISettingsService saved)
    {
        _saved = saved;
        _sizes = Sizes(saved.Current.Terminals);
        saved.Changed += OnSavedChanged;
    }

    public AppSettings Current => _own with
    {
        Terminals = _own.Terminals with
        {
            MonitorFontSize = _saved.Current.Terminals.MonitorFontSize,
            ConsoleFontSize = _saved.Current.Terminals.ConsoleFontSize,
        },
    };

    public event EventHandler? Changed;

    public void Update(AppSettings settings)
    {
        _own = settings.Normalize();
        Changed?.Invoke(this, EventArgs.Empty);
    }

    private void OnSavedChanged(object? sender, EventArgs e)
    {
        var sizes = Sizes(_saved.Current.Terminals);
        if (sizes == _sizes) return;   // some unrelated setting was saved
        _sizes = sizes;
        Changed?.Invoke(this, EventArgs.Empty);
    }

    private static (int, int) Sizes(TerminalSettings t) => (t.MonitorFontSize, t.ConsoleFontSize);

    public void Dispose() => _saved.Changed -= OnSavedChanged;
}
