using CommunityToolkit.Mvvm.ComponentModel;
using DecompDiff.Core.Models;

namespace DecompDiff.App.ViewModels;

public partial class FileSlotViewModel : ObservableObject
{
    public string Badge { get; set; } = "";

    [ObservableProperty]
    private string _fileName = "선택된 파일 없음";

    [ObservableProperty]
    private string _fullPath = "";

    [ObservableProperty]
    private string _status = "파일을 선택하세요.";

    [ObservableProperty]
    private string _detail = "";

    [ObservableProperty]
    private bool _hasError;

    [ObservableProperty]
    private string _lineCountText = "";

    [ObservableProperty]
    private bool _hasSource;

    public ClassFileInspection? Inspection { get; set; }
}
