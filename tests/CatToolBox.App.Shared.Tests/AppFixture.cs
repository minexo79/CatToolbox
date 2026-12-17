using CommunityToolkit.Mvvm.Messaging;
using CatToolBox.App.Services;
using CatToolBox.App.ViewModels;
using CatToolBox.Core.Services;
using CatToolBox.Infrastructure.Persistence;
using CatToolBox.TestSupport;

namespace CatToolBox.App.Tests;

/// <summary>Runs posted actions immediately, so view models can be tested without a UI dispatcher.</summary>
public sealed class ImmediateDispatcher : IUiDispatcher
{
    public void Post(Action action) => action();

    /// <summary>The terminal tests flush their sessions themselves; nothing here may start the UI timer.</summary>
    public IDisposable StartTimer(TimeSpan interval, Action tick) => throw new NotSupportedException("No UI timer in view model tests.");
}

/// <summary>
/// Real services + real repositories over SQLite in-memory, wired like the app does (but with an isolated
/// messenger per test). The view models are therefore tested against real behaviour, not mocks.
/// </summary>
public sealed class AppFixture : IAsyncDisposable
{
    private AppFixture(TestDb db) => Db = db;

    public TestDb Db { get; }
    public IMessenger Messenger { get; } = new WeakReferenceMessenger();
    public IUiDispatcher Ui { get; } = new ImmediateDispatcher();

    public TodoService Todos { get; private set; } = null!;
    public CategoryService Categories { get; private set; } = null!;
    public CategoryCatalog Catalog { get; private set; } = null!;
    public QuickAddViewModel QuickAdd { get; private set; } = null!;
    public TodoEditorViewModel Editor { get; private set; } = null!;
    public TodoListViewModel List { get; private set; } = null!;
    public CategoriesViewModel CategoriesVm { get; private set; } = null!;
    public MessageSourceService Sources { get; private set; } = null!;
    public MessageSourceCatalog SourceCatalog { get; private set; } = null!;
    public MessageSourcesViewModel SourcesVm { get; private set; } = null!;

    public static async Task<AppFixture> CreateAsync()
    {
        var f = new AppFixture(await TestDb.CreateMigratedAsync(seed: true));
        f.Todos = new TodoService(new TodoRepository(f.Db), f.Db.Clock);
        f.Categories = new CategoryService(new CategoryRepository(f.Db));

        f.Catalog = new CategoryCatalog(f.Categories);
        f.Sources = new MessageSourceService(new MessageSourceRepository(f.Db));
        f.SourceCatalog = new MessageSourceCatalog(f.Sources);
        f.QuickAdd = new QuickAddViewModel(f.Todos, f.Catalog, f.SourceCatalog, f.Messenger);
        f.Editor = new TodoEditorViewModel(f.Todos, f.Catalog, f.SourceCatalog, f.Messenger);
        var settings = NSubstitute.Substitute.For<CatToolBox.Core.Abstractions.ISettingsService>();
        NSubstitute.SubstituteExtensions.Returns(settings.Current, new CatToolBox.Core.Abstractions.AppSettings());
        f.List = new TodoListViewModel(f.Todos, f.Catalog, f.QuickAdd, f.Editor, f.Messenger, f.Ui, settings);
        f.CategoriesVm = new CategoriesViewModel(f.Categories, f.Catalog, f.Messenger);
        f.SourcesVm = new MessageSourcesViewModel(f.Sources, f.SourceCatalog, f.Messenger);

        await f.Catalog.ReloadAsync();
        await f.SourceCatalog.ReloadAsync();
        await f.List.ReloadAsync();
        return f;
    }

    public ValueTask DisposeAsync() => Db.DisposeAsync();
}
