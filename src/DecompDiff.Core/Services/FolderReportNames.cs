namespace DecompDiff.Core.Services;

public static class FolderReportNames
{
    public const string FallbackFileName = "DiffReport.html";

    private static readonly HashSet<string> Reserved = new(StringComparer.OrdinalIgnoreCase)
    {
        "CON", "PRN", "AUX", "NUL",
        "COM1", "COM2", "COM3", "COM4", "COM5", "COM6", "COM7", "COM8", "COM9",
        "LPT1", "LPT2", "LPT3", "LPT4", "LPT5", "LPT6", "LPT7", "LPT8", "LPT9"
    };

    public static string Suggest(string? folderPath)
    {
        var leaf = Leaf(folderPath);
        var stem = string.IsNullOrWhiteSpace(leaf) ? "DiffReport" : Sanitize(leaf) + "_DiffReport";
        return EnsureHtml(stem);
    }

    public static string NormalizeUserFileName(string? name)
    {
        var text = (name ?? "").Trim();
        if (text.EndsWith(".html", StringComparison.OrdinalIgnoreCase))
        {
            text = text[..^5].Trim();
        }

        text = Sanitize(text);
        if (string.IsNullOrWhiteSpace(text))
        {
            return FallbackFileName;
        }

        return EnsureHtml(text);
    }

    private static string EnsureHtml(string stem)
    {
        var text = stem.Trim();
        if (Reserved.Contains(text))
        {
            text += "_";
        }

        if (text.EndsWith(".html", StringComparison.OrdinalIgnoreCase))
        {
            return text;
        }

        return text + ".html";
    }

    private static string Leaf(string? folderPath)
    {
        if (string.IsNullOrWhiteSpace(folderPath))
        {
            return "";
        }

        var text = folderPath.Trim().TrimEnd('\\', '/');
        if (text.Length == 2 && text[1] == ':')
        {
            return "";
        }

        return Path.GetFileName(text);
    }

    private static string Sanitize(string value)
    {
        var invalid = Path.GetInvalidFileNameChars();
        var buffer = new char[value.Length];
        for (var index = 0; index < value.Length; index++)
        {
            var character = value[index];
            buffer[index] = invalid.Contains(character) ? '_' : character;
        }

        return new string(buffer).Trim().TrimEnd('.', ' ');
    }
}
