using System.Diagnostics;
using System.IO;

namespace DecompDiff.App.Services;

public static class ExplorerOpener
{
    public static Func<string, bool>? Launch { get; set; }

    public static bool TryOpen(string? folder)
    {
        if (!TryNormalize(folder, out var full))
        {
            return false;
        }

        try
        {
            if (Launch is not null)
            {
                return Launch(full);
            }

            var start = new ProcessStartInfo
            {
                FileName = "explorer.exe",
                UseShellExecute = false
            };
            start.ArgumentList.Add(full);
            Process.Start(start);
            return true;
        }
        catch
        {
            return false;
        }
    }

    public static bool TryNormalize(string? folder, out string full)
    {
        full = "";
        if (string.IsNullOrWhiteSpace(folder))
        {
            return false;
        }

        try
        {
            full = Path.GetFullPath(folder);
        }
        catch
        {
            return false;
        }

        if (full.IndexOfAny(['"', '\r', '\n']) >= 0 || !Directory.Exists(full))
        {
            return false;
        }

        return true;
    }
}
