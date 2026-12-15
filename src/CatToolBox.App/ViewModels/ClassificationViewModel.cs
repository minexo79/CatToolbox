namespace CatToolBox.App.ViewModels;

/// <summary>
/// The "Categories &amp; customer sources" page: the two existing management view models side by side.
/// It adds no logic of its own; the view opens a small edit popup and drives the two view models' commands.
/// </summary>
public sealed class ClassificationViewModel(CategoriesViewModel categories, CustomerSourcesViewModel sources)
{
    public CategoriesViewModel Categories { get; } = categories;
    public CustomerSourcesViewModel Sources { get; } = sources;
}
