using DecompDiff.App.Services;
using DecompDiff.App.ViewModels;
using DecompDiff.App.Views;
using DecompDiff.Core.Models;
using DecompDiff.Core.Services;
using DecompDiff.Diff;
using DecompDiff.Tests.Support;

namespace DecompDiff.Tests;

public class FolderComparisonTests
{
    [Fact]
    public void Folder_scan_stays_inside_the_selected_root()
    {
        var root = TempDirectory();
        try
        {
            var selected = Path.Combine(root, "selected");
            var outside = Path.Combine(root, "outside");
            WriteClass(selected, "Inside.class", 1);
            WriteClass(outside, "Secret.class", 2);
            Assert.True(FolderComparisonService.StaysInside(selected, Path.Combine(selected, "Inside.class")));
            Assert.False(FolderComparisonService.StaysInside(selected, Path.Combine(outside, "Secret.class")));
            Assert.False(FolderComparisonService.StaysInside(selected, Path.Combine(selected, "..", "outside", "Secret.class")));

            var plan = new FolderComparisonService(new FakeEngine(), new DiffService()).CreatePlan(selected, selected);
            Assert.Contains(plan.Files, file => file.RelativePath.EndsWith("Inside.class", StringComparison.OrdinalIgnoreCase));
            Assert.DoesNotContain(plan.Files, file => file.RelativePath.Contains("Secret", StringComparison.OrdinalIgnoreCase));
            Assert.DoesNotContain(plan.Files, file => file.RelativePath.Contains("..", StringComparison.Ordinal));
        }
        finally
        {
            Delete(root);
        }
    }

    [Fact]
    public async Task Matches_by_relative_path_and_keeps_same_names_in_other_folders_apart()
    {
        var root = TempDirectory();
        try
        {
            var left = Path.Combine(root, "A");
            var right = Path.Combine(root, "B");
            WriteClass(Path.Combine(left, "approval", "web"), "ApprovalController.class", 1);
            WriteClass(Path.Combine(right, "approval", "web"), "ApprovalController.class", 1);
            WriteClass(Path.Combine(left, "other"), "ApprovalController.class", 1);
            WriteClass(Path.Combine(right, "onlyb"), "Extra.class", 1);
            File.WriteAllText(Path.Combine(left, "note.txt"), "skip");

            var engine = new FakeEngine();
            var service = new FolderComparisonService(engine, new DiffService());
            var plan = service.CreatePlan(left, right);

            Assert.Equal(3, plan.Total);
            Assert.Contains(plan.Files, file => file.RelativePath == Relative("approval", "web", "ApprovalController.class") && file.Status == FolderFileStatus.Pending);
            Assert.Contains(plan.Files, file => file.RelativePath == Relative("other", "ApprovalController.class") && file.Status == FolderFileStatus.OnlyInA);
            Assert.Contains(plan.Files, file => file.RelativePath == Relative("onlyb", "Extra.class") && file.Status == FolderFileStatus.OnlyInB);
            Assert.DoesNotContain(plan.Files, file => file.RelativePath.Contains("note.txt", StringComparison.OrdinalIgnoreCase));

            var calls = 0;
            engine.Handler = (_, _) =>
            {
                calls++;
                return Task.FromResult(Source("class Same {}"));
            };
            await service.ExecuteAsync(plan, new ComparisonOptions(), null, CancellationToken.None);

            Assert.Equal(0, calls);
            var matched = plan.Files.Single(file => file.RelativePath == Relative("approval", "web", "ApprovalController.class"));
            Assert.Equal(FolderFileStatus.Identical, matched.Status);
            Assert.True(matched.BinaryIdentical);
            Assert.True(matched.SourceIdentical);
            Assert.NotNull(matched.LeftModified);
            Assert.NotNull(matched.RightModified);
            var older = matched.LeftModified!.Value.AddHours(-2);
            File.SetLastWriteTime(matched.LeftPath!, older);
            var again = service.CreatePlan(left, right);
            await service.ExecuteAsync(again, new ComparisonOptions(), null, CancellationToken.None);
            var retimed = again.Files.Single(file => file.RelativePath == matched.RelativePath);
            Assert.Equal(FolderFileStatus.Identical, retimed.Status);
            Assert.NotEqual(retimed.LeftModified, retimed.RightModified);
        }
        finally
        {
            Delete(root);
        }
    }

