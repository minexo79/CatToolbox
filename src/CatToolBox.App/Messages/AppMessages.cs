using CommunityToolkit.Mvvm.ComponentModel;
using CatToolBox.App.Localization;
using CatToolBox.Core.Abstractions;
using CatToolBox.Core.Enums;
using CatToolBox.Core.Terminals;

namespace CatToolBox.App.Messages;

public enum AppPage
{
    Home,
    Todos,
    Photos,
    Apify,
    Riserbot,
    SerialMonitor,
    TextConsole,
    Log,
    Settings,
    About,
    Meeting,
}

/// <summary>Sent whenever a todo was created, changed, deleted or restored, so lists reload.</summary>
public sealed record TodoChanged;

/// <summary>Asks the main window to show a page (e.g. clicking the toast opens a page). With a <paramref name="TodoId"/>, the todo page also opens that todo.</summary>
public sealed record NavigateRequest(AppPage Page, Guid? TodoId = null, int? SettingsTab = null);

/// <summary>
/// One entry of a ComboBox: a value plus the key of its label. <see cref="Name"/> is looked up in the current language
/// and raises a change notification when the language switches, so open dropdowns relabel themselves.
/// 下拉選單的一個選項；Name 隨語言切換即時更新。
/// </summary>
public sealed class Option<T> : ObservableObject
{
    public Option(T value, string nameKey)
    {
        Value = value;
        NameKey = nameKey;
        Translator.Instance.PropertyChanged += (_, _) => OnPropertyChanged(nameof(Name));
    }

    public T Value { get; }
    public string NameKey { get; }
    public string Name => Translator.Instance.Get(NameKey);
}

/// <summary>The fixed choice lists shown in the UI. Labels come from the language dictionaries (see <see cref="Translator"/>).</summary>
public static class Choices
{
    public static IReadOnlyList<Option<Priority>> Priorities { get; } =
    [
        new(Priority.Urgent, "Priority.Urgent"),
        new(Priority.High, "Priority.High"),
        new(Priority.Normal, "Priority.Normal"),
        new(Priority.Low, "Priority.Low"),
    ];

    /// <summary>Same as <see cref="Priorities"/> plus a leading "all" entry (null) for the list filter.</summary>
    public static IReadOnlyList<Option<Priority?>> PriorityFilters { get; } =
    [
        new(null, "Priority.All"),
        .. Priorities.Select(p => new Option<Priority?>(p.Value, p.NameKey)),
    ];

    public static IReadOnlyList<Option<TodoView>> Views { get; } =
    [
        new(TodoView.Open, "View.Open"),
        new(TodoView.Done, "View.Done"),
        new(TodoView.All, "View.All"),
        new(TodoView.Trash, "View.Trash"),
    ];

    public static IReadOnlyList<Option<TodoStatus>> Statuses { get; } =
    [
        new(TodoStatus.Todo, "Status.Todo"),
        new(TodoStatus.InProgress, "Status.InProgress"),
        new(TodoStatus.Done, "Status.Done"),
        new(TodoStatus.Archived, "Status.Archived"),
    ];


    /// <summary>The language picker. Its labels are the same in every language (each language in its own name).</summary>
    public static IReadOnlyList<Option<string>> Languages { get; } =
    [
        new(AppLanguages.TraditionalChinese, "Lang.ZhTw"),
        new(AppLanguages.SimplifiedChinese, "Lang.ZhCn"),
        new(AppLanguages.English, "Lang.En"),
    ];

    public static IReadOnlyList<Option<AppTheme>> Themes { get; } =
    [
        new(AppTheme.System, "Theme.System"),
        new(AppTheme.Light, "Theme.Light"),
        new(AppTheme.Dark, "Theme.Dark"),
    ];

    public static IReadOnlyList<Option<CatBreed>> CatBreeds { get; } =
    [
        new(CatBreed.Orange, "Cat.Orange"),
        new(CatBreed.Calico, "Cat.Calico"),
        new(CatBreed.White, "Cat.White"),
        new(CatBreed.Tabby, "Cat.Tabby"),
        new(CatBreed.Tuxedo, "Cat.Tuxedo"),
        new(CatBreed.Black, "Cat.Black"),
    ];

