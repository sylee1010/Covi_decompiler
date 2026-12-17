namespace DecompDiff.Core.Models;

public sealed class ComparisonExportRequest
{
    public required ClassFileInspection FileA { get; init; }

    public required ClassFileInspection FileB { get; init; }

    public DecompileOutcome? OutcomeA { get; init; }

    public DecompileOutcome? OutcomeB { get; init; }

    public CodeDiffResult? Diff { get; init; }

    public ComparisonOptions Options { get; init; } = new();

    public DateTimeOffset ExecutedAt { get; init; } = DateTimeOffset.Now;

    public bool ComparisonCompleted { get; init; }

    public string? WorkError { get; init; }
}

public sealed class ComparisonExportResult
{
    public bool Success { get; init; }

    public string? ErrorMessage { get; init; }

    public IReadOnlyList<string> WrittenFiles { get; init; } = [];
}
