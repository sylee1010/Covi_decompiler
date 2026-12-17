using DecompDiff.Core.Models;

namespace DecompDiff.Core.Interfaces;

public interface IDecompilerEngine
{
    string Name { get; }

    string Version { get; }

    void ResetRuntimeCache();

    Task<RuntimeCheckResult> CheckRuntimeAsync(CancellationToken cancellationToken);

    Task<DecompileOutcome> DecompileAsync(
        string classFilePath,
        IProgress<string>? progress,
        CancellationToken cancellationToken);
}

public interface IDiffService
{
    CodeDiffResult Compare(string? leftSource, string? rightSource, ComparisonOptions options);
}

public interface IClassFileInspector
{
    ClassFileInspection Inspect(string? path);
}

public interface IComparisonReportWriter
{
    IReadOnlyList<string> GetOutputPaths(string folder, ComparisonExportRequest request);

    ComparisonExportResult Export(string folder, ComparisonExportRequest request);
}

public interface IWorkLogger
{
    void Info(string message);

    void Error(string message);
}

public interface IFileDialogService
{
    string? PickClassFile(string title);

    string? PickAssemblyFile(string title);

    string? PickSaveFile(string title, string filter, string suggestedFileName);

    string? PickFolder(string title);

    HtmlReportSaveChoice? PickHtmlReport(string suggestedFileName, string? initialDirectory);

    bool Confirm(string message, string title);

    void ShowMessage(string message, string title);

    bool NotifySaved(string folder, IReadOnlyList<string> files);

    bool OpenFolder(string folder);
}

public interface IClipboardService
{
    void SetText(string text);
}
