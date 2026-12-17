using System.IO.Compression;
using DecompDiff.App.Services;

namespace DecompDiff.Tests;

public class PortableBundleTests
{
    [Fact]
    public void Runtime_zip_expands_to_java_beside_the_bundle()
    {
        var root = Path.Combine(Path.GetTempPath(), "DecompDiffTests", Guid.NewGuid().ToString("N"));
        try
        {
            var home = Path.Combine(root, "jdk", "bin");
            Directory.CreateDirectory(home);
            File.WriteAllBytes(Path.Combine(home, "java.exe"), [0x4D, 0x5A]);
            var zip = Path.Combine(root, "jre.zip");
            ZipFile.CreateFromDirectory(Path.Combine(root, "jdk"), zip);
            var bundle = Path.Combine(root, "bundle");
            var note = new MemoryStream("temurin"u8.ToArray());
            using (var stream = File.OpenRead(zip))
            {
                PortableBundleExtractor.Extract(bundle, stream, [("LICENSES/JAVA-RUNTIME.txt", note)]);
            }

            Assert.True(File.Exists(Path.Combine(bundle, "runtime", "bin", "java.exe")));
            Assert.Equal("temurin", File.ReadAllText(Path.Combine(bundle, "LICENSES", "JAVA-RUNTIME.txt")));
            Assert.True(File.Exists(Path.Combine(bundle, ".stamp")));
        }
        finally
        {
            if (Directory.Exists(root))
            {
                Directory.Delete(root, true);
            }
        }
    }
}
