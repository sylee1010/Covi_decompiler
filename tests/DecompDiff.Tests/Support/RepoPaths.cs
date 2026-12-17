namespace DecompDiff.Tests.Support;

internal static class RepoPaths
{
    public static string Root()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null)
        {
            if (File.Exists(Path.Combine(directory.FullName, "DecompDiff.sln")))
            {
                return directory.FullName;
            }

            directory = directory.Parent;
        }

        throw new InvalidOperationException("솔루션 루트를 찾지 못했습니다.");
    }

    public static string CfrJar => Path.Combine(Root(), "tools", "decompiler", "cfr-0.152.jar");

    public static string VineflowerJar => Path.Combine(Root(), "tools", "decompiler", "vineflower-1.12.0.jar");

    public static string Fixture(params string[] parts) => Path.Combine(new[] { Root(), "tests", "fixtures", "java" }.Concat(parts).ToArray());
}
