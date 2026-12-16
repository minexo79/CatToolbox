using System.Text;
using System.Text.Json.Nodes;
using CatToolBox.Core.Calendar;

namespace CatToolBox.Riserbot;

/// <summary>Cuts one calendar list into <c>calendar.events</c> messages of at most 4096 bytes each.</summary>
public static class CalendarFrames
{
    public static IReadOnlyList<JsonObject> Build(CalendarSnapshot snapshot)
    {
        var frames = new List<JsonObject>();
        var frame = Empty(snapshot, 0);
        var size = Size(frame);
        foreach (var e in snapshot.Events)
        {
            var item = new JsonObject { ["title"] = e.Title, ["startMs"] = e.StartMs, ["endMs"] = e.EndMs, ["source"] = e.Source, ["allDay"] = e.AllDay };
            var events = frame["events"]!.AsArray();
            var itemSize = Size(item);
            var comma = events.Count > 0 ? 1 : 0;
            if (events.Count > 0 && size + comma + itemSize > AgentMessages.MaxBytes)
            {
                frames.Add(frame);
                frame = Empty(snapshot, frames.Count);
                events = frame["events"]!.AsArray();
                size = Size(frame);
                comma = 0;
            }
            events.Add((JsonNode)item);
            size += comma + itemSize;
        }
        frame["last"] = true;
        frames.Add(frame);
        return frames;
    }

    // Measured with "last": false, the longer of the two.
    private static JsonObject Empty(CalendarSnapshot snapshot, int seq) => new()
    {
        ["type"] = "calendar.events", ["seq"] = seq, ["last"] = false,
        ["sources"] = new JsonArray([.. snapshot.Sources.Select(s => (JsonNode)s)]), ["events"] = new JsonArray(),
    };

    private static int Size(JsonNode node) => Encoding.UTF8.GetByteCount(WireJson.ToWire(node));
}
