
namespace CatToolBox.App.Tests;

public sealed class CategoriesViewModelTests : IAsyncLifetime
{
    private AppFixture _f = null!;

    public async Task InitializeAsync() => _f = await AppFixture.CreateAsync();
    public async Task DisposeAsync() => await _f.DisposeAsync();

    [Fact]
    public async Task TC_APP_CAT_01_Add_rename_and_delete()
    {
        var before = _f.Catalog.Items.Count;

        _f.CategoriesVm.NewName = "VIP";
        await _f.CategoriesVm.AddCommand.ExecuteAsync(null);
        Assert.Equal(before + 1, _f.Catalog.Items.Count);

        _f.CategoriesVm.Selected = _f.Catalog.Items.Single(c => c.Name == "VIP");
        _f.CategoriesVm.EditName = "VIP客戶";
        await _f.CategoriesVm.SaveCommand.ExecuteAsync(null);
        Assert.Contains(_f.Catalog.Items, c => c.Name == "VIP客戶");

        _f.CategoriesVm.Selected = _f.Catalog.Items.Single(c => c.Name == "VIP客戶");
        await _f.CategoriesVm.DeleteCommand.ExecuteAsync(null);
        Assert.Equal(before, _f.Catalog.Items.Count);
    }

    [Fact]
    public async Task TC_APP_CAT_01_Duplicate_name_shows_an_error()
    {
        _f.CategoriesVm.NewName = _f.Catalog.Items[0].Name.ToLowerInvariant();

        await _f.CategoriesVm.AddCommand.ExecuteAsync(null);

        Assert.NotNull(_f.CategoriesVm.ErrorMessage);
    }
}
