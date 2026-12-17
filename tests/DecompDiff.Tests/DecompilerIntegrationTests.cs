using DecompDiff.Core.Services;
using DecompDiff.Decompiler;
using DecompDiff.Diff;
using DecompDiff.Tests.Support;

namespace DecompDiff.Tests;

[Collection(JavaProcessCollection.Name)]
public class DecompilerIntegrationTests
{
    private static string JavaPath => JavaLocator.Resolve(null);

    [Fact]
    public async Task Cfr_runtime_is_available_on_this_machine()
    {
        var engine = CreateCfr();
        var check = await engine.CheckRuntimeAsync(CancellationToken.None);
        Assert.True(check.CanRun, check.Message);
        Assert.Equal("0.152", check.EngineVersion);
        Assert.True(check.JavaMajor >= 8, check.JavaVersion);
    }

    [Fact]
    public async Task Decompile_same_class_twice_is_identical_and_preserves_the_original()
    {
        var classFile = Compile("v1");
        var before = Sha256Hasher.Compute(classFile);
        var directoryListing = Directory.GetFiles(Path.GetDirectoryName(classFile)!, "*", SearchOption.AllDirectories);
        var engine = CreateCfr();
        var first = await engine.DecompileAsync(classFile, null, CancellationToken.None);
        var second = await engine.DecompileAsync(classFile, null, CancellationToken.None);
        Assert.True(first.Success, first.ErrorMessage);
        Assert.True(second.Success, second.ErrorMessage);
        Assert.Contains("totalPrice", first.Source);
        Assert.Contains("KRW", first.Source);
        Assert.True(first.OriginalUnchanged);
        Assert.Equal(before, Sha256Hasher.Compute(classFile));
        Assert.Equal(directoryListing.OrderBy(path => path), Directory.GetFiles(Path.GetDirectoryName(classFile)!, "*", SearchOption.AllDirectories).OrderBy(path => path));

        var diff = new DiffService().Compare(first.Source, second.Source, new Core.Models.ComparisonOptions());
        Assert.True(diff.AreIdentical);
    }

    [Fact]
    public async Task Method_addition_deletion_logic_and_field_changes_are_visible()
    {
        var baseline = await Decompile("v1");
        var added = await Decompile("v2");
        var removed = await Decompile("v3");
        var logic = await Decompile("v4");
        var fields = await Decompile("v5");
        var options = new Core.Models.ComparisonOptions();
        var service = new DiffService();

        var addDiff = service.Compare(baseline, added, options);
        Assert.Contains(addDiff.Rows, row => row.Kind == Core.Models.DiffChangeKind.Added && row.RightText.Contains("discountedPrice", StringComparison.Ordinal));

        var deleteDiff = service.Compare(baseline, removed, options);
        Assert.Contains(deleteDiff.Rows, row => row.Kind == Core.Models.DiffChangeKind.Deleted && row.LeftText.Contains("label", StringComparison.Ordinal));

        var logicDiff = service.Compare(baseline, logic, options);
        Assert.False(logicDiff.AreIdentical);
        Assert.Contains("tax", logic);
        Assert.Contains(logicDiff.Rows, row => row.CountsAsChange && (row.LeftText.Contains("totalPrice", StringComparison.Ordinal) || row.RightText.Contains("tax", StringComparison.Ordinal) || row.LeftText.Contains("unitPrice", StringComparison.Ordinal)));

        var fieldDiff = service.Compare(baseline, fields, options);
        Assert.False(fieldDiff.AreIdentical);
        Assert.Contains("USD", fields);
        Assert.Contains("MAX_ITEMS = 20", fields);
        Assert.Contains(fieldDiff.Rows, row => row.CountsAsChange && (row.RightText.Contains("USD", StringComparison.Ordinal) || row.LeftText.Contains("KRW", StringComparison.Ordinal)));
    }

    [Fact]
    public async Task Korean_string_literal_survives_decompilation()
    {
        var source = JavaCompiler.CompileFile(RepoPaths.Fixture("korean", "Greeting.java"), TempDirectory());
        var before = Sha256Hasher.Compute(source);
        var outcome = await CreateCfr().DecompileAsync(source, null, CancellationToken.None);
        Assert.True(outcome.Success, outcome.ErrorMessage);
        Assert.Contains("안녕하세요", outcome.Source);
        Assert.Equal(before, Sha256Hasher.Compute(source));
    }

