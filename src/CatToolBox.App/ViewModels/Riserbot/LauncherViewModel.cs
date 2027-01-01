using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using CatToolBox.App.Localization;
using CatToolBox.App.Services;
using CatToolBox.Core.Riserbot;
using CatToolBox.Riserbot;

namespace CatToolBox.App.ViewModels.Riserbot;

/// <summary>
/// The quick-launch page: the list on the left, a form for the selected entry on the right.
/// Every change is saved at once through <see cref="ILauncherStore"/>; a refused list (invalid entry, duplicate id, more than 24)
/// shows an error and leaves the list as it was.
/// </summary>
public sealed partial class LauncherViewModel : ObservableObject
{
    /// <summary>The icons the Pi's screen knows that make sense for a program.</summary>
    public static IReadOnlyList<string> Icons { get; } =
    [
        "apps", "calc", "calendar", "camera", "chat", "clock", "cloud", "gamepad", "gear", "globe", "home", "key", "lan",
        "monitor", "moon", "music", "note", "palette", "play", "power", "server", "sun", "timer", "volume",
    ];

    private readonly ILauncherStore _store;
    private readonly IAppLauncher _launcher;
    private readonly string _importPath;

    public LauncherViewModel(ILauncherStore store, IAppLauncher launcher, IUiDispatcher ui)
    {
        _store = store;
        _launcher = launcher;
        _importPath = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "RiserBot", "riserbot-desktop", "launcher.json");
        store.Changed += (_, _) => ui.Post(Reload);
        Reload();
    }

    public ObservableCollection<LauncherApp> Items { get; } = [];
    public IReadOnlyList<string> IconChoices => Icons;

    [ObservableProperty] private LauncherApp? _selected;
    [ObservableProperty] private string _id = "";
    [ObservableProperty] private string _name = "";
    [ObservableProperty] private string _icon = "apps";
    [ObservableProperty] private string _path = "";
    [ObservableProperty] private string _argsText = "";
    [ObservableProperty] private string? _message;

    partial void OnSelectedChanged(LauncherApp? value)
    {
        if (value is null)
            return;
        Id = value.Id;
        Name = value.Name;
        Icon = value.Icon;
        Path = value.Path;
        ArgsText = string.Join(' ', value.Args ?? []);
    }

    [RelayCommand]
    private void New()
    {
        Selected = null;
        Id = Name = Path = ArgsText = "";
        Icon = "apps";
        Message = null;
    }

    [RelayCommand]
    private void Save()
    {
        var entry = new LauncherApp(Id.Trim(), Name.Trim(), Icon, Path.Trim(), ArgsText.Split(' ', StringSplitOptions.RemoveEmptyEntries));
        var list = Items.ToList();
        var index = Selected is null ? -1 : list.IndexOf(Selected);
        if (index >= 0)
            list[index] = entry;
        else
            list.Add(entry);
        Commit(list, entry);
    }

    [RelayCommand]
    private void Delete()
    {
        if (Selected is null)
            return;
        var list = Items.Where(a => a != Selected).ToList();
        if (Commit(list, null))
            New();
    }

    [RelayCommand] private void MoveUp() => Move(-1);
    [RelayCommand] private void MoveDown() => Move(1);

    /// <summary>Opens the selected entry on this PC, the same way the Pi's button would.</summary>
    [RelayCommand]
    private void Test()
    {
        var path = Path.Trim();
        Message = !_launcher.Exists(path) ? Translator.Instance.Get("Riserbot.Launcher.NotFound")
            : !_launcher.Open(path, ArgsText.Split(' ', StringSplitOptions.RemoveEmptyEntries)) ? Translator.Instance.Get("Riserbot.Launcher.SpawnFailed")
            : Translator.Instance.Get("Riserbot.Launcher.Opened");
    }

    [RelayCommand]
    private void Import()
    {
        if (!System.IO.File.Exists(_importPath))
        {
            Message = Translator.Instance.Get("Riserbot.Launcher.NoImport");
            return;
        }
        Message = Translator.Instance.Get("Riserbot.Launcher.Imported", _store.ImportFrom(_importPath));
    }

    /// <summary>A card dragged onto another: it takes that place and the ones between shift over.</summary>
    public void MoveTo(LauncherApp moved, LauncherApp target)
    {
        var list = Items.ToList();
        var from = list.IndexOf(moved);
        var to = list.IndexOf(target);
        if (from < 0 || to < 0 || from == to)
            return;
        list.RemoveAt(from);
        list.Insert(to, moved);
        Commit(list, moved);
    }

    private void Move(int by)
    {
        if (Selected is null)
            return;
        var list = Items.ToList();
        var i = list.IndexOf(Selected);
        var j = i + by;
        if (i < 0 || j < 0 || j >= list.Count)
            return;
        (list[i], list[j]) = (list[j], list[i]);
        Commit(list, Selected);
    }

    private bool Commit(List<LauncherApp> list, LauncherApp? select)
    {
        if (!_store.Save(list))
        {
            Message = Translator.Instance.Get(list.Count > LauncherApp.MaxApps ? "Riserbot.Launcher.TooMany"
                : list.Select(a => a.Id).Distinct().Count() != list.Count ? "Riserbot.Launcher.DuplicateId" : "Riserbot.Launcher.Invalid");
            return false;
        }
        Message = null;
        Reload();
        Selected = select is null ? null : Items.FirstOrDefault(a => a.Id == select.Id);
        return true;
    }

    private void Reload()
    {
        Items.Clear();
        foreach (var a in _store.Apps)
            Items.Add(a);
    }
}
