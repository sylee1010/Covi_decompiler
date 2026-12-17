using System.Collections.ObjectModel;
using System.IO;
using System.Reflection;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DecompDiff.App.Services;
using DecompDiff.Core.Interfaces;
using DecompDiff.Core.Models;
using DecompDiff.Core.Services;
using DecompDiff.Decompiler;

namespace DecompDiff.App.ViewModels;

public partial class MainViewModel : ObservableObject
{
    private static string ReadAppVersion()
    {
        var version = typeof(MainViewModel).Assembly
            .GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;
        if (string.IsNullOrWhiteSpace(version))
        {
            return "1.0.2";
        }

        var plus = version.IndexOf('+');
        return plus >= 0 ? version[..plus] : version;
    }

    private readonly IDecompilerEngine _engine;
    private readonly IDiffService _diffService;
    private readonly IClassFileInspector _inspector;
    private readonly IComparisonReportWriter _reportWriter;
    private readonly IFileDialogService _dialogs;
    private readonly IClipboardService _clipboard;
    private readonly DotNetDecompiler _dotNet;
    private readonly DecompilerSettings? _settings;
    private CancellationTokenSource? _operation;
    private DecompileOutcome? _outcomeA;
    private DecompileOutcome? _outcomeB;
    private DecompileOutcome? _soloOutcome;
    private DecompileOutcome? _visibleA;
    private DecompileOutcome? _visibleB;
    private ClassFileInspection? _singleFileA;
    private ClassFileInspection? _singleFileB;
    private CodeDiffResult? _singleDiff;
    private CodeDiffResult? _diff;
    private string? _bannerCode;
    private readonly Dictionary<string, IReadOnlyList<CodeSyntax.MethodDefinition>> _leftMethods = new(StringComparer.Ordinal);
    private readonly Dictionary<string, IReadOnlyList<CodeSyntax.MethodDefinition>> _rightMethods = new(StringComparer.Ordinal);
    private readonly Dictionary<string, IReadOnlyList<CodeSyntax.SymbolDefinition>> _leftSymbols = new(StringComparer.Ordinal);
    private readonly Dictionary<string, IReadOnlyList<CodeSyntax.SymbolDefinition>> _rightSymbols = new(StringComparer.Ordinal);
    private readonly List<(bool Right, int Row, int Column)> _back = [];
    private readonly List<(bool Right, int Row, int Column)> _forward = [];
    private IReadOnlySet<string> _leftMethodNames = new HashSet<string>(StringComparer.Ordinal);
    private IReadOnlySet<string> _rightMethodNames = new HashSet<string>(StringComparer.Ordinal);
    private bool _hasCodeCaret;
    private bool _selectionRight;
    private int _anchorRow = -1;
    private int _anchorColumn;
    private int _focusRow = -1;
    private int _focusColumn;
    private int _paintStartRow = -1;
    private int _paintEndRow = -1;
    private int _findRow = -1;
    private int _findStart = -1;

    public MainViewModel(
        IDecompilerEngine engine,
        IDiffService diffService,
        IClassFileInspector inspector,
        IComparisonReportWriter reportWriter,
        IFileDialogService dialogs,
        IClipboardService clipboard,
        DecompilerSettings? settings = null,
        DotNetDecompiler? dotNet = null)
    {
        _engine = engine;
        _diffService = diffService;
        _inspector = inspector;
        _reportWriter = reportWriter;
        _dialogs = dialogs;
        _clipboard = clipboard;
        _dotNet = dotNet ?? new DotNetDecompiler();
        _settings = settings;
        FileA = new FileSlotViewModel { Badge = "A" };
        FileB = new FileSlotViewModel { Badge = "B" };
        if (settings is not null)
        {
            AllowWindowResize = settings.AllowWindowResize;
        }

        RestoreAssemblyDisplay();
    }

    public FileSlotViewModel FileA { get; }

    public FileSlotViewModel FileB { get; }

    [ObservableProperty]
    private ObservableCollection<DiffRowItem> _rows = [];

    [ObservableProperty]
    private ObservableCollection<DiffHunkItem> _hunkItems = [];

    [ObservableProperty]
    private int _currentHunkIndex = -1;

    [ObservableProperty]
    private int _scrollIndex = -1;

