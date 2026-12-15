namespace SumHistory.Data;

/// <summary>One saved result. The uploaded file itself is not kept.</summary>
public sealed class SumResult
{
    public Guid Id { get; init; } = Guid.CreateVersion7();
    public required string UserId { get; init; }
    public ApplicationUser? User { get; init; }
    public required string FileName { get; init; }
    public required string Column { get; init; }
    public required double Total { get; init; }
    public required int CellCount { get; init; }
    public string? Note { get; init; }

    // Slice 5, test 6b: required, with no default for existing rows. Revert after the test.
    public string Source { get; init; } = "upload";
    public DateTimeOffset CreatedAt { get; init; } = DateTimeOffset.UtcNow;
}
