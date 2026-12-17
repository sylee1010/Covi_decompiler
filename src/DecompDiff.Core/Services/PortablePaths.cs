namespace DecompDiff.Core.Services;

public static class PortablePaths
{
    public static string BundleDirectory
    {
        get
        {
            var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            var current = Path.Combine(local, "DecompDiff", "runtime-bundle");
            if (HasJava(current))
            {
                return current;
            }

            var legacy = Path.Combine(local, "JavaClassDiff", "runtime-bundle");
            if (!HasJava(legacy))
            {
                return current;
            }

            try
            {
                Directory.CreateDirectory(Path.Combine(local, "DecompDiff"));
                Directory.Move(legacy, current);
                return current;
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                return legacy;
            }
        }
    }

    private static bool HasJava(string root)
    {
        var name = OperatingSystem.IsWindows() ? "java.exe" : "java";
        return File.Exists(Path.Combine(root, "runtime", "bin", name));
    }
}
