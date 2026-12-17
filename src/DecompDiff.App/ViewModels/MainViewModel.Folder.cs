using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.Windows;
using System.Windows.Data;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DecompDiff.Core.Models;
using DecompDiff.Core.Services;

namespace DecompDiff.App.ViewModels;

public enum WorkKind
{
    Assembly,
    Decompile,
    Folder,
    Compare
}

public partial class MainViewModel
{
    private readonly FolderReportWriter _folderReports = new();
    private readonly Dictionary<string, FolderFileItem> _folderIndex = new(StringComparer.OrdinalIgnoreCase);
    private FolderComparisonResult? _folderResult;
    private ICollectionView? _folderView;
    private CancellationTokenSource? _detailCts;
    private int _detailGeneration;
    private bool _folderBatch;
    private bool _exporting;

    public IReadOnlyList<string> StatusFilters { get; } =
    [
        "전체",
        "동일",
        "수정됨",
        "A에만 존재",
        "B에만 존재",
        "비교 오류",
        "처리 중",
        "대기 중"
    ];

    [ObservableProperty]
    private string _folderAPath = "";

    [ObservableProperty]
    private string _folderBPath = "";

    [ObservableProperty]
    private string _folderSearch = "";

    [ObservableProperty]
    private string _statusFilter = "전체";

    [ObservableProperty]
    private bool _showChangedOnly;

    [ObservableProperty]
    private bool _showFolderTree;

    [ObservableProperty]
    private bool _showDetailPane = true;

    [ObservableProperty]
    private string _detailFileTitle = "파일을 선택하면 좌우 소스가 표시됩니다.";

    [ObservableProperty]
    private string _lastSavedFolder = "";

    private WorkKind _workKind = WorkKind.Assembly;

    public bool IsAssemblyMode => _workKind == WorkKind.Assembly;

    public bool IsDecompileMode => _workKind == WorkKind.Decompile;

    public bool IsFolderMode => _workKind == WorkKind.Folder;

    public bool IsSingleMode => _workKind == WorkKind.Compare;

    public bool ShowCompareOptions => !IsDecompileMode && !IsAssemblyMode;

    public ObservableCollection<FolderTreeNode> FolderTree { get; } = [];

    public GridLength FolderListLength => IsFolderMode ? new GridLength(2, GridUnitType.Star) : new GridLength(0);

    public double FolderListMinHeight => IsFolderMode ? 96 : 0;

    public bool ShowCodePane => IsDecompileMode || IsSingleMode || IsAssemblyMode;

    public bool ShowWorkDetail => ShowCodePane || ShowDetailPane;

    public GridLength DetailPaneLength => ShowCodePane
        ? new GridLength(1, GridUnitType.Star)
        : ShowDetailPane ? new GridLength(3, GridUnitType.Star) : new GridLength(0);

    public GridLength DetailSplitterLength => IsFolderMode && ShowDetailPane ? new GridLength(6) : new GridLength(0);

    public GridLength HunkListLength => new GridLength(0);

    public GridLength AssemblyTreeLength => IsAssemblyMode ? new GridLength(320) : new GridLength(0);

    public double AssemblyTreeMinWidth => IsAssemblyMode ? 180 : 0;

    public GridLength AssemblyTreeSplitterLength => IsAssemblyMode ? new GridLength(6) : new GridLength(0);

    [ObservableProperty]
    private string _folderSummary = "폴더를 선택하면 .class 파일을 상대 경로로 비교합니다.";

    [ObservableProperty]
    private double _folderPercent;

    [ObservableProperty]
    private bool _progressIndeterminate;

    [ObservableProperty]
    private ObservableCollection<FolderFileItem> _folderFiles = [];

    [ObservableProperty]
    private FolderFileItem? _selectedFolderFile;

    public ICollectionView FolderFilesView
    {
        get
        {
            if (_folderView is null)
            {
                _folderView = CollectionViewSource.GetDefaultView(FolderFiles);
                _folderView.Filter = FilterFolderFile;
                if (_folderView.SortDescriptions.Count == 0)
                {
                    _folderView.SortDescriptions.Add(new SortDescription(nameof(FolderFileItem.RelativePath), ListSortDirection.Ascending));
                }

                if (_folderView is ICollectionViewLiveShaping live)
                {
                    live.LiveFilteringProperties.Add(nameof(FolderFileItem.Status));
                    live.IsLiveFiltering = true;
                }
            }

            return _folderView;
        }
    }

