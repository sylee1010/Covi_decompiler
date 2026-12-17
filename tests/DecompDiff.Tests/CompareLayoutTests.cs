using System.Collections.ObjectModel;
using System.Runtime.ExceptionServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using DecompDiff.App;
using DecompDiff.App.Converters;
using DecompDiff.App.ViewModels;
using DecompDiff.App.Views;
using DecompDiff.Core.Models;
using DecompDiff.Core.Services;
using DecompDiff.Diff;
using DecompDiff.Tests.Support;

namespace DecompDiff.Tests;

public class CompareLayoutTests
{
    [Fact]
    public void Splitter_resizes_both_panes_and_keeps_ratio_when_the_window_grows()
    {
        RunOnSta(() =>
        {
            var application = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
            application.Resources.MergedDictionaries.Add(new ResourceDictionary
            {
                Source = new Uri("pack://application:,,,/CS.Decomp;component/Themes/AppTheme.xaml", UriKind.Absolute)
            });
            application.Resources["ResizeModeConverter"] = new BoolToResizeModeConverter();

            var viewModel = CreateViewModel();
            viewModel.SelectFolderModeCommand.Execute(null);
            viewModel.Rows = new ObservableCollection<DiffRowItem>(CreateRows());
            var window = new MainWindow(viewModel);
            try
            {
                window.Width = 1000;
                window.Height = 700;
                window.Show();
                window.UpdateLayout();
                Pump();
                Assert.Equal("CS.Decomp", window.Title);
                Assert.Contains("1.0.2", string.Join(" ", FindTexts(window)));

                Assert.Equal(ResizeMode.NoResize, window.ResizeMode);
                var splitter = (GridSplitter)window.FindName("CenterSplitter")!;
                var grid = (Grid)window.FindName("CompareGrid")!;
                var left = grid.ColumnDefinitions[0];
                var right = grid.ColumnDefinitions[2];
                Assert.Equal(GridResizeDirection.Columns, splitter.ResizeDirection);
                Assert.Equal(GridResizeBehavior.PreviousAndNext, splitter.ResizeBehavior);
                Assert.False(splitter.ShowsPreview);
                Assert.True(left.ActualWidth > 200, $"left {left.ActualWidth}");
                Assert.True(right.ActualWidth > 200, $"right {right.ActualWidth}");
                Assert.InRange(Math.Abs(left.ActualWidth - right.ActualWidth), 0, 24);

                var beforeLeft = left.ActualWidth;
                var beforeRight = right.ActualWidth;
                left.Width = new GridLength(beforeLeft + 90, GridUnitType.Pixel);
                right.Width = new GridLength(Math.Max(220, beforeRight - 90), GridUnitType.Pixel);
                window.UpdateLayout();
                Assert.True(left.ActualWidth > beforeLeft + 40, $"dragged left {left.ActualWidth} from {beforeLeft}");
                Assert.True(right.ActualWidth < beforeRight - 40, $"dragged right {right.ActualWidth} from {beforeRight}");
                Assert.True(left.ActualWidth >= 220);
                Assert.True(right.ActualWidth >= 220);

                var ratio = left.ActualWidth / right.ActualWidth;
                MainWindow.PreserveSplitRatio(left, right);
                window.Width = 1180;
                window.UpdateLayout();
                Pump();
                var grown = left.ActualWidth / right.ActualWidth;
                Assert.InRange(Math.Abs(grown - ratio), 0, 0.08);

                viewModel.AllowWindowResize = true;
                window.UpdateLayout();
                Assert.Equal(ResizeMode.CanResize, window.ResizeMode);

                var leftViewer = FindScrollViewer((ListBox)window.FindName("LeftCode")!);
                var rightViewer = FindScrollViewer((ListBox)window.FindName("RightCode")!);
                Assert.NotNull(leftViewer);
                Assert.NotNull(rightViewer);
                leftViewer!.ScrollToHorizontalOffset(40);
                Pump();
                Assert.True(leftViewer.HorizontalOffset > 0);
                Assert.Equal(0, rightViewer!.HorizontalOffset);

                leftViewer.ScrollToVerticalOffset(12);
                Pump();
                Assert.InRange(Math.Abs(leftViewer.VerticalOffset - rightViewer.VerticalOffset), 0, 0.6);

                viewModel.HunkItems = new ObservableCollection<DiffHunkItem>
                {
                    new() { Number = 1, KindLabel = "수정", StartRow = 4, EndRow = 4 },
                    new() { Number = 2, KindLabel = "수정", StartRow = 8, EndRow = 9 }
                };
                viewModel.CurrentHunkIndex = 1;
                Pump();
                Assert.True(viewModel.Rows.Skip(8).Take(2).All(row => row.IsCurrent));

                var buttons = FindButtons(window).ToList();
                var changed = buttons.Single(button => Equals(button.Content, "변경 파일만"));
                var all = buttons.Single(button => Equals(button.Content, "전체"));
                var tree = buttons.Single(button => Equals(button.Content, "폴더 트리"));
                var detail = buttons.Single(button => Equals(button.Content, "상세 Diff"));
                Assert.False(ButtonIcon.GetIsActive(changed));
                Assert.True(ButtonIcon.GetIsActive(all));
                Assert.False(ButtonIcon.GetIsActive(tree));
                Assert.True(ButtonIcon.GetIsActive(detail));
                Assert.Equal(11, changed.FontSize);
                Assert.Equal(29, changed.MinHeight);
                Assert.Equal(Visibility.Visible, ((WrapPanel)window.FindName("FolderTools")!).Visibility);
                Assert.Equal(Visibility.Collapsed, ((WrapPanel)window.FindName("SingleTools")!).Visibility);
                Assert.Equal(Visibility.Collapsed, ((WrapPanel)window.FindName("AssemblyTools")!).Visibility);
                viewModel.FolderAPath = @"C:\keep\TEST_면사랑_개발서버";
                viewModel.SelectSingleModeCommand.Execute(null);
                window.UpdateLayout();
                Assert.Equal(Visibility.Collapsed, ((WrapPanel)window.FindName("FolderTools")!).Visibility);
                Assert.Equal(Visibility.Visible, ((WrapPanel)window.FindName("SingleTools")!).Visibility);
                Assert.Equal(Visibility.Collapsed, ((Border)window.FindName("FolderPaths")!).Visibility);
                Assert.Equal(@"C:\keep\TEST_면사랑_개발서버", viewModel.FolderAPath);
                viewModel.SelectFolderModeCommand.Execute(null);
                window.UpdateLayout();
                Assert.Equal(Visibility.Visible, ((WrapPanel)window.FindName("FolderTools")!).Visibility);
                Assert.Equal(Colors.White, BrushColor(changed));
                Assert.Equal(Color.FromRgb(0x0B, 0x23, 0x44), BrushColor(all));
                viewModel.ShowChangedFilesCommand.Execute(null);
                window.UpdateLayout();
                Assert.True(ButtonIcon.GetIsActive(changed));
                Assert.False(ButtonIcon.GetIsActive(all));
                viewModel.ShowAllFilesCommand.Execute(null);
                window.UpdateLayout();
                Assert.True(ButtonIcon.GetIsActive(all));
                Assert.False(ButtonIcon.GetIsActive(changed));
                Assert.Equal(Color.FromRgb(0x0B, 0x23, 0x44), BrushColor(all));
                Assert.Equal(Colors.White, BrushColor(changed));
                viewModel.ToggleFolderTreeCommand.Execute(null);
                window.UpdateLayout();
                var folderNode = new FolderTreeNode { Name = "approval" };
                var changedFile = new FolderFileItem(new FolderFileResult
                {
                    RelativePath = @"approval\Changed.class",
                    Status = FolderFileStatus.Modified,
                    AddedCount = 4
                });
                changedFile.Pull();
                folderNode.Children.Add(new FolderTreeNode
                {
                    Name = "Changed.class",
                    File = changedFile
                });
                viewModel.FolderTree.Add(folderNode);
                window.UpdateLayout();
                Pump();
                var treeText = string.Join(" ", FindTexts(window));
                Assert.Contains("approval", treeText);
                Assert.Contains("Changed.class", treeText);
                Assert.Contains("수정됨", treeText);
                Assert.Contains("4", treeText);
                Assert.True(ButtonIcon.GetIsActive(tree));
                Assert.True(ButtonIcon.GetIsActive(detail));
                var folderGrid = FindDataGrid(window);
                Assert.Equal(26, folderGrid.RowHeight);
                Assert.Equal(11, folderGrid.FontSize);
                viewModel.SelectDecompileModeCommand.Execute(null);
                window.UpdateLayout();
                Pump();
                Assert.True(viewModel.IsDecompileMode);
                Assert.Equal(Visibility.Visible, ((WrapPanel)window.FindName("DecompileTools")!).Visibility);
                Assert.Equal(Visibility.Collapsed, ((WrapPanel)window.FindName("FolderTools")!).Visibility);
                Assert.Equal(Visibility.Collapsed, ((WrapPanel)window.FindName("SingleTools")!).Visibility);
                var decompileRight = (ColumnDefinition)window.FindName("RightColumn")!;
                Assert.Equal(0, decompileRight.Width.Value);
                var folderListRow = (RowDefinition)window.FindName("FolderListRow")!;
                var detailPaneRow = (RowDefinition)window.FindName("DetailPaneRow")!;
                folderListRow.Height = new GridLength(420);
                detailPaneRow.Height = new GridLength(160);
                window.UpdateLayout();
                viewModel.SelectAssemblyModeCommand.Execute(null);
                window.UpdateLayout();
                Pump();
                Assert.True(viewModel.IsAssemblyMode);
                Assert.True(folderListRow.ActualHeight < 1, $"folder row {folderListRow.ActualHeight}");
                Assert.True(detailPaneRow.ActualHeight > 200, $"detail row {detailPaneRow.ActualHeight}");
                Assert.True(((ColumnDefinition)window.FindName("RightColumn")!).ActualWidth < 1);
                Assert.Equal(Visibility.Visible, ((WrapPanel)window.FindName("AssemblyTools")!).Visibility);
                Assert.Equal(Visibility.Collapsed, ((WrapPanel)window.FindName("DecompileTools")!).Visibility);
                Assert.Equal(Visibility.Visible, ((TreeView)window.FindName("AssemblyTree")!).Visibility);
                var treeColumn = (ColumnDefinition)window.FindName("AssemblyTreeColumn")!;
                treeColumn.Width = new GridLength(320);
                treeColumn.MinWidth = 180;
                window.UpdateLayout();
                viewModel.SelectSingleModeCommand.Execute(null);
                window.UpdateLayout();
                Pump();
                Assert.True(viewModel.IsSingleMode);
                Assert.True(treeColumn.ActualWidth < 1, $"tree column {treeColumn.ActualWidth}");
                viewModel.SelectFolderModeCommand.Execute(null);
                window.UpdateLayout();
                Assert.Equal(2, buttons.Count(button => Equals(button.Content, "소스 복사") && button.IsVisible));
                Assert.Equal(2, buttons.Count(button => Equals(button.Content, "찾아보기") && ButtonIcon.GetData(button) is not null));
            }
            finally
            {
                window.Close();
                application.Shutdown();
            }
        });
    }

