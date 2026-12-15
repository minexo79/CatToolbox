using CatToolBox.Core.Abstractions;
using CatToolBox.Core.Entities;

namespace CatToolBox.Core.Services;

/// <summary>Customer source rules: unique, non-blank names. 客戶來源規則：名稱不可空白或重複。</summary>
public sealed class CustomerSourceService(ICustomerSourceRepository repository)
{
    public const int MaxNameLength = 100;

    public Task<IReadOnlyList<CustomerSource>> ListAsync(CancellationToken ct = default) => repository.ListAsync(ct);

    public async Task<CustomerSource> AddAsync(string name, CancellationToken ct = default)
    {
        var all = await repository.ListAsync(ct);
        var source = new CustomerSource
        {
            Name = ValidateName(name, all, excludeId: null),
            SortOrder = all.Count == 0 ? 0 : all.Max(s => s.SortOrder) + 1,
        };
        await repository.AddAsync(source, ct);
        return source;
    }

    public async Task UpdateAsync(Guid id, string name, CancellationToken ct = default)
    {
        var all = await repository.ListAsync(ct);
        var source = all.FirstOrDefault(s => s.Id == id)
            ?? throw new CatToolBoxNotFoundException("Err.SourceNotFound", $"Customer source {id} was not found.");
        source.Name = ValidateName(name, all, excludeId: id);
        await repository.UpdateAsync(source, ct);
    }

    public Task DeleteAsync(Guid id, CancellationToken ct = default) => repository.DeleteAsync(id, ct);

    private static string ValidateName(string? name, IReadOnlyList<CustomerSource> all, Guid? excludeId)
    {
        var trimmed = name?.Trim();
        if (string.IsNullOrEmpty(trimmed))
            throw new CatToolBoxValidationException("Err.SourceNameBlank", "Customer source name must not be empty.");
        if (trimmed.Length > MaxNameLength)
            throw new CatToolBoxValidationException("Err.SourceNameTooLong", $"Customer source name must not exceed {MaxNameLength} characters.", MaxNameLength);
        if (all.Any(s => s.Id != excludeId && string.Equals(s.Name, trimmed, StringComparison.OrdinalIgnoreCase)))
            throw new CatToolBoxValidationException("Err.SourceNameDuplicate", "A customer source with this name already exists.");
        return trimmed;
    }
}
