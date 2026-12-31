using System.Text;

namespace CatToolBox.Core.Meetings;

public enum Speaker { Me, Others }

/// <param name="At">Time since the recording started.</param>
public sealed record TranscriptLine(TimeSpan At, Speaker Speaker, string Text);

/// <summary>The words written into the Markdown file, in the UI language.</summary>
public sealed record MeetingLabels(string Heading, string Started, string Duration, string Summary, string Transcript,
    string Me, string Others, string NotCovered)
{
    public string Name(Speaker speaker) => speaker == Speaker.Me ? Me : Others;
}

public static class MeetingDocument
{
    private const int MaxTitleLength = 80;
    private const string Refused = "\\/:*?\"<>|";

    /// <summary>"yyyy-MM-dd HHmm title.md", with everything Windows refuses in a file name removed.</summary>
    public static string FileName(DateTime started, string title)
    {
        var cleaned = string.Join(' ', new string([.. title.Select(c => char.IsControl(c) || Refused.Contains(c) ? ' ' : c)])
            .Split(' ', StringSplitOptions.RemoveEmptyEntries));
        if (cleaned.Length > MaxTitleLength)
            cleaned = cleaned[..MaxTitleLength];
        cleaned = cleaned.TrimEnd(' ', '.');
        var stamp = started.ToString("yyyy-MM-dd HHmm", System.Globalization.CultureInfo.InvariantCulture);
        return cleaned.Length == 0 ? $"{stamp}.md" : $"{stamp} {cleaned}.md";
    }

    public static string UniquePath(string directory, string fileName)
    {
        var path = Path.Combine(directory, fileName);
        for (var n = 2; File.Exists(path); n++)
            path = Path.Combine(directory, $"{Path.GetFileNameWithoutExtension(fileName)} ({n}){Path.GetExtension(fileName)}");
        return path;
    }

    public static string Line(TranscriptLine line, MeetingLabels labels) =>
        $"- `{Clock(line.At)}` **{labels.Name(line.Speaker)}**：{line.Text}";

    /// <summary>The part written when a recording starts; the lines are appended below it.</summary>
    public static string Header(string title, DateTime started, MeetingLabels labels)
    {
        var heading = string.IsNullOrWhiteSpace(title) ? labels.Heading : $"{labels.Heading}：{title.Trim()}";
        return $"# {heading}\n\n{labels.Started}：{started.ToString("yyyy-MM-dd HH:mm", System.Globalization.CultureInfo.InvariantCulture)}\n";
    }

    public static string Render(string title, DateTime started, TimeSpan duration, string summary,
        TimeSpan? notCoveredFrom, IReadOnlyList<TranscriptLine> lines, MeetingLabels labels)
    {
        var md = new StringBuilder(Header(title, started, labels));
        md.Append($"{labels.Duration}：{Clock(duration)}\n\n## {labels.Summary}\n\n");
        if (summary.Length > 0)
            md.Append(summary.Trim()).Append("\n\n");
        if (notCoveredFrom is { } from)
            md.Append($"> {labels.NotCovered} {Clock(from)}\n\n");
        md.Append($"## {labels.Transcript}\n\n");
        foreach (var line in lines.OrderBy(l => l.At))
            md.Append(Line(line, labels)).Append('\n');
        return md.ToString();
    }

    public static string Clock(TimeSpan time) => $"{(int)time.TotalHours:00}:{time.Minutes:00}:{time.Seconds:00}";
}
