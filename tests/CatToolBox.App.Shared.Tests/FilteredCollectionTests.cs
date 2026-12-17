using System.Collections.ObjectModel;
using System.Collections.Specialized;
using CatToolBox.App.ViewModels;

namespace CatToolBox.App.Tests;

public sealed class FilteredCollectionTests
{
    private sealed record Row(string Text);

    private readonly ObservableCollection<Row> _source = [new("ok 1"), new("err 2"), new("ok 3")];
    private string _wanted = "ok";

    private FilteredCollection<Row> Create() => new(_source, r => r.Text.StartsWith(_wanted, StringComparison.Ordinal));

    [Fact]
    public void Shows_only_matching_rows_in_source_order()
    {
        Assert.Equal(["ok 1", "ok 3"], Create().Select(r => r.Text));
    }

    [Fact]
    public void Appended_rows_follow_one_change_each_and_only_when_they_match()
    {
        var sut = Create();
        var changes = new List<NotifyCollectionChangedEventArgs>();
        sut.CollectionChanged += (_, e) => changes.Add(e);

        _source.Add(new("ok 4"));
        _source.Add(new("err 5"));

        Assert.Equal(["ok 1", "ok 3", "ok 4"], sut.Select(r => r.Text));
        var change = Assert.Single(changes);
        Assert.Equal(NotifyCollectionChangedAction.Add, change.Action);
        Assert.Equal(2, change.NewStartingIndex);
    }

    [Fact]
    public void Rows_dropping_off_the_front_leave_the_view_too()
    {
        var sut = Create();
        var changes = new List<NotifyCollectionChangedEventArgs>();
        sut.CollectionChanged += (_, e) => changes.Add(e);

        _source.RemoveAt(0);   // "ok 1" was shown
        _source.RemoveAt(0);   // "err 2" was not

        Assert.Equal(["ok 3"], sut.Select(r => r.Text));
        var change = Assert.Single(changes);
        Assert.Equal(NotifyCollectionChangedAction.Remove, change.Action);
        Assert.Equal(0, change.OldStartingIndex);
    }

    [Fact]
    public void A_row_equal_to_a_shown_one_but_not_the_same_does_not_remove_it()
    {
        var sut = Create();
        _source.Insert(0, new("err 0"));   // not an append: rebuilt
        _source.RemoveAt(0);

        Assert.Equal(["ok 1", "ok 3"], sut.Select(r => r.Text));
    }

    [Fact]
    public void Refresh_applies_a_changed_filter_with_one_reset()
    {
        var sut = Create();
        var changes = new List<NotifyCollectionChangedAction>();
        sut.CollectionChanged += (_, e) => changes.Add(e.Action);

        _wanted = "err";
        sut.Refresh();

        Assert.Equal(["err 2"], sut.Select(r => r.Text));
        Assert.Equal([NotifyCollectionChangedAction.Reset], changes);
    }

    [Fact]
    public void Clearing_the_source_empties_the_view()
    {
        var sut = Create();

        _source.Clear();

        Assert.Empty(sut);
    }
}
