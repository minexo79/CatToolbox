using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace CatToolBox.Riserbot;

/// <summary>
/// JSON as riserbotd can read it. Its parser does not decode \uXXXX above U+007F, and System.Text.Json escapes non-ASCII
/// (emoji even with the relaxed encoders), so strings escape only " and \, are otherwise raw UTF-8, and control characters
/// become spaces. Use this for everything sent to the Pi, and for measuring it.
/// </summary>
public static class WireJson
{
    public static string ToWire(JsonNode? node)
    {
        var sb = new StringBuilder();
        Write(sb, node);
        return sb.ToString();
    }

    private static void Write(StringBuilder sb, JsonNode? node)
    {
        switch (node)
        {
            case null:
                sb.Append("null");
                break;
            case JsonObject o:
                sb.Append('{');
                var first = true;
                foreach (var (key, value) in o)
                {
                    if (!first)
                        sb.Append(',');
                    first = false;
                    Str(sb, key);
                    sb.Append(':');
                    Write(sb, value);
                }
                sb.Append('}');
                break;
            case JsonArray a:
                sb.Append('[');
                for (var i = 0; i < a.Count; i++)
                {
                    if (i > 0)
                        sb.Append(',');
                    Write(sb, a[i]);
                }
                sb.Append(']');
                break;
            case JsonValue v when v.GetValueKind() == JsonValueKind.String:
                Str(sb, v.GetValue<string>());
                break;
            default:
                sb.Append(node.ToJsonString()); // numbers and booleans
                break;
        }
    }

    private static void Str(StringBuilder sb, string s)
    {
        sb.Append('"');
        foreach (var c in s)
        {
            if (char.IsControl(c))
            {
                sb.Append(' ');
                continue;
            }
            if (c is '"' or '\\')
                sb.Append('\\');
            sb.Append(c);
        }
        sb.Append('"');
    }
}
