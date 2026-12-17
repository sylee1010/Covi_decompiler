using DecompDiff.Decompiler;

namespace DecompDiff.Tests;

public class JavaLocatorTests
{
    [Fact]
    public void Bundled_runtime_next_to_the_application_is_selected()
    {
        var root = Path.Combine(Path.GetTempPath(), "DecompDiffTests", Guid.NewGuid().ToString("N"));
        var java = Path.Combine(root, "runtime", "bin", "java.exe");
        Directory.CreateDirectory(Path.GetDirectoryName(java)!);
        File.WriteAllBytes(java, [0x4D, 0x5A]);

        var resolved = JavaLocator.Resolve(null, root);

        Assert.Equal(Path.GetFullPath(java), resolved);
    }

    [Fact]
    public void Explicit_java_path_is_kept_when_the_file_is_missing()
    {
        var configured = Path.Combine(Path.GetTempPath(), "DecompDiffMissing", "java.exe");
        var root = Path.Combine(Path.GetTempPath(), "DecompDiffTests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.Combine(root, "runtime", "bin"));
        File.WriteAllBytes(Path.Combine(root, "runtime", "bin", "java.exe"), [0x4D, 0x5A]);

        var resolved = JavaLocator.Resolve(configured, root);

        Assert.Equal(configured, resolved);
    }

    [Fact]
    public void Configured_path_is_ignored_unless_it_is_java()
    {
        var root = Path.Combine(Path.GetTempPath(), "DecompDiffTests", Guid.NewGuid().ToString("N"));
        var java = Path.Combine(root, "runtime", "bin", "java.exe");
        var other = Path.Combine(root, "cmd.exe");
        Directory.CreateDirectory(Path.GetDirectoryName(java)!);
        File.WriteAllBytes(java, [0x4D, 0x5A]);
        File.WriteAllBytes(other, [0x4D, 0x5A]);

        var resolved = JavaLocator.Resolve(other, root);

        Assert.Equal(Path.GetFullPath(java), resolved);
        Assert.False(JavaLocator.IsJavaExecutable(other));
    }
}