    [ObservableProperty]
    private int _scrollToken;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(DecompileCommand))]
    [NotifyCanExecuteChangedFor(nameof(CompareCommand))]
    [NotifyCanExecuteChangedFor(nameof(SaveCommand))]
    [NotifyCanExecuteChangedFor(nameof(CancelCommand))]
    [NotifyCanExecuteChangedFor(nameof(SelectFileACommand))]
    [NotifyCanExecuteChangedFor(nameof(SelectFileBCommand))]
    [NotifyCanExecuteChangedFor(nameof(PreviousDiffCommand))]
    [NotifyCanExecuteChangedFor(nameof(NextDiffCommand))]
    [NotifyCanExecuteChangedFor(nameof(CompareFoldersCommand))]
    [NotifyCanExecuteChangedFor(nameof(ExportFolderCommand))]
    [NotifyCanExecuteChangedFor(nameof(BrowseFolderACommand))]
    [NotifyCanExecuteChangedFor(nameof(BrowseFolderBCommand))]
    [NotifyCanExecuteChangedFor(nameof(OpenSavedFolderCommand))]
    [NotifyCanExecuteChangedFor(nameof(SaveDisplayedCommand))]
    [NotifyCanExecuteChangedFor(nameof(OpenAssemblyCommand))]
    [NotifyCanExecuteChangedFor(nameof(DecompileWholeAssemblyCommand))]
    [NotifyCanExecuteChangedFor(nameof(ExportAssemblyCommand))]
    private bool _isBusy;

    [ObservableProperty]
    private string _statusText = "비교할 .class 파일 두 개를 선택하세요.";

    [ObservableProperty]
    private string _environmentText = "환경을 확인하는 중...";

    public string AppVersion { get; } = ReadAppVersion();

    [ObservableProperty]
    private string _diffSummary = "비교 전";

    [ObservableProperty]
    private string _emptyMessage = "왼쪽과 오른쪽에서 .class 파일을 선택한 뒤 디컴파일을 실행하세요.";

    [ObservableProperty]
    private BannerLevel _bannerLevel = BannerLevel.None;

    [ObservableProperty]
    private string _bannerText = "";

    [ObservableProperty]
    private bool _codeFindOpen;

    [ObservableProperty]
    private string _codeFindText = "";

    [ObservableProperty]
    private string _codeFindStatus = "";

    [ObservableProperty]
    private bool _ignoreTrailingWhitespace = true;

    [ObservableProperty]
    private bool _ignoreIndentation;

    [ObservableProperty]
    private bool _ignoreBlankLines;

    [ObservableProperty]
    private bool _collapseWhitespaceOutsideLiterals;

    [ObservableProperty]
    private double _zoom = 13;

    [ObservableProperty]
    private double _leftTextLayoutWidth = 480;

    [ObservableProperty]
    private double _rightTextLayoutWidth = 480;

    [ObservableProperty]
    private bool _wrapLines;

    [ObservableProperty]
    private bool _allowWindowResize;

    [ObservableProperty]
    private bool _comparisonCompleted;

    [ObservableProperty]
    private bool _areIdentical;

    public bool HasRows => Rows.Count > 0;

    public double RowHeight => CodeTextMetrics.LineHeight(Zoom, 1);

    public string DiffPositionText =>
        CurrentHunkIndex < 0 ? $"차이 0 / {HunkItems.Count}" : $"차이 {CurrentHunkIndex + 1} / {HunkItems.Count}";

    public async Task InitializeAsync()
    {
        await RefreshEnvironmentAsync().ConfigureAwait(true);
    }

    [RelayCommand]
    private async Task RefreshEnvironmentAsync()
    {
        _engine.ResetRuntimeCache();
        try
        {
            var check = await _engine.CheckRuntimeAsync(CancellationToken.None).ConfigureAwait(true);
            EnvironmentText = check.Message;
            if (!check.CanRun)
            {
                SetBanner("env", check.Message, BannerLevel.Error);
            }
            else if (_bannerCode == "env")
            {
                ClearBanner();
            }
        }
        catch (Exception exception)
        {
            EnvironmentText = "환경 확인 실패";
            SetBanner("env", "디컴파일 환경을 확인하지 못했습니다. " + exception.Message, BannerLevel.Error);
        }
    }

    [RelayCommand(CanExecute = nameof(CanSelect))]
    private void SelectFileA()
    {
        var path = _dialogs.PickClassFile(IsDecompileMode ? "디컴파일할 Java Class 파일" : "비교할 Java Class 파일 A");
        if (!string.IsNullOrWhiteSpace(path))
        {
            SetFileA(path);
        }
    }

    [RelayCommand(CanExecute = nameof(CanSelect))]
    private void SelectFileB()
    {
        var path = _dialogs.PickClassFile("비교할 Java Class 파일 B");
        if (!string.IsNullOrWhiteSpace(path))
        {
            SetFileB(path);
        }
    }

    [RelayCommand(CanExecute = nameof(CanDecompile))]
    private async Task DecompileAsync()
    {
        if (IsBusy)
        {
            return;
        }

        if (IsDecompileMode)
        {
            await DecompileOneAsync().ConfigureAwait(true);
            return;
        }

        RestoreSingleFileSlots();
        _operation = new CancellationTokenSource();
        var token = _operation.Token;
        IsBusy = true;
        ProgressIndeterminate = true;
        ClearBanner();
        try
        {
            RevalidateSelections();
            if (!HasBothFiles())
            {
                SetBanner("validate", "두 .class 파일을 모두 선택한 뒤 다시 실행하세요.", BannerLevel.Warning);
                return;
            }

            WarnIfSameFile();
            StatusText = "파일 A를 디컴파일하는 중...";
            var progress = new Progress<string>(message => StatusText = message);
            _outcomeA = await _engine.DecompileAsync(FileA.Inspection!.FullPath, progress, token).ConfigureAwait(true);
            ApplyOutcome(FileA, _outcomeA);
            if (_outcomeA.Cancelled)
            {
                SetBanner("cancel", "디컴파일 작업을 취소했습니다.", BannerLevel.Warning);
                ShowSingleSource(_outcomeA.Success ? _outcomeA.Source : null, left: true);
                return;
            }

            StatusText = "파일 B를 디컴파일하는 중...";
            _outcomeB = await _engine.DecompileAsync(FileB.Inspection!.FullPath, progress, token).ConfigureAwait(true);
            ApplyOutcome(FileB, _outcomeB);
            if (_outcomeB.Cancelled)
            {
                SetBanner("cancel", "디컴파일 작업을 취소했습니다.", BannerLevel.Warning);
                ShowSingleSource(_outcomeA.Success ? _outcomeA.Source : null, left: true);
                return;
            }

            if (!_outcomeA.OriginalUnchanged || !_outcomeB.OriginalUnchanged)
            {
                SetBanner("hash", "원본 Class 파일의 해시가 작업 전후에 달라졌습니다. 결과를 저장하기 전에 파일을 확인하세요.", BannerLevel.Error);
            }

            if (_outcomeA.Success && _outcomeB.Success)
            {
                await CompareCoreAsync().ConfigureAwait(true);
                var warning = FirstWarning(_outcomeA, _outcomeB);
                if (!string.IsNullOrWhiteSpace(warning) && _outcomeA.OriginalUnchanged && _outcomeB.OriginalUnchanged)
                {
                    SetBanner("warn", warning, BannerLevel.Warning);
                }

                StatusText = AreIdentical
                    ? "디컴파일을 완료했습니다. 두 코드가 동일합니다."
                    : $"디컴파일을 완료했습니다. {DiffSummary}";
            }
            else
            {
                var failed = !_outcomeA.Success ? "파일 A" : "파일 B";
                var message = !_outcomeA.Success ? _outcomeA.ErrorMessage : _outcomeB.ErrorMessage;
                SetBanner("decompile", $"{failed} 디컴파일에 실패했습니다.{Environment.NewLine}{message}", BannerLevel.Error);
                StatusText = $"{failed} 디컴파일에 실패했습니다.";
                if (_outcomeA.Success)
                {
                    ShowSingleSource(_outcomeA.Source, left: true);
                }
                else if (_outcomeB.Success)
                {
                    ShowSingleSource(_outcomeB.Source, left: false);
                }
                else
                {
                    ClearDiff();
                }
            }
        }
        catch (OperationCanceledException)
        {
            SetBanner("cancel", "디컴파일 작업을 취소했습니다.", BannerLevel.Warning);
            StatusText = "작업을 취소했습니다.";
        }
        catch (Exception exception)
        {
            SetBanner("decompile", "디컴파일 중 오류가 발생했습니다. " + exception.Message, BannerLevel.Error);
            StatusText = "디컴파일에 실패했습니다.";
        }
        finally
        {
            _visibleA = _outcomeA;
            _visibleB = _outcomeB;
            IsBusy = false;
            ProgressIndeterminate = false;
            _operation.Dispose();
            _operation = null;
            NotifyFileCommands();
            SaveDisplayedCommand.NotifyCanExecuteChanged();
        }
    }

    private async Task DecompileOneAsync()
    {
        if (IsBusy)
        {
            return;
        }

        RestoreSingleFileSlots();
        if (_singleFileA?.IsValid != true)
        {
            SetBanner("validate", ".class 파일 하나를 선택한 뒤 디컴파일하세요.", BannerLevel.Warning);
            return;
        }

        _operation = new CancellationTokenSource();
        var token = _operation.Token;
        IsBusy = true;
        ProgressIndeterminate = true;
        ClearBanner();
        try
        {
            StatusText = "파일을 디컴파일하는 중...";
            var progress = new Progress<string>(message => StatusText = message);
            var outcome = await _engine.DecompileAsync(_singleFileA.FullPath, progress, token).ConfigureAwait(true);
            if (outcome.Cancelled)
            {
                SetBanner("cancel", "디컴파일 작업을 취소했습니다.", BannerLevel.Warning);
                StatusText = "작업을 취소했습니다.";
                return;
            }

            _soloOutcome = outcome;
            _visibleA = outcome;
            ApplyOutcome(FileA, outcome);
            DetailFileTitle = string.IsNullOrWhiteSpace(FileA.FileName) ? "단일 파일 디컴파일" : FileA.FileName;
            if (!outcome.OriginalUnchanged)
            {
                SetBanner("hash", "원본 Class 파일의 해시가 작업 전후에 달라졌습니다. 결과를 저장하기 전에 파일을 확인하세요.", BannerLevel.Error);
            }

            if (outcome.Success)
            {
                ShowSingleSource(outcome.Source, left: true);
                DiffSummary = "디컴파일 결과";
                StatusText = "디컴파일을 완료했습니다.";
                if (!string.IsNullOrWhiteSpace(outcome.WarningMessage) && outcome.OriginalUnchanged)
                {
                    SetBanner("warn", outcome.WarningMessage, BannerLevel.Warning);
                }
            }
            else
            {
                SetBanner("decompile", "디컴파일에 실패했습니다." + Environment.NewLine + outcome.ErrorMessage, BannerLevel.Error);
                StatusText = "디컴파일에 실패했습니다.";
            }
        }
        catch (OperationCanceledException)
        {
            SetBanner("cancel", "디컴파일 작업을 취소했습니다.", BannerLevel.Warning);
            StatusText = "작업을 취소했습니다.";
        }
        catch (Exception exception)
        {
            SetBanner("decompile", "디컴파일 중 오류가 발생했습니다. " + exception.Message, BannerLevel.Error);
            StatusText = "디컴파일에 실패했습니다.";
        }
        finally
        {
            IsBusy = false;
            ProgressIndeterminate = false;
            _operation?.Dispose();
            _operation = null;
            NotifyFileCommands();
            SaveDisplayedCommand.NotifyCanExecuteChanged();
        }
    }

    [RelayCommand(CanExecute = nameof(CanCompare))]
    private async Task CompareAsync()
    {
        if (IsBusy || _outcomeA?.Success != true || _outcomeB?.Success != true)
        {
            return;
        }

        IsBusy = true;
        ProgressIndeterminate = true;
        try
        {
            StatusText = "코드를 비교하는 중...";
            await CompareCoreAsync().ConfigureAwait(true);
            StatusText = AreIdentical ? "두 코드가 동일합니다." : DiffSummary;
        }
        finally
        {
            IsBusy = false;
            ProgressIndeterminate = false;
        }
    }

    [RelayCommand(CanExecute = nameof(CanSave))]
    private void Save()
    {
        if (_outcomeA is null && _outcomeB is null)
        {
            return;
        }

        var folder = _dialogs.PickFolder("비교 결과를 저장할 폴더");
        if (string.IsNullOrWhiteSpace(folder))
        {
            return;
        }

        var request = BuildExportRequest();
        var targets = _reportWriter.GetOutputPaths(folder, request);
        if (targets.Any(File.Exists) && !_dialogs.Confirm("선택한 폴더에 같은 이름의 결과 파일이 있습니다. 덮어쓸까요? 원본 .class 파일은 변경하지 않습니다.", "결과 저장"))
        {
            StatusText = "결과 저장을 취소했습니다.";
            return;
        }

        var beforeA = SafeHash(_singleFileA?.FullPath);
        var beforeB = SafeHash(_singleFileB?.FullPath);
        var result = _reportWriter.Export(folder, request);
        var afterA = SafeHash(_singleFileA?.FullPath);
        var afterB = SafeHash(_singleFileB?.FullPath);
        if (!HashSame(beforeA, afterA) || !HashSame(beforeB, afterB))
        {
            SetBanner("hash", "결과를 저장한 뒤 원본 Class 파일 해시가 달라졌습니다.", BannerLevel.Error);
            return;
        }

        if (!result.Success)
        {
            SetBanner("save", result.ErrorMessage ?? "결과를 저장하지 못했습니다.", BannerLevel.Error);
            return;
        }

        FinishSave(folder, result.WrittenFiles);
    }

    [RelayCommand(CanExecute = nameof(CanCancel))]
    private void Cancel() => _operation?.Cancel();

    [RelayCommand(CanExecute = nameof(CanPrevious))]
    private void PreviousDiff()
    {
        if (CurrentHunkIndex > 0)
        {
            CurrentHunkIndex--;
        }
    }

    [RelayCommand(CanExecute = nameof(CanNext))]
    private void NextDiff()
    {
        if (CurrentHunkIndex < HunkItems.Count - 1)
        {
            CurrentHunkIndex++;
        }
    }

    [RelayCommand]
    private void CopySource(string? side)
    {
        if (IsAssemblyMode)
        {
            if (string.IsNullOrEmpty(_assemblySource))
            {
                SetBanner("copy", "복사할 디컴파일 결과가 없습니다.", BannerLevel.Warning);
                return;
            }

            try
            {
                _clipboard.SetText(_assemblySource);
                SetBanner("copy", "디컴파일한 C# 소스를 복사했습니다.", BannerLevel.Success);
            }
            catch (Exception exception)
            {
                SetBanner("copy", "클립보드에 복사하지 못했습니다. " + exception.Message, BannerLevel.Error);
            }

            return;
        }

        var outcome = side == "B" ? _visibleB ?? _outcomeB : _visibleA ?? _outcomeA;
        if (outcome?.Success != true || string.IsNullOrEmpty(outcome.Source))
        {
            SetBanner("copy", "복사할 디컴파일 결과가 없습니다.", BannerLevel.Warning);
            return;
        }

        try
        {
            _clipboard.SetText(outcome.Source);
            SetBanner("copy", side == "B" ? "파일 B 소스를 복사했습니다." : "파일 A 소스를 복사했습니다.", BannerLevel.Success);
        }
        catch (Exception exception)
        {
            SetBanner("copy", "클립보드에 복사하지 못했습니다. " + exception.Message, BannerLevel.Error);
        }
    }

    [RelayCommand]
    private void DismissBanner() => ClearBanner();

    public void SetFileA(string? path) => SetFile(path, FileA, left: true);

    public void SetFileB(string? path) => SetFile(path, FileB, left: false);

    public void AdjustZoom(int delta) => Zoom = Math.Clamp(Zoom + delta, 10, 22);

    private void SetFile(string? path, FileSlotViewModel slot, bool left)
    {
        if (IsBusy || string.IsNullOrWhiteSpace(path))
        {
            return;
        }

        var inspection = _inspector.Inspect(path);
        slot.Inspection = inspection.IsValid ? inspection : null;
        slot.FullPath = inspection.FullPath;
        slot.FileName = string.IsNullOrWhiteSpace(inspection.FileName) ? Path.GetFileName(path) : inspection.FileName;
        slot.HasSource = false;
        slot.LineCountText = "";
        if (!inspection.IsValid)
        {
            slot.HasError = true;
            slot.Status = inspection.Error ?? "파일을 확인할 수 없습니다.";
            slot.Detail = "";
            SetBanner("validate", slot.Status, BannerLevel.Error);
        }
        else
        {
            slot.HasError = false;
            slot.Status = "선택됨";
            var hash = inspection.Sha256.Length >= 12 ? inspection.Sha256[..12] : inspection.Sha256;
            slot.Detail = $"{inspection.Length:N0} bytes · SHA256 {hash}";
            if (_bannerCode == "validate")
            {
                ClearBanner();
            }
        }

        if (left)
        {
            _singleFileA = slot.Inspection;
            _outcomeA = null;
            _visibleA = null;
        }
        else
        {
            _singleFileB = slot.Inspection;
            _outcomeB = null;
            _visibleB = null;
        }

        _singleDiff = null;
        DetailFileTitle = slot.FileName;

        ClearDiff();
        WarnIfSameFile();
        NotifyFileCommands();
        StatusText = inspection.IsValid ? $"{slot.Badge} 파일을 선택했습니다." : slot.Status;
    }

    private void RevalidateSelections()
    {
        if (FileA.Inspection is not null)
        {
            var again = _inspector.Inspect(FileA.Inspection.FullPath);
            if (!again.IsValid)
            {
                if (string.Equals(FileA.Inspection.FullPath, _singleFileA?.FullPath, StringComparison.OrdinalIgnoreCase))
                {
                    _singleFileA = null;
                }

                FileA.Inspection = null;
                FileA.HasError = true;
                FileA.Status = again.Error ?? "파일 A를 다시 확인할 수 없습니다.";
            }
        }

        if (FileB.Inspection is not null)
        {
            var again = _inspector.Inspect(FileB.Inspection.FullPath);
            if (!again.IsValid)
            {
                if (string.Equals(FileB.Inspection.FullPath, _singleFileB?.FullPath, StringComparison.OrdinalIgnoreCase))
                {
                    _singleFileB = null;
                }

                FileB.Inspection = null;
                FileB.HasError = true;
                FileB.Status = again.Error ?? "파일 B를 다시 확인할 수 없습니다.";
            }
        }
    }

    private void RestoreSingleFileSlots()
    {
        RestoreSlot(FileA, _singleFileA);
        RestoreSlot(FileB, _singleFileB);
    }

    private static void RestoreSlot(FileSlotViewModel slot, ClassFileInspection? inspection)
    {
        if (inspection is null)
        {
            return;
        }

        slot.Inspection = inspection;
        slot.FileName = inspection.FileName;
        slot.FullPath = inspection.FullPath;
        slot.HasError = false;
        slot.Status = "선택됨";
        var hash = inspection.Sha256.Length >= 12 ? inspection.Sha256[..12] : inspection.Sha256;
        slot.Detail = $"{inspection.Length:N0} bytes · SHA256 {hash}";
    }

    private void FinishSave(string folder, IReadOnlyList<string> files)
    {
        LastSavedFolder = folder;
        var opened = _dialogs.NotifySaved(folder, files);
        StatusText = opened
            ? "결과를 저장했습니다. 저장 폴더를 열었습니다."
            : "결과를 저장했습니다. 저장 폴더는 열지 못했습니다.";
        SetBanner("save", StatusText + Environment.NewLine + string.Join(Environment.NewLine, files), BannerLevel.Success);
        OpenSavedFolderCommand.NotifyCanExecuteChanged();
    }

    private void WarnIfSameFile()
    {
        if (IsSameFile())
        {
            SetBanner("same", "같은 파일을 양쪽에 선택했습니다. 비교는 계속할 수 있으며, 정상적이라면 차이점이 없어야 합니다.", BannerLevel.Warning);
        }
        else if (_bannerCode == "same")
        {
            ClearBanner();
        }
    }

    private bool IsSameFile()
    {
        var left = FileA.Inspection?.FullPath;
        var right = FileB.Inspection?.FullPath;
        return !string.IsNullOrWhiteSpace(left)
            && !string.IsNullOrWhiteSpace(right)
            && string.Equals(left, right, StringComparison.OrdinalIgnoreCase);
    }

    private async Task CompareCoreAsync()
    {
        var options = CurrentOptions();
        var left = _outcomeA?.Source ?? "";
        var right = _outcomeB?.Source ?? "";
        var diff = await Task.Run(() => _diffService.Compare(left, right, options)).ConfigureAwait(true);
        ApplyDiff(diff, compared: true);
        _singleDiff = diff;
        _visibleA = _outcomeA;
        _visibleB = _outcomeB;
        DetailFileTitle = string.IsNullOrWhiteSpace(FileA.FileName) ? "단일 파일 비교" : FileA.FileName;
    }

    private void ApplyOutcome(FileSlotViewModel slot, DecompileOutcome outcome)
    {
        slot.HasSource = outcome.Success && !string.IsNullOrEmpty(outcome.Source);
        slot.LineCountText = slot.HasSource ? $"{CountLines(outcome.Source)}줄" : "";
        if (outcome.Cancelled)
        {
            slot.Status = "취소됨";
            slot.HasError = false;
            return;
        }

        if (!outcome.Success)
        {
            slot.Status = "디컴파일 실패";
            slot.HasError = true;
            return;
        }

        slot.HasError = !outcome.OriginalUnchanged;
        slot.Status = outcome.OriginalUnchanged
            ? $"{outcome.EngineName} {outcome.EngineVersion}"
            : "원본 해시 변경";
        if (!string.IsNullOrWhiteSpace(outcome.WarningMessage) && outcome.OriginalUnchanged)
        {
            slot.Detail = TrimDetail(outcome.WarningMessage);
        }
    }

    private void ShowSingleSource(string? source, bool left)
    {
        if (string.IsNullOrEmpty(source))
        {
            ClearDiff();
            EmptyMessage = "디컴파일 결과를 표시할 수 없습니다.";
            return;
        }

        var lines = source.Replace("\r\n", "\n").Replace('\r', '\n').TrimEnd('\n').Split('\n');
        var rows = lines.Select((line, index) => new DiffRow
        {
            LeftLineNumber = left ? index + 1 : null,
            LeftText = left ? line : "",
            RightLineNumber = left ? null : index + 1,
            RightText = left ? "" : line,
            Kind = DiffChangeKind.Unchanged,
            CountsAsChange = false
        }).ToList();
        ApplyDiff(new CodeDiffResult
        {
            Rows = rows,
            Hunks = [],
            Options = CurrentOptions()
        }, compared: false);
        DiffSummary = "한쪽 디컴파일이 실패하여 비교하지 않았습니다.";
        EmptyMessage = DiffSummary;
    }

    private void ApplyDiff(CodeDiffResult diff, bool compared)
    {
        _diff = diff;
        ComparisonCompleted = compared;
        AreIdentical = compared && diff.AreIdentical;
        var csharp = IsAssemblyMode;
        var leftComments = CodeSyntax.BlockCommentStarts(diff.Rows.Select(row => row.LeftText).ToList(), csharp);
        var rightComments = CodeSyntax.BlockCommentStarts(diff.Rows.Select(row => row.RightText).ToList(), csharp);
        var items = diff.Rows.Select((row, index) => new DiffRowItem
        {
            LeftLineNumber = row.LeftLineNumber,
            LeftText = row.LeftText,
            RightLineNumber = row.RightLineNumber,
            RightText = row.RightText,
            Kind = row.Kind,
            CountsAsChange = row.CountsAsChange,
            LeftInBlockComment = leftComments[index],
            RightInBlockComment = rightComments[index]
        }).ToList();
        ReplaceMethodIndex(items, csharp);
        ResetSelectionState();
        Rows = new ObservableCollection<DiffRowItem>(items);
        HunkItems = new ObservableCollection<DiffHunkItem>(diff.Hunks.Select(hunk => new DiffHunkItem
        {
            Number = hunk.Number,
            KindLabel = hunk.KindLabel,
            LeftRange = hunk.LeftRange,
            RightRange = hunk.RightRange,
            Preview = hunk.Preview,
            StartRow = hunk.StartRow,
            EndRow = hunk.EndRow
        }));
        DiffSummary = !compared
            ? "비교하지 않았습니다."
            : diff.AreIdentical
                ? "두 코드가 동일합니다."
                : $"추가 {diff.AddedCount} · 삭제 {diff.DeletedCount} · 수정 {diff.ModifiedCount} · 차이 구간 {diff.Hunks.Count}";
        EmptyMessage = Rows.Count == 0 ? "표시할 코드가 없습니다." : "";
        var lineHeight = RowHeight;
        foreach (var item in items)
        {
            item.DisplayHeight = lineHeight;
        }

        UpdateCodeWidths();
        CurrentHunkIndex = -1;
        if (HunkItems.Count > 0)
        {
            CurrentHunkIndex = 0;
        }

        OnPropertyChanged(nameof(DiffPositionText));
        PreviousDiffCommand.NotifyCanExecuteChanged();
        NextDiffCommand.NotifyCanExecuteChanged();
        SaveCommand.NotifyCanExecuteChanged();
        CompareCommand.NotifyCanExecuteChanged();
    }

    private void ClearDiff()
    {
        _diff = null;
        ResetSelectionState();
        ComparisonCompleted = false;
        AreIdentical = false;
        Rows = [];
        HunkItems = [];
        ReplaceMethodIndex([], false);
        CurrentHunkIndex = -1;
        DiffSummary = "비교 전";
        EmptyMessage = "왼쪽과 오른쪽에서 .class 파일을 선택한 뒤 디컴파일을 실행하세요.";
        OnPropertyChanged(nameof(DiffPositionText));
        PreviousDiffCommand.NotifyCanExecuteChanged();
        NextDiffCommand.NotifyCanExecuteChanged();
        SaveCommand.NotifyCanExecuteChanged();
        CompareCommand.NotifyCanExecuteChanged();
    }

    public bool IsCSharpCode => IsAssemblyMode;

    public IReadOnlySet<string> LeftMethodNames => _leftMethodNames;

    public IReadOnlySet<string> RightMethodNames => _rightMethodNames;

    public void SetCodeCaret(bool right, int row, int column, bool extend)
    {
        if (row < 0 || row >= Rows.Count)
        {
            return;
        }

        column = Math.Clamp(column, 0, LineText(right, row).Length);
        if (!extend || !_hasCodeCaret || _selectionRight != right)
        {
            _anchorRow = row;
            _anchorColumn = column;
        }

        _focusRow = row;
        _focusColumn = column;
        _selectionRight = right;
        _hasCodeCaret = true;
        _findRow = -1;
        _findStart = -1;
        PaintCodeSelection();
    }

    public void SelectWord(bool right, int row, int column)
    {
        if (row < 0 || row >= Rows.Count)
        {
            return;
        }

        var word = CodeSyntax.WordAt(LineText(right, row), column);
        if (word is null)
        {
            SetCodeCaret(right, row, column, extend: false);
            return;
        }

        _selectionRight = right;
        _hasCodeCaret = true;
        _anchorRow = row;
        _anchorColumn = word.Value.Start;
        _focusRow = row;
        _focusColumn = word.Value.Start + word.Value.Length;
        _findRow = -1;
        _findStart = -1;
        PaintCodeSelection();
    }

    public bool TryCopyCodeSelection()
    {
        if (!TryGetSelection(out var startRow, out var startColumn, out var endRow, out var endColumn)
            || (startRow == endRow && startColumn == endColumn))
        {
            return false;
        }

        var builder = new System.Text.StringBuilder();
        for (var row = startRow; row <= endRow; row++)
        {
            var line = LineText(_selectionRight, row);
            var from = row == startRow ? startColumn : 0;
            var to = row == endRow ? endColumn : line.Length;
            if (row > startRow)
            {
                builder.Append('\n');
            }

            builder.Append(line.AsSpan(from, Math.Max(0, to - from)));
        }

        try
        {
            _clipboard.SetText(builder.ToString());
            StatusText = "선택한 코드를 복사했습니다.";
            return true;
        }
        catch (Exception exception)
        {
            SetBanner("copy", "클립보드에 복사하지 못했습니다. " + exception.Message, BannerLevel.Error);
            return false;
        }
    }

    public void GoToSelectedMethod()
    {
        if (!TryGetNavigationWord(out var row, out var column, out var name))
        {
            SetBanner("nav", "이름 위에 커서를 두거나 선택한 뒤 F12를 누르세요.", BannerLevel.Warning);
            return;
        }

        if (CodeSyntax.IsKeyword(name))
        {
            SetBanner("nav", "키워드에는 정의가 없습니다.", BannerLevel.Warning);
            return;
        }

        GoToDefinition(_selectionRight, row, column, name);
    }

    public void NavigateCode(bool backward)
    {
        var source = backward ? _back : _forward;
        var destination = backward ? _forward : _back;
        if (source.Count == 0)
        {
            StatusText = backward ? "이동할 이전 위치가 없습니다." : "이동할 다음 위치가 없습니다.";
            return;
        }

        if (_hasCodeCaret)
        {
            destination.Add((_selectionRight, _anchorRow, _anchorColumn));
        }

        var target = source[^1];
        source.RemoveAt(source.Count - 1);
        var line = LineText(target.Right, target.Row);
        var word = CodeSyntax.WordAt(line, target.Column);
        if (word is null)
        {
            SelectSpan(target.Right, target.Row, target.Column, 0);
            Reveal(target.Row, target.Column, target.Right);
        }
        else
        {
            SelectSpan(target.Right, target.Row, word.Value.Start, word.Value.Length);
            Reveal(target.Row, word.Value.Start, target.Right);
        }

        StatusText = backward ? "이전 위치로 이동했습니다." : "다음 위치로 이동했습니다.";
    }

    public void BeginCodeFind()
    {
        var selected = SelectedCodeText();
        if (!string.IsNullOrWhiteSpace(selected))
        {
            CodeFindText = selected;
        }

        CodeFindOpen = true;
        UpdateCodeFindStatus();
    }

    public void CloseCodeFind()
    {
        CodeFindOpen = false;
        ClearFindMarks();
    }

    public void ResetCodeFind()
    {
        CodeFindOpen = false;
        CodeFindText = "";
        CodeFindStatus = "";
        _findRow = -1;
        _findStart = -1;
        ClearFindMarks();
    }

    [RelayCommand]
    private void FindNextCode() => FindCode(forward: true);

    [RelayCommand]
    private void FindPreviousCode() => FindCode(forward: false);

    [RelayCommand]
    private void CloseCodeFindBox() => CloseCodeFind();

    partial void OnCodeFindTextChanged(string value)
    {
        ClearFindMarks();
        UpdateCodeFindStatus();
    }

    public void FindCode(bool forward)
    {
        if (string.IsNullOrWhiteSpace(CodeFindText))
        {
            CodeFindOpen = true;
            CodeFindStatus = "찾을 문자를 입력하세요.";
            return;
        }

        if (Rows.Count == 0)
        {
            CodeFindStatus = "검색할 소스가 없습니다.";
            return;
        }

        CodeFindOpen = true;
        var query = CodeFindText;
        var matches = FindMatches(query, _selectionRight);
        if (matches.Count == 0 && _selectionRight)
        {
            matches = FindMatches(query, right: false);
            if (matches.Count > 0)
            {
                _selectionRight = false;
            }
        }

        if (matches.Count == 0)
        {
            ClearFindMarks();
            CodeFindStatus = "";
            _dialogs.ShowMessage("일치하는 파일 없습니다.", "찾기");
            return;
        }

        MarkFindHits(matches, _selectionRight);

        var originRow = _findRow >= 0 ? _findRow : _hasCodeCaret ? _anchorRow : 0;
        var originStart = _findRow >= 0 ? _findStart : _hasCodeCaret ? _anchorColumn : forward ? -1 : int.MaxValue;
        var index = forward
            ? matches.FindIndex(match => match.Row > originRow || (match.Row == originRow && match.Start > originStart))
            : matches.FindLastIndex(match => match.Row < originRow || (match.Row == originRow && match.Start < originStart));
        if (index < 0)
        {
            index = forward ? 0 : matches.Count - 1;
        }

        var found = matches[index];
        _findRow = found.Row;
        _findStart = found.Start;
        SelectSpan(_selectionRight, found.Row, found.Start, found.Length);
        Reveal(found.Row, found.Start, _selectionRight);
        CodeFindStatus = (index + 1) + "/" + matches.Count;
        StatusText = "검색 " + CodeFindStatus;
    }

    private bool TryGetNavigationWord(out int row, out int column, out string name)
    {
        row = -1;
        column = 0;
        name = "";
        if (!TryGetSelection(out var startRow, out var startColumn, out var endRow, out var endColumn) || startRow != endRow)
        {
            return false;
        }

        var line = LineText(_selectionRight, startRow);
        var word = startColumn == endColumn
            ? CodeSyntax.WordAt(line, startColumn)
            : WordInside(line, startColumn, endColumn);
        if (word is null || word.Value.Name.Length == 0)
        {
            return false;
        }

        row = startRow;
        column = word.Value.Start;
        name = word.Value.Name;
        return true;
    }

    private CodeSyntax.CodeWord? WordInside(string line, int start, int end)
    {
        var words = new List<CodeSyntax.CodeWord>();
        for (var index = start; index < end;)
        {
            var word = CodeSyntax.WordAt(line, index);
            if (word is null || word.Value.Start >= end)
            {
                index++;
                continue;
            }

            if (word.Value.Start + word.Value.Length <= start)
            {
                index++;
                continue;
            }

            words.Add(word.Value);
            index = Math.Max(index + 1, word.Value.Start + word.Value.Length);
        }

        if (words.Count == 0)
        {
            return CodeSyntax.WordAt(line, start);
        }

        if (words.Count == 1)
        {
            return words[0];
        }

        CodeSyntax.CodeWord? call = null;
        var calls = 0;
        foreach (var word in words)
        {
            if (!CodeSyntax.TryGetCallAt(line, word.Start, out _))
            {
                continue;
            }

            call = word;
            calls++;
        }

        if (calls == 1)
        {
            return call;
        }

        var methods = _selectionRight ? _rightMethods : _leftMethods;
        var known = words.Where(word => methods.ContainsKey(word.Name)).ToList();
        if (known.Count == 1)
        {
            return known[0];
        }

        var atEnd = CodeSyntax.WordAt(line, Math.Max(start, end - 1));
        if (atEnd is not null && atEnd.Value.Start < end && atEnd.Value.Start + atEnd.Value.Length > start)
        {
            return atEnd;
        }

        return words[0];
    }

    private void GoToDefinition(bool right, int row, int column, string name)
    {
        var methods = (right ? _rightMethods : _leftMethods).TryGetValue(name, out var methodRows)
            ? methodRows
            : [];
        var symbols = (right ? _rightSymbols : _leftSymbols).TryGetValue(name, out var symbolRows)
            ? symbolRows
            : [];
        if (methods.Any(item => item.Row == row && item.Column == column)
            || symbols.Any(item => item.Row == row && item.Column == column))
        {
            ShowDefinition(right, row, column, name, movedFromReference: false);
            return;
        }

        var isCall = CodeSyntax.TryGetCallAt(LineText(right, row), column, out var arity);
        if (isCall && methods.Count > 0)
        {
            var target = ChooseMethod(methods, arity, row);
            ShowDefinition(right, target.Row, target.Column, name, movedFromReference: true);
            return;
        }

        var symbol = NearestSymbol(symbols, row, column);
        if (symbol is not null)
        {
            ShowDefinition(right, symbol.Value.Row, symbol.Value.Column, name, movedFromReference: true);
            return;
        }

        if (methods.Count > 0)
        {
            var target = ChooseMethod(methods, isCall ? arity : -1, row);
            ShowDefinition(right, target.Row, target.Column, name, movedFromReference: true);
            return;
        }

        SetBanner("nav", name + " 정의를 현재 소스에서 찾지 못했습니다.", BannerLevel.Warning);
    }

    private static CodeSyntax.MethodDefinition ChooseMethod(IReadOnlyList<CodeSyntax.MethodDefinition> definitions, int arity, int fromRow)
    {
        IReadOnlyList<CodeSyntax.MethodDefinition> pool = definitions;
        if (arity >= 0)
        {
            var exact = definitions.Where(item => item.Arity == arity).ToList();
            if (exact.Count > 0)
            {
                pool = exact;
            }
            else
            {
                var unknown = definitions.Where(item => item.Arity < 0).ToList();
                if (unknown.Count > 0)
                {
                    pool = unknown;
                }
            }
        }

        return pool
            .OrderBy(item => Math.Abs(item.Row - fromRow))
            .ThenBy(item => item.Row)
            .First();
    }

    private static CodeSyntax.SymbolDefinition? NearestSymbol(IReadOnlyList<CodeSyntax.SymbolDefinition> symbols, int row, int column)
    {
        CodeSyntax.SymbolDefinition? before = null;
        var beforeDistance = int.MaxValue;
        CodeSyntax.SymbolDefinition? after = null;
        var afterDistance = int.MaxValue;
        foreach (var symbol in symbols)
        {
            var isBefore = symbol.Row < row || (symbol.Row == row && symbol.Column < column);
            var distance = Math.Abs(symbol.Row - row);
            if (isBefore && (distance < beforeDistance || (distance == beforeDistance && (before is null || symbol.Row >= before.Value.Row))))
            {
                before = symbol;
                beforeDistance = distance;
            }
            else if (!isBefore && distance < afterDistance)
            {
                after = symbol;
                afterDistance = distance;
            }
        }

        return before ?? after;
    }

    private void ShowDefinition(bool right, int row, int column, string name, bool movedFromReference)
    {
        var sameWord = _hasCodeCaret
            && _selectionRight == right
            && _anchorRow == row
            && _focusRow == row
            && _anchorColumn >= column
            && _anchorColumn <= column + name.Length;
        if (!sameWord && _hasCodeCaret)
        {
            var point = (_selectionRight, _focusRow, _focusColumn);
            if (_back.Count == 0 || _back[^1] != point)
            {
                _back.Add(point);
                if (_back.Count > 50)
                {
                    _back.RemoveAt(0);
                }
            }

            _forward.Clear();
        }

        SelectSpan(right, row, column, name.Length);
        Reveal(row, column, right);
        StatusText = !movedFromReference || sameWord
            ? name + " 정의입니다."
            : name + " 정의로 이동했습니다.";
        if (_bannerCode == "nav")
        {
            ClearBanner();
        }
    }

    public int ScrollColumn { get; private set; } = -1;

    public bool ScrollOnRight { get; private set; }

    private void Reveal(int row, int column, bool right)
    {
        ScrollOnRight = right;
        ScrollColumn = column;
        ScrollIndex = row;
        ScrollToken++;
    }

    private void SelectSpan(bool right, int row, int start, int length)
    {
        if (row < 0 || row >= Rows.Count)
        {
            return;
        }

        var lineLength = LineText(right, row).Length;
        start = Math.Clamp(start, 0, lineLength);
        length = Math.Clamp(length, 0, lineLength - start);
        _selectionRight = right;
        _hasCodeCaret = true;
        _anchorRow = row;
        _anchorColumn = start;
        _focusRow = row;
        _focusColumn = start + length;
        PaintCodeSelection();
    }

    private string? SelectedCodeText()
    {
        if (!TryGetSelection(out var startRow, out var startColumn, out var endRow, out var endColumn)
            || (startRow == endRow && startColumn == endColumn))
        {
            return null;
        }

        var line = LineText(_selectionRight, startRow);
        var end = startRow == endRow ? endColumn : line.Length;
        var text = line[startColumn..Math.Clamp(end, startColumn, line.Length)].Trim();
        return text.Length == 0 || text.Length > 200 ? null : text;
    }

    private List<(int Row, int Start, int Length)> FindMatches(string query, bool right)
    {
        var matches = new List<(int Row, int Start, int Length)>();
        for (var row = 0; row < Rows.Count; row++)
        {
            var line = LineText(right, row);
            var start = 0;
            while (start < line.Length)
            {
                var found = line.IndexOf(query, start, StringComparison.OrdinalIgnoreCase);
                if (found < 0)
                {
                    break;
                }

                matches.Add((row, found, query.Length));
                start = found + Math.Max(1, query.Length);
            }
        }

        return matches;
    }

    private void MarkFindHits(IReadOnlyList<(int Row, int Start, int Length)> matches, bool right)
    {
        ClearFindMarks();
        var counts = new int[Rows.Count];
        foreach (var match in matches)
        {
            if (match.Row >= 0 && match.Row < counts.Length)
            {
                counts[match.Row]++;
            }
        }

        for (var index = 0; index < Rows.Count; index++)
        {
            if (right)
            {
                Rows[index].RightFindCount = counts[index];
            }
            else
            {
                Rows[index].LeftFindCount = counts[index];
            }
        }
    }

    private void ClearFindMarks()
    {
        foreach (var row in Rows)
        {
            row.LeftFindCount = 0;
            row.RightFindCount = 0;
        }
    }

    private void UpdateCodeFindStatus()
    {
        if (string.IsNullOrWhiteSpace(CodeFindText) || Rows.Count == 0)
        {
            CodeFindStatus = "";
            return;
        }

        var count = FindMatches(CodeFindText, _selectionRight).Count;
        CodeFindStatus = count == 0 ? "없음" : count + "개";
    }

    private void ReplaceMethodIndex(IReadOnlyList<DiffRowItem> rows, bool csharp)
    {
        _leftMethods.Clear();
        _rightMethods.Clear();
        _leftSymbols.Clear();
        _rightSymbols.Clear();
        var left = rows.Select(row => row.LeftText).ToList();
        var right = rows.Select(row => row.RightText).ToList();
        foreach (var pair in CodeSyntax.IndexMethodDefinitions(left, csharp))
        {
            _leftMethods[pair.Key] = pair.Value;
        }

        foreach (var pair in CodeSyntax.IndexMethodDefinitions(right, csharp))
        {
            _rightMethods[pair.Key] = pair.Value;
        }

        foreach (var pair in CodeSyntax.IndexSymbols(left, csharp))
        {
            _leftSymbols[pair.Key] = pair.Value;
        }

        foreach (var pair in CodeSyntax.IndexSymbols(right, csharp))
        {
            _rightSymbols[pair.Key] = pair.Value;
        }

        _leftMethodNames = _leftMethods.Keys.ToHashSet(StringComparer.Ordinal);
        _rightMethodNames = _rightMethods.Keys.ToHashSet(StringComparer.Ordinal);
        OnPropertyChanged(nameof(LeftMethodNames));
        OnPropertyChanged(nameof(RightMethodNames));
        OnPropertyChanged(nameof(IsCSharpCode));
    }

    private void ResetSelectionState()
    {
        _hasCodeCaret = false;
        _selectionRight = false;
        _anchorRow = -1;
        _anchorColumn = 0;
        _focusRow = -1;
        _focusColumn = 0;
        _paintStartRow = -1;
        _paintEndRow = -1;
        _findRow = -1;
        _findStart = -1;
        _back.Clear();
        _forward.Clear();
    }

    private void PaintCodeSelection()
    {
        if (!TryGetSelection(out var startRow, out var startColumn, out var endRow, out var endColumn))
        {
            return;
        }

        var first = _paintStartRow < 0 ? startRow : Math.Min(_paintStartRow, startRow);
        var last = _paintEndRow < 0 ? endRow : Math.Max(_paintEndRow, endRow);
        _paintStartRow = startRow;
        _paintEndRow = endRow;
        for (var index = first; index <= last && index < Rows.Count; index++)
        {
            var item = Rows[index];
            item.LeftSelectionStart = -1;
            item.LeftSelectionLength = 0;
            item.RightSelectionStart = -1;
            item.RightSelectionLength = 0;
            if (index < startRow || index > endRow)
            {
                continue;
            }

            var line = LineText(_selectionRight, index);
            var from = index == startRow ? startColumn : 0;
            var to = index == endRow ? endColumn : line.Length;
            var length = Math.Max(0, to - from);
            if (_selectionRight)
            {
                item.RightSelectionStart = length == 0 ? -1 : from;
                item.RightSelectionLength = length;
            }
            else
            {
                item.LeftSelectionStart = length == 0 ? -1 : from;
                item.LeftSelectionLength = length;
            }
        }
    }

    private bool TryGetSelection(out int startRow, out int startColumn, out int endRow, out int endColumn)
    {
        startRow = 0;
        startColumn = 0;
        endRow = 0;
        endColumn = 0;
        if (!_hasCodeCaret || Rows.Count == 0 || _anchorRow < 0 || _focusRow < 0)
        {
            return false;
        }

        if (_anchorRow < _focusRow || (_anchorRow == _focusRow && _anchorColumn <= _focusColumn))
        {
            startRow = _anchorRow;
            startColumn = _anchorColumn;
            endRow = _focusRow;
            endColumn = _focusColumn;
        }
        else
        {
            startRow = _focusRow;
            startColumn = _focusColumn;
            endRow = _anchorRow;
            endColumn = _anchorColumn;
        }

        startRow = Math.Clamp(startRow, 0, Rows.Count - 1);
        endRow = Math.Clamp(endRow, 0, Rows.Count - 1);
        startColumn = Math.Clamp(startColumn, 0, LineText(_selectionRight, startRow).Length);
        endColumn = Math.Clamp(endColumn, 0, LineText(_selectionRight, endRow).Length);
        return true;
    }

    private string LineText(bool right, int row) => right ? Rows[row].RightText : Rows[row].LeftText;

    private ComparisonExportRequest BuildExportRequest() => new()
    {
        FileA = _singleFileA ?? new ClassFileInspection(),
        FileB = _singleFileB ?? new ClassFileInspection(),
        OutcomeA = _outcomeA,
        OutcomeB = _outcomeB,
        Diff = _singleDiff,
        Options = CurrentOptions(),
        ExecutedAt = DateTimeOffset.Now,
        ComparisonCompleted = _singleDiff is not null,
        WorkError = BannerLevel == BannerLevel.Error ? BannerText : null
    };

    private bool HasBothFiles() => _singleFileA?.IsValid == true && _singleFileB?.IsValid == true;

    private ComparisonOptions CurrentOptions() => new()
    {
        IgnoreTrailingWhitespace = IgnoreTrailingWhitespace,
        IgnoreIndentation = IgnoreIndentation,
        IgnoreBlankLines = IgnoreBlankLines,
        CollapseWhitespaceOutsideLiterals = CollapseWhitespaceOutsideLiterals
    };

    private void SetBanner(string code, string text, BannerLevel level)
    {
        _bannerCode = code;
        BannerText = text;
        BannerLevel = level;
    }

    private void ClearBanner()
    {
        _bannerCode = null;
        BannerText = "";
        BannerLevel = BannerLevel.None;
    }

    private void NotifyFileCommands()
    {
        DecompileCommand.NotifyCanExecuteChanged();
        CompareCommand.NotifyCanExecuteChanged();
        SaveCommand.NotifyCanExecuteChanged();
        SelectFileACommand.NotifyCanExecuteChanged();
        SelectFileBCommand.NotifyCanExecuteChanged();
    }

    private bool CanSelect() => !IsBusy;

    private bool CanDecompile() => !IsBusy && ((IsDecompileMode && _singleFileA?.IsValid == true) || (IsSingleMode && HasBothFiles()));

    private bool CanCompare() => !IsBusy && IsSingleMode && _outcomeA?.Success == true && _outcomeB?.Success == true;

    private bool CanSave() => !IsBusy && IsSingleMode && (_outcomeA is not null || _outcomeB is not null);

    private bool CanCancel() => IsBusy && _operation is not null;

    private bool CanPrevious() => !IsBusy && CurrentHunkIndex > 0;

    private bool CanNext() => !IsBusy && HunkItems.Count > 0 && CurrentHunkIndex < HunkItems.Count - 1;

    partial void OnRowsChanged(ObservableCollection<DiffRowItem> value) => OnPropertyChanged(nameof(HasRows));

    partial void OnCurrentHunkIndexChanged(int value)
    {
        HighlightCurrent();
        if (value >= 0 && value < HunkItems.Count)
        {
            ScrollColumn = -1;
            ScrollIndex = HunkItems[value].StartRow;
            ScrollToken++;
        }

        OnPropertyChanged(nameof(DiffPositionText));
        PreviousDiffCommand.NotifyCanExecuteChanged();
        NextDiffCommand.NotifyCanExecuteChanged();
    }

    partial void OnZoomChanged(double value)
    {
        if (value < 10 || value > 22)
        {
            Zoom = Math.Clamp(value, 10, 22);
            return;
        }

        OnPropertyChanged(nameof(RowHeight));
        if (!WrapLines)
        {
            UpdateCodeWidths();
            ResetRowHeights();
        }
    }

    partial void OnWrapLinesChanged(bool value)
    {
        if (!value)
        {
            UpdateCodeWidths();
            ResetRowHeights();
        }
    }

    partial void OnAllowWindowResizeChanged(bool value)
    {
        if (_settings is null || _settings.AllowWindowResize == value)
        {
            return;
        }

        _settings.AllowWindowResize = value;
        try
        {
            DecompilerSettingsStore.Save(_settings);
        }
        catch (Exception exception)
        {
            StatusText = "창 크기 설정을 저장하지 못했습니다. " + exception.Message;
        }
    }

    public void UpdateCodeWidths(double pixelsPerDip = 1)
    {
        if (WrapLines)
        {
            return;
        }

        LeftTextLayoutWidth = Math.Max(160, MaxLineWidth(row => row.LeftText, pixelsPerDip) + 28);
        RightTextLayoutWidth = Math.Max(160, MaxLineWidth(row => row.RightText, pixelsPerDip) + 28);
    }

    public void ResetRowHeights()
    {
        var height = RowHeight;
        foreach (var row in Rows)
        {
            row.DisplayHeight = height;
        }
    }

    public void ApplyWrappedHeights(double leftWidth, double rightWidth, double pixelsPerDip)
    {
        LeftTextLayoutWidth = Math.Max(80, leftWidth);
        RightTextLayoutWidth = Math.Max(80, rightWidth);
        var minimum = RowHeight;
        foreach (var row in Rows)
        {
            var height = Math.Max(
                CodeTextMetrics.Height(row.LeftText, Zoom, LeftTextLayoutWidth, pixelsPerDip),
                CodeTextMetrics.Height(row.RightText, Zoom, RightTextLayoutWidth, pixelsPerDip));
            row.DisplayHeight = Math.Max(minimum, height);
        }
    }

    private double MaxLineWidth(Func<DiffRowItem, string> text, double pixelsPerDip)
    {
        var max = 0d;
        foreach (var row in Rows)
        {
            var width = CodeTextMetrics.Width(text(row), Zoom, pixelsPerDip);
            if (width > max)
            {
                max = width;
            }
        }

        return max;
    }

    partial void OnIgnoreTrailingWhitespaceChanged(bool value) => QueueRecompare();

    partial void OnIgnoreIndentationChanged(bool value) => QueueRecompare();

    partial void OnIgnoreBlankLinesChanged(bool value) => QueueRecompare();

    partial void OnCollapseWhitespaceOutsideLiteralsChanged(bool value) => QueueRecompare();

    private void HighlightCurrent()
    {
        var start = -1;
        var end = -1;
        if (CurrentHunkIndex >= 0 && CurrentHunkIndex < HunkItems.Count)
        {
            start = HunkItems[CurrentHunkIndex].StartRow;
            end = HunkItems[CurrentHunkIndex].EndRow;
        }

        for (var index = 0; index < Rows.Count; index++)
        {
            Rows[index].IsCurrent = index >= start && index <= end;
        }
    }

    private async void QueueRecompare()
    {
        if (IsBusy || _outcomeA?.Success != true || _outcomeB?.Success != true)
        {
            return;
        }

        try
        {
            await CompareCoreAsync().ConfigureAwait(true);
            StatusText = AreIdentical ? "두 코드가 동일합니다." : DiffSummary;
        }
        catch (Exception exception)
        {
            SetBanner("diff", "비교 옵션을 적용하지 못했습니다. " + exception.Message, BannerLevel.Error);
        }
    }

    private static int CountLines(string source)
    {
        if (source.Length == 0)
        {
            return 0;
        }

        var normalized = source.Replace("\r\n", "\n").Replace('\r', '\n');
        if (normalized.EndsWith('\n'))
        {
            normalized = normalized[..^1];
        }

        return normalized.Length == 0 ? 0 : normalized.Split('\n').Length;
    }

    private static string? SafeHash(string? path)
    {
        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
        {
            return null;
        }

        try
        {
            return Sha256Hasher.Compute(path);
        }
        catch
        {
            return null;
        }
    }

    private static bool HashSame(string? before, string? after)
    {
        if (before is null && after is null)
        {
            return true;
        }

        return string.Equals(before, after, StringComparison.OrdinalIgnoreCase);
    }

    private static string? FirstWarning(DecompileOutcome left, DecompileOutcome right)
    {
        if (!string.IsNullOrWhiteSpace(left.WarningMessage))
        {
            return left.WarningMessage;
        }

        return string.IsNullOrWhiteSpace(right.WarningMessage) ? null : right.WarningMessage;
    }

    private static string TrimDetail(string text)
    {
        var trimmed = text.Trim();
        return trimmed.Length <= 180 ? trimmed : trimmed[..180] + "...";
    }
}
