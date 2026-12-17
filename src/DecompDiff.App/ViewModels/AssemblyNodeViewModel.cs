using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using DecompDiff.Core.Models;

namespace DecompDiff.App.ViewModels;

public sealed partial class AssemblyNodeViewModel : ObservableObject
{
    [ObservableProperty]
    private bool _isExpanded;

    public string Name { get; init; } = "";

    public string KindLabel { get; init; } = "";

    public bool IsCompilerGenerated { get; init; }

    public DotNetNode Model { get; init; } = new();

    public ObservableCollection<AssemblyNodeViewModel> Children { get; init; } = [];
}
