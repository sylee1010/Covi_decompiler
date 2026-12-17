using DiffPlex;
using DiffPlex.Chunkers;
using DecompDiff.Core.Interfaces;
using DecompDiff.Core.Models;

namespace DecompDiff.Diff;

public sealed class DiffService : IDiffService
{
    public CodeDiffResult Compare(string? leftSource, string? rightSource, ComparisonOptions options)
    {
        options ??= new ComparisonOptions();
        var left = LineNormalizer.SplitLines(leftSource)
            .Select((text, index) => new SourceLine(index, text, LineNormalizer.BuildKey(text, options), LineNormalizer.IsIgnorableBlank(text, options)))
            .ToList();
        var right = LineNormalizer.SplitLines(rightSource)
            .Select((text, index) => new SourceLine(index, text, LineNormalizer.BuildKey(text, options), LineNormalizer.IsIgnorableBlank(text, options)))
            .ToList();

        var leftMap = left.Where(line => !line.Ignored).Select(line => line.Index).ToList();
        var rightMap = right.Where(line => !line.Ignored).Select(line => line.Index).ToList();
        var operations = BuildOperations(left, right, leftMap, rightMap);
        var rows = Expand(left, right, leftMap, rightMap, operations);
        return Finish(rows, options);
    }

    private static List<Operation> BuildOperations(
        List<SourceLine> left,
        List<SourceLine> right,
        List<int> leftMap,
        List<int> rightMap)
    {
        var operations = new List<Operation>();
        if (leftMap.Count == 0 && rightMap.Count == 0)
        {
            return operations;
        }

        if (leftMap.Count == 0)
        {
            for (var index = 0; index < rightMap.Count; index++)
            {
                operations.Add(new Operation(OperationType.Insert, -1, index));
            }

            return operations;
        }

        if (rightMap.Count == 0)
        {
            for (var index = 0; index < leftMap.Count; index++)
            {
                operations.Add(new Operation(OperationType.Delete, index, -1));
            }

            return operations;
        }

        var leftText = string.Join('\n', leftMap.Select(index => left[index].Key));
        var rightText = string.Join('\n', rightMap.Select(index => right[index].Key));
        var diff = Differ.Instance.CreateDiffs(leftText, rightText, ignoreWhiteSpace: false, ignoreCase: false, LineChunker.Instance);
        if (diff.PiecesOld.Count != leftMap.Count || diff.PiecesNew.Count != rightMap.Count)
        {
            return Naive(leftMap.Count, rightMap.Count, left, right, leftMap, rightMap);
        }

        var leftCursor = 0;
        var rightCursor = 0;
        foreach (var block in diff.DiffBlocks)
        {
            while (leftCursor < block.DeleteStartA && rightCursor < block.InsertStartB)
            {
                operations.Add(new Operation(OperationType.Equal, leftCursor, rightCursor));
                leftCursor++;
                rightCursor++;
            }

            var paired = Math.Min(block.DeleteCountA, block.InsertCountB);
            for (var index = 0; index < paired; index++)
            {
                var same = string.Equals(left[leftMap[leftCursor]].Key, right[rightMap[rightCursor]].Key, StringComparison.Ordinal);
                operations.Add(new Operation(same ? OperationType.Equal : OperationType.Modify, leftCursor, rightCursor));
                leftCursor++;
                rightCursor++;
            }

            for (var index = paired; index < block.DeleteCountA; index++)
            {
                operations.Add(new Operation(OperationType.Delete, leftCursor, -1));
                leftCursor++;
            }

            for (var index = paired; index < block.InsertCountB; index++)
            {
                operations.Add(new Operation(OperationType.Insert, -1, rightCursor));
                rightCursor++;
            }
        }

        while (leftCursor < leftMap.Count && rightCursor < rightMap.Count)
        {
            operations.Add(new Operation(OperationType.Equal, leftCursor, rightCursor));
            leftCursor++;
            rightCursor++;
        }

        while (leftCursor < leftMap.Count)
        {
            operations.Add(new Operation(OperationType.Delete, leftCursor, -1));
            leftCursor++;
        }

        while (rightCursor < rightMap.Count)
        {
            operations.Add(new Operation(OperationType.Insert, -1, rightCursor));
            rightCursor++;
        }

        return operations;
    }

