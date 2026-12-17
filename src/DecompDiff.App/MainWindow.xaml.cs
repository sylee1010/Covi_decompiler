using System.IO;
using System.Windows;
using System.Windows.Data;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using DecompDiff.App.Services;
using DecompDiff.App.ViewModels;
using DecompDiff.App.Views;

namespace DecompDiff.App;

public partial class MainWindow : Window
{
    private readonly DispatcherTimer _layoutTimer;
    private bool _syncingHunkSelection;
    private bool _syncingVerticalScroll;
    private ListBox? _selectingList;
    private Point _selectOrigin;
    private bool _selectDragged;

    public MainWindow(MainViewModel viewModel)
    {
        DataContext = viewModel;
        InitializeComponent();
        FitDefaultSizeToWorkArea();
        _layoutTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(40) };
        _layoutTimer.Tick += (_, _) =>
        {
            _layoutTimer.Stop();
            RefreshCodeLayout();
        };
        Loaded += async (_, _) =>
        {
            RefreshCodeLayout();
            PlaceTreeTools(FolderTreeView, FolderTreeTools, FolderTreeColumns);
            PlaceTreeTools(AssemblyTree, AssemblyTreeTools);
            await viewModel.InitializeAsync();
        };
        viewModel.PropertyChanged += (_, args) =>
        {
            if (args.PropertyName == nameof(MainViewModel.CurrentHunkIndex))
            {
                SyncHunkSelection();
            }

            if (args.PropertyName == nameof(MainViewModel.ScrollToken))
            {
                ScrollCodeTo(viewModel);
            }

            if (args.PropertyName is nameof(MainViewModel.WrapLines) or nameof(MainViewModel.Zoom) or nameof(MainViewModel.Rows))
            {
                ScheduleLayout();
            }

            if (args.PropertyName is nameof(MainViewModel.IsDecompileMode) or nameof(MainViewModel.IsAssemblyMode))
            {
                ApplyDecompileColumns(viewModel.IsDecompileMode || viewModel.IsAssemblyMode);
            }

            if (args.PropertyName is nameof(MainViewModel.FolderListLength)
                or nameof(MainViewModel.FolderListMinHeight)
                or nameof(MainViewModel.DetailSplitterLength)
                or nameof(MainViewModel.DetailPaneLength))
            {
                RestoreWorkRows();
            }

            if (args.PropertyName is nameof(MainViewModel.AssemblyTreeLength)
                or nameof(MainViewModel.AssemblyTreeMinWidth)
                or nameof(MainViewModel.AssemblyTreeSplitterLength))
            {
                RestoreAssemblyColumns();
            }
        };
        ApplyDecompileColumns(viewModel.IsDecompileMode || viewModel.IsAssemblyMode);
        LeftCode.AddHandler(ScrollViewer.ScrollChangedEvent, new ScrollChangedEventHandler(LeftCode_ScrollChanged));
        RightCode.AddHandler(ScrollViewer.ScrollChangedEvent, new ScrollChangedEventHandler(RightCode_ScrollChanged));
    }

    private void ApplyDecompileColumns(bool decompileOnly)
    {
        if (decompileOnly)
        {
            SplitColumn.Width = new GridLength(0);
            RightColumn.MinWidth = 0;
            RightColumn.Width = new GridLength(0);
            LeftColumn.Width = new GridLength(1, GridUnitType.Star);
            return;
        }

        SplitColumn.Width = new GridLength(6);
        RightColumn.MinWidth = 220;
        LeftColumn.Width = new GridLength(1, GridUnitType.Star);
        RightColumn.Width = new GridLength(1, GridUnitType.Star);
    }

    private void RestoreWorkRows()
    {
        BindRow(FolderListRow, RowDefinition.HeightProperty, nameof(MainViewModel.FolderListLength));
        BindRow(FolderListRow, RowDefinition.MinHeightProperty, nameof(MainViewModel.FolderListMinHeight));
        BindRow(DetailSplitRow, RowDefinition.HeightProperty, nameof(MainViewModel.DetailSplitterLength));
        BindRow(DetailPaneRow, RowDefinition.HeightProperty, nameof(MainViewModel.DetailPaneLength));
    }

    private void BindRow(RowDefinition row, DependencyProperty property, string path)
    {
        row.SetBinding(property, new Binding(path) { Source = DataContext });
    }

    private void RestoreAssemblyColumns()
    {
        BindColumn(AssemblyTreeColumn, ColumnDefinition.WidthProperty, nameof(MainViewModel.AssemblyTreeLength));
        BindColumn(AssemblyTreeColumn, ColumnDefinition.MinWidthProperty, nameof(MainViewModel.AssemblyTreeMinWidth));
        BindColumn(AssemblyTreeSplitColumn, ColumnDefinition.WidthProperty, nameof(MainViewModel.AssemblyTreeSplitterLength));
        AssemblyCodeColumn.Width = new GridLength(1, GridUnitType.Star);
    }

    private void BindColumn(ColumnDefinition column, DependencyProperty property, string path)
    {
        column.SetBinding(property, new Binding(path) { Source = DataContext });
    }

    internal static void PreserveSplitRatio(ColumnDefinition left, ColumnDefinition right)
    {
        var leftWidth = Math.Max(1, left.ActualWidth);
        var rightWidth = Math.Max(1, right.ActualWidth);
        left.Width = new GridLength(leftWidth, GridUnitType.Star);
        right.Width = new GridLength(rightWidth, GridUnitType.Star);
    }

    protected override void OnDpiChanged(DpiScale oldDpi, DpiScale newDpi)
    {
        base.OnDpiChanged(oldDpi, newDpi);
        ScheduleLayout();
    }

    private void FitDefaultSizeToWorkArea()
    {
        var area = SystemParameters.WorkArea;
        if (Width > area.Width - 24)
        {
            Width = Math.Max(760, area.Width - 24);
        }

        if (Height > area.Height - 24)
        {
            Height = Math.Max(520, area.Height - 24);
        }
    }

    private void Help_Click(object sender, RoutedEventArgs e)
    {
        var help = new Views.HelpWindow { Owner = this };
        help.ShowDialog();
    }

    private void FileA_Drop(object sender, DragEventArgs e)
    {
        if (TryGetClassFile(e, out var path) && DataContext is MainViewModel viewModel)
        {
            viewModel.SetFileA(path);
        }
    }

    private void FileB_Drop(object sender, DragEventArgs e)
    {
        if (TryGetClassFile(e, out var path) && DataContext is MainViewModel viewModel)
        {
            viewModel.SetFileB(path);
        }
    }

    private void Window_Drop(object sender, DragEventArgs e)
    {
        if (DataContext is not MainViewModel viewModel || e.Data.GetData(DataFormats.FileDrop) is not string[] files)
        {
            return;
        }

        if (viewModel.IsAssemblyMode)
        {
            var assembly = files.FirstOrDefault(IsDotNetAssembly);
            if (assembly is not null)
            {
                _ = viewModel.OpenDotNetAssemblyAsync(assembly);
            }

            return;
        }

        var classes = files.Where(path => path.EndsWith(".class", StringComparison.OrdinalIgnoreCase)).ToArray();
        if (viewModel.IsDecompileMode)
        {
            if (classes.Length >= 1)
            {
                viewModel.SetFileA(classes[0]);
            }

            return;
        }

        if (classes.Length >= 2)
        {
            viewModel.SetFileA(classes[0]);
            viewModel.SetFileB(classes[1]);
        }
    }

    private void Tree_ScrollChanged(object sender, ScrollChangedEventArgs e)
    {
        if (sender is not TreeView tree)
        {
            return;
        }

        PlaceTreeTools(tree, ReferenceEquals(tree, AssemblyTree) ? AssemblyTreeTools : FolderTreeTools, ReferenceEquals(tree, FolderTreeView) ? FolderTreeColumns : null);
    }

    private static void PlaceTreeTools(TreeView tree, StackPanel tools, FrameworkElement? columns = null)
    {
        var barWidth = 0d;
        var viewer = FindScrollViewer(tree);
        if (viewer?.ComputedVerticalScrollBarVisibility == Visibility.Visible)
        {
            viewer.ApplyTemplate();
            barWidth = viewer.Template.FindName("PART_VerticalScrollBar", viewer) is FrameworkElement bar && bar.ActualWidth > 1
                ? bar.ActualWidth
                : SystemParameters.VerticalScrollBarWidth;
        }

        var right = 6 + barWidth;
        if (Math.Abs(tools.Margin.Right - right) > 0.5)
        {
            tools.Margin = new Thickness(0, tools.Margin.Top, right, 0);
        }

        var paddingRight = 56 + barWidth;
        if (Math.Abs(tree.Padding.Right - paddingRight) > 0.5)
        {
            tree.Padding = new Thickness(tree.Padding.Left, tree.Padding.Top, paddingRight, tree.Padding.Bottom);
        }

        if (columns is Border header)
        {
            var headerRight = paddingRight + 8;
            if (Math.Abs(header.Padding.Right - headerRight) > 0.5)
            {
                header.Padding = new Thickness(header.Padding.Left, header.Padding.Top, headerRight, header.Padding.Bottom);
            }
        }
    }

    private void AssemblyTree_SelectedItemChanged(object sender, RoutedPropertyChangedEventArgs<object> e)
    {
        if (DataContext is MainViewModel viewModel && e.NewValue is ViewModels.AssemblyNodeViewModel node)
        {
            _ = viewModel.SelectAssemblyNodeAsync(node);
        }
    }

    private static bool IsDotNetAssembly(string path)
    {
        var extension = Path.GetExtension(path);
        return extension.Equals(".dll", StringComparison.OrdinalIgnoreCase)
            || extension.Equals(".exe", StringComparison.OrdinalIgnoreCase)
            || extension.Equals(".winmd", StringComparison.OrdinalIgnoreCase)
            || extension.Equals(".netmodule", StringComparison.OrdinalIgnoreCase);
    }

    private static bool TryGetClassFile(DragEventArgs e, out string path)
    {
        path = "";
        if (e.Data.GetData(DataFormats.FileDrop) is not string[] files)
        {
            return false;
        }

        var classFile = files.FirstOrDefault(file => file.EndsWith(".class", StringComparison.OrdinalIgnoreCase));
        if (string.IsNullOrWhiteSpace(classFile))
        {
            return false;
        }

        path = classFile;
        return true;
    }

    private void File_DragOver(object sender, DragEventArgs e)
    {
        e.Effects = e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.None;
        e.Handled = true;
    }

    private void Window_DragOver(object sender, DragEventArgs e)
    {
        e.Effects = e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.None;
        e.Handled = true;
    }

    private void Window_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (DataContext is not MainViewModel viewModel)
        {
            return;
        }

        if (e.Key == Key.F && Keyboard.Modifiers == ModifierKeys.Control)
        {
            viewModel.BeginCodeFind();
            Dispatcher.BeginInvoke(() =>
            {
                CodeFindBox.Focus();
                CodeFindBox.SelectAll();
            }, DispatcherPriority.Input);
            e.Handled = true;
            return;
        }

        if (ReferenceEquals(Keyboard.FocusedElement, CodeFindBox))
        {
            if (e.Key == Key.F2)
            {
                viewModel.FindCode(forward: false);
                e.Handled = true;
            }
            else if (e.Key is Key.Enter or Key.F3)
            {
                viewModel.FindCode(e.Key != Key.Enter || Keyboard.Modifiers != ModifierKeys.Shift);
                e.Handled = true;
            }
            else if (e.Key == Key.Escape)
            {
                viewModel.CloseCodeFind();
                LeftCode.Focus();
                e.Handled = true;
            }

            return;
        }

        if (Keyboard.FocusedElement is TextBox)
        {
            return;
        }

        if (e.Key == Key.F2)
        {
            viewModel.FindCode(forward: false);
            e.Handled = true;
            return;
        }

        if (e.Key == Key.F3)
        {
            viewModel.FindCode(forward: true);
            e.Handled = true;
            return;
        }

        if (e.Key == Key.Escape && viewModel.CodeFindOpen)
        {
            viewModel.CloseCodeFind();
            e.Handled = true;
            return;
        }

        if (e.Key == Key.C && Keyboard.Modifiers == ModifierKeys.Control)
        {
            if (viewModel.TryCopyCodeSelection())
            {
                e.Handled = true;
            }

            return;
        }

        if (e.Key is Key.OemMinus or Key.Subtract
            && Keyboard.Modifiers is ModifierKeys.Control or (ModifierKeys.Control | ModifierKeys.Shift))
        {
            viewModel.NavigateCode(Keyboard.Modifiers == ModifierKeys.Control);
            e.Handled = true;
            return;
        }

        if (e.Key != Key.F12)
        {
            return;
        }

        viewModel.GoToSelectedMethod();
        e.Handled = true;
    }

    private void Code_PreviewMouseDown(object sender, MouseButtonEventArgs e)
    {
        if (DataContext is not MainViewModel viewModel)
        {
            return;
        }

        if (e.ChangedButton == MouseButton.XButton1)
        {
            viewModel.NavigateCode(backward: true);
            e.Handled = true;
        }
        else if (e.ChangedButton == MouseButton.XButton2)
        {
            viewModel.NavigateCode(backward: false);
            e.Handled = true;
        }
    }

    private void Code_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (sender is not ListBox list || DataContext is not MainViewModel viewModel)
        {
            return;
        }

        if (!TryHitCode(list, e.GetPosition(list), out var row, out var column))
        {
            return;
        }

        var right = ReferenceEquals(list, RightCode);
        list.Focus();
        if (e.ClickCount >= 2)
        {
            viewModel.SelectWord(right, row, column);
            _selectingList = null;
            _selectDragged = false;
            if (list.IsMouseCaptured)
            {
                list.ReleaseMouseCapture();
            }
        }
        else
        {
            viewModel.SetCodeCaret(right, row, column, Keyboard.Modifiers == ModifierKeys.Shift);
            _selectingList = list;
            _selectOrigin = e.GetPosition(list);
            _selectDragged = false;
            list.CaptureMouse();
        }

        e.Handled = true;
    }

    private void Code_PreviewMouseMove(object sender, MouseEventArgs e)
    {
        if (_selectingList is null || !ReferenceEquals(sender, _selectingList) || e.LeftButton != MouseButtonState.Pressed)
        {
            return;
        }

        if (DataContext is not MainViewModel viewModel)
        {
            return;
        }

        if (!_selectDragged)
        {
            var moved = e.GetPosition(_selectingList) - _selectOrigin;
            if (Math.Abs(moved.X) < 4 && Math.Abs(moved.Y) < 4)
            {
                return;
            }

            _selectDragged = true;
        }

        if (!TryHitCode(_selectingList, e.GetPosition(_selectingList), out var row, out var column))
        {
            return;
        }

        viewModel.SetCodeCaret(ReferenceEquals(_selectingList, RightCode), row, column, extend: true);
        e.Handled = true;
    }

    private void Code_PreviewMouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (_selectingList is null || !ReferenceEquals(sender, _selectingList))
        {
            return;
        }

        _selectingList = null;
        _selectDragged = false;
        if (sender is ListBox list && list.IsMouseCaptured)
        {
            list.ReleaseMouseCapture();
        }
    }

    private static bool TryHitCode(ListBox list, Point point, out int row, out int column)
    {
        row = -1;
        column = 0;
        if (list.InputHitTest(point) is not DependencyObject hit)
        {
            return false;
        }

        var codeRow = FindParent<DiffCodeRow>(hit);
        if (codeRow?.DataContext is not DiffRowItem || codeRow.CodeHost is null)
        {
            return false;
        }

        row = list.Items.IndexOf(codeRow.DataContext);
        if (row < 0)
        {
            return false;
        }

        if (!codeRow.IsCodeSource(hit))
        {
            return false;
        }

        column = codeRow.ColumnAt(Mouse.GetPosition(codeRow.CodeHost));
        return true;
    }

    private static T? FindParent<T>(DependencyObject? node) where T : DependencyObject
    {
        while (node is not null)
        {
            if (node is T match)
            {
                return match;
            }

            node = ElementTree.Parent(node);
        }

        return null;
    }

    private void CodeList_PreviewMouseWheel(object sender, MouseWheelEventArgs e)
    {
        if (Keyboard.Modifiers != ModifierKeys.Control || DataContext is not MainViewModel viewModel)
        {
            return;
        }

        viewModel.AdjustZoom(e.Delta > 0 ? 1 : -1);
        e.Handled = true;
    }

    private void ScrollCodeTo(MainViewModel viewModel)
    {
        if (viewModel.ScrollIndex < 0)
        {
            return;
        }

        _syncingVerticalScroll = true;
        ScrollListTo(LeftCode, viewModel.ScrollIndex, viewModel.ScrollOnRight ? -1 : viewModel.ScrollColumn);
        if (RightCode.IsVisible && RightCode.ActualWidth > 1)
        {
            ScrollListTo(RightCode, viewModel.ScrollIndex, viewModel.ScrollOnRight ? viewModel.ScrollColumn : -1);
        }

        _syncingVerticalScroll = false;
        Dispatcher.BeginInvoke(() =>
        {
            _syncingVerticalScroll = true;
            ScrollListTo(LeftCode, viewModel.ScrollIndex, viewModel.ScrollOnRight ? -1 : viewModel.ScrollColumn);
            if (RightCode.IsVisible && RightCode.ActualWidth > 1)
            {
                ScrollListTo(RightCode, viewModel.ScrollIndex, viewModel.ScrollOnRight ? viewModel.ScrollColumn : -1);
            }

            _syncingVerticalScroll = false;
        }, DispatcherPriority.Loaded);
    }

    private void ScrollListTo(ListBox list, int index, int column)
    {
        if (index < 0 || index >= list.Items.Count || list.ActualHeight < 1)
        {
            return;
        }

        var viewer = FindScrollViewer(list);
        if (viewer is null)
        {
            return;
        }

        var viewport = viewer.ViewportHeight;
        var offset = viewport > 1 ? Math.Max(0, index - (viewport - 1) / 2) : index;
        viewer.ScrollToVerticalOffset(offset);
        if (column < 0 || DataContext is not MainViewModel viewModel || viewModel.WrapLines)
        {
            return;
        }

        var line = viewModel.ScrollOnRight ? viewModel.Rows[index].RightText : viewModel.Rows[index].LeftText;
        var prefix = column >= line.Length ? line : line[..column];
        var x = 112 + CodeTextMetrics.Width(prefix, viewModel.Zoom, VisualTreeHelper.GetDpi(list).PixelsPerDip);
        var width = viewer.ViewportWidth;
        if (width > 1 && (x < viewer.HorizontalOffset + 24 || x > viewer.HorizontalOffset + width - 48))
        {
            viewer.ScrollToHorizontalOffset(Math.Max(0, x - (width * 0.25)));
        }
    }

    private void LeftCode_ScrollChanged(object sender, ScrollChangedEventArgs e) =>
        SyncVerticalScroll(e, LeftCode, RightCode);

    private void RightCode_ScrollChanged(object sender, ScrollChangedEventArgs e) =>
        SyncVerticalScroll(e, RightCode, LeftCode);

    private void SyncVerticalScroll(ScrollChangedEventArgs e, ListBox source, ListBox target)
    {
        if (_syncingVerticalScroll || Math.Abs(e.VerticalChange) < 0.01)
        {
            return;
        }

        var sourceViewer = FindScrollViewer(source);
        var targetViewer = FindScrollViewer(target);
        if (sourceViewer is null || targetViewer is null)
        {
            return;
        }

        if (Math.Abs(sourceViewer.VerticalOffset - targetViewer.VerticalOffset) < 0.1)
        {
            return;
        }

        _syncingVerticalScroll = true;
        targetViewer.ScrollToVerticalOffset(sourceViewer.VerticalOffset);
        _syncingVerticalScroll = false;
    }

    private void CenterSplitter_DragCompleted(object sender, DragCompletedEventArgs e)
    {
        PreserveSplitRatio(LeftColumn, RightColumn);
        ScheduleLayout();
    }

    private void CodePane_SizeChanged(object sender, SizeChangedEventArgs e)
    {
        if (DataContext is MainViewModel { WrapLines: true })
        {
            ScheduleLayout();
        }
    }

    private void ScheduleLayout()
    {
        _layoutTimer.Stop();
        _layoutTimer.Start();
    }

    private void RefreshCodeLayout()
    {
        if (DataContext is not MainViewModel viewModel || LeftCode.ActualWidth <= 0 || RightCode.ActualWidth <= 0)
        {
            return;
        }

        var dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
        var horizontal = viewModel.WrapLines ? ScrollBarVisibility.Disabled : ScrollBarVisibility.Auto;
        ScrollViewer.SetHorizontalScrollBarVisibility(LeftCode, horizontal);
        ScrollViewer.SetHorizontalScrollBarVisibility(RightCode, horizontal);
        if (!viewModel.WrapLines)
        {
            viewModel.UpdateCodeWidths(dpi);
            viewModel.ResetRowHeights();
            return;
        }

        viewModel.ApplyWrappedHeights(TextViewportWidth(LeftCode), TextViewportWidth(RightCode), dpi);
    }

    private static double TextViewportWidth(ListBox list)
    {
        var viewer = FindScrollViewer(list);
        var viewport = viewer?.ViewportWidth ?? list.ActualWidth;
        return Math.Max(80, viewport - 76);
    }

    private void HunkList_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_syncingHunkSelection || DataContext is not MainViewModel viewModel || sender is not ListView list)
        {
            return;
        }

        if (list.SelectedIndex != viewModel.CurrentHunkIndex)
        {
            viewModel.CurrentHunkIndex = list.SelectedIndex;
        }
    }

    private void SyncHunkSelection()
    {
        if (DataContext is not MainViewModel viewModel)
        {
            return;
        }

        if (HunkList.SelectedIndex == viewModel.CurrentHunkIndex)
        {
            return;
        }

        _syncingHunkSelection = true;
        HunkList.SelectedIndex = viewModel.CurrentHunkIndex;
        if (viewModel.CurrentHunkIndex >= 0 && viewModel.CurrentHunkIndex < HunkList.Items.Count)
        {
            HunkList.ScrollIntoView(HunkList.Items[viewModel.CurrentHunkIndex]);
        }

        _syncingHunkSelection = false;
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
}
