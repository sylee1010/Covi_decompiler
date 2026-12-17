namespace DecompDiff.App.ViewModels;

public sealed class DiffHunkItem
{
    public int Number { get; init; }

    public string KindLabel { get; init; } = "";

    public string LeftRange { get; init; } = "";

    public string RightRange { get; init; } = "";

    public string Preview { get; init; } = "";

    public int StartRow { get; init; }

    public int EndRow { get; init; }
}
