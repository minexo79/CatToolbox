using CatToolBox.Core.Abstractions;
using CatToolBox.Core.Terminals;
using CatToolBox.Infrastructure.Apify;
using Microsoft.Extensions.Logging;

namespace CatToolBox.Infrastructure.Terminals;

/// <summary>Predefined commands in <c>terminals\predefine_commands.json</c>: the filled slots by index.</summary>
public sealed class PredefinedCommandStore : IPredefinedCommandStore
{

    private sealed record Content(Dictionary<int, PredefinedCommand?>? Commands);

    private readonly object _gate = new();
    private readonly string _path;
    private readonly ILogger<PredefinedCommandStore> _logger;
    private readonly Dictionary<int, PredefinedCommand> _commands = [];
    private readonly bool _canWrite;

    public PredefinedCommandStore(IAppPaths paths, TimeProvider clock, ILogger<PredefinedCommandStore> logger)
    {
        _path = Path.Combine(paths.TerminalsDirectory, "predefine_commands.json");
        _logger = logger;
        var loaded = JsonFile.Read<Content>(_path, clock, logger, out _canWrite);
        if (loaded is null) return;

        foreach (var (index, command) in loaded.Commands ?? [])
            if (index >= 0 && command?.Data is { Length: > 0 })
                _commands[index] = command with { Name = command.Name ?? "" };
    }

    public event EventHandler? Changed;


    public PredefinedCommand? Get(int index)
    {
        lock (_gate) return _commands.GetValueOrDefault(index);
    }

    public void Set(int index, PredefinedCommand? command)
    {
        lock (_gate)
        {
            if (command is null) _commands.Remove(index);
            else _commands[index] = command;
            Write();
        }

        Changed?.Invoke(this, EventArgs.Empty);
    }


    private void Write()
    {
        if (!_canWrite) return;
        var sorted = _commands.OrderBy(p => p.Key).ToDictionary(p => p.Key, p => (PredefinedCommand?)p.Value);
        JsonFile.Write(_path, new Content(sorted), _logger);
    }
}