    private static List<Operation> Naive(
        int leftCount,
        int rightCount,
        List<SourceLine> left,
        List<SourceLine> right,
        List<int> leftMap,
        List<int> rightMap)
    {
        var operations = new List<Operation>();
        var shared = Math.Min(leftCount, rightCount);
        for (var index = 0; index < shared; index++)
        {
            var same = string.Equals(left[leftMap[index]].Key, right[rightMap[index]].Key, StringComparison.Ordinal);
            operations.Add(new Operation(same ? OperationType.Equal : OperationType.Modify, index, index));
        }

        for (var index = shared; index < leftCount; index++)
        {
            operations.Add(new Operation(OperationType.Delete, index, -1));
        }

        for (var index = shared; index < rightCount; index++)
        {
            operations.Add(new Operation(OperationType.Insert, -1, index));
        }

        return operations;
    }

    private static List<DiffRow> Expand(
        List<SourceLine> left,
        List<SourceLine> right,
        List<int> leftMap,
        List<int> rightMap,
        List<Operation> operations)
    {
        var rows = new List<DiffRow>();
        var leftCursor = 0;
        var rightCursor = 0;
        foreach (var operation in operations)
        {
            switch (operation.Type)
            {
                case OperationType.Equal:
                case OperationType.Modify:
                    var leftIndex = leftMap[operation.Left];
                    var rightIndex = rightMap[operation.Right];
                    FlushIgnored(rows, left, right, ref leftCursor, leftIndex, ref rightCursor, rightIndex, flushLeft: true, flushRight: true);
                    rows.Add(Pair(left[leftIndex], right[rightIndex], operation.Type == OperationType.Modify));
                    leftCursor = leftIndex + 1;
                    rightCursor = rightIndex + 1;
                    break;
                case OperationType.Delete:
                    var deletedIndex = leftMap[operation.Left];
                    FlushIgnored(rows, left, right, ref leftCursor, deletedIndex, ref rightCursor, rightCursor, flushLeft: true, flushRight: false);
                    rows.Add(Deleted(left[deletedIndex]));
                    leftCursor = deletedIndex + 1;
                    break;
                case OperationType.Insert:
                    var insertedIndex = rightMap[operation.Right];
                    FlushIgnored(rows, left, right, ref leftCursor, leftCursor, ref rightCursor, insertedIndex, flushLeft: false, flushRight: true);
                    rows.Add(Added(right[insertedIndex]));
                    rightCursor = insertedIndex + 1;
                    break;
            }
        }

        FlushIgnored(rows, left, right, ref leftCursor, left.Count, ref rightCursor, right.Count, flushLeft: true, flushRight: true);
        return rows;
    }

    private static void FlushIgnored(
        List<DiffRow> rows,
        List<SourceLine> left,
        List<SourceLine> right,
        ref int leftCursor,
        int leftUntil,
        ref int rightCursor,
        int rightUntil,
        bool flushLeft,
        bool flushRight)
    {
        var pendingLeft = new List<SourceLine>();
        var pendingRight = new List<SourceLine>();
        if (flushLeft)
        {
            while (leftCursor < leftUntil && leftCursor < left.Count && left[leftCursor].Ignored)
            {
                pendingLeft.Add(left[leftCursor]);
                leftCursor++;
            }
        }

        if (flushRight)
        {
            while (rightCursor < rightUntil && rightCursor < right.Count && right[rightCursor].Ignored)
            {
                pendingRight.Add(right[rightCursor]);
                rightCursor++;
            }
        }

        var count = Math.Max(pendingLeft.Count, pendingRight.Count);
        for (var index = 0; index < count; index++)
        {
            SourceLine? leftLine = index < pendingLeft.Count ? pendingLeft[index] : null;
            SourceLine? rightLine = index < pendingRight.Count ? pendingRight[index] : null;
            rows.Add(new DiffRow
            {
                LeftLineNumber = leftLine is null ? null : leftLine.Index + 1,
                LeftText = leftLine?.Text ?? "",
                RightLineNumber = rightLine is null ? null : rightLine.Index + 1,
                RightText = rightLine?.Text ?? "",
                Kind = DiffChangeKind.Unchanged,
                CountsAsChange = false
            });
        }
    }