    [Fact]
    public async Task Hash_difference_uses_decompiled_source_and_a_failure_does_not_stop_the_rest()
    {
        var root = TempDirectory();
        try
        {
            var left = Path.Combine(root, "A");
            var right = Path.Combine(root, "B");
            WriteClass(Path.Combine(left, "pkg"), "Changed.class", 1);
            WriteClass(Path.Combine(right, "pkg"), "Changed.class", 2);
            WriteClass(Path.Combine(left, "pkg"), "SameText.class", 3);
            WriteClass(Path.Combine(right, "pkg"), "SameText.class", 4);
            WriteClass(Path.Combine(left, "pkg"), "Broken.class", 5);
            WriteClass(Path.Combine(right, "pkg"), "Broken.class", 6);

            var engine = new FakeEngine
            {
                Handler = (path, _) =>
                {
                    if (path.Contains("Broken.class", StringComparison.OrdinalIgnoreCase))
                    {
                        return Task.FromResult(new DecompileOutcome { Success = false, ErrorMessage = "디컴파일 실패" });
                    }

                    var source = path.Contains("Changed.class", StringComparison.OrdinalIgnoreCase) && path.Contains(Path.Combine("A", "pkg"), StringComparison.OrdinalIgnoreCase)
                        ? "class Changed {\n    int a;\n}\n"
                        : "class Changed {\n    int b;\n}\n";
                    if (path.Contains("SameText.class", StringComparison.OrdinalIgnoreCase))
                    {
                        source = "class SameText {}\n";
                    }

                    return Task.FromResult(Source(source));
                }
            };
            var service = new FolderComparisonService(engine, new DiffService());
            var plan = service.CreatePlan(left, right);
            await service.ExecuteAsync(plan, new ComparisonOptions(), null, CancellationToken.None);

            var changed = plan.Files.Single(file => file.RelativePath.EndsWith("Changed.class", StringComparison.OrdinalIgnoreCase));
            var sameText = plan.Files.Single(file => file.RelativePath.EndsWith("SameText.class", StringComparison.OrdinalIgnoreCase));
            var broken = plan.Files.Single(file => file.RelativePath.EndsWith("Broken.class", StringComparison.OrdinalIgnoreCase));
            Assert.Equal(FolderFileStatus.Modified, changed.Status);
            Assert.False(changed.BinaryIdentical);
            Assert.True(changed.ChangeCount > 0);
            Assert.Equal(FolderFileStatus.Identical, sameText.Status);
            Assert.False(sameText.BinaryIdentical);
            Assert.True(sameText.SourceIdentical);
            Assert.Equal(FolderFileStatus.Error, broken.Status);
            Assert.Contains("디컴파일 실패", broken.ErrorMessage);
            Assert.NotEqual(true, broken.SourceIdentical);
            Assert.Equal(1, plan.ModifiedCount);
            Assert.Equal(1, plan.ErrorCount);
        }
        finally
        {
            Delete(root);
        }
    }

