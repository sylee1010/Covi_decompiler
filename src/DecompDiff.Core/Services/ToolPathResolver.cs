namespace DecompDiff.Core.Services;

public static class ToolPathResolver
{
    public static string? Find(params string[] parts)
    {
        var relative = Path.Combine(parts);
        foreach (var start in StartDirectories())
        {
            var directory = new DirectoryInfo(start);
            for (var depth = 0; depth < 10 && directory is not null; depth++)
            {
                var candidate = Path.Combine(directory.FullName, relative);
                if (File.Exists(candidate))
                {
                    return Path.GetFullPath(candidate);
                }

                directory = directory.Parent;
            }
        }

        var bundled = Path.Combine(PortablePaths.BundleDirectory, relative);
        return File.Exists(bundled) ? Path.GetFullPath(bundled) : null;
    }

    private static IEnumerable<string> StartDirectories()
    {
        var processDirectory = Path.GetDirectoryName(Environment.ProcessPath);
        if (!string.IsNullOrWhiteSpace(processDirectory))
        {
            yield return processDirectory;
        }

        if (!string.IsNullOrWhiteSpace(AppContext.BaseDirectory))
        {
            yield return AppContext.BaseDirectory;
        }
    }
}