    [Fact]
    public async Task Truncated_class_is_rejected_by_the_engine()
    {
        var path = Path.Combine(TempDirectory(), "Broken.class");
        File.WriteAllBytes(path, [0xCA, 0xFE, 0xBA, 0xBE, 0, 0, 0, 51]);
        var before = Sha256Hasher.Compute(path);
        var outcome = await CreateCfr().DecompileAsync(path, null, CancellationToken.None);
        Assert.False(outcome.Success);
        Assert.Contains("실패", outcome.ErrorMessage);
        Assert.Equal(before, Sha256Hasher.Compute(path));
        Assert.True(outcome.OriginalUnchanged);
    }

    [Fact]
    public async Task Missing_engine_jar_is_reported()
    {
        var engine = new CfrDecompiler(new Core.Models.DecompilerSettings
        {
            JavaPath = JavaPath,
            CfrJarPath = Path.Combine(Path.GetTempPath(), "DecompDiffMissing", "cfr.jar")
        }, new ProcessExecutor(), NullWorkLogger.Instance);
        var check = await engine.CheckRuntimeAsync(CancellationToken.None);
        Assert.False(check.CanRun);
        Assert.True(check.JavaFound);
        Assert.False(check.EngineFound);
        Assert.Contains("찾지 못했", check.Message);
    }

    [Fact]
    public async Task Missing_java_runtime_is_reported()
    {
        var engine = new CfrDecompiler(new Core.Models.DecompilerSettings
        {
            JavaPath = Path.Combine(Path.GetTempPath(), "DecompDiffMissing", "java.exe"),
            CfrJarPath = RepoPaths.CfrJar
        }, new ProcessExecutor(), NullWorkLogger.Instance);
        var check = await engine.CheckRuntimeAsync(CancellationToken.None);
        Assert.False(check.CanRun);
        Assert.False(check.JavaFound);
        Assert.Contains("Java", check.Message);
    }

    [Fact]
    public async Task Vineflower_refuses_java_8_and_the_jar_cannot_start()
    {
        var engine = new VineflowerDecompiler(new Core.Models.DecompilerSettings
        {
            JavaPath = JavaPath,
            VineflowerJarPath = RepoPaths.VineflowerJar
        }, new ProcessExecutor(), NullWorkLogger.Instance);
        var check = await engine.CheckRuntimeAsync(CancellationToken.None);
        if (check.JavaMajor < 17)
        {
            Assert.False(check.CanRun);
            Assert.Contains("17", check.Message);
            var launch = await new ProcessExecutor().ExecuteAsync(new ProcessRequest
            {
                FileName = JavaPath,
                Arguments = ["-jar", RepoPaths.VineflowerJar],
                WorkingDirectory = Path.GetTempPath(),
                Timeout = TimeSpan.FromSeconds(20)
            }, CancellationToken.None);
            Assert.Contains("UnsupportedClassVersionError", launch.StandardError + launch.StandardOutput);
        }
        else
        {
            Assert.True(check.CanRun, check.Message);
        }

        var java8 = @"C:\eGovFrame-3.5.1\bin\zulu8.31.0.1-jdk8.0.181\bin\java.exe";
        if (!File.Exists(java8))
        {
            return;
        }

        var java8Engine = new VineflowerDecompiler(new Core.Models.DecompilerSettings
        {
            JavaPath = java8,
            VineflowerJarPath = RepoPaths.VineflowerJar
        }, new ProcessExecutor(), NullWorkLogger.Instance);
        var java8Check = await java8Engine.CheckRuntimeAsync(CancellationToken.None);
        Assert.False(java8Check.CanRun);
        Assert.Equal(8, java8Check.JavaMajor);
    }

    private static CfrDecompiler CreateCfr() => new(
        new Core.Models.DecompilerSettings
        {
            JavaPath = JavaPath,
            CfrJarPath = RepoPaths.CfrJar,
            TimeoutSeconds = 60
        },
        new ProcessExecutor(),
        NullWorkLogger.Instance);

    private static async Task<string> Decompile(string folder)
    {
        var classFile = Compile(folder);
        var outcome = await CreateCfr().DecompileAsync(classFile, null, CancellationToken.None);
        Assert.True(outcome.Success, outcome.ErrorMessage);
        Assert.True(outcome.OriginalUnchanged);
        return outcome.Source;
    }

    private static string Compile(string folder)
    {
        var java = RepoPaths.Fixture(folder, "OrderService.java");
        return JavaCompiler.CompileFile(java, TempDirectory());
    }

    private static string TempDirectory()
    {
        var path = Path.Combine(Path.GetTempPath(), "DecompDiffTests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(path);
        return path;
    }
}

[CollectionDefinition(JavaProcessCollection.Name, DisableParallelization = true)]
public sealed class JavaProcessCollection
{
    public const string Name = "JavaProcess";
}
