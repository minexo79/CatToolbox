using System.IO;
using Microsoft.Extensions.Logging;

namespace CatToolBox.MeetingLab.Diagnostics;

/// <summary>Every log line, kept for the log tab and appended to a file of the day.</summary>
public sealed class LogStore(string directory) : ILoggerProvider
{
    private readonly List<string> _lines = [];

    public IReadOnlyList<string> Lines { get { lock (_lines) return [.. _lines]; } }

    public void Add(string line)
    {
        lock (_lines)
        {
            _lines.Add(line);
            try
            {
                Directory.CreateDirectory(directory);
                File.AppendAllText(Path.Combine(directory, $"lab-{DateTime.Now:yyyyMMdd}.log"), line + Environment.NewLine);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
            }
        }
    }

    public ILogger CreateLogger(string categoryName) => new Writer(this, categoryName[(categoryName.LastIndexOf('.') + 1)..]);

    public void Dispose()
    {
    }

    private sealed class Writer(LogStore store, string name) : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel logLevel) => logLevel != LogLevel.None;

        public void Log<TState>(LogLevel level, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
            store.Add($"{DateTime.Now:HH:mm:ss.fff} [{level}] {name}: {formatter(state, exception)}{(exception is null ? "" : Environment.NewLine + exception)}");
    }
}