    [RelayCommand(CanExecute = nameof(CanSelect))]
    private void BrowseFolderA()
    {
        var path = _dialogs.PickFolder("기준 폴더 A");
        if (!string.IsNullOrWhiteSpace(path))
        {
            FolderAPath = path;
        }
    }

    [RelayCommand(CanExecute = nameof(CanSelect))]
    private void BrowseFolderB()
    {
        var path = _dialogs.PickFolder("비교 폴더 B");
        if (!string.IsNullOrWhiteSpace(path))
        {
            FolderBPath = path;
        }
    }

    [RelayCommand(CanExecute = nameof(CanCompareFolders))]
    private async Task CompareFoldersAsync()
    {
        if (IsBusy)
        {
            return;
        }

        var left = FolderAPath?.Trim() ?? "";
        var right = FolderBPath?.Trim() ?? "";
        if (!Directory.Exists(left) || !Directory.Exists(right))
        {
            SetBanner("folder", "기준 폴더와 비교 폴더를 모두 지정하세요. 경로는 직접 입력하거나 찾아보기로 고를 수 있습니다.", BannerLevel.Warning);
            return;
        }

        _operation = new CancellationTokenSource();
        var token = _operation.Token;
        IsBusy = true;
        _folderBatch = true;
        ProgressIndeterminate = false;
        FolderPercent = 0;
        ClearBanner();
        if (string.Equals(Path.GetFullPath(left), Path.GetFullPath(right), StringComparison.OrdinalIgnoreCase))
        {
            SetBanner("folder", "같은 폴더를 양쪽에 선택했습니다. 비교는 계속합니다.", BannerLevel.Warning);
        }

        var service = FolderService();
        var plan = service.CreatePlan(left, right);
        ReplaceFolderFiles(plan);
        StatusText = $"폴더 비교를 시작합니다. 전체 {plan.Total}개";
        var progress = new Progress<FolderComparisonProgress>(UpdateFolderProgress);
        try
        {
            await service.ExecuteAsync(plan, CurrentOptions(), progress, token).ConfigureAwait(true);
            StatusText = plan.Cancelled
                ? "폴더 비교를 취소했습니다. " + FolderSummary
                : "폴더 비교를 마쳤습니다. " + FolderSummary;
        }
        catch (OperationCanceledException)
        {
            plan.Cancelled = true;
            RefreshVisibleFolderItems();
            FolderSummary = BuildFolderSummary();
            StatusText = "폴더 비교를 취소했습니다. " + FolderSummary;
            SetBanner("folder", "폴더 비교를 취소했습니다. 아직 처리하지 않은 파일은 대기 상태로 남아 있습니다.", BannerLevel.Warning);
        }
        catch (Exception exception)
        {
            SetBanner("folder", "폴더 비교 중 오류가 발생했습니다. " + exception.Message, BannerLevel.Error);
            StatusText = "폴더 비교에 실패했습니다.";
        }
        finally
        {
            _folderBatch = false;
            IsBusy = false;
            ProgressIndeterminate = false;
            _operation.Dispose();
            _operation = null;
            NotifyFileCommands();
            ExportFolderCommand.NotifyCanExecuteChanged();
            CompareFoldersCommand.NotifyCanExecuteChanged();
        }
    }