    [Fact]
    public async Task Cancel_leaves_the_remaining_pair_pending()
    {
        var root = TempDirectory();
        try
        {
            var left = Path.Combine(root, "A");
            var right = Path.Combine(root, "B");
            WriteClass(Path.Combine(left), "First.class", 1);
            WriteClass(Path.Combine(right), "First.class", 2);
            WriteClass(Path.Combine(left), "Second.class", 3);
            WriteClass(Path.Combine(right), "Second.class", 4);
            using var cts = new CancellationTokenSource();
            var engine = new FakeEngine
            {
                Handler = (path, token) =>
                {
                    if (path.Contains("Second.class", StringComparison.OrdinalIgnoreCase))
                    {
                        cts.Cancel();
                        throw new OperationCanceledException(token);
                    }

                    return Task.FromResult(Source("class First {}\n"));
                }
            };
            var service = new FolderComparisonService(engine, new DiffService());
            var plan = service.CreatePlan(left, right);
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => service.ExecuteAsync(plan, new ComparisonOptions(), null, cts.Token));

            Assert.True(plan.Cancelled);
            Assert.Equal(FolderFileStatus.Identical, plan.Files.Single(file => file.RelativePath.EndsWith("First.class")).Status);
            Assert.Equal(FolderFileStatus.Pending, plan.Files.Single(file => file.RelativePath.EndsWith("Second.class")).Status);
        }
        finally
        {
            Delete(root);
        }
    }

    [Fact]
    public void Missing_folder_is_an_error_row_and_export_contains_the_summary()
    {
        var root = TempDirectory();
        try
        {
            var engine = new FakeEngine();
            var service = new FolderComparisonService(engine, new DiffService());
            var plan = service.CreatePlan(Path.Combine(root, "missing-a"), Path.Combine(root, "missing-b"));
            Assert.Contains(plan.Files, file => file.Status == FolderFileStatus.Error);

            var left = Path.Combine(root, "A");
            var right = Path.Combine(root, "B");
            Directory.CreateDirectory(right);
            WriteClass(Path.Combine(left, "approval"), "Only.class", 1);
            var ready = service.CreatePlan(left, right);
            Assert.Equal(FolderFileStatus.OnlyInA, Assert.Single(ready.Files).Status);
            var export = Path.Combine(root, "report");
            var written = new FolderReportWriter().Export(export, ready);
            Assert.Single(written);
            Assert.EndsWith("folder-comparison.html", written[0], StringComparison.OrdinalIgnoreCase);
            Assert.False(File.Exists(Path.Combine(export, "folder-comparison.csv")));
            Assert.False(File.Exists(Path.Combine(export, "folder-comparison.txt")));
            var html = File.ReadAllText(written[0]);
            Assert.Contains("A에만 존재", html);
            Assert.Contains(Relative("approval", "Only.class"), html);
            Assert.Contains("전체 <strong>1</strong>", html);
            Assert.Contains("기준 폴더(A):", html);
        }
        finally
        {
            Delete(root);
        }
    }

    [Fact]
    public void Html_report_encodes_paths_and_keeps_identical_rows_out_of_the_default_view()
    {
        var root = TempDirectory();
        try
        {
            var relative = @"approval\web\승인.class";
            var result = new FolderComparisonResult
            {
                LeftRoot = @"C:\WorkDoc\면사랑\분개 & 확인\A",
                RightRoot = @"C:\WorkDoc\면사랑\TEST운영 병합확인",
                Files =
                [
                    new FolderFileResult
                    {
                        RelativePath = @"same\Same.class",
                        Status = FolderFileStatus.Identical,
                        LeftPath = "a",
                        RightPath = "b",
                        LeftHash = "AA",
                        RightHash = "AA",
                        BinaryIdentical = true
                    },
                    new FolderFileResult
                    {
                        RelativePath = relative,
                        Status = FolderFileStatus.Modified,
                        AddedCount = 1,
                        LeftPath = "a",
                        RightPath = "b",
                        LeftHash = "AA",
                        RightHash = "BB"
                    },
                    new FolderFileResult
                    {
                        RelativePath = @"only\Only.class",
                        Status = FolderFileStatus.OnlyInA,
                        LeftPath = "a",
                        LeftHash = "AA"
                    },
                    new FolderFileResult
                    {
                        RelativePath = @"bad\Broken.class",
                        Status = FolderFileStatus.Error,
                        ErrorMessage = "실패 <script>"
                    },
                    new FolderFileResult
                    {
                        RelativePath = @"smarts4j.coviapproval\New.class",
                        Status = FolderFileStatus.OnlyInB,
                        RightPath = "b"
                    }
                ]
            };
            var details = new Dictionary<string, IReadOnlyList<DiffRow>>
            {
                [relative] =
                [
                    new DiffRow
                    {
                        LeftLineNumber = 3,
                        LeftText = "return old;",
                        RightLineNumber = 3,
                        RightText = "return new;",
                        Kind = DiffChangeKind.Modified,
                        CountsAsChange = true
                    }
                ]
            };
            var html = File.ReadAllText(new FolderReportWriter().Export(Path.Combine(root, "report"), result, details)[0]);
            Assert.Contains("기준 폴더(A): C:\\WorkDoc\\면사랑\\분개 &amp; 확인\\A", html);
            Assert.Contains("비교 폴더(B): C:\\WorkDoc\\면사랑\\TEST운영 병합확인", html);
            Assert.Contains("전체 <strong>5</strong>", html);
            Assert.Contains("동일 <strong>1</strong>", html);
            Assert.Contains("수정됨 <strong>1</strong>", html);
            Assert.Contains("A에만 존재 <strong>1</strong>", html);
            Assert.Contains("B에만 존재 <strong>1</strong>", html);
            Assert.Contains("비교 오류 <strong>1</strong>", html);
            Assert.Contains("class=\"identical\"", html);
            Assert.Contains("tr.identical{display:none}", html);
            Assert.Contains("href=\"#diff-2\"", html);
            Assert.Contains("id=\"diff-2\"", html);
            Assert.Contains("전체 상세 펼치기", html);
            Assert.Contains("function setDetails", html);
            Assert.Contains("class=\"tree\"", html);
            Assert.Contains("class=\"folder\" open", html);
            Assert.Contains(">approval<", html);
            Assert.Contains(">smarts4j.coviapproval<", html);
            Assert.Contains("class=\"pill modified\">수정<", html);
            Assert.Contains("class=\"pill only-a\">A만<", html);
            Assert.Contains("class=\"pill only-b\">new<", html);
            Assert.Contains("class=\"pill error\">오류<", html);
            Assert.Contains("li class=\"identical\"", html);
            Assert.Contains("function setTree", html);
            Assert.DoesNotContain("class=\"diff\" open", html);
            Assert.DoesNotContain("class=\"diff identical\" open", html);
            Assert.Contains("class=\"ctl\">return</span>", html);
            Assert.Contains("class=\"id\">old</span>", html);
            Assert.Contains("class=\"kw\">new</span>", html);
            Assert.Contains(".kw{color:#0000FF}", html);
            Assert.Contains(">변경<", html);
            Assert.Contains(">동일<", html);
            Assert.Contains(">A에만 존재<", html);
            Assert.Contains(">-<", html);
            Assert.Contains("실패 &lt;script&gt;", html);
            Assert.DoesNotContain("folder-comparison.csv", html);
        }
        finally
        {
            Delete(root);
        }
    }

    [Fact]
    public void Report_name_uses_the_last_directory_and_one_html_extension()
    {
        Assert.Equal(
            "TEST_면사랑_개발서버_DiffReport.html",
            FolderReportNames.Suggest(@"C:\WorkDoc\면사랑\분개전표 문서연결\TEST_면사랑_개발서버\"));
        Assert.Equal(
            "TEST운영 병합확인_DiffReport.html",
            FolderReportNames.Suggest(@"C:\WorkDoc\면사랑\분개전표 문서연결\TEST운영 병합확인"));
        Assert.Equal("DiffReport.html", FolderReportNames.Suggest(@"C:\"));
        Assert.Equal("사용자 리포트.html", FolderReportNames.NormalizeUserFileName("사용자 리포트.html"));
        Assert.Equal("사용자 리포트.html", FolderReportNames.NormalizeUserFileName("사용자 리포트"));
        Assert.Equal("bad_name.html", FolderReportNames.NormalizeUserFileName("bad:name.html"));
        Assert.Equal("DiffReport.html", FolderReportNames.NormalizeUserFileName("   "));
    }

    [Fact]
    public void Html_save_window_offers_the_suggested_name()
    {
        Exception? error = null;
        var thread = new Thread(() =>
        {
            try
            {
                var window = new HtmlReportSaveWindow("TEST_면사랑_개발서버_DiffReport.html", @"D:\DiffResult");
                Assert.Equal("TEST_면사랑_개발서버_DiffReport.html", window.FileNameBox.Text);
                Assert.Equal(@"D:\DiffResult", window.FolderBox.Text);
                window.Close();
            }
            catch (Exception exception)
            {
                error = exception;
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        Assert.True(thread.Join(TimeSpan.FromSeconds(15)));
        if (error is not null)
        {
            throw error;
        }
    }

    [Fact]
    public async Task View_filters_modified_files_and_selection_loads_the_detail()
    {
        var (viewModel, engine, dialogs, _) = Create();
        var root = TempDirectory();
        try
        {
            var left = Path.Combine(root, "A");
            var right = Path.Combine(root, "B");
            WriteClass(Path.Combine(left, "approval", "web"), "Same.class", 1);
            WriteClass(Path.Combine(right, "approval", "web"), "Same.class", 1);
            WriteClass(Path.Combine(left, "approval", "web"), "Changed.class", 2);
            WriteClass(Path.Combine(right, "approval", "web"), "Changed.class", 3);
            WriteClass(Path.Combine(left, "only"), "Left.class", 4);
            engine.Handler = (path, _) =>
            {
                var source = path.Contains($"{Path.DirectorySeparatorChar}A{Path.DirectorySeparatorChar}", StringComparison.OrdinalIgnoreCase)
                    ? "alpha\nbeta\n"
                    : "alpha\nBETA\n";
                return Task.FromResult(Source(source));
            };

            viewModel.FolderAPath = left;
            viewModel.FolderBPath = right;
            await viewModel.CompareFoldersCommand.ExecuteAsync(null);

            Assert.Equal(3, viewModel.FolderFiles.Count);
            Assert.Contains("수정 1", viewModel.FolderSummary);
            Assert.Contains("A만 1", viewModel.FolderSummary);
            var modified = viewModel.FolderFiles.Single(file => file.RelativePath.EndsWith("Changed.class", StringComparison.OrdinalIgnoreCase));
            Assert.Equal(FolderFileStatus.Modified, modified.Status);
            Assert.Equal("다름", modified.BinaryText);

            _ = viewModel.FolderFilesView;
            Assert.False(viewModel.ShowChangedOnly);
            Assert.Equal(3, viewModel.FolderFilesView.Cast<FolderFileItem>().Count());
            viewModel.ShowChangedFilesCommand.Execute(null);
            Assert.Equal(2, viewModel.FolderFilesView.Cast<FolderFileItem>().Count());
            viewModel.ToggleFolderTreeCommand.Execute(null);
            var approval = Assert.Single(viewModel.FolderTree, node => node.Name == "approval");
            Assert.True(approval.IsExpanded);
            Assert.Contains(approval.Children, node => node.Name == "web");
            viewModel.CollapseFolderTreeCommand.Execute(null);
            Assert.True(approval.IsExpanded);
            Assert.All(approval.Children, node => Assert.False(node.IsExpanded));
            viewModel.CollapseFolderTreeCommand.Execute(null);
            Assert.False(approval.IsExpanded);
            viewModel.ExpandFolderTreeCommand.Execute(null);
            Assert.True(approval.IsExpanded);
            Assert.All(approval.Children, node => Assert.False(node.IsExpanded));
            viewModel.ExpandFolderTreeCommand.Execute(null);
            Assert.All(approval.Children, node => Assert.True(node.IsExpanded));
            Assert.DoesNotContain(viewModel.FolderFilesView.Cast<FolderFileItem>(), file => file.Status == FolderFileStatus.Identical);
            viewModel.ShowAllFilesCommand.Execute(null);
            Assert.Equal(3, viewModel.FolderFilesView.Cast<FolderFileItem>().Count());
            viewModel.FolderSearch = "missing-name";
            Assert.Empty(viewModel.FolderFilesView.Cast<FolderFileItem>());
            viewModel.ShowChangedFilesCommand.Execute(null);
            viewModel.FolderSearch = "approval";
            Assert.Single(viewModel.FolderFilesView.Cast<FolderFileItem>());

            viewModel.FolderSearch = "";
            viewModel.SelectedFolderFile = modified;
            var until = DateTime.UtcNow.AddSeconds(5);
            while (!viewModel.ComparisonCompleted && DateTime.UtcNow < until)
            {
                await Task.Delay(30);
            }

            Assert.True(viewModel.ComparisonCompleted);
            Assert.Contains("Changed.class", viewModel.FileA.FullPath, StringComparison.OrdinalIgnoreCase);
            Assert.Contains("Changed.class", viewModel.FileB.FullPath, StringComparison.OrdinalIgnoreCase);
            Assert.True(viewModel.Rows.Count > 0);

            var only = viewModel.FolderFiles.Single(file => file.Status == FolderFileStatus.OnlyInA);
            viewModel.SelectedFolderFile = null;
            viewModel.SelectedFolderFile = only;
            until = DateTime.UtcNow.AddSeconds(5);
            while (!viewModel.FileB.Status.Contains("없습니다", StringComparison.Ordinal) && DateTime.UtcNow < until)
            {
                await Task.Delay(30);
            }

            Assert.Contains("없습니다", viewModel.FileB.Status);
            Assert.Contains("Left.class", viewModel.FileA.FullPath, StringComparison.OrdinalIgnoreCase);
            until = DateTime.UtcNow.AddSeconds(5);
            while (viewModel.IsBusy && DateTime.UtcNow < until)
            {
                await Task.Delay(30);
            }

            var export = Path.Combine(root, "out");
            dialogs.NextFolder = export;
            dialogs.NextHtmlFileName = "사용자 리포트.html";
            await viewModel.ExportFolderCommand.ExecuteAsync(null);
            var reportPath = Path.Combine(export, "사용자 리포트.html");
            var report = File.ReadAllText(reportPath);
            Assert.Contains(Relative("approval", "web", "Changed.class"), report);
            Assert.Contains("href=\"#diff-", report);
            Assert.Contains("class=\"folder\" open>", report);
            Assert.DoesNotContain("class=\"diff\" open", report);
            Assert.DoesNotContain("class=\"diff identical\" open", report);
            Assert.False(File.Exists(reportPath + ".html"));
            Assert.False(File.Exists(Path.Combine(export, "folder-comparison.csv")));
            Assert.Equal(export, dialogs.LastSavedFolder);
            Assert.Contains(dialogs.LastSavedFiles, name => name.EndsWith("사용자 리포트.html", StringComparison.OrdinalIgnoreCase));

            dialogs.ConfirmResult = false;
            dialogs.LastSavedFiles.Clear();
            await viewModel.ExportFolderCommand.ExecuteAsync(null);
            Assert.Empty(dialogs.LastSavedFiles);

            dialogs.ConfirmResult = true;
            dialogs.CancelHtmlReport = true;
            await viewModel.ExportFolderCommand.ExecuteAsync(null);
            Assert.Empty(dialogs.LastSavedFiles);
            dialogs.CancelHtmlReport = false;

            var blocked = Path.Combine(root, "not-a-folder.txt");
            File.WriteAllText(blocked, "x");
            dialogs.LastSavedFiles.Clear();
            dialogs.NextFolder = blocked;
            await viewModel.ExportFolderCommand.ExecuteAsync(null);
            Assert.Empty(dialogs.LastSavedFiles);
            Assert.Equal(BannerLevel.Error, viewModel.BannerLevel);
            var remembered = viewModel.FolderAPath;
            var count = viewModel.FolderFiles.Count;
            viewModel.SelectSingleModeCommand.Execute(null);
            Assert.False(viewModel.IsFolderMode);
            Assert.Equal(remembered, viewModel.FolderAPath);
            Assert.Equal(count, viewModel.FolderFiles.Count);
            Assert.True(viewModel.FolderFiles.Count > 0);
        }
        finally
        {
            Delete(root);
        }
    }

    [Fact]
    public async Task Folder_detail_does_not_replace_the_single_file_save()
    {
        var (viewModel, engine, dialogs, _) = Create();
        var root = TempDirectory();
        try
        {
            var single = Path.Combine(root, "single");
            WriteClass(single, "Left.class", 1);
            WriteClass(single, "Right.class", 2);
            viewModel.SelectSingleModeCommand.Execute(null);
            viewModel.SetFileA(Path.Combine(single, "Left.class"));
            viewModel.SetFileB(Path.Combine(single, "Right.class"));
            engine.Handler = (path, _) => Task.FromResult(Source(path.Contains("Left.class", StringComparison.OrdinalIgnoreCase) ? "class SingleLeft {}\n" : "class SingleRight {}\n"));
            await viewModel.DecompileCommand.ExecuteAsync(null);
            Assert.True(viewModel.ComparisonCompleted, viewModel.BannerText + " | " + viewModel.StatusText + " | " + viewModel.FileA.Status);

            var left = Path.Combine(root, "A");
            var right = Path.Combine(root, "B");
            WriteClass(Path.Combine(left, "pkg"), "Other.class", 3);
            WriteClass(Path.Combine(right, "pkg"), "Other.class", 4);
            engine.Handler = (_, _) => Task.FromResult(Source("class FolderOnly {}\n"));
            viewModel.FolderAPath = left;
            viewModel.FolderBPath = right;
            viewModel.SelectFolderModeCommand.Execute(null);
            await viewModel.CompareFoldersCommand.ExecuteAsync(null);
            viewModel.SelectedFolderFile = viewModel.FolderFiles.Single();
            var until = DateTime.UtcNow.AddSeconds(5);
            while ((viewModel.IsBusy || !viewModel.FileA.FullPath.Contains("Other.class", StringComparison.OrdinalIgnoreCase)) && DateTime.UtcNow < until)
            {
                await Task.Delay(30);
            }

            Assert.False(viewModel.IsBusy);

            var export = Path.Combine(root, "single-out");
            Directory.CreateDirectory(export);
            dialogs.NextFolder = export;
            viewModel.SelectSingleModeCommand.Execute(null);
            viewModel.SaveCommand.Execute(null);
            Assert.True(Directory.Exists(export), viewModel.StatusText + " | " + viewModel.BannerText + " | " + viewModel.FileA.FileName);
            var report = File.ReadAllText(Path.Combine(export, "comparison-report.txt"));
            var java = File.ReadAllText(Path.Combine(export, "Left.decompiled.java"));
            Assert.Contains("Left.class", report);
            Assert.Contains("SingleLeft", java);
            Assert.DoesNotContain("FolderOnly", java);
        }
        finally
        {
            Delete(root);
        }
    }

    [Fact]
    public void Explorer_open_rejects_missing_paths_and_accepts_a_real_folder_without_using_the_shell()
    {
        Assert.False(ExplorerOpener.TryOpen(null));
        Assert.False(ExplorerOpener.TryOpen(Path.Combine(Path.GetTempPath(), "DecompDiffMissing", Guid.NewGuid().ToString("N"))));
        var folder = TempDirectory();
        try
        {
            string? opened = null;
            ExplorerOpener.Launch = path =>
            {
                opened = path;
                return true;
            };
            Assert.True(ExplorerOpener.TryOpen(folder));
            Assert.Equal(Path.GetFullPath(folder), opened);
        }
        finally
        {
            ExplorerOpener.Launch = null;
            Delete(folder);
        }
    }

    [Fact]
    public void Save_popup_lists_the_folder_and_file_names()
    {
        Exception? error = null;
        var thread = new Thread(() =>
        {
            try
            {
                var window = new SaveCompletedWindow(@"D:\DiffResult\20261016", ["folder-comparison.csv", "folder-comparison.html"]);
                Assert.Equal("결과 저장 완료", window.Title);
                Assert.Equal(@"D:\DiffResult\20261016", window.FolderText.Text);
                Assert.Contains("folder-comparison.csv", window.FilesList.Items.Cast<string>());
                window.Close();
            }
            catch (Exception exception)
            {
                error = exception;
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        Assert.True(thread.Join(TimeSpan.FromSeconds(15)));
        Assert.Null(error);
    }

    private static (MainViewModel ViewModel, FakeEngine Engine, FakeDialogs Dialogs, FakeClipboard Clipboard) Create()
    {
        var engine = new FakeEngine();
        var dialogs = new FakeDialogs();
        var clipboard = new FakeClipboard();
        var viewModel = new MainViewModel(engine, new DiffService(), new ClassFileInspector(), new ComparisonReportWriter(), dialogs, clipboard);
        viewModel.SelectFolderModeCommand.Execute(null);
        return (viewModel, engine, dialogs, clipboard);
    }

    private static string Relative(params string[] parts) => Path.Combine(parts);

    private static string TempDirectory()
    {
        var path = Path.Combine(Path.GetTempPath(), "DecompDiffTests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(path);
        return path;
    }

    private static void WriteClass(string directory, string name, byte marker)
    {
        Directory.CreateDirectory(directory);
        var path = Path.Combine(directory, name);
        var bytes = new byte[] { 0xCA, 0xFE, 0xBA, 0xBE, 0, 0, 0, 52, marker };
        File.WriteAllBytes(path, bytes);
    }

    private static DecompileOutcome Source(string source) => new()
    {
        Success = true,
        Source = source,
        EngineName = "CFR",
        EngineVersion = "0.152",
        OriginalUnchanged = true,
        Sha256Before = "AA",
        Sha256After = "AA"
    };

    private static void Delete(string path)
    {
        try
        {
            if (Directory.Exists(path))
            {
                Directory.Delete(path, recursive: true);
            }
        }
        catch (IOException)
        {
        }
    }
}
