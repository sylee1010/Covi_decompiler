namespace DecompDiff.Core.Models;

public enum FolderFileStatus
{
    Pending,
    Running,
    Identical,
    Modified,
    OnlyInA,
    OnlyInB,
    Error
}

public sealed class FolderFileResult
{
    public string RelativePath { get; init; } = "";

    public string? LeftPath { get; set; }

    public string? RightPath { get; set; }

    public long LeftLength { get; set; }

    public long RightLength { get; set; }

    public DateTime? LeftModified { get; set; }

    public DateTime? RightModified { get; set; }

    public string? LeftHash { get; set; }

    public string? RightHash { get; set; }

    public bool BinaryIdentical { get; set; }

    public bool? SourceIdentical { get; set; }

    public FolderFileStatus Status { get; set; } = FolderFileStatus.Pending;

    public int AddedCount { get; set; }

    public int DeletedCount { get; set; }

    public int ModifiedCount { get; set; }

    public string? ErrorMessage { get; set; }

    public int ChangeCount => AddedCount + DeletedCount + ModifiedCount;

    public string StatusText => Status switch
    {
        FolderFileStatus.Pending => "대기 중",
        FolderFileStatus.Running => "처리 중",
        FolderFileStatus.Identical => "동일",
        FolderFileStatus.Modified => "수정됨",
        FolderFileStatus.OnlyInA => "A에만 존재",
        FolderFileStatus.OnlyInB => "B에만 존재",
        FolderFileStatus.Error => "비교 오류",
        _ => Status.ToString()
    };
}

public static class FolderStatusMarks
{
    public static string Badge(FolderFileStatus status) => status switch
    {
        FolderFileStatus.OnlyInB => "new",
        FolderFileStatus.OnlyInA => "A만",
        FolderFileStatus.Modified => "수정",
        FolderFileStatus.Error => "오류",
        FolderFileStatus.Identical => "동일",
        FolderFileStatus.Running => "처리",
        _ => "대기"
    };
}

public sealed class FolderComparisonResult
{
    public string LeftRoot { get; init; } = "";

    public string RightRoot { get; init; } = "";

    public IReadOnlyList<FolderFileResult> Files { get; init; } = [];

    public bool Cancelled { get; set; }

    public int Total => Files.Count;

    public int IdenticalCount => Files.Count(file => file.Status == FolderFileStatus.Identical);

    public int ModifiedCount => Files.Count(file => file.Status == FolderFileStatus.Modified);

    public int OnlyInACount => Files.Count(file => file.Status == FolderFileStatus.OnlyInA);

    public int OnlyInBCount => Files.Count(file => file.Status == FolderFileStatus.OnlyInB);

    public int ErrorCount => Files.Count(file => file.Status == FolderFileStatus.Error);

    public int PendingCount => Files.Count(file => file.Status is FolderFileStatus.Pending or FolderFileStatus.Running);

    public int CompletedCount => Total - PendingCount;
}

public sealed class FolderComparisonProgress
{
    public int Total { get; init; }

    public int Completed { get; init; }

    public int Pending { get; init; }

    public int ErrorCount { get; init; }

    public string? CurrentRelativePath { get; init; }

    public double Percent => Total == 0 ? 0 : Completed * 100d / Total;
}