    [RelayCommand(CanExecute = nameof(CanExportFolder))]
    private async Task ExportFolderAsync()
    {
        if (IsBusy || _folderResult is null)
        {
            return;
        }

        var suggested = FolderReportNames.Suggest(_folderResult.LeftRoot);
        var initial = Directory.Exists(LastSavedFolder) ? LastSavedFolder : null;
        var choice = _dialogs.PickHtmlReport(suggested, initial);
        if (choice is null)
        {
            StatusText = "HTML 리포트 저장을 취소했습니다.";
            return;
        }

        var folder = choice.Folder.Trim();
        var fileName = FolderReportNames.NormalizeUserFileName(choice.FileName);
        if (string.IsNullOrWhiteSpace(folder) || File.Exists(folder))
        {
            SetBanner("folder-save", "저장 위치가 파일이라 폴더를 만들 수 없습니다.", BannerLevel.Error);
            return;
        }

        var target = Path.Combine(folder, fileName);
        if (File.Exists(target) && !_dialogs.Confirm("같은 이름의 HTML 리포트가 있습니다. 덮어쓸까요? 원본 .class 파일은 변경하지 않습니다.", "HTML 리포트 저장"))
        {
            StatusText = "HTML 리포트 저장을 취소했습니다.";
            return;
        }

        _operation = new CancellationTokenSource();
        var token = _operation.Token;
        IsBusy = true;
        _exporting = true;
        ProgressIndeterminate = true;
        try
        {
            var details = await BuildReportDetailsAsync(token).ConfigureAwait(true);
            var written = _folderReports.Export(folder, _folderResult, details, fileName);
            FinishSave(folder, written);
        }
        catch (OperationCanceledException)
        {
            StatusText = "HTML 리포트 저장을 취소했습니다.";
            SetBanner("folder-save", "HTML 리포트 저장을 취소했습니다. 파일은 만들지 않았습니다.", BannerLevel.Warning);
        }
        catch (Exception exception)
        {
            SetBanner("folder-save", "폴더 비교 결과를 저장하지 못했습니다. " + exception.Message, BannerLevel.Error);
        }
        finally
        {
            _exporting = false;
            IsBusy = false;
            ProgressIndeterminate = false;
            _operation?.Dispose();
            _operation = null;
            NotifyFileCommands();
            ExportFolderCommand.NotifyCanExecuteChanged();
        }
    }

    partial void OnSelectedFolderFileChanged(FolderFileItem? value)
    {
        if (value is null || _folderBatch || _exporting)
        {
            return;
        }

        _ = ShowFolderDetailAsync(value);
    }

    partial void OnFolderSearchChanged(string value) => RefreshFolderPresentation();

    partial void OnStatusFilterChanged(string value) => RefreshFolderPresentation();

    public bool ViewingAllFiles => !ShowChangedOnly;

    partial void OnShowChangedOnlyChanged(bool value)
    {
        OnPropertyChanged(nameof(ViewingAllFiles));
        RefreshFolderPresentation();
    }

    partial void OnShowFolderTreeChanged(bool value)
    {
        if (value)
        {
            RebuildFolderTree();
        }
    }

    partial void OnShowDetailPaneChanged(bool value) => NotifyWorkLayout();

    private void NotifyWorkKind()
    {
        OnPropertyChanged(nameof(IsAssemblyMode));
        OnPropertyChanged(nameof(IsDecompileMode));
        OnPropertyChanged(nameof(IsFolderMode));
        OnPropertyChanged(nameof(IsSingleMode));
        OnPropertyChanged(nameof(ShowCompareOptions));
        OnPropertyChanged(nameof(IsCSharpCode));
        NotifyWorkLayout();
        NotifyFileCommands();
        CompareFoldersCommand.NotifyCanExecuteChanged();
        ExportFolderCommand.NotifyCanExecuteChanged();
        SaveDisplayedCommand.NotifyCanExecuteChanged();
    }

    private void NotifyWorkLayout()
    {
        OnPropertyChanged(nameof(FolderListLength));
        OnPropertyChanged(nameof(FolderListMinHeight));
        OnPropertyChanged(nameof(ShowCodePane));
        OnPropertyChanged(nameof(ShowWorkDetail));
        OnPropertyChanged(nameof(DetailPaneLength));
        OnPropertyChanged(nameof(DetailSplitterLength));
        OnPropertyChanged(nameof(HunkListLength));
        OnPropertyChanged(nameof(AssemblyTreeLength));
        OnPropertyChanged(nameof(AssemblyTreeMinWidth));
        OnPropertyChanged(nameof(AssemblyTreeSplitterLength));
    }

