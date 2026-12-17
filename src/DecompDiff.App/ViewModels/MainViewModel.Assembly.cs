using System.Collections.ObjectModel;
using System.IO;
using System.Text;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DecompDiff.Core.Models;
using DecompDiff.Decompiler;

namespace DecompDiff.App.ViewModels;

public partial class MainViewModel
{
    private DotNetAssemblySession? _session;
    private string? _assemblySource;
    private string _assemblyTitle = "DLL 디컴파일";
    private int _assemblyGeneration;
    private List<DotNetNode> _assemblyRoots = [];

    public ObservableCollection<AssemblyNodeViewModel> AssemblyNodes { get; } = [];

    [ObservableProperty]
    private string _assemblySearch = "";

    [ObservableProperty]
    private bool _showCompilerMembers;

    partial void OnAssemblySearchChanged(string value) => RefreshAssemblyTree();

    partial void OnShowCompilerMembersChanged(bool value) => RefreshAssemblyTree();

    [RelayCommand(CanExecute = nameof(CanOpenAssembly))]
    private async Task OpenAssemblyAsync()
    {
        var path = _dialogs.PickAssemblyFile("디컴파일할 .NET 어셈블리");
        if (!string.IsNullOrWhiteSpace(path))
        {
            await OpenDotNetAssemblyAsync(path).ConfigureAwait(true);
        }
    }

    [RelayCommand(CanExecute = nameof(CanUseAssembly))]
    private async Task DecompileWholeAssemblyAsync()
    {
        if (IsBusy || _session is null)
        {
            return;
        }

        _operation = new CancellationTokenSource();
        var token = _operation.Token;
        IsBusy = true;
        ProgressIndeterminate = true;
        ClearBanner();
        try
        {
            StatusText = "어셈블리 전체를 디컴파일하는 중...";
            var session = _session;
            var source = await Task.Run(session.DecompileWholeModule, token).ConfigureAwait(true);
            ShowAssemblySource(source, _assemblyTitle + " 전체");
            StatusText = "어셈블리 전체를 디컴파일했습니다.";
        }
        catch (OperationCanceledException)
        {
            SetBanner("cancel", "디컴파일 작업을 취소했습니다.", BannerLevel.Warning);
            StatusText = "작업을 취소했습니다.";
        }
        catch (Exception exception)
        {
            SetBanner("assembly", "전체 디컴파일에 실패했습니다. " + exception.Message, BannerLevel.Error);
            StatusText = "전체 디컴파일에 실패했습니다.";
        }
        finally
        {
            FinishAssemblyOperation();
        }
    }

    [RelayCommand(CanExecute = nameof(CanUseAssembly))]
    private async Task ExportAssemblyAsync()
    {
        if (IsBusy || _session is null)
        {
            return;
        }

        var folder = _dialogs.PickFolder("디컴파일한 C# 프로젝트를 저장할 폴더");
        if (string.IsNullOrWhiteSpace(folder))
        {
            return;
        }

        if (Directory.EnumerateFileSystemEntries(folder).Any()
            && !_dialogs.Confirm("선택한 폴더에 파일이 있습니다. 디컴파일 결과를 그 폴더에 쓸까요?", "프로젝트 저장"))
        {
            StatusText = "프로젝트 저장을 취소했습니다.";
            return;
        }

        _operation = new CancellationTokenSource();
        var token = _operation.Token;
        IsBusy = true;
        ProgressIndeterminate = true;
        ClearBanner();
        try
        {
            StatusText = "C# 프로젝트를 저장하는 중...";
            var session = _session;
            var files = await Task.Run(() => session.ExportProject(folder, token), token).ConfigureAwait(true);
            FinishSave(folder, ShownFiles(files));
        }
        catch (OperationCanceledException)
        {
            SetBanner("cancel", "프로젝트 저장을 취소했습니다. 이미 쓴 파일은 폴더에 남아 있습니다.", BannerLevel.Warning);
            StatusText = "프로젝트 저장을 취소했습니다.";
        }
        catch (Exception exception)
        {
            SetBanner("assembly", "프로젝트를 저장하지 못했습니다. " + exception.Message, BannerLevel.Error);
            StatusText = "프로젝트 저장에 실패했습니다.";
        }
        finally
        {
            FinishAssemblyOperation();
        }
    }

