using DecompDiff.App.ViewModels;
using DecompDiff.Core.Models;
using DecompDiff.Core.Services;
using DecompDiff.Diff;
using DecompDiff.Tests.Support;

namespace DecompDiff.Tests;

public class MainViewModelTests
{
    [Fact]
    public void Rejects_a_non_class_file_and_warns_when_the_same_file_is_selected()
    {
        var (viewModel, _, _, _) = Create();
        Assert.Equal("1.0.2", viewModel.AppVersion);
        var directory = TempDirectory();
        var text = Path.Combine(directory, "Note.txt");
        File.WriteAllText(text, "nope");
        viewModel.SetFileA(text);
        Assert.Equal(BannerLevel.Error, viewModel.BannerLevel);
        Assert.Contains(".class", viewModel.FileA.Status);

        var classFile = WriteClass(directory, "Same.class");
        viewModel.SetFileA(classFile);
        viewModel.SetFileB(classFile);
        Assert.Equal(BannerLevel.Warning, viewModel.BannerLevel);
        Assert.Contains("같은 파일", viewModel.BannerText);
    }

    [Fact]
    public async Task Decompile_one_file_keeps_the_earlier_comparison()
    {
        var (viewModel, engine, _, _) = Create();
        var directory = TempDirectory();
        viewModel.SetFileA(WriteClass(directory, "A.class"));
        viewModel.SetFileB(WriteClass(directory, "B.class"));
        engine.Handler = (path, _) => Task.FromResult(Success(path.EndsWith("A.class", StringComparison.OrdinalIgnoreCase) ? "left-a\n" : "right-b\n"));
        await viewModel.DecompileCommand.ExecuteAsync(null);
        Assert.True(viewModel.ComparisonCompleted);
        var summary = viewModel.DiffSummary;

        viewModel.SelectDecompileModeCommand.Execute(null);
        engine.Handler = (_, _) => Task.FromResult(Success("solo source\n"));
        await viewModel.DecompileCommand.ExecuteAsync(null);
        Assert.Contains(viewModel.Rows, row => row.LeftText.Contains("solo source", StringComparison.Ordinal));
        Assert.Equal("디컴파일 결과", viewModel.DiffSummary);

        viewModel.SelectSingleModeCommand.Execute(null);
        Assert.Equal(summary, viewModel.DiffSummary);
        Assert.Contains(viewModel.Rows, row => row.LeftText.Contains("left-a", StringComparison.Ordinal));

        viewModel.SelectDecompileModeCommand.Execute(null);
        Assert.Equal("디컴파일 결과", viewModel.DiffSummary);
        Assert.Contains(viewModel.Rows, row => row.LeftText.Contains("solo source", StringComparison.Ordinal));
        Assert.DoesNotContain(viewModel.Rows, row => row.RightText.Contains("right-b", StringComparison.Ordinal));
    }

    [Fact]
    public async Task F12_jumps_to_the_selected_method_and_selection_can_be_copied()
    {
        var (viewModel, engine, _, clipboard) = Create();
        viewModel.SelectDecompileModeCommand.Execute(null);
        var directory = TempDirectory();
        viewModel.SetFileA(WriteClass(directory, "A.class"));
        engine.Handler = (_, _) => Task.FromResult(Success("""
            public class Sample {
                public void save() {
                }
                public void run() {
                    save();
                }
            }
            """));
        await viewModel.DecompileCommand.ExecuteAsync(null);
        viewModel.GoToSelectedMethod();
        Assert.Contains("커서", viewModel.BannerText);

        var call = -1;
        for (var index = 0; index < viewModel.Rows.Count; index++)
        {
            if (viewModel.Rows[index].LeftText.Contains("save();", StringComparison.Ordinal))
            {
                call = index;
            }
        }

        Assert.True(call > 0);
        var line = viewModel.Rows[call].LeftText;
        var column = line.IndexOf("save", StringComparison.Ordinal);
        viewModel.SetCodeCaret(right: false, call, column + 1, extend: false);
        viewModel.GoToSelectedMethod();
        var definition = viewModel.ScrollIndex;
        Assert.Contains("void save()", viewModel.Rows[definition].LeftText, StringComparison.Ordinal);
        Assert.Equal("save", viewModel.Rows[definition].LeftText.Substring(viewModel.Rows[definition].LeftSelectionStart, viewModel.Rows[definition].LeftSelectionLength));
        Assert.Contains(viewModel.LeftMethodNames, name => name == "save");

        viewModel.SetCodeCaret(right: false, call, 0, extend: false);
        viewModel.SetCodeCaret(right: false, call, line.Length, extend: true);
        viewModel.GoToSelectedMethod();
        Assert.Equal(definition, viewModel.ScrollIndex);

        viewModel.SetCodeCaret(right: false, call, column, extend: false);
        viewModel.SetCodeCaret(right: false, call, column + 4, extend: true);
        Assert.True(viewModel.TryCopyCodeSelection());
        Assert.Equal("save", clipboard.Text);

        viewModel.SetCodeCaret(right: false, definition, 0, extend: false);
        viewModel.SetCodeCaret(right: false, definition + 1, 0, extend: true);
        Assert.True(viewModel.TryCopyCodeSelection());
        Assert.Equal(viewModel.Rows[definition].LeftText + "\n", clipboard.Text);
    }