    [RelayCommand]
    private void SelectAssemblyMode() => TrySetWorkKind(WorkKind.Assembly);

    [RelayCommand]
    private void SelectDecompileMode() => TrySetWorkKind(WorkKind.Decompile);

    [RelayCommand]
    private void SelectFolderMode() => TrySetWorkKind(WorkKind.Folder);

    [RelayCommand]
    private void SelectSingleMode() => TrySetWorkKind(WorkKind.Compare);

    private void TrySetWorkKind(WorkKind kind)
    {
        if (_workKind == kind)
        {
            return;
        }

        if (IsBusy && !_dialogs.Confirm("진행 중인 작업을 취소하고 화면을 바꿀까요? 입력한 경로와 이미 끝난 비교 결과는 유지합니다.", "작업 모드"))
        {
            NotifyWorkKind();
            return;
        }

        if (IsBusy)
        {
            Cancel();
        }

        _workKind = kind;
        ResetCodeFind();
        NotifyWorkKind();
        if (kind == WorkKind.Compare && _singleDiff is not null)
        {
            ApplyDiff(_singleDiff, compared: true);
            _visibleA = _outcomeA;
            _visibleB = _outcomeB;
        }
        else if (kind == WorkKind.Compare)
        {
            ClearDiff();
            DetailFileTitle = "단일 파일 비교";
        }
        else if (kind == WorkKind.Decompile)
        {
            RestoreSoloDisplay();
        }
        else if (kind == WorkKind.Assembly)
        {
            RestoreAssemblyDisplay();
        }
        else if (kind == WorkKind.Folder)
        {
            RestoreFolderDisplay();
        }
    }

    private void RestoreFolderDisplay()
    {
        if (SelectedFolderFile is { } item)
        {
            ShowDetailPane = true;
            ClearDiff();
            DetailFileTitle = item.RelativePath;
            EmptyMessage = item.RelativePath + " 상세 비교를 불러오는 중...";
            _ = ShowFolderDetailAsync(item);
            return;
        }

        ClearDiff();
        DetailFileTitle = "파일을 선택하면 좌우 소스가 표시됩니다.";
        EmptyMessage = "폴더를 비교한 뒤 목록에서 파일을 선택하세요.";
    }

    private void RestoreSoloDisplay()
    {
        DetailFileTitle = string.IsNullOrWhiteSpace(FileA.FileName) ? "단일 파일 디컴파일" : FileA.FileName;
        if (_soloOutcome?.Success == true && !string.IsNullOrEmpty(_soloOutcome.Source))
        {
            _visibleA = _soloOutcome;
            ApplyOutcome(FileA, _soloOutcome);
            ShowSingleSource(_soloOutcome.Source, left: true);
            DiffSummary = "디컴파일 결과";
            return;
        }

        ClearDiff();
        DiffSummary = "디컴파일 전";
        EmptyMessage = "디컴파일할 .class 파일을 선택한 뒤 디컴파일을 실행하세요.";
    }

    [RelayCommand]
    private void ToggleFolderTree() => ShowFolderTree = !ShowFolderTree;

    [RelayCommand]
    private void ExpandFolderTree() =>
        TreeExpansion.ExpandOne(FolderTree, node => node.Children, node => node.IsExpanded, (node, value) => node.IsExpanded = value);

    [RelayCommand]
    private void CollapseFolderTree() =>
        TreeExpansion.CollapseOne(FolderTree, node => node.Children, node => node.IsExpanded, (node, value) => node.IsExpanded = value);

    [RelayCommand]
    private void ToggleDetailPane() => ShowDetailPane = !ShowDetailPane;

    [RelayCommand]
    private void ShowAllFiles() => ShowChangedOnly = false;

    [RelayCommand]
    private void ShowChangedFiles() => ShowChangedOnly = true;

    [RelayCommand(CanExecute = nameof(CanOpenSavedFolder))]
    private void OpenSavedFolder()
    {
        if (!_dialogs.OpenFolder(LastSavedFolder))
        {
            SetBanner("folder", "저장 폴더를 열지 못했습니다. 결과 파일은 저장되어 있습니다.", BannerLevel.Warning);
        }
    }

