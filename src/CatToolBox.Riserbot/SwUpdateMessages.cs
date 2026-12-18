using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace CatToolBox.Riserbot;

public enum SwUpdateKind { Progress, Message, Success, Failure }

/// <summary>One thing swupdate reported. <see cref="Percent"/> is -1 when the event carries none.</summary>
public sealed record SwUpdateEvent(SwUpdateKind Kind, int Percent, string Text);

/// <summary>
/// Reads the JSON that swupdate's web server broadcasts on its websocket. Every value is a string. The result of an update is
/// <c>status SUCCESS</c> or <c>status FAILURE</c>; <c>DONE</c> only follows the post-update command (the device reboots next), so it is not one.
/// </summary>
public static class SwUpdateMessages
{
    /// <summary>The event, or null for a message that is not JSON, of a type that is not needed, or with a bad value.</summary>
    public static SwUpdateEvent? Parse(string json)
    {
        try
        {
            if (JsonNode.Parse(json) is not JsonObject msg)
                return null;
            return (string?)msg["type"] switch
            {
                "step" => Step(msg),
                "message" => Text(msg["text"]),
                "info" => Text(msg["source"]),      // swupdate puts the text of an info message under "source"
                "status" => (string?)msg["status"] switch
                {
                    "SUCCESS" => new SwUpdateEvent(SwUpdateKind.Success, -1, ""),
                    "FAILURE" => new SwUpdateEvent(SwUpdateKind.Failure, -1, ""),
                    _ => null,
                },
                _ => null,
            };
        }
        catch (Exception ex) when (ex is JsonException or InvalidOperationException or FormatException)
        {
            return null;
        }
    }

    private static SwUpdateEvent? Step(JsonObject msg)
    {
        if (!TryNumber(msg["percent"], out var percent))
            return null;
        var step = (string?)msg["step"] ?? "?";
        var number = (string?)msg["number"] ?? "?";
        return new SwUpdateEvent(SwUpdateKind.Progress, Math.Clamp(percent, 0, 100), $"{step}/{number} {(string?)msg["name"]}".TrimEnd());
    }

    private static SwUpdateEvent? Text(JsonNode? text) =>
        text is JsonValue v && v.TryGetValue<string>(out var s) ? new SwUpdateEvent(SwUpdateKind.Message, -1, s) : null;

    /// <summary>A number sent as JSON text ("7") or as a JSON number (7).</summary>
    private static bool TryNumber(JsonNode? node, out int value)
    {
        value = 0;
        if (node is not JsonValue v)
            return false;
        if (v.TryGetValue<int>(out value))
            return true;
        return v.TryGetValue<string>(out var s) && int.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out value);
    }
}
