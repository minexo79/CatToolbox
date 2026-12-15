namespace CatToolBox.Core.Riserbot;

/// <summary>Parses the <c>keys</c> message, e.g. "win+shift+s" or "volumemute": 1–4 keys, modifiers first, one main key.</summary>
public static class KeyCombo
{
    private static readonly string[] Modifiers = ["ctrl", "shift", "alt", "win"];

    private static readonly HashSet<string> Named =
    [
        "enter", "esc", "tab", "space", "backspace", "delete", "home", "end", "pageup", "pagedown", "left", "right", "up", "down",
        "printscreen", "volumemute", "volumeup", "volumedown", "mediaplaypause", "medianext", "mediaprev",
    ];

    public static bool TryParse(string? text, out IReadOnlyList<string> keys)
    {
        keys = [];
        if (string.IsNullOrEmpty(text))
            return false;
        var parts = text.Split('+');
        if (parts.Length > 4)
            return false;
        for (var i = 0; i < parts.Length - 1; i++)
            if (Array.IndexOf(Modifiers, parts[i]) < 0 || Array.IndexOf(parts, parts[i]) != i)
                return false;
        if (!IsMainKey(parts[^1]))
            return false;
        keys = parts;
        return true;
    }

    private static bool IsMainKey(string key)
    {
        if (Named.Contains(key))
            return true;
        if (key.Length == 1)
            return key[0] is (>= 'a' and <= 'z') or (>= '0' and <= '9');
        return key.Length is 2 or 3 && key[0] == 'f' && int.TryParse(key.AsSpan(1), out var n) && n is >= 1 and <= 24
            && key[1] != '0' && !key.Contains('+');
    }
}