    [Fact]
    public void Wrapped_rows_use_the_same_height_on_both_sides()
    {
        var viewModel = CreateViewModel();
        viewModel.Rows = new ObservableCollection<DiffRowItem>(CreateRows());
        viewModel.WrapLines = true;
        viewModel.ApplyWrappedHeights(80, 80, 1);

        foreach (var row in viewModel.Rows)
        {
            Assert.True(row.DisplayHeight >= viewModel.RowHeight);
        }

        var longRow = viewModel.Rows[1];
        var shortRow = viewModel.Rows[0];
        Assert.True(longRow.DisplayHeight > shortRow.DisplayHeight);
    }

    private static IEnumerable<DiffRowItem> CreateRows()
    {
        for (var index = 0; index < 40; index++)
        {
            var changed = index is 4 or 8 or 9;
            yield return new DiffRowItem
            {
                LeftLineNumber = index + 1,
                RightLineNumber = index + 1,
                LeftText = index == 1 ? new string('A', 180) : $"left {index}",
                RightText = index == 1 ? "short" : $"right {index}",
                Kind = changed ? DiffChangeKind.Modified : DiffChangeKind.Unchanged,
                CountsAsChange = changed,
                DisplayHeight = 23
            };
        }
    }

    private static MainViewModel CreateViewModel()
    {
        return new MainViewModel(
            new FakeEngine(),
            new DiffService(),
            new ClassFileInspector(),
            new ComparisonReportWriter(),
            new FakeDialogs(),
            new FakeClipboard());
    }

