namespace CatToolBox.Riserbot;

public sealed record TrafficEntry(DateTimeOffset Time, bool Sent, string Type, string Text);

/// <summary>The messages exchanged with the Pi, newest 1000 kept in memory for the log page. Never written to the log file.</summary>
public sealed class TrafficFeed
{
    public const int MaxEntries = 1000;
    private readonly Lock _gate = new();
    private readonly Queue<TrafficEntry> _entries = new();
    private Action<TrafficEntry>? _added;

    public void Add(bool sent, string text)
    {
        var type = "?";
        try { type = (string?)System.Text.Json.Nodes.JsonNode.Parse(text)?["type"] ?? "?"; }
        catch (System.Text.Json.JsonException) { }
        var entry = new TrafficEntry(DateTimeOffset.Now, sent, type, text);
        lock (_gate)
        {
            _entries.Enqueue(entry);
            if (_entries.Count > MaxEntries)
                _entries.Dequeue();
            _added?.Invoke(entry);
        }
    }

    /// <summary>The entries so far (oldest first), then every later one is reported; none is missed in between.</summary>
    public IReadOnlyList<TrafficEntry> Follow(Action<TrafficEntry> added)
    {
        lock (_gate)
        {
            _added += added;
            return [.. _entries];
        }
    }
}
