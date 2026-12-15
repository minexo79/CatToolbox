using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using CatToolBox.App.Services;
using CatToolBox.Riserbot;

namespace CatToolBox.App.ViewModels.Riserbot;

public enum TrafficDirection { All, Sent, Received }

/// <summary>
/// The messages exchanged with the Pi (newest first, at most 1000), filtered by direction and by a piece of the type name.
/// The per-second <c>status</c> messages are hidden until asked for. Changing a filter re-applies it to what is kept; nothing is reloaded.
/// </summary>
public sealed partial class TrafficViewModel : ObservableObject
{
    private readonly List<TrafficEntry> _all = [];   // oldest first

    public TrafficViewModel(TrafficFeed feed, IUiDispatcher ui)
    {
        foreach (var e in feed.Follow(e => ui.Post(() => Add(e))))
            Add(e);
    }

    public ObservableCollection<TrafficEntry> Entries { get; } = [];
    public IReadOnlyList<TrafficDirection> Directions { get; } = Enum.GetValues<TrafficDirection>();

    [ObservableProperty] private TrafficDirection _direction;
    [ObservableProperty] private string _typeFilter = "";
    [ObservableProperty] private bool _showStatus;

    partial void OnDirectionChanged(TrafficDirection value) => Apply();
    partial void OnTypeFilterChanged(string value) => Apply();
    partial void OnShowStatusChanged(bool value) => Apply();

    [RelayCommand]
    private void Clear()
    {
        _all.Clear();
        Entries.Clear();
    }

    private void Add(TrafficEntry e)
    {
        _all.Add(e);
        if (_all.Count > TrafficFeed.MaxEntries)
            _all.RemoveAt(0);
        if (Matches(e))
        {
            Entries.Insert(0, e);
            while (Entries.Count > TrafficFeed.MaxEntries)
                Entries.RemoveAt(Entries.Count - 1);
        }
    }

    private void Apply()
    {
        Entries.Clear();
        foreach (var e in Enumerable.Reverse(_all).Where(Matches))
            Entries.Add(e);
    }

    private bool Matches(TrafficEntry e) =>
        (ShowStatus || e.Type != "status")
        && Direction switch { TrafficDirection.Sent => e.Sent, TrafficDirection.Received => !e.Sent, _ => true }
        && (string.IsNullOrWhiteSpace(TypeFilter) || e.Type.Contains(TypeFilter.Trim(), StringComparison.OrdinalIgnoreCase));
}
