using CatToolBox.Core.Entities;

namespace CatToolBox.App.Tests;

public sealed class CustomerSourcesViewModelTests : IAsyncLifetime
{
    private AppFixture _f = null!;

    public async Task InitializeAsync() => _f = await AppFixture.CreateAsync();
    public async Task DisposeAsync() => await _f.DisposeAsync();

    [Fact]
    public async Task TC_APP_SRC_01_Add_rename_and_delete()
    {
        var before = _f.SourceCatalog.Items.Count;

        _f.SourcesVm.NewName = "Trade show";
        await _f.SourcesVm.AddCommand.ExecuteAsync(null);
        Assert.Equal(before + 1, _f.SourceCatalog.Items.Count);
        Assert.Equal("", _f.SourcesVm.NewName);
        Assert.Equal(before + 2, _f.SourceCatalog.Options.Count); // "(none)" + every source

        _f.SourcesVm.Selected = _f.SourceCatalog.Items.Single(s => s.Name == "Trade show");
        _f.SourcesVm.EditName = "Expo";
        await _f.SourcesVm.SaveCommand.ExecuteAsync(null);
        Assert.Contains(_f.SourceCatalog.Items, s => s.Name == "Expo");
        Assert.Contains(_f.SourceCatalog.Options, o => o.Name == "Expo");

        _f.SourcesVm.Selected = _f.SourceCatalog.Items.Single(s => s.Name == "Expo");
        await _f.SourcesVm.DeleteCommand.ExecuteAsync(null);
        Assert.Equal(before, _f.SourceCatalog.Items.Count);
    }

    [Fact]
    public async Task TC_APP_SRC_01_Duplicate_name_shows_an_error()
    {
        _f.SourcesVm.NewName = _f.SourceCatalog.Items[0].Name.ToLowerInvariant();

        await _f.SourcesVm.AddCommand.ExecuteAsync(null);

        Assert.NotNull(_f.SourcesVm.ErrorMessage);
    }

    [Fact]
    public void TC_APP_SRC_02_The_option_list_starts_with_none()
    {
        Assert.Null(_f.SourceCatalog.Options[0].Id);
        Assert.Equal(_f.SourceCatalog.Items.Select(s => (Guid?)s.Id).ToList(), _f.SourceCatalog.Options.Skip(1).Select(o => o.Id).ToList());
    }

    [Fact]
    public async Task TC_APP_SRC_03_Editing_a_todo_can_change_and_clear_its_customer_source()
    {
        _f.QuickAdd.Title = "call";
        _f.QuickAdd.CustomerSourceId = DefaultCustomerSources.PhoneId;
        await _f.QuickAdd.AddCommand.ExecuteAsync(null);
        await _f.List.WhenIdle;
        _f.List.Selected = _f.List.Items.Single();
        Assert.Equal(DefaultCustomerSources.PhoneId, _f.Editor.CustomerSourceId);

        _f.Editor.CustomerSourceId = DefaultCustomerSources.LineId;
        await _f.Editor.SaveCommand.ExecuteAsync(null);
        await _f.List.WhenIdle;
        Assert.Equal("LINE", _f.List.Items.Single().CustomerSource?.Name);

        _f.List.Selected = _f.List.Items.Single();
        _f.Editor.CustomerSourceId = null;
        await _f.Editor.SaveCommand.ExecuteAsync(null);
        await _f.List.WhenIdle;
        Assert.Null(_f.List.Items.Single().CustomerSourceId);
    }

    [Fact]
    public async Task TC_APP_SRC_04_Deleting_a_source_reloads_the_todo_list()
    {
        _f.QuickAdd.Title = "call";
        _f.QuickAdd.CustomerSourceId = DefaultCustomerSources.PhoneId;
        await _f.QuickAdd.AddCommand.ExecuteAsync(null);
        await _f.List.WhenIdle;
        Assert.NotNull(_f.List.Items.Single().CustomerSourceId);

        _f.SourcesVm.Selected = _f.SourceCatalog.Items.Single(s => s.Id == DefaultCustomerSources.PhoneId);
        await _f.SourcesVm.DeleteCommand.ExecuteAsync(null);
        await _f.List.WhenIdle;

        Assert.Null(_f.List.Items.Single().CustomerSourceId);
    }
}
