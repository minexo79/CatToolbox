using System.Collections;
using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;

namespace CatToolBox.App.ViewModels;

/// <summary>
/// A read-only live view of a source collection: the items that pass the filter, in source order. Framework-neutral
/// stand-in for WPF's ListCollectionView, so the WPF and Avalonia lists bind to the same view model.
///
/// It follows the source as the terminal sessions change it: appends (one change per item), removals from the front
/// (the oldest rows dropping out) and resets. Anything else, and <see cref="Refresh"/>, rebuilds and raises one Reset.
/// Touch it on the UI thread only, like its source.
/// </summary>
public sealed class FilteredCollection<T> : IReadOnlyList<T>, IList, INotifyCollectionChanged, INotifyPropertyChanged where T : class
{
    private readonly ObservableCollection<T> _source;
    private readonly Func<T, bool> _filter;
    private readonly List<T> _items = [];

    public FilteredCollection(ObservableCollection<T> source, Func<T, bool> filter)
    {
        _source = source;
        _filter = filter;
        _items.AddRange(source.Where(filter));
        source.CollectionChanged += OnSourceChanged;
    }

    public event NotifyCollectionChangedEventHandler? CollectionChanged;
    public event PropertyChangedEventHandler? PropertyChanged;

    public int Count => _items.Count;
    public T this[int index] => _items[index];

    /// <summary>Applies the filter again to every source item (the filter text changed) and redraws the list.</summary>
    public void Refresh()
    {
        _items.Clear();
        _items.AddRange(_source.Where(_filter));
        Raise(new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Reset));
    }

    private void OnSourceChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        switch (e.Action)
        {
            case NotifyCollectionChangedAction.Add when e.NewStartingIndex == _source.Count - e.NewItems!.Count:
                foreach (T item in e.NewItems)
                    if (_filter(item))
                    {
                        _items.Add(item);
                        Raise(new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Add, item, _items.Count - 1));
                    }
                break;
            case NotifyCollectionChangedAction.Remove when e.OldStartingIndex == 0:
                foreach (T item in e.OldItems!)
                    if (_items.Count > 0 && ReferenceEquals(_items[0], item))
                    {
                        _items.RemoveAt(0);
                        Raise(new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Remove, item, 0));
                    }
                break;
            default:
                Refresh();
                break;
        }
    }

    private void Raise(NotifyCollectionChangedEventArgs change)
    {
        CollectionChanged?.Invoke(this, change);
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Count)));
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs("Item[]"));
    }

    public IEnumerator<T> GetEnumerator() => _items.GetEnumerator();
    IEnumerator IEnumerable.GetEnumerator() => _items.GetEnumerator();

    // IList (read-only) lets WPF and Avalonia index the view instead of copying it.
    object? IList.this[int index] { get => _items[index]; set => throw new NotSupportedException(); }
    bool IList.IsReadOnly => true;
    bool IList.IsFixedSize => false;
    bool ICollection.IsSynchronized => false;
    object ICollection.SyncRoot => this;
    bool IList.Contains(object? value) => value is T item && _items.Contains(item);
    int IList.IndexOf(object? value) => value is T item ? _items.IndexOf(item) : -1;
    void ICollection.CopyTo(Array array, int index) => ((ICollection)_items).CopyTo(array, index);
    int IList.Add(object? value) => throw new NotSupportedException();
    void IList.Clear() => throw new NotSupportedException();
    void IList.Insert(int index, object? value) => throw new NotSupportedException();
    void IList.Remove(object? value) => throw new NotSupportedException();
    void IList.RemoveAt(int index) => throw new NotSupportedException();
}
