using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace CatToolBox.Core.Meetings;

/// <summary>What the list of meetings shows of one file.</summary>
public sealed record SavedMeetingInfo(string Title, string Started, string Duration, string Summary, string Preview);

/// <summary>Reads a meeting file back: to list it, show it, or make its summary again.</summary>
public static partial class SavedMeeting
{
    /// <summary>What "me" is called in a saved file, in every UI language there has been: a file is read back whatever
    /// the language is now. Reword <c>Meeting.Doc.Me</c> → add the new word here and keep the old one.</summary>
    public static readonly IReadOnlyList<string> MyLabels = ["我", "Me"];

    [GeneratedRegex(@"^- `(\d+):(\d\d):(\d\d)` \*\*(.+?)\*\*：(.*)$")]
    private static partial Regex Spoken();

    /// <summary>
    /// <see cref="Read"/> for the list of meetings: everything it shows stands before the first sentence, so the rest of
    /// the file (hours of transcript) is not read.
    /// </summary>
    public static SavedMeetingInfo ReadFile(string path)
    {
        var head = new List<string>();
        foreach (var line in File.ReadLines(path))
        {
            head.Add(line);
            if (Spoken().IsMatch(line))
                break;
        }

        return Read(string.Join('\n', head));
    }

    /// <summary>Reads by position, so it works with the headings of either language.</summary>
    public static SavedMeetingInfo Read(string markdown)
    {
        var all = Split(markdown).ToList();
        var heading = all[0].TrimStart('#', ' ');
        var title = heading[(heading.IndexOf('：') + 1)..];
        var first = all.FindIndex(l => Spoken().IsMatch(l));
        var start = all.FindIndex(l => l.StartsWith("## ", StringComparison.Ordinal));
        var transcript = first < 0
            ? all.FindLastIndex(l => l.StartsWith("## ", StringComparison.Ordinal))
            : all.FindLastIndex(first, l => l.StartsWith("## ", StringComparison.Ordinal));
        var summary = start >= 0 && transcript > start
            ? string.Join('\n', all[(start + 1)..transcript]).Trim()
            : "";
        var preview = summary.Split('\n').Select(l => l.Trim().TrimStart('-', '*', ' '))
            .FirstOrDefault(l => l.Length > 0 && l[0] is not ('#' or '>') && l is not ("無" or "无" or "None")) ?? "";
        return new(title, Value(2), Value(3), summary, preview);

        // "Started：…" and "Duration：…" are the two lines under the heading.
        string Value(int line) => line < all.Count && all[line].IndexOf('：') is >= 0 and var at && !Spoken().IsMatch(all[line])
            && !all[line].StartsWith('#')
                ? all[line][(at + 1)..]
                : "";
    }

    public static IReadOnlyList<TranscriptLine> Lines(string markdown)
    {
        var lines = new List<TranscriptLine>();
        foreach (var text in Split(markdown))
        {
            if (Spoken().Match(text) is not { Success: true } m)
                continue;
            var at = new TimeSpan(Number(m, 1), Number(m, 2), Number(m, 3));
            lines.Add(new(at, MyLabels.Contains(m.Groups[4].Value) ? Speaker.Me : Speaker.Others, m.Groups[5].Value));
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
