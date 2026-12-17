using DecompDiff.Core.Interfaces;
using DecompDiff.Core.Models;

namespace DecompDiff.Tests.Support;

internal sealed class FakeEngine : IDecompilerEngine
{
    public string Name => "CFR";

    public string Version => "0.152";

    public RuntimeCheckResult Runtime { get; set; } = new()
    {
        CanRun = true,
        JavaFound = true,
        EngineFound = true,
        EngineName = "CFR",
        EngineVersion = "0.152",
        JavaVersion = "1.8.0_181",
        JavaMajor = 8,
        Message = "CFR 0.152 · Java 1.8.0_181"
    };

    public Func<string, CancellationToken, Task<DecompileOutcome>>? Handler { get; set; }

    public TaskCompletionSource<bool> Started { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public void ResetRuntimeCache()
    {
    }

    public Task<RuntimeCheckResult> CheckRuntimeAsync(CancellationToken cancellationToken) => Task.FromResult(Runtime);

    public Task<DecompileOutcome> DecompileAsync(string classFilePath, IProgress<string>? progress, CancellationToken cancellationToken)
    {
        progress?.Report(classFilePath);
        if (Handler is not null)
        {
            return Handler(classFilePath, cancellationToken);
        }

        return Task.FromResult(new DecompileOutcome
        {
            Success = true,
            Source = "public class Sample {\n}\n",
            EngineName = Name,
            EngineVersion = Version,
            OriginalUnchanged = true,
            Sha256Before = "AA",
            Sha256After = "AA"
        });
    }
}

internal sealed class FakeDialogs : IFileDialogService
{
    public string? NextFolder { get; set; }

    public string? NextAssembly { get; set; }

    public string? NextSaveFile { get; set; }

    public string? NextHtmlFileName { get; set; }

    public bool CancelHtmlReport { get; set; }

    public bool ConfirmResult { get; set; } = true;

    public List<string> Messages { get; } = [];

    public string? LastSavedFolder { get; private set; }

    public List<string> LastSavedFiles { get; } = [];

    public List<string> OpenedFolders { get; } = [];

    public string? PickClassFile(string title) => null;

    public string? PickAssemblyFile(string title) => NextAssembly;

    public string? PickSaveFile(string title, string filter, string suggestedFileName) => NextSaveFile;

    public string? PickFolder(string title) => NextFolder;

    public HtmlReportSaveChoice? PickHtmlReport(string suggestedFileName, string? initialDirectory)
    {
        if (CancelHtmlReport || string.IsNullOrWhiteSpace(NextFolder))
        {
            return null;
        }

        return new HtmlReportSaveChoice
        {
            Folder = NextFolder,
            FileName = string.IsNullOrWhiteSpace(NextHtmlFileName) ? suggestedFileName : NextHtmlFileName
        };
    }

    public bool Confirm(string message, string title) => ConfirmResult;

    public void ShowMessage(string message, string title) => Messages.Add(message);

    public bool NotifySaved(string folder, IReadOnlyList<string> files)
    {
        LastSavedFolder = folder;
        LastSavedFiles.Clear();
        LastSavedFiles.AddRange(files);
        return true;
    }

    public bool OpenFolder(string folder)
    {
        OpenedFolders.Add(folder);
        return true;
    }
}

internal sealed class FakeClipboard : IClipboardService
{
    public string? Text { get; private set; }

    public void SetText(string text) => Text = text;
}
