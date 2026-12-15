using CatToolBox.Core.Abstractions;
using CatToolBox.Core.Entities;
using CatToolBox.Core.Enums;
using CatToolBox.Infrastructure.Persistence;
using CatToolBox.TestSupport;

namespace CatToolBox.Infrastructure.Tests;

public sealed class QueryTests : IAsyncLifetime
{
    private TestDb _db = null!;
    private TodoRepository _repo = null!;
    private Category _clients = null!;
    private Category _internal = null!;

    private static readonly DateTimeOffset T0 = new(2026, 11, 1, 0, 0, 0, TimeSpan.Zero);

    public async Task InitializeAsync()
    {
        _db = await TestDb.CreateMigratedAsync(seed: true);
        _repo = new TodoRepository(_db);
        var categories = await new CategoryRepository(_db).ListAsync();
        _clients = categories[0];
        _internal = categories[3];
    }

    public async Task DisposeAsync() => await _db.DisposeAsync();

    private Task Add(string title, TodoStatus status = TodoStatus.Todo, Priority priority = Priority.Normal,
        Guid? category = null, DateTimeOffset? due = null, int createdDays = 0, string? description = null, string? customer = null) =>
        _repo.AddAsync(new TodoItem
        {
            Title = title, Status = status, Priority = priority, CategoryId = category, DueDate = due,
            Description = description, CustomerName = customer,
            CreatedAt = T0.AddDays(createdDays), UpdatedAt = T0.AddDays(createdDays),
        });

    private async Task<string[]> Titles(TodoFilter filter) => (await _repo.ListAsync(filter)).Select(t => t.Title).ToArray();

    [Fact]
    public async Task TC_INF_QRY_01_Views_return_only_matching_todos()
    {
        await Add("open");
        await Add("doing", TodoStatus.InProgress);
        await Add("done", TodoStatus.Done);
        await Add("archived", TodoStatus.Archived);
        await _repo.AddAsync(new TodoItem { Title = "trash", IsDeleted = true });

        Assert.Equal(["doing", "open"], (await Titles(new(View: TodoView.Open))).Order());
        Assert.Equal(["done"], await Titles(new(View: TodoView.Done)));
        Assert.Equal(4, (await Titles(new(View: TodoView.All))).Length);
        Assert.Equal(["trash"], await Titles(new(View: TodoView.Trash)));
    }

    [Fact]
    public async Task TC_INF_QRY_02_Filters_by_priority_and_category_including_uncategorised()
    {
        await Add("urgent-client", priority: Priority.Urgent, category: _clients.Id);
        await Add("low-internal", priority: Priority.Low, category: _internal.Id);
        await Add("none");

        Assert.Equal(["urgent-client"], await Titles(new(Priority: Priority.Urgent)));
        Assert.Equal(["low-internal"], await Titles(new(CategoryId: _internal.Id)));
        Assert.Equal(["none"], await Titles(new(UncategorizedOnly: true)));
    }

    [Fact]
    public async Task TC_INF_QRY_03_Search_matches_title_description_and_customer_case_insensitively()
    {
        await Add("Fix Printer");
        await Add("other", description: "the printer is broken");
        await Add("third", customer: "PRINTER Corp");
        await Add("unrelated");

        Assert.Equal(3, (await Titles(new(SearchText: "printer"))).Length);
    }

    [Fact]
    public async Task TC_INF_QRY_03_Search_treats_percent_and_underscore_literally()
    {
        await Add("100% done");
        await Add("a_b");
        await Add("axb");

        Assert.Equal(["100% done"], await Titles(new(SearchText: "100%")));
        Assert.Equal(["a_b"], await Titles(new(SearchText: "a_b")));
    }

    [Fact]
    public async Task TC_INF_QRY_04_Default_order_is_open_first_then_priority_then_due_then_newest()
    {
        await Add("done-urgent", TodoStatus.Done, Priority.Urgent);
        await Add("normal-newer", priority: Priority.Normal, createdDays: 5);
        await Add("normal-older", priority: Priority.Normal, createdDays: 1);
        await Add("high-no-due", priority: Priority.High);
        await Add("high-due-late", priority: Priority.High, due: T0.AddDays(20));
        await Add("high-due-soon", priority: Priority.High, due: T0.AddDays(2));

        Assert.Equal(
            ["high-due-soon", "high-due-late", "high-no-due", "normal-newer", "normal-older", "done-urgent"],
            await Titles(new(View: TodoView.All)));
    }

    [Fact]
    public async Task TC_INF_QRY_05_Combined_filters_must_all_match()
    {
        await Add("match", priority: Priority.High, category: _clients.Id, description: "invoice");
        await Add("wrong-priority", priority: Priority.Low, category: _clients.Id, description: "invoice");
        await Add("wrong-category", priority: Priority.High, category: _internal.Id, description: "invoice");
        await Add("wrong-text", priority: Priority.High, category: _clients.Id, description: "other");

        Assert.Equal(["match"], await Titles(new(SearchText: "invoice", Priority: Priority.High, CategoryId: _clients.Id)));
    }
}