    public static IReadOnlyList<Option<TodoLayout>> Layouts { get; } =
    [
        new(TodoLayout.Cards, "Layout.Cards"),
        new(TodoLayout.Table, "Layout.Table"),
    ];

    /// <summary>Transports the serial monitor offers (SSH is a console-only transport).</summary>
    public static IReadOnlyList<Option<TransportKind>> MonitorKinds { get; } =
    [
        new(TransportKind.Serial, "Terminal.Kind.Serial"),
        new(TransportKind.Tcp, "Terminal.Kind.Tcp"),
        new(TransportKind.Udp, "Terminal.Kind.Udp"),
    ];

    public static IReadOnlyList<Option<TransportKind>> ConsoleKinds { get; } =
    [
        new(TransportKind.Serial, "Terminal.Kind.Serial"),
        new(TransportKind.Ssh, "Terminal.Kind.Ssh"),
    ];

    public static IReadOnlyList<Option<NewLineMode>> NewLines { get; } =
    [
        new(NewLineMode.None, "Terminal.NewLine.None"),
        new(NewLineMode.Cr, "Terminal.NewLine.Cr"),
        new(NewLineMode.Lf, "Terminal.NewLine.Lf"),
        new(NewLineMode.CrLf, "Terminal.NewLine.CrLf"),
    ];

    public static IReadOnlyList<Option<SerialParity>> Parities { get; } =
    [
        new(SerialParity.None, "Terminal.Parity.None"),
        new(SerialParity.Odd, "Terminal.Parity.Odd"),
        new(SerialParity.Even, "Terminal.Parity.Even"),
        new(SerialParity.Mark, "Terminal.Parity.Mark"),
        new(SerialParity.Space, "Terminal.Parity.Space"),
    ];

    public static IReadOnlyList<Option<SerialStopBits>> StopBitChoices { get; } =
    [
        new(SerialStopBits.One, "Terminal.StopBits.One"),
        new(SerialStopBits.OnePointFive, "Terminal.StopBits.OnePointFive"),
        new(SerialStopBits.Two, "Terminal.StopBits.Two"),
    ];

    public static IReadOnlyList<Option<SerialFlow>> FlowControls { get; } =
    [
        new(SerialFlow.None, "Terminal.Flow.None"),
        new(SerialFlow.XOnXOff, "Terminal.Flow.XOnXOff"),
        new(SerialFlow.RtsCts, "Terminal.Flow.RtsCts"),
    ];

    public static IReadOnlyList<Option<CatToolBox.Core.Meetings.LlmProvider>> LlmProviders { get; } =
    [
        .. Enum.GetValues<CatToolBox.Core.Meetings.LlmProvider>()
            .Select(p => new Option<CatToolBox.Core.Meetings.LlmProvider>(p, $"Meeting.Provider.{p}")),
    ];

    public static IReadOnlyList<Option<SshAuth>> SshAuths { get; } =
    [
        new(SshAuth.Password, "Terminal.SshAuth.Password"),
        new(SshAuth.KeyFile, "Terminal.SshAuth.KeyFile"),
    ];

    public static string Name(Priority priority) => Translator.Instance.Get($"Priority.{priority}");

    /// <summary>Every dictionary key this class can ask for (a test checks that each one is translated).</summary>
    public static IEnumerable<string> AllKeys() => Priorities.Select(o => o.NameKey)
        .Concat(PriorityFilters.Select(o => o.NameKey))
        .Concat(Views.Select(o => o.NameKey))
        .Concat(Statuses.Select(o => o.NameKey))
        .Concat(Languages.Select(o => o.NameKey))
        .Concat(Layouts.Select(o => o.NameKey))
        .Concat(Themes.Select(o => o.NameKey))
        .Concat(CatBreeds.Select(o => o.NameKey))
        .Concat(MonitorKinds.Select(o => o.NameKey))
        .Concat(ConsoleKinds.Select(o => o.NameKey))
        .Concat(NewLines.Select(o => o.NameKey))
        .Concat(Parities.Select(o => o.NameKey))
        .Concat(StopBitChoices.Select(o => o.NameKey))
        .Concat(FlowControls.Select(o => o.NameKey))
        .Concat(SshAuths.Select(o => o.NameKey))
        .Concat(LlmProviders.Select(o => o.NameKey))
        .Distinct();
}
