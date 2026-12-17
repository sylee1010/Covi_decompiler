using DecompDiff.Core.Models;
using DecompDiff.Core.Services;
using DecompDiff.Diff;

namespace DecompDiff.Tests;

public class ReportWriterTests
{
    [Fact]
    public void Export_writes_java_sources_and_reports_without_touching_class_files()
    {
        var directory = Path.Combine(Path.GetTempPath(), "DecompDiffTests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        var classPath = Path.Combine(directory, "OrderService.class");
        File.WriteAllBytes(classPath, [0xCA, 0xFE, 0xBA, 0xBE, 1, 2, 3, 4]);
        var before = Sha256Hasher.Compute(classPath);

        var diff = new DiffService().Compare("keep\nold\n", "keep\nfresh\n", new ComparisonOptions());
        var request = new ComparisonExportRequest
        {
            FileA = new ClassFileInspection { IsValid = true, FileName = "OrderService.class", FullPath = classPath, Sha256 = before, Length = 8 },
            FileB = new ClassFileInspection { IsValid = true, FileName = "OrderService.class", FullPath = classPath, Sha256 = before, Length = 8 },
            OutcomeA = new DecompileOutcome { Success = true, Source = "class A {\nvoid old() {}\n}\n", EngineName = "CFR", EngineVersion = "0.152", JavaVersion = "1.8.0_181", OriginalUnchanged = true, Sha256Before = before, Sha256After = before },
            OutcomeB = new DecompileOutcome { Success = true, Source = "class A {\nvoid fresh() {}\n}\n", EngineName = "CFR", EngineVersion = "0.152", JavaVersion = "1.8.0_181", OriginalUnchanged = true, Sha256Before = before, Sha256After = before },
            Diff = diff,
            ComparisonCompleted = true,
            ExecutedAt = new DateTimeOffset(2026, 10, 14, 16, 40, 0, TimeSpan.FromHours(9))
        };

        var writer = new ComparisonReportWriter();
        var folder = Path.Combine(directory, "out");
        Directory.CreateDirectory(folder);
        var result = writer.Export(folder, request);

        Assert.True(result.Success, result.ErrorMessage);
        Assert.True(File.Exists(Path.Combine(folder, "A-OrderService.decompiled.java")));
        Assert.True(File.Exists(Path.Combine(folder, "B-OrderService.decompiled.java")));
        var html = File.ReadAllText(Path.Combine(folder, "comparison-report.html"));
        var markdown = File.ReadAllText(Path.Combine(folder, "comparison-report.md"));
        var text = File.ReadAllText(Path.Combine(folder, "comparison-report.txt"));
        Assert.Contains("CFR 0.152", html);
        Assert.Contains("2026-10-14", html);
        Assert.Contains(".kw{color:#0000FF}", html);
        Assert.Contains("class=\"id\">old</span>", html);
        Assert.Contains("추가", markdown);
        Assert.Contains("작업 일시", markdown);
        Assert.Contains("-old", text);
        Assert.Contains("+fresh", text);
        Assert.Equal(before, Sha256Hasher.Compute(classPath));
    }

    [Fact]
    public void Settings_file_round_trips_engine_name()
    {
        var path = Path.Combine(Path.GetTempPath(), "DecompDiffTests", Guid.NewGuid().ToString("N") + ".json");
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, """{"engine":"vineflower","timeoutSeconds":30}""");
        var settings = DecompilerSettingsStore.Load(path, applyEnvironment: false);
        Assert.Equal("vineflower", settings.Engine);
        Assert.Equal(30, settings.TimeoutSeconds);
        Assert.False(settings.AllowWindowResize);
    }

    [Fact]
    public void Settings_save_round_trips_window_resize_flag()
    {
        var path = Path.Combine(Path.GetTempPath(), "DecompDiffTests", Guid.NewGuid().ToString("N") + ".json");
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var settings = new DecompilerSettings
        {
            Engine = "cfr",
            TimeoutSeconds = 45,
            AllowWindowResize = true
        };

        DecompilerSettingsStore.Save(settings, path);
        var loaded = DecompilerSettingsStore.Load(path, applyEnvironment: false);

        Assert.Equal("cfr", loaded.Engine);
        Assert.Equal(45, loaded.TimeoutSeconds);
        Assert.True(loaded.AllowWindowResize);
    }
}
