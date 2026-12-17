using Avalonia.Controls;
using Avalonia.Controls.Templates;

namespace CatToolBox.Mac;

/// <summary>
/// Picks the view for a page's view model by name: CatToolBox.App.ViewModels.Apify.MatchesViewModel →
/// CatToolBox.Mac.Views.Apify.MatchesView. A page needs no registration; a missing view shows its type name, so a gap is visible.
/// </summary>
public sealed class ViewLocator : IDataTemplate
{
    private const string ViewModels = "CatToolBox.App.ViewModels";
    private const string Views = "CatToolBox.Mac.Views";

    public static Type? ViewTypeFor(Type viewModel)
    {
        var name = viewModel.FullName;
        if (name is null || !name.StartsWith(ViewModels, StringComparison.Ordinal) || !name.EndsWith("ViewModel", StringComparison.Ordinal))
            return null;
        var view = Views + name[ViewModels.Length..^"ViewModel".Length] + "View";
        return typeof(ViewLocator).Assembly.GetType(view);
    }

    public Control Build(object? data) =>
        data is not null && ViewTypeFor(data.GetType()) is { } type
            ? (Control)Activator.CreateInstance(type)!
            : new TextBlock { Text = data?.GetType().Name ?? "" };

    public bool Match(object? data) => data is not null && data.GetType().FullName?.StartsWith(ViewModels, StringComparison.Ordinal) == true;
}
