using System.Text;
using DecompDiff.Core.Models;

namespace DecompDiff.Core.Services;

public static class UnifiedDiffFormatter
{
    public static string Format(IReadOnlyList<DiffRow> rows, string oldLabel, string newLabel, int context = 3)
    {
        if (rows.Count == 0 || rows.All(row => !row.CountsAsChange))
        {
            return "차이점이 없습니다.";
        }

        var include = new bool[rows.Count];
        for (var index = 0; index < rows.Count; index++)
        {
            if (!rows[index].CountsAsChange)
            {
                continue;
            }

            var from = Math.Max(0, index - context);
            var to = Math.Min(rows.Count - 1, index + context);
            for (var cursor = from; cursor <= to; cursor++)
            {
                include[cursor] = true;
            }
        }

        var builder = new StringBuilder();
        builder.Append("--- ").AppendLine(oldLabel);
        builder.Append("+++ ").AppendLine(newLabel);

        var indexCursor = 0;
        while (indexCursor < rows.Count)
        {
            if (!include[indexCursor])
            {
                indexCursor++;
                continue;
            }

            var start = indexCursor;
            while (indexCursor < rows.Count && include[indexCursor])
            {
                indexCursor++;
            }

            AppendHunk(builder, rows, start, indexCursor - 1);
        }

        return builder.ToString().TrimEnd();
    }

    private static void AppendHunk(StringBuilder builder, IReadOnlyList<DiffRow> rows, int start, int end)
    {
        var leftNumbers = new List<int>();
        var rightNumbers = new List<int>();
        for (var index = start; index <= end; index++)
        {
            if (rows[index].LeftLineNumber is int left)
            {
                leftNumbers.Add(left);
            }

            if (rows[index].RightLineNumber is int right)
            {
                rightNumbers.Add(right);
            }
        }

        var leftStart = leftNumbers.Count == 0 ? 0 : leftNumbers[0];
        var rightStart = rightNumbers.Count == 0 ? 0 : rightNumbers[0];
        builder.Append("@@ -").Append(leftStart).Append(',').Append(leftNumbers.Count)
            .Append(" +").Append(rightStart).Append(',').Append(rightNumbers.Count)
            .AppendLine(" @@");

        for (var index = start; index <= end; index++)
        {
            var row = rows[index];
            if (row.Kind == DiffChangeKind.Modified && row.CountsAsChange)
            {
                builder.Append('-').AppendLine(row.LeftText);
                builder.Append('+').AppendLine(row.RightText);
            }
            else if (row.Kind == DiffChangeKind.Deleted)
            {
                builder.Append('-').AppendLine(row.LeftText);
            }
            else if (row.Kind == DiffChangeKind.Added)
            {
                builder.Append('+').AppendLine(row.RightText);
            }
            else
            {
                var text = row.LeftText.Length > 0 || row.LeftLineNumber is not null ? row.LeftText : row.RightText;
                builder.Append(' ').AppendLine(text);
            }
        }
    }
}
