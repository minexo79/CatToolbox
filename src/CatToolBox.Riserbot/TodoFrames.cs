using System.Text;
using System.Text.Json.Nodes;
using CatToolBox.Core.Enums;
using CatToolBox.Core.Riserbot;

namespace CatToolBox.Riserbot;

/// <summary>Cuts the open todos into <c>todo.list</c> messages of at most 4096 bytes each.</summary>
public static class TodoFrames
{
    public const int MaxTodos = 50;
    public const int MaxTitle = 80;

    public static IReadOnlyList<JsonObject> Build(TodoSnapshot snapshot)
    {
        var frames = new List<JsonObject>();
        var frame = Empty(0);
        var size = Size(frame);
        foreach (var t in snapshot.Todos.Take(MaxTodos))
        {
            var item = Item(t);
            var todos = frame["todos"]!.AsArray();
            var itemSize = Size(item);
            var comma = todos.Count > 0 ? 1 : 0;
            if (todos.Count > 0 && size + comma + itemSize > AgentMessages.MaxBytes)
            {
                frames.Add(frame);
                frame = Empty(frames.Count);
                todos = frame["todos"]!.AsArray();
                size = Size(frame);
                comma = 0;
            }
            todos.Add((JsonNode)item);
            size += comma + itemSize;
        }
        frame["last"] = true;
        frames.Add(frame);
        return frames;
    }

    private static JsonObject Item(TodoPushItem t)
    {
        var title = AgentMessages.Text(t.Title, MaxTitle);
        var o = new JsonObject
        {
            ["title"] = title.Length > 0 ? title : "-",
            ["priority"] = t.Priority switch { Priority.Low => "low", Priority.High => "high", Priority.Urgent => "urgent", _ => "normal" },
            ["status"] = t.InProgress ? "inProgress" : "todo",
        };
        if (t.DueMs is { } due and >= 0)
            o["dueMs"] = due;
        return o;
    }

    // Measured with "last": false, the longer of the two.
    private static JsonObject Empty(int seq) => new() { ["type"] = "todo.list", ["seq"] = seq, ["last"] = false, ["todos"] = new JsonArray() };

    private static int Size(JsonNode node) => Encoding.UTF8.GetByteCount(WireJson.ToWire(node));
}
