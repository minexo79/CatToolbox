using CatToolBox.App.Localization;
using CatToolBox.App.Services;
using CatToolBox.App.ViewModels.Terminals;
using CatToolBox.App.Views.Terminals;
using CatToolBox.Core.Abstractions;
using CatToolBox.Core.Terminals;
using Microsoft.Extensions.Logging;

namespace CatToolBox.App.Terminals;

/// <summary>
/// The serial monitor and text console windows opened besides the main window (from the tool bar or the tray / taskbar right-click menu).
/// Each one has its own connection, rows and settings; closing the window disconnects it.
/// </summary>
public enum TerminalWindowKind { SerialMonitor, TextConsole }

public sealed class TerminalWindows(
    ISettingsService settings, ITransportFactory factory, ISerialPortCatalog ports, IPredefinedCommandStore commands, ISshLoginPrompt login,
    IUiDispatcher ui, TimeProvider clock, ILogger<TransportSession> logger, SessionPump pump)
{
    private readonly List<TerminalWindow> _open = [];
    private int _lastNumber = 1;   // the page inside the main window is number 1

    public IReadOnlyList<TerminalWindow> OpenWindows => _open;

    public event Action? LastClosed;

    public TerminalWindow Open(TerminalWindowKind kind)
    {
        var session = new TransportSession(factory, ui, clock, logger);
        pump.Register(session);
        var own = new TransientSettings(settings, kind);
        void OpenAnother() => Open(kind);
        IAsyncDisposable model = kind == TerminalWindowKind.SerialMonitor
            ? new SerialMonitorViewModel(session, own, ports, ui, commands) { SaveSettings = own.Save, OpenNewWindow = OpenAnother }
            : new TextConsoleViewModel(session, own, ports, login, ui) { SaveSettings = own.Save, OpenNewWindow = OpenAnother };

        var window = new TerminalWindow { DataContext = model };
        var number = ++_lastNumber;
        var key = kind == TerminalWindowKind.SerialMonitor ? "Nav.SerialMonitor" : "Nav.TextConsole";
        void SetTitle(object? sender, EventArgs e) => window.Title = $"{Translator.Instance.Get(key)} {number}";
        SetTitle(null, EventArgs.Empty);
        Translator.Instance.LanguageChanged += SetTitle;

        window.Closed += async (_, _) =>
        {
            Translator.Instance.LanguageChanged -= SetTitle;
            pump.Unregister(session);
            _open.Remove(window);
            if (_open.Count == 0) LastClosed?.Invoke();
            own.Dispose();
            await model.DisposeAsync();
        };

        _open.Add(window);
        window.Show();
        window.Activate();
        return window;
    }
}