    [RelayCommand(CanExecute = nameof(CanSaveDisplayed))]
    private void SaveDisplayed()
    {
        if (IsAssemblyMode)
        {
            SaveAssemblySource();
            return;
        }

        var outcomeA = IsDecompileMode ? _soloOutcome : _visibleA ?? _outcomeA;
        var outcomeB = IsDecompileMode ? null : _visibleB ?? _outcomeB;
        if (outcomeA is null && outcomeB is null)
        {
            return;
        }

        var folder = _dialogs.PickFolder("화면에 표시된 소스를 저장할 폴더");
        if (string.IsNullOrWhiteSpace(folder))
        {
            return;
        }

        var request = new ComparisonExportRequest
        {
            FileA = FileA.Inspection ?? _singleFileA ?? new ClassFileInspection(),
            FileB = IsDecompileMode ? new ClassFileInspection() : FileB.Inspection ?? _singleFileB ?? new ClassFileInspection(),
            OutcomeA = outcomeA,
            OutcomeB = outcomeB,
            Diff = IsDecompileMode ? null : _diff,
            Options = CurrentOptions(),
            ExecutedAt = DateTimeOffset.Now,
            ComparisonCompleted = !IsDecompileMode && _diff is not null && (_visibleA is null || ReferenceEquals(_diff, _singleDiff) || outcomeA?.Success == true),
            WorkError = null
        };
        var targets = _reportWriter.GetOutputPaths(folder, request);
        if (targets.Any(File.Exists) && !_dialogs.Confirm("선택한 폴더에 같은 이름의 결과 파일이 있습니다. 덮어쓸까요? 원본 .class 파일은 변경하지 않습니다.", "소스 저장"))
        {
            StatusText = "소스 저장을 취소했습니다.";
            return;
        }

        var result = _reportWriter.Export(folder, request);
        if (!result.Success)
        {
            SetBanner("save", result.ErrorMessage ?? "소스를 저장하지 못했습니다.", BannerLevel.Error);
            return;
        }

        FinishSave(folder, result.WrittenFiles);
    }

    [RelayCommand]
    private void OpenDiff(FolderFileItem? item)
    {
        if (item is null || !item.CanOpenDiff)
        {
            return;
        }

        ShowDetailPane = true;
        DetailFileTitle = item.RelativePath;
        if (ReferenceEquals(SelectedFolderFile, item))
        {
            _ = ShowFolderDetailAsync(item);
            return;
        }

        SelectedFolderFile = item;
    }

