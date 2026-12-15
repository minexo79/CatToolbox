using CatToolBox.Core.Entities;
using CatToolBox.Core.Services;

namespace CatToolBox.Core.Tests;

public sealed class CustomerSourceServiceTests
{
    private readonly InMemoryCustomerSourceRepository _repo = new();
    private readonly CustomerSourceService _sut;

    public CustomerSourceServiceTests() => _sut = new CustomerSourceService(_repo);

    [Fact]
    public async Task TC_CORE_SRC_01_Add_places_new_source_last_and_trims_the_name()
    {
        await _sut.AddAsync("LINE");
        var b = await _sut.AddAsync("  Trade show ");

        Assert.Equal(1, b.SortOrder);
        Assert.Equal("Trade show", b.Name);
        Assert.Equal(2, _repo.Items.Count);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public async Task TC_CORE_SRC_02_Blank_name_is_rejected(string name)
    {
        var ex = await Assert.ThrowsAsync<CatToolBoxValidationException>(() => _sut.AddAsync(name));
        Assert.Equal("Err.SourceNameBlank", ex.Key);
    }

    [Fact]
    public async Task TC_CORE_SRC_02_Too_long_name_is_rejected()
    {
        var ex = await Assert.ThrowsAsync<CatToolBoxValidationException>(() => _sut.AddAsync(new string('x', CustomerSourceService.MaxNameLength + 1)));
        Assert.Equal("Err.SourceNameTooLong", ex.Key);
    }

    [Fact]
    public async Task TC_CORE_SRC_02_Duplicate_name_is_rejected_case_insensitively()
    {
        await _sut.AddAsync("Referral");
        var ex = await Assert.ThrowsAsync<CatToolBoxValidationException>(() => _sut.AddAsync("referral"));
        Assert.Equal("Err.SourceNameDuplicate", ex.Key);
    }

    [Fact]
    public async Task TC_CORE_SRC_03_Rename_works_but_cannot_take_another_sources_name()
    {
        var a = await _sut.AddAsync("A");
        await _sut.AddAsync("B");

        await Assert.ThrowsAsync<CatToolBoxValidationException>(() => _sut.UpdateAsync(a.Id, "b"));
        await _sut.UpdateAsync(a.Id, "A2");
        await _sut.UpdateAsync(a.Id, "A2"); // keeping its own name is fine

        Assert.Equal("A2", a.Name);
    }

    [Fact]
    public async Task TC_CORE_SRC_03_Renaming_an_unknown_source_throws_NotFound()
    {
        var ex = await Assert.ThrowsAsync<CatToolBoxNotFoundException>(() => _sut.UpdateAsync(Guid.NewGuid(), "x"));
        Assert.Equal("Err.SourceNotFound", ex.Key);
    }

    [Fact]
    public async Task TC_CORE_SRC_04_Delete_removes_the_source()
    {
        var a = await _sut.AddAsync("A");

        await _sut.DeleteAsync(a.Id);

        Assert.Empty(_repo.Items);
    }
}
