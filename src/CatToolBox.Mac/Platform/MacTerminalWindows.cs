using CatToolBox.App.Localization;
using CatToolBox.App.Services;
using CatToolBox.App.Startup;
using CatToolBox.App.Terminals;
using CatToolBox.App.ViewModels.Terminals;
using CatToolBox.Core.Abstractions;
using CatToolBox.Core.Terminals;
using CatToolBox.Mac.Views.Terminals;
using Microsoft.Extensions.DependencyInjection;

namespace CatToolBox.Mac.Platform;

/// <summary>
/// The serial monitor and text console windows opened besides the main window (tool bar, menu bar item, Dock menu).
/// Each has its own connection, rows and settings; closing the window disconnects it. Same rules as the WPF shell.
/// </summary>
public sealed class MacTerminalWindows(IServiceProvider services)
{
    private readonly List<TerminalWindow> _open = [];
    private int _lastNumber = 1;   // the page inside the main window is number 1

    public int OpenCount => _open.Count;

    public event Action? LastClosed;

    public TerminalWindow Open(TerminalWindowKind kind)
    {
        var settings = services.GetRequiredService<ISettingsService>();
        var ports = services.GetRequiredService<ISerialPortCatalog>();
        var ui = services.GetRequiredService<IUiDispatcher>();
        var session = AppServices.NewSession(services);
        var own = new TransientSettings(settings, kind);
        void OpenAnother() => Open(kind);
        IAsyncDisposable model = kind == TerminalWindowKind.SerialMonitor
            ? new SerialMonitorViewModel(session, own, ports, ui, services.GetRequiredService<IPredefinedCommandStore>()) { SaveSettings = own.Save, OpenNewWindow = OpenAnother }
            : new TextConsoleViewModel(session, own, ports, services.GetRequiredService<ISshLoginPrompt>(), ui) { SaveSettings = own.Save, OpenNewWindow = OpenAnother };

        var window = new TerminalWindow { DataContext = model };
        var number = ++_lastNumber;
        var key = kind == TerminalWindowKind.SerialMonitor ? "Nav.SerialMonitor" : "Nav.TextConsole";
        void SetTitle(object? sender, EventArgs e) => window.Title = $"{Translator.Instance.Get(key)} {number}";
        SetTitle(null, EventArgs.Empty);
        Translator.Instance.LanguageChanged += SetTitle;

        window.Closed += async (_, _) =>
        {
            Translator.Instance.LanguageChanged -= SetTitle;
            services.GetRequiredService<SessionPump>().Unregister(session);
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
