using System.Text;
using System.Xml.Linq;

namespace CatToolBox.App.Localization;

/// <summary>
/// Reads Strings.&lt;code&gt;.xaml — a XAML resource dictionary of &lt;sys:String x:Key="..."&gt; entries, embedded in this
/// assembly — without a UI framework, giving every text exactly what WPF's XAML reader gives it:
///   xml:space="preserve" on the entry (or an ancestor) → the text as written, CR removed;
///   otherwise → every run of whitespace (space, tab, CR, LF, also when written as &amp;#10;) becomes one space, the ends
///   are trimmed, and one line break between two East Asian characters is dropped.
/// Both shells read the dictionaries through this class, so a text looks the same on Windows and macOS.
/// The whitespace rules are ported from System.Xaml's XamlText (dotnet/wpf, MIT licence).
/// </summary>
public static class XamlStringDictionary
{
    private static readonly XNamespace Xaml = "http://schemas.microsoft.com/winfx/2006/xaml";

    /// <summary>The embedded dictionary for <paramref name="language"/> ("zh-TW", "en"); empty when there is none.</summary>
    public static IReadOnlyDictionary<string, string> Load(string language)
    {
        using var stream = typeof(XamlStringDictionary).Assembly.GetManifestResourceStream($"Localization.Strings.{language}.xaml");
        return stream is null ? new Dictionary<string, string>() : Parse(XDocument.Load(stream));
    }

    /// <summary>Key → text of a string dictionary; a duplicate key throws.</summary>
    public static Dictionary<string, string> Parse(XDocument document) =>
        document.Root!.Elements()
            .Where(e => e.Name.LocalName == "String" && e.Attribute(Xaml + "Key") is not null)
            .ToDictionary(e => (string)e.Attribute(Xaml + "Key")!, e => IsSpacePreserved(e) ? e.Value.Replace("\r", "") : Collapse(e.Value));

    private static bool IsSpacePreserved(XElement element) =>
        element.AncestorsAndSelf().Select(e => (string?)e.Attribute(XNamespace.Xml + "space")).FirstOrDefault(v => v is not null) == "preserve";

    /// <summary>Removes leading and trailing whitespace and collapses each inner run to one space (XamlText.CollapseWhitespace).</summary>
    internal static string Collapse(string text)
    {
        var sb = new StringBuilder(text.Length);
        var first = 0;
        while (first < text.Length)
        {
            var ch = text[first];
            if (!IsWhitespace(ch))
            {
                sb.Append(ch);
                first++;
                continue;
            }

            var next = first;
            while (++next < text.Length && IsWhitespace(text[next])) { }

            // Only a run in the middle becomes a space. XAML drops a two-character run that starts with a line feed
            // between two East Asian characters (the check, length included, is WPF's own).
            if (first != 0 && next != text.Length
                && !(ch == '\n' && next - first == 2 && text[first - 1] >= 0x1100 && HasEastAsianCharsAround(first, next, text)))
                sb.Append(' ');
            first = next;
        }
        return sb.ToString();
    }

    private static bool IsWhitespace(char ch) => ch is ' ' or '\t' or '\n' or '\r';

    private static bool HasEastAsianCharsAround(int start, int end, string text)
    {
        var before = start - 2 < 0 ? text[0] : ScalarValue(start - 1, start - 2, text);
        if (!IsEastAsian(before))
            return false;
        var after = end + 1 >= text.Length ? text[end] : ScalarValue(end, end, text);
        return IsEastAsian(after);
    }

    // XamlText.ComputeUnicodeScalarValue, including its surrogate arithmetic, so the result matches WPF exactly.
    private static int ScalarValue(int takeOne, int takeTwo, string text)
    {
        var high = text[takeTwo];
        if (char.IsHighSurrogate(high) && takeTwo + 1 < text.Length && char.IsLowSurrogate(text[takeTwo + 1]))
            return (((high & 0x03FF) << 10) | (text[takeTwo + 1] & 0x3FF)) + 0x1000;
        return text[takeOne];
    }

    private static readonly (int Min, int Max)[] EastAsianRanges =
    [
        (0x1100, 0x11FF), (0x2E80, 0x2FD5), (0x2FF0, 0x2FFB), (0x3040, 0x319F), (0x31F0, 0xA4CF),
        (0xAC00, 0xD7A3), (0xF900, 0xFAFF), (0xFF00, 0xFFEF), (0x20000, 0x2A6D6), (0x2F800, 0x2FA1D),
    ];

    private static bool IsEastAsian(int value) => EastAsianRanges.Any(r => value >= r.Min && value <= r.Max);
}
