using CommunityToolkit.Mvvm.ComponentModel;
using DecompDiff.Core.Models;

namespace DecompDiff.App.ViewModels;

public partial class DiffRowItem : ObservableObject
{
    public int? LeftLineNumber { get; init; }

    public string LeftText { get; init; } = "";

    public int? RightLineNumber { get; init; }

    public string RightText { get; init; } = "";

    public DiffChangeKind Kind { get; init; }

    public bool CountsAsChange { get; init; }

    public bool LeftInBlockComment { get; init; }

    public bool RightInBlockComment { get; init; }

    [ObservableProperty]
    private int _leftSelectionStart = -1;

    [ObservableProperty]
    private int _leftSelectionLength;

    [ObservableProperty]
    private int _rightSelectionStart = -1;

    [ObservableProperty]
    private int _rightSelectionLength;

    [ObservableProperty]
    private bool _isCurrent;

    [ObservableProperty]
    private int _leftFindCount;

    [ObservableProperty]
    private int _rightFindCount;

    [ObservableProperty]
    private double _displayHeight = 23;

    public string LeftLineDisplay => LeftLineNumber?.ToString() ?? "";

    public string RightLineDisplay => RightLineNumber?.ToString() ?? "";
}
