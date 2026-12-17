using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CatToolBox.App.Localization;
using CatToolBox.Core.Entities;
using CatToolBox.Core.Services;

namespace CatToolBox.App.ViewModels;

/// <summary>
/// One entry of a category ComboBox: a category, or the leading "(none)" entry (Id = null).
/// Without the "(none)" entry a todo that has no category would leave the previous highlight in place when switching.
/// </summary>
public sealed class CategoryOption : ObservableObject
{
    private readonly string? _literal;
    private readonly string? _nameKey;

    public CategoryOption(Category category)
    {
        Id = category.Id;
        _literal = category.Name;
    }

    private CategoryOption(string nameKey)
    {
        _nameKey = nameKey;
        Translator.Instance.PropertyChanged += (_, _) => OnPropertyChanged(nameof(Name));
    }

    public static CategoryOption None() => new("Source.None");

    public Guid? Id { get; }
    public string Name => _literal ?? Translator.Instance.Get(_nameKey!);
}

/// <summary>The one shared, always-fresh list of categories that every screen's ComboBox binds to.</summary>
public sealed class CategoryCatalog(CategoryService service)
{
    /// <summary>The categories as stored (the management page lists these).</summary>
    public ObservableCollection<Category> Items { get; } = [];

    /// <summary>"(none)" followed by <see cref="Items"/>; what the todo ComboBoxes bind to.</summary>
    public ObservableCollection<CategoryOption> Options { get; } = [CategoryOption.None()];

    public async Task ReloadAsync(CancellationToken ct = default)
    {
        var list = await service.ListAsync(ct);
        Items.Clear();
        while (Options.Count > 1)
            Options.RemoveAt(1);
        foreach (var category in list)
        {
            Items.Add(category);
            Options.Add(new CategoryOption(category));
        }
    }
}
