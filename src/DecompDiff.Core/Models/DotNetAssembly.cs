namespace DecompDiff.Core.Models;

public enum DotNetNodeKind
{
    Assembly,
    Namespace,
    Type,
    Field,
    Property,
    Event,
    Method
}

public sealed class DotNetAssemblyInfo
{
    public string Path { get; init; } = "";

    public string Name { get; init; } = "";

    public string Version { get; init; } = "";

    public string Runtime { get; init; } = "";

    public int TypeCount { get; init; }
}

public sealed class DotNetNode
{
    public string Name { get; init; } = "";

    public string KindLabel { get; init; } = "";

    public DotNetNodeKind Kind { get; init; }

    public int Token { get; init; }

    public bool IsCompilerGenerated { get; init; }

    public List<DotNetNode> Children { get; init; } = [];
}
