using System.IO;
using System.IO.Compression;
using System.Reflection;
using DecompDiff.Core.Services;

namespace DecompDiff.App.Services;

internal static class PortableBundleExtractor
{
    public const string JreResource = "DecompDiff.App.Bundle.jre.zip";

    private static readonly (string Resource, string Relative)[] Files =
    [
        ("DecompDiff.App.Bundle.cfr-0.152.jar", "tools/decompiler/cfr-0.152.jar"),
        ("DecompDiff.App.Bundle.vineflower-1.12.0.jar", "tools/decompiler/vineflower-1.12.0.jar"),
        ("DecompDiff.App.Bundle.CFR-LICENSE.txt", "LICENSES/CFR-LICENSE.txt"),
        ("DecompDiff.App.Bundle.APACHE-2.0.txt", "LICENSES/APACHE-2.0.txt"),
        ("DecompDiff.App.Bundle.VINEFLOWER-NOTICE.txt", "LICENSES/VINEFLOWER-NOTICE.txt"),
        ("DecompDiff.App.Bundle.JAVA-RUNTIME.txt", "LICENSES/JAVA-RUNTIME.txt")
    ];

    public static bool NeedsExtract()
    {
        using var jre = Open(JreResource);
        if (jre is null)
        {
            return false;
        }

        var root = PortablePaths.BundleDirectory;
        var stampPath = Path.Combine(root, ".stamp");
        var ready = File.Exists(Path.Combine(root, "runtime", "bin", "java.exe"))
            && File.Exists(Path.Combine(root, "tools", "decompiler", "cfr-0.152.jar"))
            && File.Exists(Path.Combine(root, "tools", "decompiler", "vineflower-1.12.0.jar"))
            && File.Exists(stampPath);
        return !ready || File.ReadAllText(stampPath).Trim() != jre.Length.ToString();
    }

    public static void ExtractEmbedded()
    {
        using var jre = Open(JreResource) ?? throw new InvalidOperationException("실행 파일 안에 Java 런타임이 없습니다.");
        var files = new List<(string Relative, Stream Content)>();
        try
        {
            foreach (var (resource, relative) in Files)
            {
                var stream = Open(resource);
                if (stream is null)
                {
                    if (relative.EndsWith(".jar", StringComparison.OrdinalIgnoreCase))
                    {
                        throw new InvalidOperationException("실행 파일 안에 디컴파일 엔진이 없습니다. " + relative);
                    }

                    continue;
                }

                files.Add((relative, stream));
            }

            Extract(PortablePaths.BundleDirectory, jre, files);
        }
        finally
        {
            foreach (var (_, stream) in files)
            {
                stream.Dispose();
            }
        }
    }

    public static void Extract(string bundleDirectory, Stream jreZip, IReadOnlyList<(string Relative, Stream Content)> files)
    {
        var staging = bundleDirectory + ".partial";
        if (Directory.Exists(staging))
        {
            Directory.Delete(staging, true);
        }

        Directory.CreateDirectory(staging);
        var tempZip = Path.Combine(Path.GetTempPath(), "DecompDiff-" + Guid.NewGuid().ToString("N") + ".zip");
        var extract = Path.Combine(Path.GetTempPath(), "DecompDiff-" + Guid.NewGuid().ToString("N"));
        try
        {
            using (var output = File.Create(tempZip))
            {
                jreZip.CopyTo(output);
            }

            ZipFile.ExtractToDirectory(tempZip, extract);
            var javaName = OperatingSystem.IsWindows() ? "java.exe" : "java";
            var java = Directory.EnumerateFiles(extract, javaName, SearchOption.AllDirectories)
                .FirstOrDefault(path => path.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.OrdinalIgnoreCase));
            if (java is null)
            {
                throw new InvalidOperationException("Java 런타임 압축에서 java.exe 를 찾지 못했습니다.");
            }

            var home = Directory.GetParent(java)?.Parent?.FullName
                ?? throw new InvalidOperationException("Java 런타임 폴더를 찾지 못했습니다.");
            CopyDirectory(home, Path.Combine(staging, "runtime"));
            foreach (var (relative, content) in files)
            {
                var target = Path.Combine(staging, relative.Replace('/', Path.DirectorySeparatorChar));
                Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                using var output = File.Create(target);
                content.CopyTo(output);
            }

            File.WriteAllText(Path.Combine(staging, ".stamp"), new FileInfo(tempZip).Length.ToString());
            if (Directory.Exists(bundleDirectory))
            {
                Directory.Delete(bundleDirectory, true);
            }

            Directory.Move(staging, bundleDirectory);
        }
        finally
        {
            if (File.Exists(tempZip))
            {
                File.Delete(tempZip);
            }

            if (Directory.Exists(extract))
            {
                Directory.Delete(extract, true);
            }

            if (Directory.Exists(staging))
            {
                try
                {
                    Directory.Delete(staging, true);
                }
                catch (IOException)
                {
                }
            }
        }
    }

    private static Stream? Open(string name) => Assembly.GetExecutingAssembly().GetManifestResourceStream(name);

    private static void CopyDirectory(string source, string destination)
    {
        Directory.CreateDirectory(destination);
        foreach (var path in Directory.EnumerateFileSystemEntries(source))
        {
            if (IsReparsePoint(path))
            {
                continue;
            }

            var target = Path.Combine(destination, Path.GetFileName(path));
            if (Directory.Exists(path))
            {
                CopyDirectory(path, target);
                continue;
            }

            File.Copy(path, target, true);
        }
    }

    private static bool IsReparsePoint(string path)
    {
        try
        {
            return (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0;
        }
        catch (IOException)
        {
            return true;
        }
    }
}