    public async Task OpenDotNetAssemblyAsync(string? path)
    {
        if (IsBusy)
        {
            return;
        }

        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
        {
            SetBanner("assembly", "어셈블리 파일을 찾을 수 없습니다.", BannerLevel.Warning);
            return;
        }

        _operation = new CancellationTokenSource();
        var token = _operation.Token;
        IsBusy = true;
        ProgressIndeterminate = true;
        ClearBanner();
        try
        {
            StatusText = "어셈블리를 여는 중...";
            var session = await Task.Run(() => _dotNet.Open(path), token).ConfigureAwait(true);
            _session?.Dispose();
            _session = session;
            _assemblyRoots = session.Roots.ToList();
            _assemblyTitle = session.Info.Name;
            AssemblySearch = "";
            RefreshAssemblyTree();
            var root = AssemblyNodes.FirstOrDefault();
            if (root is not null)
            {
                var source = await Task.Run(() => session.Decompile(root.Model), token).ConfigureAwait(true);
                ShowAssemblySource(source, session.Info.Name);
            }

            StatusText = $"{session.Info.Name} {session.Info.Version} 을 열었습니다. 형식 {session.Info.TypeCount}개";
            DecompileWholeAssemblyCommand.NotifyCanExecuteChanged();
            ExportAssemblyCommand.NotifyCanExecuteChanged();
        }
        catch (OperationCanceledException)
        {
            SetBanner("cancel", "어셈블리 열기를 취소했습니다.", BannerLevel.Warning);
            StatusText = "작업을 취소했습니다.";
        }
        catch (Exception exception)
        {
            var message = exception.InnerException?.Message ?? exception.Message;
            SetBanner("assembly", message, BannerLevel.Error);
            StatusText = "어셈블리를 열지 못했습니다.";
        }
        finally
        {
            FinishAssemblyOperation();
        }
    }

    public async Task SelectAssemblyNodeAsync(AssemblyNodeViewModel? node)
    {
        if (node is null || IsBusy || _session is null)
        {
            return;
        }

        var generation = ++_assemblyGeneration;
        _operation = new CancellationTokenSource();
        var token = _operation.Token;
        IsBusy = true;
        ProgressIndeterminate = true;
        try
        {
            StatusText = node.Name + " 디컴파일 중...";
            var session = _session;
            var model = node.Model;
            var source = await Task.Run(() => session.Decompile(model), token).ConfigureAwait(true);
            if (generation != _assemblyGeneration)
            {
                return;
            }

            ShowAssemblySource(source, node.Name);
            StatusText = node.KindLabel + " " + node.Name + " 을 표시했습니다.";
        }
        catch (OperationCanceledException)
        {
            StatusText = "디컴파일을 취소했습니다.";
        }
        catch (Exception exception)
        {
            SetBanner("assembly", node.Name + " 디컴파일에 실패했습니다. " + exception.Message, BannerLevel.Error);
            StatusText = "디컴파일에 실패했습니다.";
        }
        finally
        {
            if (generation == _assemblyGeneration)
            {
                FinishAssemblyOperation();
            }
        }
    }

