using System.IO;
using CommunityToolkit.Mvvm.ComponentModel;
using DecompDiff.Core.Models;

namespace DecompDiff.App.ViewModels;

public partial class FolderFileItem : ObservableObject
{
    public FolderFileItem(FolderFileResult model)
    {
        Model = model;
    }

    public FolderFileResult Model { get; }

    public string RelativePath => Model.RelativePath;

    public string FileName => Path.GetFileName(Model.RelativePath);

    public string PathTip => Model.LeftPath ?? Model.RightPath ?? Model.RelativePath;

    public FolderFileStatus Status => Model.Status;

    public bool CanOpenDiff => Model.Status is not (FolderFileStatus.Pending or FolderFileStatus.Running);

    [ObservableProperty]
    private string _statusText = "";

    [ObservableProperty]
    private string _changeText = "-";

    [ObservableProperty]
    private string _leftSizeText = "-";

    [ObservableProperty]
    private string _rightSizeText = "-";

    [ObservableProperty]
    private string _binaryText = "-";

    [ObservableProperty]
    private string _errorMessage = "";

    [ObservableProperty]
    private string _leftModifiedText = "-";

    [ObservableProperty]
    private string _rightModifiedText = "-";

    public void Pull()
    {
        StatusText = Model.StatusText;
        ChangeText = Model.Status is FolderFileStatus.Identical or FolderFileStatus.Modified
            ? Model.ChangeCount.ToString()
            : "-";
        LeftSizeText = Model.LeftPath is null ? "-" : Model.LeftLength.ToString("N0");
        RightSizeText = Model.RightPath is null ? "-" : Model.RightLength.ToString("N0");
        BinaryText = Model.LeftHash is null || Model.RightHash is null
            ? "-"
            : Model.BinaryIdentical ? "동일" : "다름";
        ErrorMessage = Model.ErrorMessage ?? "";
        LeftModifiedText = FormatModified(Model.LeftPath, Model.LeftModified);
        RightModifiedText = FormatModified(Model.RightPath, Model.RightModified);
        OnPropertyChanged(nameof(Status));
        OnPropertyChanged(nameof(CanOpenDiff));
    }

    private static string FormatModified(string? path, DateTime? modified) =>
        path is null || modified is null ? "-" : modified.Value.ToString("yyyy-MM-dd HH:mm");
}
