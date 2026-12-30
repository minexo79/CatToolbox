using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace CatToolBox.Core.Meetings;

/// <summary>Reads a meeting file back, so its summary can be made again.</summary>
public static partial class SavedMeeting
{
    [GeneratedRegex(@"^- `(\d+):(\d\d):(\d\d)` \*\*(.+?)\*\*：(.*)$")]
    private static partial Regex Spoken();

    public static IReadOnlyList<TranscriptLine> Lines(string markdown)
    {
        var lines = new List<TranscriptLine>();
        foreach (var text in Split(markdown))
        {
            if (Spoken().Match(text) is not { Success: true } m)
                continue;
            var at = new TimeSpan(Number(m, 1), Number(m, 2), Number(m, 3));
            lines.Add(new(at, m.Groups[4].Value is "我" or "Me" ? Speaker.Me : Speaker.Others, m.Groups[5].Value));
        }

        return lines;
    }

    /// <summary>The file with another summary. The summary has headings of its own, so the transcript heading is
    /// the last one before the first sentence.</summary>
    public static string WithSummary(string markdown, string summary, MeetingLabels labels)
    {
        var all = Split(markdown).ToList();
        var first = all.FindIndex(l => Spoken().IsMatch(l));
        if (first < 0)
            throw new InvalidDataException("The file has no transcript.");

        var start = all.FindIndex(l => l.StartsWith("## ", StringComparison.Ordinal));
        var transcript = all.FindLastIndex(first, l => l.StartsWith("## ", StringComparison.Ordinal));
        List<string> head, tail;
        if (start >= 0 && transcript > start)
        {
            head = all[..(start + 1)];
            tail = all[transcript..];
        }
        else
        {
            // The recording never finished: only the header and the sentences are there.
            head = [.. all[..first].AsEnumerable().Reverse().SkipWhile(l => l.Length == 0).Reverse(), "", $"## {labels.Summary}"];
            tail = [$"## {labels.Transcript}", "", .. all[first..]];
        }

        return string.Join('\n', [.. head, "", summary.Trim(), "", .. tail]);
    }

    /// <summary>Writes the file, keeping what it held before as ".bak".</summary>
    public static void Overwrite(string path, string content)
    {
        var temp = path + ".tmp";
        File.WriteAllText(temp, content, Encoding.UTF8);
        File.Replace(temp, path, path + ".bak");
    }

    private static string[] Split(string markdown) => markdown.ReplaceLineEndings("\n").Split('\n');
    private static int Number(Match m, int group) => int.Parse(m.Groups[group].Value, CultureInfo.InvariantCulture);
}