    private void SaveAssemblySource()
    {
        if (string.IsNullOrEmpty(_assemblySource))
        {
            return;
        }

        var path = _dialogs.PickSaveFile("C# 소스 저장", "C# 소스 (*.cs)|*.cs", SaveFileName(_assemblyTitle));
        if (string.IsNullOrWhiteSpace(path))
        {
            StatusText = "소스 저장을 취소했습니다.";
            return;
        }

        try
        {
            File.WriteAllText(path, _assemblySource, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
            FinishSave(Path.GetDirectoryName(path) ?? "", new[] { Path.GetFileName(path) });
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            SetBanner("save", "소스를 저장하지 못했습니다. " + exception.Message, BannerLevel.Error);
        }
    }

    private void RestoreAssemblyDisplay()
    {
        DetailFileTitle = _assemblyTitle;
        if (!string.IsNullOrEmpty(_assemblySource))
        {
            ShowSingleSource(_assemblySource, left: true);
            DiffSummary = "DLL 디컴파일";
            return;
        }

        ClearDiff();
        DiffSummary = "디컴파일 전";
        EmptyMessage = ".NET DLL 또는 EXE를 연 뒤 왼쪽 트리에서 형식이나 멤버를 선택하세요.";
    }

    private void ShowAssemblySource(string source, string title)
    {
        _assemblySource = source;
        _assemblyTitle = string.IsNullOrWhiteSpace(title) ? "DLL 디컴파일" : title;
        DetailFileTitle = _assemblyTitle;
        ShowSingleSource(source, left: true);
        DiffSummary = "DLL 디컴파일";
        SaveDisplayedCommand.NotifyCanExecuteChanged();
    }

    [RelayCommand]
    private void ExpandAssembly() =>
        TreeExpansion.ExpandOne(AssemblyNodes, node => node.Children, node => node.IsExpanded, (node, value) => node.IsExpanded = value);

    [RelayCommand]
    private void CollapseAssembly() =>
        TreeExpansion.CollapseOne(AssemblyNodes, node => node.Children, node => node.IsExpanded, (node, value) => node.IsExpanded = value);

    private void RefreshAssemblyTree()
    {
        AssemblyNodes.Clear();
        foreach (var root in _assemblyRoots)
        {
            var node = ProjectNode(root, AssemblySearch, ShowCompilerMembers);
            if (node is not null)
            {
                AssemblyNodes.Add(node);
            }
        }
    }

    private static AssemblyNodeViewModel? ProjectNode(DotNetNode node, string search, bool showGenerated)
    {
        if (!showGenerated && node.IsCompilerGenerated)
        {
            return null;
        }

        var matched = string.IsNullOrWhiteSpace(search)
            || node.Name.Contains(search, StringComparison.OrdinalIgnoreCase);
        var childSearch = matched ? "" : search;
        var children = new ObservableCollection<AssemblyNodeViewModel>();
        foreach (var child in node.Children)
        {
            var projected = ProjectNode(child, childSearch, showGenerated);
            if (projected is not null)
            {
                children.Add(projected);
            }
        }

        if (!matched && children.Count == 0)
        {
            return null;
        }

        return new AssemblyNodeViewModel
        {
            Name = node.Name,
            KindLabel = node.KindLabel,
            IsCompilerGenerated = node.IsCompilerGenerated,
            Model = node,
            Children = children
        };
    }

    private void FinishAssemblyOperation()
    {
        IsBusy = false;
        ProgressIndeterminate = false;
        _operation?.Dispose();
        _operation = null;
        NotifyFileCommands();
        SaveDisplayedCommand.NotifyCanExecuteChanged();
        DecompileWholeAssemblyCommand.NotifyCanExecuteChanged();
        ExportAssemblyCommand.NotifyCanExecuteChanged();
    }

    private bool CanOpenAssembly() => !IsBusy;

    private bool CanUseAssembly() => !IsBusy && _session is not null;

    private static IReadOnlyList<string> ShownFiles(IReadOnlyList<string> files)
    {
        if (files.Count <= 40)
        {
            return files;
        }

        return files.Take(39).Append($"외 {files.Count - 39}개 파일").ToList();
    }

    private static string SaveFileName(string title)
    {
        var name = title;
        var paren = name.IndexOf('(');
        if (paren > 0)
        {
            name = name[..paren];
        }

        foreach (var invalid in Path.GetInvalidFileNameChars())
        {
            name = name.Replace(invalid, '_');
        }

        name = name.Trim();
        return (string.IsNullOrWhiteSpace(name) ? "Decompiled" : name) + ".cs";
    }
}
