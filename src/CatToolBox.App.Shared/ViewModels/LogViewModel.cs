using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.Input;
using CatToolBox.App.Apify;
using CatToolBox.App.Logging;
using CatToolBox.App.Services;
using CatToolBox.Core.Abstractions;

namespace CatToolBox.App.ViewModels;

/// <summary>The log page: the newest lines of the app log, and a way to the log files for older ones.</summary>
public sealed partial class LogViewModel
{
    private readonly IFolderOpener _folders;
    private readonly IAppPaths _paths;

    public LogViewModel(LogFeed feed, IUiDispatcher ui, IFolderOpener folders, IAppPaths paths, Riserbot.TrafficViewModel traffic)
    {
        Traffic = traffic;
        _folders = folders;
        _paths = paths;
        foreach (var line in feed.Follow(line => ui.Post(() => Add(line))))
            Add(line);
    }

    /// <summary>The messages exchanged with the Pi (second tab).</summary>
    public Riserbot.TrafficViewModel Traffic { get; }

    /// <summary>Newest first.</summary>
    public ObservableCollection<string> Lines { get; } = [];

    [RelayCommand]
    private void OpenFolder() => _folders.Open(_paths.LogDirectory);

    private void Add(string line)
    {
        Lines.Insert(0, line);
        while (Lines.Count > LogFeed.MaxLines)
            Lines.RemoveAt(Lines.Count - 1);
    }
}
