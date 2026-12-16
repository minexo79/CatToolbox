using CatToolBox.App.Terminals;
using CatToolBox.App.ViewModels.Terminals;
using CatToolBox.Core.Abstractions;
using CatToolBox.Core.Terminals;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;

namespace CatToolBox.App.Tests.Terminals;

/// <summary>An in-memory settings service that behaves like the real one: it normalises and announces changes.</summary>
public sealed class FakeSettings : ISettingsService
{
    public AppSettings Current { get; private set; } = new();

    public event EventHandler? Changed;

    public void Update(AppSettings settings)
    {
        Current = settings.Normalize();
        Changed?.Invoke(this, EventArgs.Empty);
    }
}

public sealed class FakePorts(params string[] ports) : ISerialPortCatalog
{
    public List<string> Ports { get; } = [.. ports];

    public IReadOnlyList<string> ListPorts() => Ports;
}

/// <summary>Wires the terminal pages to fakes: no device, no WPF dispatcher.</summary>
public sealed class TerminalHarness
{
    public FakeSettings Settings { get; } = new();
    public FakeTransportFactory Factory { get; } = new();
    public FakePorts Ports { get; } = new("COM3", "COM10");
    public FakeTimeProvider Clock { get; } = new(new DateTimeOffset(2026, 12, 15, 12, 0, 0, TimeSpan.Zero));
    public ImmediateDispatcher Ui { get; } = new();

    public TransportSession NewSession() => new(Factory, Ui, Clock, NullLogger<TransportSession>.Instance);

    public SerialMonitorViewModel NewMonitor() => new(NewSession(), Settings, Ports, Ui, new FakeCommandStore());

    public TextConsoleViewModel NewConsole(ISshLoginPrompt login) => new(NewSession(), Settings, Ports, login, Ui);
}
