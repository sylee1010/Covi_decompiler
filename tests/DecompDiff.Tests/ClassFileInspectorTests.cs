using DecompDiff.Core.Services;

namespace DecompDiff.Tests;

public class ClassFileInspectorTests
{
    private readonly ClassFileInspector _inspector = new();

    [Fact]
    public void Rejects_missing_extension_and_bad_magic()
    {
        var directory = CreateDirectory();
        var textFile = Path.Combine(directory, "Note.txt");
        File.WriteAllText(textFile, "hello");
        var extension = _inspector.Inspect(textFile);
        Assert.False(extension.IsValid);
        Assert.Contains(".class", extension.Error);

        var bad = Path.Combine(directory, "Bad.class");
        File.WriteAllBytes(bad, [1, 2, 3, 4, 5, 6, 7, 8]);
        var magic = _inspector.Inspect(bad);
        Assert.False(magic.IsValid);
        Assert.Contains("CAFEBABE", magic.Error);
    }

    [Fact]
    public void Accepts_class_magic_and_keeps_hash_stable()
    {
        var directory = CreateDirectory();
        var path = Path.Combine(directory, "Ok.class");
        File.WriteAllBytes(path, [0xCA, 0xFE, 0xBA, 0xBE, 0, 0, 0, 52, 1, 2, 3]);
        var first = _inspector.Inspect(path);
        var second = _inspector.Inspect(path);
        Assert.True(first.IsValid);
        Assert.Equal("Ok.class", first.FileName);
        Assert.Equal(first.Sha256, second.Sha256);
        Assert.Equal(11, first.Length);
    }

    [Fact]
    public void Rejects_empty_directory_and_oversized_file()
    {
        var directory = CreateDirectory();
        var empty = Path.Combine(directory, "Empty.class");
        File.WriteAllBytes(empty, []);
        Assert.Contains("비어", _inspector.Inspect(empty).Error);

        var folder = _inspector.Inspect(directory);
        Assert.Contains("폴더", folder.Error);

        var smallLimit = new ClassFileInspector(maxFileSize: 8);
        var path = Path.Combine(directory, "Large.class");
        File.WriteAllBytes(path, [0xCA, 0xFE, 0xBA, 0xBE, 1, 2, 3, 4, 5]);
        Assert.Contains("제한 크기", smallLimit.Inspect(path).Error);
    }

    [Fact]
    public void Reading_a_class_does_not_change_its_hash()
    {
        var directory = CreateDirectory();
        var path = Path.Combine(directory, "Stable.class");
        File.WriteAllBytes(path, [0xCA, 0xFE, 0xBA, 0xBE, 9, 8, 7]);
        var before = Sha256Hasher.Compute(path);
        _ = _inspector.Inspect(path);
        var after = Sha256Hasher.Compute(path);
        Assert.Equal(before, after);
    }

    private static string CreateDirectory()
    {
        var path = Path.Combine(Path.GetTempPath(), "DecompDiffTests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(path);
        return path;
    }
}
