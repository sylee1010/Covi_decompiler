using System.Text;
using DecompDiff.Core.Models;

namespace DecompDiff.Diff;

public static class LineNormalizer
{
    public static IReadOnlyList<string> SplitLines(string? text)
    {
        if (string.IsNullOrEmpty(text))
        {
            return [];
        }

        var normalized = text.Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n');
        if (normalized.EndsWith('\n'))
        {
            normalized = normalized[..^1];
        }

        if (normalized.Length == 0)
        {
            return [];
        }

        return normalized.Split('\n');
    }

    public static string BuildKey(string line, ComparisonOptions options)
    {
        var text = line;
        if (options.IgnoreTrailingWhitespace)
        {
            text = text.TrimEnd();
        }

        if (options.IgnoreIndentation)
        {
            text = text.TrimStart();
        }

        if (options.CollapseWhitespaceOutsideLiterals)
        {
            text = CollapseOutsideLiterals(text);
        }

        return text;
    }

    public static bool IsIgnorableBlank(string line, ComparisonOptions options) =>
        options.IgnoreBlankLines && string.IsNullOrWhiteSpace(line);

    private static string CollapseOutsideLiterals(string line)
    {
        var builder = new StringBuilder(line.Length);
        var inString = false;
        var inChar = false;
        var escape = false;
        var pendingSpace = false;
        foreach (var character in line)
        {
            if (escape)
            {
                builder.Append(character);
                escape = false;
                pendingSpace = false;
                continue;
            }

            if ((inString || inChar) && character == '\\')
            {
                builder.Append(character);
                escape = true;
                pendingSpace = false;
                continue;
            }

            if (!inChar && character == '"')
            {
                FlushSpace(builder, ref pendingSpace);
                inString = !inString;
                builder.Append(character);
                continue;
            }

            if (!inString && character == '\'')
            {
                FlushSpace(builder, ref pendingSpace);
                inChar = !inChar;
                builder.Append(character);
                continue;
            }

            if (!inString && !inChar && char.IsWhiteSpace(character))
            {
                if (builder.Length > 0)
                {
                    pendingSpace = true;
                }

                continue;
            }

            FlushSpace(builder, ref pendingSpace);
            builder.Append(character);
        }

        return builder.ToString();
    }

    private static void FlushSpace(StringBuilder builder, ref bool pendingSpace)
    {
        if (!pendingSpace)
        {
            return;
        }

        builder.Append(' ');
        pendingSpace = false;
    }
}
