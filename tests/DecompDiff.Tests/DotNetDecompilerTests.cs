using DecompDiff.App.ViewModels;
using DecompDiff.Core.Models;
using DecompDiff.Core.Services;
using DecompDiff.Decompiler;
using DecompDiff.Diff;

namespace DecompDiff.Tests;

public class DotNetDecompilerTests
{
    [Fact]
    public void Open_lists_types_and_decompiles_a_known_method()
    {
        using var session = new DotNetDecompiler().Open(typeof(Sha256Hasher).Assembly.Location);
        Assert.Equal("DecompDiff.Core", session.Info.Name);
        Assert.Contains(".", session.Info.Version);
        var type = Find(session.Roots, "Sha256Hasher");
        Assert.NotNull(type);
        Assert.Equal(DotNetNodeKind.Type, type!.Kind);

        var source = session.Decompile(type);
        Assert.Contains("class Sha256Hasher", source, StringComparison.Ordinal);
        Assert.Contains("Compute", source, StringComparison.Ordinal);

        var method = Find(session.Roots, "Compute(");
        Assert.NotNull(method);
        var methodSource = session.Decompile(method!);
        Assert.Contains("Compute", methodSource, StringComparison.Ordinal);
        Assert.Contains("SHA256", methodSource, StringComparison.Ordinal);
    }

    [Fact]
    public void Open_rejects_a_file_that_is_not_a_managed_assembly()
    {
        var path = Path.Combine(Path.GetTempPath(), "DecompDiffTests", Guid.NewGuid().ToString("N") + ".dll");
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, "not a dotnet assembly");
        var exception = Assert.Throws<InvalidOperationException>(() => new DotNetDecompiler().Open(path));
        Assert.Contains("관리되는 .NET 어셈블리", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Export_writes_a_project_and_the_decompiled_type()
    {
        var folder = Path.Combine(Path.GetTempPath(), "DecompDiffTests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        using var session = new DotNetDecompiler().Open(typeof(Sha256Hasher).Assembly.Location);
        var files = session.ExportProject(folder, CancellationToken.None);
        Assert.Contains(files, file => file.EndsWith(".csproj", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(files, file => file.EndsWith(".cs", StringComparison.OrdinalIgnoreCase)
            && File.ReadAllText(file).Contains("Sha256Hasher", StringComparison.Ordinal));
    }

    [Fact]
    public async Task View_shows_decompiled_source_and_keeps_it_across_modes()
    {
        var dialogs = new Support.FakeDialogs();
        var clipboard = new Support.FakeClipboard();
        var viewModel = new MainViewModel(
            new Support.FakeEngine(),
            new DiffService(),
            new ClassFileInspector(),
            new ComparisonReportWriter(),
            dialogs,
            clipboard);
        viewModel.SelectAssemblyModeCommand.Execute(null);
        await viewModel.OpenDotNetAssemblyAsync(typeof(Sha256Hasher).Assembly.Location);
        Assert.Contains(viewModel.AssemblyNodes, node => node.Name == "DecompDiff.Core");
        viewModel.ExpandAssemblyCommand.Execute(null);
        Assert.True(viewModel.AssemblyNodes[0].IsExpanded);
        Assert.All(viewModel.AssemblyNodes.SelectMany(node => node.Children), node => Assert.False(node.IsExpanded));
        viewModel.ExpandAssemblyCommand.Execute(null);
        Assert.Contains(viewModel.AssemblyNodes.SelectMany(node => node.Children), node => node.Children.Count > 0 && node.IsExpanded);
        viewModel.CollapseAssemblyCommand.Execute(null);
        Assert.True(viewModel.AssemblyNodes[0].IsExpanded);
        Assert.All(viewModel.AssemblyNodes.SelectMany(node => node.Children), node => Assert.False(node.IsExpanded));
        viewModel.CollapseAssemblyCommand.Execute(null);
        Assert.False(viewModel.AssemblyNodes[0].IsExpanded);
        var type = FindView(viewModel.AssemblyNodes, "Sha256Hasher");
        Assert.NotNull(type);
        await viewModel.SelectAssemblyNodeAsync(type);
        Assert.Contains(viewModel.Rows, row => row.LeftText.Contains("Compute", StringComparison.Ordinal));
        Assert.Equal("DLL 디컴파일", viewModel.DiffSummary);

        viewModel.SelectFolderModeCommand.Execute(null);
        Assert.Empty(viewModel.Rows);
        Assert.Equal("파일을 선택하면 좌우 소스가 표시됩니다.", viewModel.DetailFileTitle);
        Assert.DoesNotContain(viewModel.Rows, row => row.LeftText.Contains("Compute", StringComparison.Ordinal));
        viewModel.SelectAssemblyModeCommand.Execute(null);
        Assert.Contains(viewModel.Rows, row => row.LeftText.Contains("Compute", StringComparison.Ordinal));
        viewModel.SelectSingleModeCommand.Execute(null);
        viewModel.SelectAssemblyModeCommand.Execute(null);
        Assert.Contains(viewModel.Rows, row => row.LeftText.Contains("Compute", StringComparison.Ordinal));
        Assert.Equal("DLL 디컴파일", viewModel.DiffSummary);

        var saved = Path.Combine(Path.GetTempPath(), "DecompDiffTests", Guid.NewGuid().ToString("N") + ".cs");
        dialogs.NextSaveFile = saved;
        viewModel.SaveDisplayedCommand.Execute(null);
        Assert.True(File.Exists(saved));
        Assert.Contains("Compute", File.ReadAllText(saved), StringComparison.Ordinal);

        viewModel.CopySourceCommand.Execute("A");
        Assert.Contains("Compute", clipboard.Text, StringComparison.Ordinal);
    }

    private static DotNetNode? Find(IEnumerable<DotNetNode> nodes, string name)
    {
        foreach (var node in nodes)
        {
            if (node.Name.Contains(name, StringComparison.Ordinal))
            {
                return node;
            }

            var child = Find(node.Children, name);
            if (child is not null)
            {
                return child;
            }
        }

        return null;
    }

    private static AssemblyNodeViewModel? FindView(IEnumerable<AssemblyNodeViewModel> nodes, string name)
    {
        foreach (var node in nodes)
        {
            if (node.Name.Contains(name, StringComparison.Ordinal))
            {
                return node;
            }

            var child = FindView(node.Children, name);
            if (child is not null)
            {
                return child;
            }
        }

        return null;
    }
}
