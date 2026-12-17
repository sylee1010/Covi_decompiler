using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;

namespace DecompDiff.App.ViewModels;

public sealed partial class FolderTreeNode : ObservableObject
{
    [ObservableProperty]
    private bool _isExpanded = true;

    public string Name { get; init; } = "";

    public FolderFileItem? File { get; init; }

    public ObservableCollection<FolderTreeNode> Children { get; } = [];

    public bool IsFile => File is not null;
}
