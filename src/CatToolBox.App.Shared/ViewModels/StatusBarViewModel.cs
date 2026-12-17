using System.ComponentModel;
using System.Reflection;
using CommunityToolkit.Mvvm.ComponentModel;
using CatToolBox.App.Localization;
using CatToolBox.App.Messages;
using CatToolBox.App.ViewModels.Apify;
using CatToolBox.App.ViewModels.Terminals;

namespace CatToolBox.App.ViewModels;

/// <summary>
/// The window's bottom status bar: the message on the left (the current page's error, else the Apify status),
/// the Apify last / next check and match count in the middle, the app version on the right.
/// Pages no longer show these themselves; this only reads from them.
/// </summary>
public sealed class StatusBarViewModel : ObservableObject
{
    private readonly MatchesViewModel _alerts;
    private readonly TodoListViewModel _todos;
    private readonly CategoriesViewModel _categories;
    private readonly MessageSourcesViewModel _sources;
    private readonly IReadOnlyDictionary<AppPage, IPageStatus> _pageStatus;
    private AppPage _page = AppPage.Home;
    private bool _classification;

    public StatusBarViewModel(MatchesViewModel alerts, TodoListViewModel todos, CategoriesViewModel categories, MessageSourcesViewModel sources,
        IReadOnlyDictionary<AppPage, IPageStatus>? pageStatus = null)
    {
        _pageStatus = pageStatus ?? new Dictionary<AppPage, IPageStatus>();
        _alerts = alerts;
        _todos = todos;
        _categories = categories;
        _sources = sources;

        foreach (var source in new INotifyPropertyChanged[] { alerts, todos, todos.QuickAdd, todos.Editor, categories, sources })
            source.PropertyChanged += (_, _) => Refresh();
        foreach (var status in _pageStatus.Values)
            status.PropertyChanged += (_, _) => Refresh();
        todos.Items.CollectionChanged += (_, _) => Refresh();
        categories.Catalog.Items.CollectionChanged += (_, _) => Refresh();
        sources.Catalog.Items.CollectionChanged += (_, _) => Refresh();
        Translator.Instance.LanguageChanged += (_, _) => OnPropertyChanged(string.Empty);
    }

    /// <summary>Called when the page changes: errors belong to the page they happened on.</summary>
    public void SetPage(AppPage page, bool classificationTab = false)
    {
        _page = page;
        _classification = classificationTab;
        Refresh();
    }

    private string? PageError => _page switch
    {
        AppPage.Todos when _classification => First(_categories.ErrorMessage, _sources.ErrorMessage),
        AppPage.Todos => First(_todos.ErrorMessage, _todos.QuickAdd.ErrorMessage, _todos.Editor.ErrorMessage),
        _ => null,
    };

    private IPageStatus? Terminal => _pageStatus.GetValueOrDefault(_page);

    /// <summary>The message follows the page: its error first, else a line about what the page shows.</summary>
    public string Message => PageError ?? Terminal?.StatusText ?? _page switch
    {
        AppPage.Apify => _alerts.StatusText,
        AppPage.Todos when _classification => Translator.Instance.Get("Status.Categories", _categories.Catalog.Items.Count, _sources.Catalog.Items.Count),
        AppPage.Todos => Translator.Instance.Get("Status.Todos", _todos.Items.Count),
        _ => Translator.Instance.Get("Apify.Status.Ready"),
    };
    public bool IsError => PageError is not null || Terminal?.HasError == true;
    public string LastCheckText => _alerts.LastCheckText;
    public string NextCheckText => _alerts.NextCheckText;
    public string CountText => _alerts.CountText;

    /// <summary>"v0.1.1" (the build's commit hash after the "+" is left out).</summary>
    public string VersionText => "v" + ShortVersion;

    public string VersionTip => Full;

    private static readonly string Full =
        Assembly.GetEntryAssembly()?.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion
        ?? Assembly.GetExecutingAssembly().GetName().Version?.ToString(3)
        ?? "?";

    private static string ShortVersion => Full.Split('+')[0];

    private static string? First(params string?[] messages) => messages.FirstOrDefault(m => !string.IsNullOrEmpty(m));

    private void Refresh()
    {
        OnPropertyChanged(nameof(Message));
        OnPropertyChanged(nameof(IsError));
        OnPropertyChanged(nameof(LastCheckText));
        OnPropertyChanged(nameof(NextCheckText));
        OnPropertyChanged(nameof(CountText));
    }
}
