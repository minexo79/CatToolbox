namespace CatToolBox.Core.Photos;

/// <summary><paramref name="ErrorKey"/> is a UI dictionary key; <paramref name="FailedPath"/> the file that stopped the unit.</summary>
public sealed record MoveOutcome(bool Success, string? ErrorKey = null, string? FailedPath = null);

/// <summary>The only thing that moves the user's files: archiving, removing and undoing all go through it.</summary>
public interface IMediaArchiver
{
    /// <summary>Moves one unit, all of it or none of it. Never overwrites.</summary>
    Task<MoveOutcome> MoveUnitAsync(Guid batchId, BatchKind kind, IReadOnlyList<PlannedMove> moves, CancellationToken ct = default);

    /// <summary>
    /// Finishes (or takes back) what was interrupted by the app stopping. Returns how many units are still waiting
    /// because a drive of theirs is not there.
    /// </summary>
    Task<int> ResumeAsync(CancellationToken ct = default);

    /// <summary>True when both files hold the same bytes.</summary>
    bool SameContent(string first, string second);

    /// <summary>Puts the units of a batch back; one outcome per unit.</summary>
    Task<IReadOnlyList<MoveOutcome>> UndoBatchAsync(Guid batchId, CancellationToken ct = default);
}
