namespace DecompDiff.Core.Models;

public enum DiffChangeKind
{
    Unchanged = 0,
    Added = 1,
    Deleted = 2,
    Modified = 3
}

public sealed class DiffRow
{
    public int? LeftLineNumber { get; init; }

    public string LeftText { get; init; } = "";

    public int? RightLineNumber { get; init; }

    public string RightText { get; init; } = "";

    public DiffChangeKind Kind { get; init; }

    public bool CountsAsChange { get; init; }
}

public sealed class DiffHunk
{
    public int Number { get; init; }

    public string KindLabel { get; init; } = "";

    public int StartRow { get; init; }

    public int EndRow { get; init; }

    public int? LeftStart { get; init; }

    public int? LeftEnd { get; init; }

    public int? RightStart { get; init; }

    public int? RightEnd { get; init; }

    public string Preview { get; init; } = "";

    public string LeftRange => FormatRange(LeftStart, LeftEnd);

    public string RightRange => FormatRange(RightStart, RightEnd);

    public static string FormatRange(int? start, int? end)
    {
        if (start is null)
        {
            return "-";
        }

        if (end is null || end == start)
        {
            return start.Value.ToString();
        }

        return $"{start}-{end}";
    }
}

public sealed class CodeDiffResult
{
    public static CodeDiffResult Empty { get; } = new()
    {
        Rows = [],
        Hunks = []
    };

    public required IReadOnlyList<DiffRow> Rows { get; init; }

    public required IReadOnlyList<DiffHunk> Hunks { get; init; }

    public int AddedCount { get; init; }

    public int DeletedCount { get; init; }

    public int ModifiedCount { get; init; }

    public ComparisonOptions Options { get; init; } = new();

    public bool AreIdentical => AddedCount == 0 && DeletedCount == 0 && ModifiedCount == 0;
}
