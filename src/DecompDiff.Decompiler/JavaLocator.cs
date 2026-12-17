using System.Diagnostics;
using DecompDiff.Core.Services;

namespace DecompDiff.Decompiler;

public static class JavaLocator
{
    public static string Resolve(string? configured, string? applicationDirectory = null)
    {
        if (configured is not null && IsJavaExecutable(configured))
        {
            return configured.Trim();
        }

        var bundled = FindBundled(applicationDirectory);
        if (bundled is not null)
        {
            return bundled;
        }

        var javaHome = Environment.GetEnvironmentVariable("JAVA_HOME");
        if (!string.IsNullOrWhiteSpace(javaHome))
        {
            var fromHome = Path.Combine(javaHome, "bin", ExecutableName());
            if (File.Exists(fromHome))
            {
                return Path.GetFullPath(fromHome);
            }
        }

        return WhereJava() ?? "java";
    }

    public static string? FindBundled(string? applicationDirectory = null)
    {
        if (!string.IsNullOrWhiteSpace(applicationDirectory))
        {
            return ExistingJava(applicationDirectory);
        }

        foreach (var start in StartDirectories())
        {
            var directory = new DirectoryInfo(start);
            for (var depth = 0; depth < 6 && directory is not null; depth++)
            {
                var found = ExistingJava(directory.FullName);
                if (found is not null)
                {
                    return found;
                }

                directory = directory.Parent;
            }
        }

        return ExistingJava(PortablePaths.BundleDirectory);
    }

    public static string ExpectedBundledPath(string? applicationDirectory = null)
    {
        var extracted = ExistingJava(PortablePaths.BundleDirectory);
        if (extracted is not null)
        {
            return extracted;
        }

        var root = applicationDirectory;
        if (string.IsNullOrWhiteSpace(root))
        {
            root = Path.GetDirectoryName(Environment.ProcessPath) ?? AppContext.BaseDirectory;
        }

        return Path.Combine(root, "runtime", "bin", ExecutableName());
    }

    private static string? ExistingJava(string root)
    {
        var candidate = Path.Combine(root, "runtime", "bin", ExecutableName());
        return File.Exists(candidate) ? Path.GetFullPath(candidate) : null;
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

    public static bool IsJavaExecutable(string? path)
    {
        if (string.IsNullOrWhiteSpace(path) || path.IndexOfAny(['"', '\r', '\n']) >= 0)
        {
            return false;
        }

        string name;
        try
        {
            name = Path.GetFileName(path.Trim());
        }
        catch
        {
            return false;
        }

        return name.Equals(ExecutableName(), StringComparison.OrdinalIgnoreCase);
    }

    private static string ExecutableName() => OperatingSystem.IsWindows() ? "java.exe" : "java";

    private static string? WhereJava()
    {
        try
        {
            var startInfo = new ProcessStartInfo
            {
                FileName = OperatingSystem.IsWindows() ? "where.exe" : "which",
                Arguments = "java",
                RedirectStandardOutput = true,
                UseShellExecute = false,
                CreateNoWindow = true
            };
            using var process = Process.Start(startInfo);
            if (process is null)
            {
                return null;
            }

            var output = process.StandardOutput.ReadToEnd();
            process.WaitForExit(3000);
            return output
                .Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries)
                .Select(line => line.Trim())
                .FirstOrDefault(IsJavaExecutable);
        }
        catch
        {
            return null;
        }
    }
}
