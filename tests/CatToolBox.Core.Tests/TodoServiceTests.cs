using Microsoft.Extensions.Time.Testing;
using CatToolBox.Core.Abstractions;
using CatToolBox.Core.Entities;
using CatToolBox.Core.Enums;
using CatToolBox.Core.Services;

namespace CatToolBox.Core.Tests;

public sealed class TodoServiceTests
{
    private readonly InMemoryTodoRepository _repo = new();
    private readonly FakeTimeProvider _clock = new(new DateTimeOffset(2026, 11, 10, 8, 0, 0, TimeSpan.Zero));
    private readonly TodoService _sut;

    public TodoServiceTests() => _sut = new TodoService(_repo, _clock);

    [Fact]
    public async Task TC_CORE_TODO_01_Create_with_valid_title_applies_defaults()
    {
        var item = await _sut.CreateAsync(new NewTodo("Call customer"));

        Assert.Single(_repo.Items);
        Assert.Equal(Priority.Normal, item.Priority);
        Assert.Equal(TodoStatus.Todo, item.Status);
        Assert.Equal(_clock.GetUtcNow(), item.CreatedAt);
        Assert.Equal(item.CreatedAt, item.UpdatedAt);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData(null)]
    public async Task TC_CORE_TODO_02_Blank_title_is_rejected(string? title)
    {
        await Assert.ThrowsAsync<CatToolBoxValidationException>(() => _sut.CreateAsync(new NewTodo(title!)));
        Assert.Empty(_repo.Items);
    }

    [Fact]
    public async Task TC_CORE_TODO_03_Title_is_trimmed_and_length_limited()
    {
        var item = await _sut.CreateAsync(new NewTodo("  hello  "));
        Assert.Equal("hello", item.Title);

        await Assert.ThrowsAsync<CatToolBoxValidationException>(
            () => _sut.CreateAsync(new NewTodo(new string('x', TodoService.MaxTitleLength + 1))));
        await _sut.CreateAsync(new NewTodo(new string('x', TodoService.MaxTitleLength)));
    }

    [Fact]
    public async Task TC_CORE_TODO_04_Update_changes_UpdatedAt_but_not_CreatedAt()
    {
        var item = await _sut.CreateAsync(new NewTodo("a"));
        var created = item.CreatedAt;
        _clock.Advance(TimeSpan.FromHours(1));

        await _sut.UpdateAsync(new TodoItem { Id = item.Id, Title = "b", Priority = Priority.High });

        Assert.Equal("b", item.Title);
        Assert.Equal(Priority.High, item.Priority);
        Assert.Equal(created, item.CreatedAt);
        Assert.Equal(created + TimeSpan.FromHours(1), item.UpdatedAt);
    }

    [Fact]
    public async Task TC_CORE_TODO_05_Done_sets_CompletedAt_and_reopen_clears_it()
    {
        var item = await _sut.CreateAsync(new NewTodo("a"));

        await _sut.SetStatusAsync(item.Id, TodoStatus.Done);
        Assert.Equal(TodoStatus.Done, item.Status);
        Assert.Equal(_clock.GetUtcNow(), item.CompletedAt);

        await _sut.SetStatusAsync(item.Id, TodoStatus.Todo);
        Assert.Null(item.CompletedAt);
    }

    [Fact]
    public async Task TC_CORE_TODO_06_Delete_is_soft_and_restore_brings_it_back()
    {
        var item = await _sut.CreateAsync(new NewTodo("a"));

        await _sut.DeleteAsync(item.Id);
        Assert.Empty(await _sut.ListAsync(new TodoFilter(View: TodoView.All)));
        Assert.Single(await _sut.ListAsync(new TodoFilter(View: TodoView.Trash)));

        await _sut.RestoreAsync(item.Id);
        Assert.Single(await _sut.ListAsync(new TodoFilter(View: TodoView.All)));
        Assert.Empty(await _sut.ListAsync(new TodoFilter(View: TodoView.Trash)));
    }

    [Fact]
    public async Task TC_CORE_TODO_07_Manual_entry_keeps_customer_source_and_customer()
    {
        var item = await _sut.CreateAsync(new NewTodo("Quote", CustomerSourceId: DefaultCustomerSources.LineId, CustomerName: " Mr. Wang "));

        Assert.Equal(DefaultCustomerSources.LineId, item.CustomerSourceId);
        Assert.Equal("Mr. Wang", item.CustomerName);
    }

    [Fact]
    public async Task TC_CORE_TODO_08_Unknown_id_throws_NotFound()
    {
        var id = Guid.NewGuid();
        await Assert.ThrowsAsync<CatToolBoxNotFoundException>(() => _sut.UpdateAsync(new TodoItem { Id = id, Title = "x" }));
        await Assert.ThrowsAsync<CatToolBoxNotFoundException>(() => _sut.DeleteAsync(id));
        await Assert.ThrowsAsync<CatToolBoxNotFoundException>(() => _sut.SetStatusAsync(id, TodoStatus.Done));
    }
}

public sealed class CategoryServiceTests
{
    private readonly InMemoryCategoryRepository _repo = new();
    private readonly CategoryService _sut;

    public CategoryServiceTests() => _sut = new CategoryService(_repo);

    [Fact]
    public async Task TC_CORE_CAT_01_Add_places_new_category_last()
    {
        await _sut.AddAsync("A");
        var b = await _sut.AddAsync("B");

        Assert.Equal(1, b.SortOrder);
        Assert.Equal(2, _repo.Items.Count);
    }

    [Theory]
    [InlineData("")]
    [InlineData("  ")]
    public async Task TC_CORE_CAT_02_Blank_name_is_rejected(string name)
    {
        await Assert.ThrowsAsync<CatToolBoxValidationException>(() => _sut.AddAsync(name));
    }

    [Fact]
    public async Task TC_CORE_CAT_02_Duplicate_name_is_rejected_case_insensitively()
    {
        await _sut.AddAsync("Clients");
        await Assert.ThrowsAsync<CatToolBoxValidationException>(() => _sut.AddAsync("clients"));
    }

    [Fact]
    public async Task TC_CORE_CAT_03_Rename_to_other_name_rejected_but_own_name_allowed()
    {
        var a = await _sut.AddAsync("A");
        await _sut.AddAsync("B");

        await Assert.ThrowsAsync<CatToolBoxValidationException>(() => _sut.UpdateAsync(a.Id, "b", "#112233"));
        await _sut.UpdateAsync(a.Id, "A", "#112233");

        Assert.Equal("#112233", a.ColorHex);
    }

    [Theory]
    [InlineData("red")]
    [InlineData("#12345")]
    [InlineData("#GGGGGG")]
    public async Task TC_CORE_CAT_04_Invalid_colour_is_rejected(string colour)
    {
        await Assert.ThrowsAsync<CatToolBoxValidationException>(() => _sut.AddAsync("X", colour));
    }
}
