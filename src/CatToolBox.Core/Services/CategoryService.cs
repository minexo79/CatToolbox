using System.Text.RegularExpressions;
using CatToolBox.Core.Abstractions;
using CatToolBox.Core.Entities;

namespace CatToolBox.Core.Services;

/// <summary>Category rules: unique non-blank names and #RRGGBB colours. 分類規則：名稱不可空白或重複、顏色需為 #RRGGBB。</summary>
public sealed partial class CategoryService(ICategoryRepository repository)
{
    public Task<IReadOnlyList<Category>> ListAsync(CancellationToken ct = default) => repository.ListAsync(ct);

    public async Task<Category> AddAsync(string name, string colorHex = "#5B8DEF", CancellationToken ct = default)
    {
        var all = await repository.ListAsync(ct);
        var category = new Category
        {
            Name = ValidateName(name, all, excludeId: null),
            ColorHex = ValidateColor(colorHex),
            SortOrder = all.Count == 0 ? 0 : all.Max(c => c.SortOrder) + 1,
        };
        await repository.AddAsync(category, ct);
        return category;
    }

    public async Task UpdateAsync(Guid id, string name, string colorHex, CancellationToken ct = default)
    {
        var all = await repository.ListAsync(ct);
        var category = all.FirstOrDefault(c => c.Id == id)
            ?? throw new CatToolBoxNotFoundException("Err.CategoryNotFound", $"Category {id} was not found.");
        category.Name = ValidateName(name, all, excludeId: id);
        category.ColorHex = ValidateColor(colorHex);
        await repository.UpdateAsync(category, ct);
    }

    public Task DeleteAsync(Guid id, CancellationToken ct = default) => repository.DeleteAsync(id, ct);

    private static string ValidateName(string? name, IReadOnlyList<Category> all, Guid? excludeId)
    {
        var trimmed = name?.Trim();
        if (string.IsNullOrEmpty(trimmed))
            throw new CatToolBoxValidationException("Err.CategoryNameBlank", "Category name must not be empty.");
        if (all.Any(c => c.Id != excludeId && string.Equals(c.Name, trimmed, StringComparison.OrdinalIgnoreCase)))
            throw new CatToolBoxValidationException("Err.CategoryNameDuplicate", "A category with this name already exists.");
        return trimmed;
    }

    private static string ValidateColor(string? colorHex)
    {
        if (colorHex is null || !HexColor().IsMatch(colorHex))
            throw new CatToolBoxValidationException("Err.ColorInvalid", "Colour must be in the form #RRGGBB.");
        return colorHex.ToUpperInvariant();
    }

    [GeneratedRegex("^#[0-9A-Fa-f]{6}$")]
    private static partial Regex HexColor();
}
