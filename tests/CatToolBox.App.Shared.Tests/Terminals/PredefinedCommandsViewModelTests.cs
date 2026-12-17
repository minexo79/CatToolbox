using CatToolBox.App.ViewModels.Terminals;
using CatToolBox.Core.Terminals;

namespace CatToolBox.App.Tests.Terminals;

public sealed class PredefinedCommandsViewModelTests
{
    private readonly FakeCommandStore _store = new();
    private readonly List<PredefinedCommand> _sent = [];
    private readonly List<PredefinedCommand> _copied = [];
    private readonly PredefinedCommandsViewModel _sut;

    public PredefinedCommandsViewModelTests() =>
        _sut = new PredefinedCommandsViewModel(_store, c => { _sent.Add(c); return Task.CompletedTask; }, _copied.Add);

    [Fact]
    public void Shows_one_page_of_twelve_slots()
    {
        Assert.Equal(12, _sut.Slots.Count);
        Assert.Equal(Enumerable.Range(1, 10), _sut.Pages);
    }

    [Fact]
    public void Every_page_has_twelve_slots()
    {
        _sut.NextPageCommand.Execute(null);
        Assert.Equal(Enumerable.Range(12, 12), _sut.Slots.Select(s => s.Index));
    }

    [Fact]
    public void There_is_no_page_after_the_tenth()
    {
        _sut.Page = 99;
        Assert.Equal(10, _sut.Page);
        Assert.False(_sut.NextPageCommand.CanExecute(null));
    }

    [Fact]
    public async Task Clicking_a_defined_slot_sends_it()
    {
        _store.Set(1, new PredefinedCommand("ping", "AT", false));
        await _sut.ActivateCommand.ExecuteAsync(_sut.Slots[1]);
        Assert.Equal("AT", Assert.Single(_sent).Data);
        Assert.False(_sut.IsEditing);
    }

    [Fact]
    public async Task Clicking_an_empty_slot_opens_the_editor_and_saving_defines_it()
    {
        await _sut.ActivateCommand.ExecuteAsync(_sut.Slots[4]);
        Assert.True(_sut.IsEditing);

        _sut.EditName = "Reset";
        _sut.EditData = "AA 55";
        _sut.EditHex = true;
        _sut.SaveEditCommand.Execute(null);

        Assert.False(_sut.IsEditing);
        Assert.Equal(new PredefinedCommand("Reset", "AA 55", true), _store.Get(4));
        Assert.Equal("Reset", _sut.Slots[4].Label);
    }

    [Fact]
    public void Invalid_hex_is_not_saved()
    {
        _sut.EditCommand.Execute(_sut.Slots[0]);
        _sut.EditData = "ZZ";
        _sut.EditHex = true;
        _sut.SaveEditCommand.Execute(null);

        Assert.True(_sut.IsEditing);
        Assert.Equal("Terminal.Error.HexInvalid", _sut.EditError);
        Assert.Null(_store.Get(0));
    }

    [Fact]
    public void Without_a_name_the_data_is_the_label()
    {
        _store.Set(0, new PredefinedCommand("", "AT+GMR", false));
        Assert.Equal("AT+GMR", _sut.Slots[0].Label);
    }

    [Fact]
    public async Task Function_keys_address_the_slots_of_the_page_that_is_showing()
    {
        _store.Set(14, new PredefinedCommand("third", "C", false));
        _sut.Page = 2;
        await _sut.SendAtAsync(2);
        _sut.CopyAt(2);
        Assert.Equal("C", Assert.Single(_sent).Data);
        Assert.Equal("C", Assert.Single(_copied).Data);
    }

    [Fact]
    public async Task Function_keys_on_an_empty_slot_do_nothing()
    {
        await _sut.SendAtAsync(7);
        _sut.CopyAt(7);
        Assert.Empty(_sent);
        Assert.Empty(_copied);
        Assert.False(_sut.IsEditing);
    }

    [Fact]
    public void Clearing_a_slot_empties_it()
    {
        _store.Set(0, new PredefinedCommand("a", "AT", false));
        _sut.RemoveCommand.Execute(_sut.Slots[0]);
        Assert.False(_sut.Slots[0].IsDefined);
    }

    [Fact]
    public void After_Dispose_it_no_longer_listens_to_the_shared_store()
    {
        _sut.Dispose();
        Assert.Equal(0, _store.Listeners);
    }
}

public sealed class FakeCommandStore : IPredefinedCommandStore
{
    private readonly Dictionary<int, PredefinedCommand> _commands = [];
    private EventHandler? _changed;

    public int Listeners => _changed?.GetInvocationList().Length ?? 0;

    public event EventHandler? Changed
    {
        add => _changed += value;
        remove => _changed -= value;
    }

    public PredefinedCommand? Get(int index) => _commands.GetValueOrDefault(index);

    public void Set(int index, PredefinedCommand? command)
    {
        if (command is null) _commands.Remove(index);
        else _commands[index] = command;
        _changed?.Invoke(this, EventArgs.Empty);
    }

}