    private static Color BrushColor(Button button)
    {
        button.ApplyTemplate();
        var border = (Border)button.Template.FindName("Border", button)!;
        return ((SolidColorBrush)border.Background).Color;
    }

    private static IEnumerable<string> FindTexts(DependencyObject root)
    {
        if (root is TextBlock block && !string.IsNullOrWhiteSpace(block.Text))
        {
            yield return block.Text;
        }

        var count = VisualTreeHelper.GetChildrenCount(root);
        for (var index = 0; index < count; index++)
        {
            foreach (var text in FindTexts(VisualTreeHelper.GetChild(root, index)))
            {
                yield return text;
            }
        }
    }

    private static IEnumerable<Button> FindButtons(DependencyObject root)
    {
        if (root is Button button)
        {
            yield return button;
        }

        var count = VisualTreeHelper.GetChildrenCount(root);
        for (var index = 0; index < count; index++)
        {
            foreach (var child in FindButtons(VisualTreeHelper.GetChild(root, index)))
            {
                yield return child;
            }
        }
    }

    private static DataGrid FindDataGrid(DependencyObject root) =>
        FindDataGridCore(root) ?? throw new InvalidOperationException("폴더 비교 그리드를 찾지 못했습니다.");

    private static DataGrid? FindDataGridCore(DependencyObject root)
    {
        if (root is DataGrid grid)
        {
            return grid;
        }

        var count = VisualTreeHelper.GetChildrenCount(root);
        for (var index = 0; index < count; index++)
        {
            var found = FindDataGridCore(VisualTreeHelper.GetChild(root, index));
            if (found is not null)
            {
                return found;
            }
        }

        return null;
    }

    private static ScrollViewer? FindScrollViewer(DependencyObject root)
    {
        if (root is ScrollViewer viewer)
        {
            return viewer;
        }

        var count = VisualTreeHelper.GetChildrenCount(root);
        for (var index = 0; index < count; index++)
        {
            var found = FindScrollViewer(VisualTreeHelper.GetChild(root, index));
            if (found is not null)
            {
                return found;
            }
        }

        return null;
    }

    private static void Pump()
    {
        var frame = new DispatcherFrame();
        Dispatcher.CurrentDispatcher.BeginInvoke(DispatcherPriority.Background, new DispatcherOperationCallback(state =>
        {
            ((DispatcherFrame)state!).Continue = false;
            return null;
        }), frame);
        Dispatcher.PushFrame(frame);
    }

    private static void RunOnSta(Action action)
    {
        Exception? error = null;
        var thread = new Thread(() =>
        {
            try
            {
                action();
            }
            catch (Exception exception)
            {
                error = exception;
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        Assert.True(thread.Join(TimeSpan.FromSeconds(30)), "UI 테스트가 제한 시간 안에 끝나지 않았습니다.");
        if (error is not null)
        {
            ExceptionDispatchInfo.Capture(error).Throw();
        }
    }
}
