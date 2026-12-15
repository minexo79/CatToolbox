using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using CatToolBox.Core.Terminals;

namespace CatToolBox.App.Controls;

/// <summary>
/// <c>AnsiInlines.Runs</c> on a TextBlock writes styled runs as coloured text. The list is replaced (not edited) when the
/// line changes, so a binding to it redraws the line.
/// </summary>
public static class AnsiInlines
{
    // The 16 colours of the dark theme (index 0-7 normal, 8-15 bright).
    private static readonly Brush[] Palette = new[]
    {
        "#000000", "#CD3131", "#0DBC79", "#E5E510", "#2472C8", "#BC3FBC", "#11A8CD", "#E5E5E5",
        "#666666", "#F14C4C", "#23D18B", "#F5F543", "#3B8EEA", "#D670D6", "#29B8DB", "#FFFFFF",
    }.Select(hex =>
    {
        var brush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
        brush.Freeze();
        return (Brush)brush;
    }).ToArray();

    public static readonly DependencyProperty RunsProperty =
        DependencyProperty.RegisterAttached("Runs", typeof(IReadOnlyList<AnsiRun>), typeof(AnsiInlines), new PropertyMetadata(null, OnRunsChanged));

    public static IReadOnlyList<AnsiRun>? GetRuns(DependencyObject d) => (IReadOnlyList<AnsiRun>?)d.GetValue(RunsProperty);

    public static void SetRuns(DependencyObject d, IReadOnlyList<AnsiRun>? value) => d.SetValue(RunsProperty, value);

    private static void OnRunsChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not TextBlock block) return;
        block.Inlines.Clear();
        if (e.NewValue is not IReadOnlyList<AnsiRun> runs) return;

        foreach (var run in runs)
        {
            var inline = new Run(run.Text);
            // reverse video swaps the two colours; the terminal defaults count as light grey text on the dark surface
            var foreground = run.Style.Reverse ? run.Style.Background ?? 0 : run.Style.Foreground;
            var background = run.Style.Reverse ? run.Style.Foreground ?? 7 : run.Style.Background;
            if (foreground is { } fg and >= 0 and < 16) inline.Foreground = Palette[fg];
            if (background is { } bg and >= 0 and < 16) inline.Background = Palette[bg];
            if (run.Style.Bold) inline.FontWeight = FontWeights.Bold;
            block.Inlines.Add(inline);
        }
    }
}
