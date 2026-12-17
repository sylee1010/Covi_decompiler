namespace DecompDiff.Core.Models;

public sealed class ClassFileInspection
{
    public bool IsValid { get; init; }

    public string? Error { get; init; }

    public string FullPath { get; init; } = "";

    public string FileName { get; init; } = "";

    public long Length { get; init; }

    public string Sha256 { get; init; } = "";
}
