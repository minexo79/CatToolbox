using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CatToolBox.App.Localization;
using CatToolBox.Core.Entities;
using CatToolBox.Core.Services;

namespace CatToolBox.App.ViewModels;

/// <summary>
/// One entry of a customer-source ComboBox: a source, or the leading "(none)" entry (Id = null).
/// The "(none)" label follows the UI language.
/// </summary>
public sealed class SourceOption : ObservableObject
{
    private readonly string? _literal;
    private readonly string? _nameKey;

    public SourceOption(CustomerSource source)
    {
        Id = source.Id;
        _literal = source.Name;
    }

    private SourceOption(string nameKey)
    {
        _nameKey = nameKey;
        Translator.Instance.PropertyChanged += (_, _) => OnPropertyChanged(nameof(Name));
    }

    public static SourceOption None() => new("Source.None");

    public Guid? Id { get; }
    public string Name => _literal ?? Translator.Instance.Get(_nameKey!);
}

/// <summary>The one shared, always-fresh list of customer sources that every screen's ComboBox binds to.</summary>
public sealed class CustomerSourceCatalog(CustomerSourceService service)
{
    /// <summary>The sources as stored (the management page lists these).</summary>
    public ObservableCollection<CustomerSource> Items { get; } = [];

    /// <summary>"(none)" followed by <see cref="Items"/>; what the todo ComboBoxes bind to.</summary>
    public ObservableCollection<SourceOption> Options { get; } = [SourceOption.None()];

    public async Task ReloadAsync(CancellationToken ct = default)
    {
        var list = await service.ListAsync(ct);
        Items.Clear();
        while (Options.Count > 1)
            Options.RemoveAt(1);
        foreach (var source in list)
        {
            Items.Add(source);
            Options.Add(new SourceOption(source));
        }
    }
}