    private async Task ShowFolderDetailAsync(FolderFileItem item)
    {
        var previous = _detailCts;
        var cts = new CancellationTokenSource();
        previous?.Cancel();
        _detailCts = cts;
        _operation = cts;
        var generation = ++_detailGeneration;
        var token = cts.Token;
        IsBusy = true;
        ProgressIndeterminate = true;
        try
        {
            var model = item.Model;
            if (model.Status is FolderFileStatus.Pending or FolderFileStatus.Running)
            {
                StatusText = model.RelativePath + " · " + model.StatusText;
                return;
            }

            DetailFileTitle = model.RelativePath;
            ShowDetailPane = true;
            PresentFolderSlots(model);
            if (model.Status == FolderFileStatus.Error)
            {
                _visibleA = null;
                _visibleB = null;
                ClearDiff();
                var message = string.IsNullOrWhiteSpace(model.ErrorMessage)
                    ? "이 파일을 비교하지 못했습니다."
                    : model.ErrorMessage;
                EmptyMessage = message;
                SetBanner("folder-file", model.RelativePath + Environment.NewLine + message, BannerLevel.Error);
                StatusText = model.RelativePath + " · 비교 오류";
                return;
            }

            if (model.LeftPath is null)
            {
                _visibleA = null;
                FileA.Status = "A 폴더에 이 파일이 없습니다.";
                _visibleB = await _engine.DecompileAsync(model.RightPath!, null, token).ConfigureAwait(true);
                if (generation != _detailGeneration)
                {
                    return;
                }

                ApplyOutcome(FileB, _visibleB);
                ShowPresentSide(_visibleB, left: false, "A 폴더에 이 파일이 없습니다.");
                return;
            }

            if (model.RightPath is null)
            {
                _visibleB = null;
                FileB.Status = "B 폴더에 이 파일이 없습니다.";
                _visibleA = await _engine.DecompileAsync(model.LeftPath, null, token).ConfigureAwait(true);
                if (generation != _detailGeneration)
                {
                    return;
                }

                ApplyOutcome(FileA, _visibleA);
                ShowPresentSide(_visibleA, left: true, "B 폴더에 이 파일이 없습니다.");
                return;
            }

            StatusText = model.RelativePath + " 상세 비교를 불러오는 중...";
            _visibleA = await _engine.DecompileAsync(model.LeftPath, null, token).ConfigureAwait(true);
            if (generation != _detailGeneration)
            {
                return;
            }

            if (_visibleA.Cancelled)
            {
                return;
            }

            _visibleB = await _engine.DecompileAsync(model.RightPath, null, token).ConfigureAwait(true);
            if (generation != _detailGeneration || _visibleB.Cancelled)
            {
                return;
            }

            ApplyOutcome(FileA, _visibleA);
            ApplyOutcome(FileB, _visibleB);
            if (_visibleA.Success && _visibleB.Success)
            {
                if (_bannerCode == "folder-file")
                {
                    ClearBanner();
                }

                var diff = await Task.Run(() => _diffService.Compare(_visibleA.Source, _visibleB.Source, CurrentOptions()), token).ConfigureAwait(true);
                if (generation != _detailGeneration)
                {
                    return;
                }

                ApplyDiff(diff, compared: true);
                var binary = model.BinaryIdentical ? "바이너리 동일" : "바이너리 해시가 다릅니다";
                StatusText = $"{model.RelativePath} · {DiffSummary} · {binary}";
            }
            else
            {
                var message = !_visibleA.Success ? "A: " + _visibleA.ErrorMessage : "B: " + _visibleB.ErrorMessage;
                if (_visibleA.Success)
                {
                    ShowSingleSource(_visibleA.Source, left: true);
                }
                else if (_visibleB.Success)
                {
                    ShowSingleSource(_visibleB.Source, left: false);
                }
                else
                {
                    ClearDiff();
                }

                EmptyMessage = message;
                SetBanner("folder-file", message, BannerLevel.Error);
                StatusText = model.RelativePath + " · 상세 비교 오류";
            }
        }
        catch (OperationCanceledException)
        {
            if (generation == _detailGeneration)
            {
                StatusText = "상세 비교를 취소했습니다.";
            }
        }
        catch (Exception exception)
        {
            if (generation == _detailGeneration)
            {
                ClearDiff();
                EmptyMessage = exception.Message;
                SetBanner("folder-file", exception.Message, BannerLevel.Error);
            }
        }
        finally
        {
            if (ReferenceEquals(_detailCts, cts))
            {
                IsBusy = false;
                ProgressIndeterminate = false;
                if (ReferenceEquals(_operation, cts))
                {
                    _operation = null;
                }

                _detailCts = null;
                cts.Dispose();
                NotifyFileCommands();
                ExportFolderCommand.NotifyCanExecuteChanged();
                CompareFoldersCommand.NotifyCanExecuteChanged();
                SaveDisplayedCommand.NotifyCanExecuteChanged();
            }
            else
            {
                cts.Dispose();
            }
        }
    }

    private void ShowPresentSide(DecompileOutcome outcome, bool left, string absence)
    {
        if (!outcome.Success)
        {
            ClearDiff();
            EmptyMessage = outcome.ErrorMessage;
            SetBanner("folder-file", outcome.ErrorMessage, BannerLevel.Error);
            return;
        }

        ShowSingleSource(outcome.Source, left);
        if (_bannerCode == "folder-file")
        {
            ClearBanner();
        }

        DiffSummary = absence;
        EmptyMessage = "";
        StatusText = absence;
    }

    private void PresentFolderSlots(FolderFileResult model)
    {
        PresentSlot(FileA, model.LeftPath, "A 폴더에 이 파일이 없습니다.");
        PresentSlot(FileB, model.RightPath, "B 폴더에 이 파일이 없습니다.");
    }