    [Fact]
    public async Task F12_opens_the_matching_definition_and_can_return()
    {
        var (viewModel, engine, _, _) = Create();
        viewModel.SelectDecompileModeCommand.Execute(null);
        var directory = TempDirectory();
        viewModel.SetFileA(WriteClass(directory, "A.class"));
        engine.Handler = (_, _) => Task.FromResult(Success("""
            public class Sample {
                private int count;
                public void save() {
                }
                public void save(boolean flag) {
                    int count = 1;
                    count = count + 1;
                    save(true);
                }
            }
            """));
        await viewModel.DecompileCommand.ExecuteAsync(null);

        var call = RowContaining(viewModel, "save(true)");
        var callColumn = viewModel.Rows[call].LeftText.IndexOf("save", StringComparison.Ordinal);
        viewModel.SetCodeCaret(right: false, call, callColumn + 1, extend: false);
        viewModel.GoToSelectedMethod();
        var definition = viewModel.ScrollIndex;
        Assert.Contains("boolean", viewModel.Rows[definition].LeftText, StringComparison.Ordinal);
        viewModel.GoToSelectedMethod();
        Assert.Equal(definition, viewModel.ScrollIndex);

        viewModel.NavigateCode(backward: true);
        Assert.Equal(call, viewModel.ScrollIndex);
        viewModel.NavigateCode(backward: false);
        Assert.Equal(definition, viewModel.ScrollIndex);

        var use = RowContaining(viewModel, "count = count");
        var useColumn = viewModel.Rows[use].LeftText.IndexOf("count", StringComparison.Ordinal);
        viewModel.SetCodeCaret(right: false, use, useColumn + 1, extend: false);
        viewModel.GoToSelectedMethod();
        Assert.Contains("int count = 1", viewModel.Rows[viewModel.ScrollIndex].LeftText, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Ctrl_F_searches_the_selected_text()
    {
        var (viewModel, engine, _, _) = Create();
        viewModel.SelectDecompileModeCommand.Execute(null);
        var directory = TempDirectory();
        viewModel.SetFileA(WriteClass(directory, "A.class"));
        engine.Handler = (_, _) => Task.FromResult(Success("""
            public class Sample {
                public void save() {
                    save();
                    save();
                }
            }
            """));
        await viewModel.DecompileCommand.ExecuteAsync(null);
        Assert.True(viewModel.RowHeight < viewModel.Zoom + 8);

        var row = -1;
        for (var index = 0; index < viewModel.Rows.Count; index++)
        {
            if (viewModel.Rows[index].LeftText.Contains("save();", StringComparison.Ordinal))
            {
                row = index;
                break;
            }
        }

        Assert.True(row > 0);
        var column = viewModel.Rows[row].LeftText.IndexOf("save", StringComparison.Ordinal);
        viewModel.SelectWord(right: false, row, column);
        viewModel.BeginCodeFind();
        Assert.True(viewModel.CodeFindOpen);
        Assert.Equal("save", viewModel.CodeFindText);
        viewModel.FindCode(forward: true);
        Assert.NotEqual(row, viewModel.ScrollIndex);
        Assert.Contains("save", viewModel.Rows[viewModel.ScrollIndex].LeftText, StringComparison.Ordinal);
        Assert.Contains("/", viewModel.CodeFindStatus);
        viewModel.FindCode(forward: false);
        Assert.Equal(row, viewModel.ScrollIndex);
        Assert.Equal(column, viewModel.Rows[row].LeftSelectionStart);
        Assert.Equal(3, viewModel.Rows.Sum(item => item.LeftFindCount));
    }

    [Fact]
    public async Task Find_shows_a_popup_when_nothing_matches_and_mode_change_clears_it()
    {
        var (viewModel, engine, dialogs, _) = Create();
        viewModel.SelectDecompileModeCommand.Execute(null);
        var directory = TempDirectory();
        viewModel.SetFileA(WriteClass(directory, "A.class"));
        engine.Handler = (_, _) => Task.FromResult(Success("""
            public class Sample {
                public void save() {
                    save();
                }
            }
            """));
        await viewModel.DecompileCommand.ExecuteAsync(null);
        viewModel.CodeFindText = "없는문자";
        viewModel.FindCode(forward: true);
        Assert.Contains("일치하는 파일 없습니다.", dialogs.Messages);
        Assert.Equal(0, viewModel.Rows.Sum(row => row.LeftFindCount + row.RightFindCount));

        viewModel.CodeFindText = "save";
        viewModel.FindCode(forward: true);
        Assert.Equal(2, viewModel.Rows.Sum(row => row.LeftFindCount));
        viewModel.CloseCodeFind();
        Assert.False(viewModel.CodeFindOpen);
        Assert.Equal(0, viewModel.Rows.Sum(row => row.LeftFindCount + row.RightFindCount));

        viewModel.BeginCodeFind();
        viewModel.CodeFindText = "save";
        viewModel.FindCode(forward: true);
        viewModel.SelectFolderModeCommand.Execute(null);
        Assert.False(viewModel.CodeFindOpen);
        Assert.Equal("", viewModel.CodeFindText);
        Assert.Equal(0, viewModel.Rows.Sum(row => row.LeftFindCount + row.RightFindCount));
    }

    [Fact]
    public async Task Decompile_compares_sources_and_navigates_changes()
    {
        var (viewModel, engine, _, _) = Create();
        var directory = TempDirectory();
        viewModel.SetFileA(WriteClass(directory, "A.class"));
        viewModel.SetFileB(WriteClass(directory, "B.class"));
        engine.Handler = (path, _) =>
        {
            var source = path.EndsWith("A.class", StringComparison.OrdinalIgnoreCase)
                ? "alpha\nbeta\ngamma\n"
                : "alpha\nBETA\ngamma\nextra\n";
            return Task.FromResult(Success(source));
        };

        await viewModel.DecompileCommand.ExecuteAsync(null);

        Assert.True(viewModel.ComparisonCompleted);
        Assert.False(viewModel.AreIdentical);
        Assert.Contains("추가", viewModel.DiffSummary);
        Assert.Equal(0, viewModel.CurrentHunkIndex);
        viewModel.NextDiffCommand.Execute(null);
        Assert.Equal(1, viewModel.CurrentHunkIndex);
        viewModel.PreviousDiffCommand.Execute(null);
        Assert.Equal(0, viewModel.CurrentHunkIndex);
    }

    [Fact]
    public async Task Identical_decompilation_is_reported()
    {
        var (viewModel, engine, _, _) = Create();
        var directory = TempDirectory();
        viewModel.SetFileA(WriteClass(directory, "A.class"));
        viewModel.SetFileB(WriteClass(directory, "B.class"));
        engine.Handler = (_, _) => Task.FromResult(Success("class Same {\n}\n"));
        await viewModel.DecompileCommand.ExecuteAsync(null);
        Assert.True(viewModel.AreIdentical);
        Assert.Contains("동일", viewModel.DiffSummary);
    }

    [Fact]
    public async Task Decompile_failure_is_shown_and_save_still_writes_a_report()
    {
        var (viewModel, engine, dialogs, _) = Create();
        var directory = TempDirectory();
        var classA = WriteClass(directory, "A.class");
        var classB = WriteClass(directory, "B.class");
        var beforeA = Sha256Hasher.Compute(classA);
        viewModel.SetFileA(classA);
        viewModel.SetFileB(classB);
        engine.Handler = (path, _) =>
        {
            if (path.EndsWith("B.class", StringComparison.OrdinalIgnoreCase))
            {
                return Task.FromResult(new DecompileOutcome
                {
                    Success = false,
                    ErrorMessage = "손상된 클래스",
                    OriginalUnchanged = true
                });
            }

            return Task.FromResult(Success("class A {}\n"));
        };

        await viewModel.DecompileCommand.ExecuteAsync(null);
        Assert.Equal(BannerLevel.Error, viewModel.BannerLevel);
        Assert.Contains("파일 B", viewModel.BannerText);

        var output = Path.Combine(directory, "out");
        Directory.CreateDirectory(output);
        dialogs.NextFolder = output;
        viewModel.SaveCommand.Execute(null);
        Assert.True(File.Exists(Path.Combine(output, "comparison-report.md")));
        Assert.Contains("실패", File.ReadAllText(Path.Combine(output, "comparison-report.md")));
        Assert.Equal(beforeA, Sha256Hasher.Compute(classA));
    }

    [Fact]
    public async Task Cancel_stops_decompilation()
    {
        var (viewModel, engine, _, _) = Create();
        var directory = TempDirectory();
        viewModel.SetFileA(WriteClass(directory, "A.class"));
        viewModel.SetFileB(WriteClass(directory, "B.class"));
        engine.Handler = async (_, token) =>
        {
            engine.Started.TrySetResult(true);
            try
            {
                await Task.Delay(Timeout.Infinite, token);
            }
            catch (OperationCanceledException)
            {
                return new DecompileOutcome { Cancelled = true, ErrorMessage = "취소", OriginalUnchanged = true };
            }

            return Success("class A {}\n");
        };

        var running = viewModel.DecompileCommand.ExecuteAsync(null);
        await engine.Started.Task.WaitAsync(TimeSpan.FromSeconds(5));
        viewModel.CancelCommand.Execute(null);
        await running.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Equal(BannerLevel.Warning, viewModel.BannerLevel);
        Assert.Contains("취소", viewModel.BannerText);
    }

    [Fact]
    public async Task Missing_engine_is_reported_on_startup()
    {
        var (viewModel, engine, _, _) = Create();
        engine.Runtime = new RuntimeCheckResult
        {
            CanRun = false,
            JavaFound = true,
            EngineFound = false,
            Message = "CFR 디컴파일 엔진을 찾지 못했습니다."
        };
        await viewModel.InitializeAsync();
        Assert.Equal(BannerLevel.Error, viewModel.BannerLevel);
        Assert.Contains("찾지 못했", viewModel.EnvironmentText);
    }

    [Fact]
    public async Task Copy_requires_a_successful_source()
    {
        var (viewModel, engine, _, clipboard) = Create();
        var directory = TempDirectory();
        viewModel.SetFileA(WriteClass(directory, "A.class"));
        viewModel.SetFileB(WriteClass(directory, "B.class"));
        engine.Handler = (_, _) => Task.FromResult(Success("class Copied {}\n"));
        await viewModel.DecompileCommand.ExecuteAsync(null);
        viewModel.CopySourceCommand.Execute("A");
        Assert.Contains("Copied", clipboard.Text);
    }

    private static (MainViewModel ViewModel, FakeEngine Engine, FakeDialogs Dialogs, FakeClipboard Clipboard) Create()
    {
        var engine = new FakeEngine();
        var dialogs = new FakeDialogs();
        var clipboard = new FakeClipboard();
        var viewModel = new MainViewModel(engine, new DiffService(), new ClassFileInspector(), new ComparisonReportWriter(), dialogs, clipboard);
        viewModel.SelectSingleModeCommand.Execute(null);
        return (viewModel, engine, dialogs, clipboard);
    }

    private static DecompileOutcome Success(string source) => new()
    {
        Success = true,
        Source = source,
        EngineName = "CFR",
        EngineVersion = "0.152",
        OriginalUnchanged = true,
        Sha256Before = "AA",
        Sha256After = "AA"
    };

    private static string TempDirectory()
    {
        var path = Path.Combine(Path.GetTempPath(), "DecompDiffTests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(path);
        return path;
    }

    private static int RowContaining(MainViewModel viewModel, string text)
    {
        for (var index = 0; index < viewModel.Rows.Count; index++)
        {
            if (viewModel.Rows[index].LeftText.Contains(text, StringComparison.Ordinal))
            {
                return index;
            }
        }

        return -1;
    }

    private static string WriteClass(string directory, string name)
    {
        var path = Path.Combine(directory, name);
        File.WriteAllBytes(path, [0xCA, 0xFE, 0xBA, 0xBE, 0, 0, 0, 52]);
        return path;
    }
}
