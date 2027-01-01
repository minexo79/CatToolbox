namespace CatToolBox.Core.Photos;

/// <summary>Planned → (Copied, across volumes) → Done; Undone = the file is back, or never left.</summary>
public enum MoveState { Planned, Copied, Done, Undone }

public enum BatchKind { Archive, Remove, Undo }

/// <summary>One line of the move journal: written before the file moves, so an interrupted run can be finished.</summary>
public sealed record MoveRecord
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public Guid BatchId { get; init; }
    public Guid UnitId { get; init; }
    public BatchKind Kind { get; init; }
    public string Source { get; init; } = "";
    public string Target { get; init; } = "";
    public MoveState State { get; init; }
    public DateTimeOffset At { get; init; }
}

/// <summary>Keep: nothing decided, the photo stays. Chosen: ticked in the review as one to keep.
/// Delete: its removal was confirmed; still set when the move failed, so it can be tried again.</summary>
public enum PhotoMark { Keep, Delete, Chosen }

/// <summary>An analysed photo: the cache (valid while length and modification time match) and the user's decision.</summary>
public sealed record PhotoRecord
{
    public string Path { get; init; } = "";
    public long Length { get; init; }
    public DateTimeOffset ModifiedUtc { get; init; }
    public DateTime CapturedLocal { get; init; }
    public bool DateUncertain { get; init; }
    public string Camera { get; init; } = "";
    public double? Sharpness { get; init; }
    public bool Unanalyzable { get; init; }
    public PhotoMark Mark { get; init; }

    /// <summary>The confirmation that settled this photo; while set it is out of the review.</summary>
    public Guid? ReviewBatch { get; init; }
}