    private static DiffRow Pair(SourceLine left, SourceLine right, bool modified)
    {
        var kind = modified ? DiffChangeKind.Modified : DiffChangeKind.Unchanged;
        return new DiffRow
        {
            LeftLineNumber = left.Index + 1,
            LeftText = left.Text,
            RightLineNumber = right.Index + 1,
            RightText = right.Text,
            Kind = kind,
            CountsAsChange = modified
        };
    }

    private static DiffRow Deleted(SourceLine left) => new()
    {
        LeftLineNumber = left.Index + 1,
        LeftText = left.Text,
        Kind = DiffChangeKind.Deleted,
        CountsAsChange = true
    };

    private static DiffRow Added(SourceLine right) => new()
    {
        RightLineNumber = right.Index + 1,
        RightText = right.Text,
        Kind = DiffChangeKind.Added,
        CountsAsChange = true
    };

    private static CodeDiffResult Finish(List<DiffRow> rows, ComparisonOptions options)
    {
        var hunks = new List<DiffHunk>();
        var index = 0;
        while (index < rows.Count)
        {
            if (!rows[index].CountsAsChange)
            {
                index++;
                continue;
            }

            var start = index;
            while (index < rows.Count && rows[index].CountsAsChange)
            {
                index++;
            }

            var end = index - 1;
            hunks.Add(CreateHunk(rows, hunks.Count + 1, start, end));
        }

        return new CodeDiffResult
        {
            Rows = rows,
            Hunks = hunks,
            AddedCount = rows.Count(row => row.CountsAsChange && row.Kind == DiffChangeKind.Added),
            DeletedCount = rows.Count(row => row.CountsAsChange && row.Kind == DiffChangeKind.Deleted),
            ModifiedCount = rows.Count(row => row.CountsAsChange && row.Kind == DiffChangeKind.Modified),
            Options = options.Clone()
        };
    }

    private static DiffHunk CreateHunk(IReadOnlyList<DiffRow> rows, int number, int start, int end)
    {
        int? leftStart = null;
        int? leftEnd = null;
        int? rightStart = null;
        int? rightEnd = null;
        string preview = "";
        var kinds = new HashSet<DiffChangeKind>();
        for (var index = start; index <= end; index++)
        {
            var row = rows[index];
            kinds.Add(row.Kind);
            if (row.LeftLineNumber is int left)
            {
                leftStart ??= left;
                leftEnd = left;
            }

            if (row.RightLineNumber is int right)
            {
                rightStart ??= right;
                rightEnd = right;
            }

            if (preview.Length == 0)
            {
                var text = row.Kind == DiffChangeKind.Added ? row.RightText : row.LeftText;
                if (string.IsNullOrWhiteSpace(text))
                {
                    text = row.RightText;
                }

                preview = text.Trim();
                if (preview.Length > 80)
                {
                    preview = preview[..80];
                }
            }
        }

        var label = kinds.Count == 1
            ? kinds.First() switch
            {
                DiffChangeKind.Added => "추가",
                DiffChangeKind.Deleted => "삭제",
                DiffChangeKind.Modified => "수정",
                _ => "변경"
            }
            : "변경";

        return new DiffHunk
        {
            Number = number,
            KindLabel = label,
            StartRow = start,
            EndRow = end,
            LeftStart = leftStart,
            LeftEnd = leftEnd,
            RightStart = rightStart,
            RightEnd = rightEnd,
            Preview = preview
        };
    }

    private sealed record SourceLine(int Index, string Text, string Key, bool Ignored);

    private enum OperationType
    {
        Equal,
        Modify,
        Delete,
        Insert
    }

    private readonly record struct Operation(OperationType Type, int Left, int Right);
}
