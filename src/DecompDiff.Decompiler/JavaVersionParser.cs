using System.Text.RegularExpressions;

namespace DecompDiff.Decompiler;

public static partial class JavaVersionParser
{
    public static string DisplayVersion(string raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            return "";
        }

        var match = VersionPattern().Match(raw);
        return match.Success ? match.Groups["v"].Value : raw.Trim();
    }

    public static int Major(string raw)
    {
        var display = DisplayVersion(raw);
        if (string.IsNullOrWhiteSpace(display))
        {
            return 0;
        }

        var parts = display.Split(['.', '_', '-', '+'], StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length == 0 || !int.TryParse(parts[0], out var first))
        {
            return 0;
        }

        if (first == 1 && parts.Length > 1 && int.TryParse(parts[1], out var second))
        {
            return second;
        }

        return first;
    }

    [GeneratedRegex("version\\s+\"(?<v>[^\"]+)\"", RegexOptions.IgnoreCase)]
    private static partial Regex VersionPattern();
}
