using CatToolBox.Core.Abstractions;
using CatToolBox.Core.Terminals;

namespace CatToolBox.App.Terminals;

/// <summary>
/// The settings of one serial monitor or text console (a page or an extra window). It starts from the saved connection and
/// view options and then has its own copy, so picking COM7 in one window leaves the others alone; <see cref="Save"/> writes
/// the copy back to settings.json. The two text sizes are the exception: they are set on the Settings page and always read
/// from the saved settings.
/// </summary>
public sealed class TransientSettings : ISettingsService, IDisposable
{
    private readonly ISettingsService _saved;
    private readonly TerminalWindowKind _kind;
    private AppSettings _own;
    private (int Monitor, int Console) _sizes;

    public TransientSettings(ISettingsService saved, TerminalWindowKind kind)
    {
        _saved = saved;
        _kind = kind;
        var t = saved.Current.Terminals;
        if (kind == TerminalWindowKind.TextConsole)
            t = t with { Serial = t.ConsoleSerial, NewLine = t.ConsoleNewLine };   // the console's own port and line ending
        _own = (new AppSettings() with { Terminals = t }).Normalize();
        _sizes = Sizes(t);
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

    /// <summary>Writes this page's or window's settings to settings.json; the other kind's saved values stay as they are.</summary>
    public void Save()
    {
        var mine = _own.Terminals;
        var saved = _saved.Current;
        _saved.Update(saved with
        {
            Terminals = _kind == TerminalWindowKind.TextConsole
                ? saved.Terminals with
                {
                    ConsoleKind = mine.ConsoleKind,
                    ConsoleSerial = mine.Serial,
                    ConsoleNewLine = mine.NewLine,
                    Ssh = mine.Ssh,
                }
                : saved.Terminals with
                {
                    MonitorKind = mine.MonitorKind,
                    Serial = mine.Serial,
                    Tcp = mine.Tcp,
                    Udp = mine.Udp,
                    NewLine = mine.NewLine,
                    HexView = mine.HexView,
                    ShowTimestamp = mine.ShowTimestamp,
                    AutoScroll = mine.AutoScroll,
                },
        });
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
