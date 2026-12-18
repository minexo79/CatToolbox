using Avalonia.Controls;
using Avalonia.Data.Converters;
using CatToolBox.Riserbot;

namespace CatToolBox.Mac.Views;

/// <summary>The log page: the app log, and the messages exchanged with the Pi.</summary>
public partial class LogView : UserControl
{
    /// <summary>
    /// One traffic row, as the WPF runs: local time, → when sent to the Pi, ← when received, then the message.
    /// </summary>
    public static readonly FuncValueConverter<TrafficEntry, string> TrafficLine = new(entry =>
        entry is null ? "" : $"{entry.Time:HH:mm:ss}{(entry.Sent ? "→" : "←")}{entry.Text}");

    /// <summary>Initializes a new instance of the LogView class.</summary>
    public LogView() => InitializeComponent();
}