    private void PresentSlot(FileSlotViewModel slot, string? path, string missing)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            slot.Inspection = null;
            slot.FileName = "없음";
            slot.FullPath = "";
            slot.Status = missing;
            slot.Detail = "";
            slot.HasError = false;
            slot.HasSource = false;
            slot.LineCountText = "";
            return;
        }

        var inspection = _inspector.Inspect(path);
        slot.Inspection = inspection.IsValid ? inspection : null;
        slot.FileName = string.IsNullOrWhiteSpace(inspection.FileName) ? Path.GetFileName(path) : inspection.FileName;
        slot.FullPath = string.IsNullOrWhiteSpace(inspection.FullPath) ? path : inspection.FullPath;
        slot.HasError = false;
        slot.HasSource = false;
        slot.LineCountText = "";
        slot.Status = "선택됨";
        slot.Detail = inspection.IsValid ? $"{inspection.Length:N0} bytes" : path;
    }

    private void ReplaceFolderFiles(FolderComparisonResult plan)
    {
        _folderResult = plan;
        FolderFiles.Clear();
        _folderIndex.Clear();
        SelectedFolderFile = null;
        foreach (var file in plan.Files)
        {
            var item = new FolderFileItem(file);
            item.Pull();
            FolderFiles.Add(item);
            _folderIndex[file.RelativePath] = item;
        }

        FolderSummary = BuildFolderSummary();
        RefreshFolderPresentation();
        ExportFolderCommand.NotifyCanExecuteChanged();
    }

    private void RefreshFolderPresentation()
    {
        _folderView?.Refresh();
        if (ShowFolderTree)
        {
            RebuildFolderTree();
        }
    }

    private void RebuildFolderTree()
    {
        FolderTree.Clear();
        var folders = new Dictionary<string, FolderTreeNode>(StringComparer.OrdinalIgnoreCase);
        foreach (FolderFileItem item in FolderFilesView)
        {
            var parts = item.RelativePath.Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            ObservableCollection<FolderTreeNode> level = FolderTree;
            var key = "";
            for (var index = 0; index < parts.Length; index++)
            {
                var part = parts[index];
                var isFile = index == parts.Length - 1;
                key = key.Length == 0 ? part : key + Path.DirectorySeparatorChar + part;
                if (isFile)
                {
                    level.Add(new FolderTreeNode { Name = part, File = item });
                    continue;
                }

                if (!folders.TryGetValue(key, out var node))
                {
                    node = new FolderTreeNode { Name = part };
                    folders[key] = node;
                    level.Add(node);
                }

                level = node.Children;
            }
        }
    }

    private void UpdateFolderProgress(FolderComparisonProgress progress)
    {
        FolderPercent = progress.Percent;
        if (!string.IsNullOrWhiteSpace(progress.CurrentRelativePath)
            && _folderIndex.TryGetValue(progress.CurrentRelativePath, out var item))
        {
            item.Pull();
        }

        FolderSummary = BuildFolderSummary();
        var name = string.IsNullOrWhiteSpace(progress.CurrentRelativePath) ? "" : " · " + progress.CurrentRelativePath;
        StatusText = $"{progress.Completed}/{progress.Total} · 대기 {progress.Pending} · 오류 {progress.ErrorCount}{name}";
    }

    private void RefreshVisibleFolderItems()
    {
        foreach (var item in FolderFiles)
        {
            item.Pull();
        }
    }

    private string BuildFolderSummary()
    {
        if (_folderResult is null)
        {
            return "폴더를 선택하면 .class 파일을 상대 경로로 비교합니다.";
        }

        return $"전체 {_folderResult.Total} · 동일 {_folderResult.IdenticalCount} · 수정 {_folderResult.ModifiedCount} · A만 {_folderResult.OnlyInACount} · B만 {_folderResult.OnlyInBCount} · 오류 {_folderResult.ErrorCount} · 대기 {_folderResult.PendingCount}";
    }

    private bool FilterFolderFile(object candidate)
    {
        if (candidate is not FolderFileItem item)
        {
            return false;
        }

        if (ShowChangedOnly && item.Status == FolderFileStatus.Identical)
        {
            return false;
        }

        if (!string.IsNullOrWhiteSpace(StatusFilter)
            && StatusFilter != "전체"
            && !string.Equals(item.StatusText, StatusFilter, StringComparison.Ordinal))
        {
            return false;
        }

        if (!string.IsNullOrWhiteSpace(FolderSearch)
            && item.RelativePath.Contains(FolderSearch.Trim(), StringComparison.OrdinalIgnoreCase) == false)
        {
            return false;
        }

        return true;
    }

    private bool CanCompareFolders() => !IsBusy && IsFolderMode;

    private async Task<Dictionary<string, IReadOnlyList<DiffRow>>> BuildReportDetailsAsync(CancellationToken token)
    {
        var map = new Dictionary<string, IReadOnlyList<DiffRow>>(StringComparer.OrdinalIgnoreCase);
        if (_folderResult is null)
        {
            return map;
        }

        foreach (var file in _folderResult.Files)
        {
            token.ThrowIfCancellationRequested();
            if (file.Status is FolderFileStatus.Identical or FolderFileStatus.Pending or FolderFileStatus.Running or FolderFileStatus.Error)
            {
                continue;
            }

            StatusText = "HTML 리포트 상세를 만드는 중... " + file.RelativePath;
            if (file.Status == FolderFileStatus.OnlyInA && file.LeftPath is not null)
            {
                var outcome = await _engine.DecompileAsync(file.LeftPath, null, token).ConfigureAwait(true);
                if (outcome.Cancelled)
                {
                    throw new OperationCanceledException(token);
                }

                if (outcome.Success)
                {
                    map[file.RelativePath] = SideRows(outcome.Source, left: true);
                }

                continue;
            }

            if (file.Status == FolderFileStatus.OnlyInB && file.RightPath is not null)
            {
                var outcome = await _engine.DecompileAsync(file.RightPath, null, token).ConfigureAwait(true);
                if (outcome.Cancelled)
                {
                    throw new OperationCanceledException(token);
                }

                if (outcome.Success)
                {
                    map[file.RelativePath] = SideRows(outcome.Source, left: false);
                }

                continue;
            }

            if (file.LeftPath is null || file.RightPath is null)
            {
                continue;
            }

            var left = await _engine.DecompileAsync(file.LeftPath, null, token).ConfigureAwait(true);
            if (left.Cancelled)
            {
                throw new OperationCanceledException(token);
            }

            var right = await _engine.DecompileAsync(file.RightPath, null, token).ConfigureAwait(true);
            if (right.Cancelled)
            {
                throw new OperationCanceledException(token);
            }

            if (left.Success && right.Success)
            {
                var diff = await Task.Run(() => _diffService.Compare(left.Source, right.Source, CurrentOptions()), token).ConfigureAwait(true);
                map[file.RelativePath] = diff.Rows;
            }
        }

        return map;
    }

    private static IReadOnlyList<DiffRow> SideRows(string source, bool left)
    {
        var lines = source.Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n').Split('\n');
        var rows = new List<DiffRow>(lines.Length);
        for (var index = 0; index < lines.Length; index++)
        {
            rows.Add(new DiffRow
            {
                LeftLineNumber = left ? index + 1 : null,
                LeftText = left ? lines[index] : "",
                RightLineNumber = left ? null : index + 1,
                RightText = left ? "" : lines[index],
                Kind = DiffChangeKind.Unchanged
            });
        }

        return rows;
    }

    private bool CanExportFolder() => !IsBusy && IsFolderMode && _folderResult is { Files.Count: > 0 };

    private bool CanOpenSavedFolder() => !IsBusy && Directory.Exists(LastSavedFolder);

    private bool CanSaveDisplayed() => !IsBusy && (IsAssemblyMode
        ? !string.IsNullOrEmpty(_assemblySource)
        : IsDecompileMode
            ? _soloOutcome?.Success == true
            : _visibleA is not null || _visibleB is not null || _outcomeA is not null || _outcomeB is not null);

    private FolderComparisonService FolderService() => new(_engine, _diffService);
}
