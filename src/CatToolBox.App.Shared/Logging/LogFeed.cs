using System.IO;
using Serilog.Core;
using Serilog.Events;
using Serilog.Formatting.Display;

namespace CatToolBox.App.Logging;

/// <summary>
/// A Serilog sink that keeps the newest lines in memory for the log page. It sits beside the file sink, so the page
/// shows the same log as the file: the app's own messages and what the post alerts did.
/// Lines can arrive from any thread.
/// </summary>
public sealed class LogFeed : ILogEventSink
{
    public const int MaxLines = 500;

    private readonly Lock _gate = new();
    private readonly Queue<string> _lines = new();   // oldest first
    private readonly MessageTemplateTextFormatter _format = new("[{Timestamp:MM-dd HH:mm:ss}] {Message:lj}");
    private Action<string>? _added;

    public void Emit(LogEvent logEvent)
    {
        var line = Format(logEvent);
        lock (_gate)
        {
            _lines.Enqueue(line);
            if (_lines.Count > MaxLines)
                _lines.Dequeue();
            _added?.Invoke(line);
        }
    }

    /// <summary>Returns the lines so far (oldest first) and reports every later one; nothing is missed in between.</summary>
    public IReadOnlyList<string> Follow(Action<string> added)
    {
        lock (_gate)
        {
            _added += added;
            return [.. _lines];
        }
    }

    private string Format(LogEvent logEvent)
    {
        using var text = new StringWriter();
        _format.Format(logEvent, text);
        var line = text.ToString();
        if (logEvent.Level >= LogEventLevel.Warning)
        {
            var level = logEvent.Level == LogEventLevel.Warning ? "[WRN] " : "[ERR] ";
            line = line.Insert(line.IndexOf(']') + 2, level);
        }
        return logEvent.Exception is { } error ? $"{line} — {error.GetType().Name}: {error.Message}" : line;
    }
}
