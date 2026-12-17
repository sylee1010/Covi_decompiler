using DecompDiff.Core.Interfaces;
using DecompDiff.Core.Models;

namespace DecompDiff.Core.Services;

public sealed class FolderComparisonService
{
    private readonly IDecompilerEngine _engine;
    private readonly IDiffService _diff;

    public FolderComparisonService(IDecompilerEngine engine, IDiffService diff)
    {
        _engine = engine;
        _diff = diff;
    }

    public static string NormalizeRelative(string relative)
    {
        var value = relative.Replace('/', Path.DirectorySeparatorChar).Replace('\\', Path.DirectorySeparatorChar);
        return value.TrimStart(Path.DirectorySeparatorChar);
    }

    public static bool StaysInside(string root, string candidate)
    {
        string fullRoot;
        string fullCandidate;
        try
        {
            fullRoot = Path.GetFullPath(root);
            fullCandidate = Path.GetFullPath(candidate);
        }
        catch
        {
            return false;
        }

        var comparison = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
        if (fullCandidate.Equals(fullRoot, comparison))
        {
            return true;
        }

        var prefix = fullRoot.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar;
        return fullCandidate.StartsWith(prefix, comparison);
    }

    private static bool RelativeStaysInside(string relative)
    {
        var parts = relative.Split([Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar], StringSplitOptions.RemoveEmptyEntries);
        return parts.Length > 0 && parts.All(part => part is not (".." or "."));
    }

    private static bool IsReparsePoint(string path)
    {
        try
        {
            return (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return true;
        }
    }

    public FolderComparisonResult CreatePlan(string leftRoot, string rightRoot)
    {
        var left = Collect(leftRoot, onlyLeft: true);
        var right = Collect(rightRoot, onlyLeft: false);
        var map = new Dictionary<string, FolderFileResult>(StringComparer.OrdinalIgnoreCase);
        foreach (var file in left.Concat(right))
        {
            if (map.TryGetValue(file.RelativePath, out var existing))
            {
                Merge(existing, file);
            }
            else
            {
                map[file.RelativePath] = file;
            }
        }

        var files = map.Values
            .OrderBy(file => file.RelativePath, StringComparer.OrdinalIgnoreCase)
            .ToList();
        foreach (var file in files)
        {
            if (file.Status == FolderFileStatus.Error)
            {
                continue;
            }

            if (file.LeftPath is null && file.RightPath is null)
            {
                file.Status = FolderFileStatus.Error;
                file.ErrorMessage ??= "비교할 파일을 찾지 못했습니다.";
                file.SourceIdentical = false;
            }
            else if (file.LeftPath is null)
            {
                file.Status = FolderFileStatus.OnlyInB;
            }
            else if (file.RightPath is null)
            {
                file.Status = FolderFileStatus.OnlyInA;
            }
            else
            {
                file.Status = FolderFileStatus.Pending;
            }
        }

        return new FolderComparisonResult
        {
            LeftRoot = leftRoot,
            RightRoot = rightRoot,
            Files = files
        };
    }

    public async Task ExecuteAsync(
        FolderComparisonResult plan,
        ComparisonOptions options,
        IProgress<FolderComparisonProgress>? progress,
        CancellationToken cancellationToken)
    {
        var index = 0;
        foreach (var file in plan.Files)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (file.Status is FolderFileStatus.OnlyInA or FolderFileStatus.OnlyInB or FolderFileStatus.Error)
            {
                index++;
                Report(plan, progress, file.RelativePath, index);
                continue;
            }

            file.Status = FolderFileStatus.Running;
            Report(plan, progress, file.RelativePath, index);
            try
            {
                await ComparePairAsync(file, options, cancellationToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                file.Status = FolderFileStatus.Pending;
                plan.Cancelled = true;
                throw;
            }
            catch (Exception exception)
            {
                file.Status = FolderFileStatus.Error;
                file.SourceIdentical = false;
                file.ErrorMessage = exception.Message;
            }

            index++;
            Report(plan, progress, file.RelativePath, index);
        }
    }

    private async Task ComparePairAsync(FolderFileResult file, ComparisonOptions options, CancellationToken cancellationToken)
    {
        file.LeftHash = Sha256Hasher.Compute(file.LeftPath!);
        file.RightHash = Sha256Hasher.Compute(file.RightPath!);
        file.LeftLength = new FileInfo(file.LeftPath!).Length;
        file.RightLength = new FileInfo(file.RightPath!).Length;
        file.BinaryIdentical = string.Equals(file.LeftHash, file.RightHash, StringComparison.OrdinalIgnoreCase);
        if (file.BinaryIdentical)
        {
            file.Status = FolderFileStatus.Identical;
            file.SourceIdentical = true;
            file.AddedCount = 0;
            file.DeletedCount = 0;
            file.ModifiedCount = 0;
            file.ErrorMessage = null;
            return;
        }

        var left = await _engine.DecompileAsync(file.LeftPath!, null, cancellationToken).ConfigureAwait(false);
        if (left.Cancelled || cancellationToken.IsCancellationRequested)
        {
            throw new OperationCanceledException(cancellationToken);
        }

        var right = await _engine.DecompileAsync(file.RightPath!, null, cancellationToken).ConfigureAwait(false);
        if (right.Cancelled || cancellationToken.IsCancellationRequested)
        {
            throw new OperationCanceledException(cancellationToken);
        }
        if (!left.Success || !right.Success)
        {
            file.Status = FolderFileStatus.Error;
            file.SourceIdentical = false;
            file.ErrorMessage = FirstError(left, right);
            return;
        }

        var diff = _diff.Compare(left.Source, right.Source, options);
        file.AddedCount = diff.AddedCount;
        file.DeletedCount = diff.DeletedCount;
        file.ModifiedCount = diff.ModifiedCount;
        file.SourceIdentical = diff.AreIdentical;
        file.ErrorMessage = null;
        file.Status = diff.AreIdentical ? FolderFileStatus.Identical : FolderFileStatus.Modified;
    }

    private static void Report(FolderComparisonResult plan, IProgress<FolderComparisonProgress>? progress, string? current, int completed)
    {
        progress?.Report(new FolderComparisonProgress
        {
            Total = plan.Total,
            Completed = completed,
            Pending = Math.Max(0, plan.Total - completed),
            ErrorCount = plan.Files.Count(file => file.Status == FolderFileStatus.Error),
            CurrentRelativePath = current
        });
    }

    private static string FirstError(DecompileOutcome left, DecompileOutcome right)
    {
        if (!left.Success && !string.IsNullOrWhiteSpace(left.ErrorMessage))
        {
            return "A: " + left.ErrorMessage;
        }

        return "B: " + (right.ErrorMessage ?? "디컴파일에 실패했습니다.");
    }

    private static void Merge(FolderFileResult target, FolderFileResult incoming)
    {
        if (incoming.LeftPath is not null)
        {
            target.LeftPath = incoming.LeftPath;
            target.LeftLength = incoming.LeftLength;
            target.LeftModified = incoming.LeftModified;
        }

        if (incoming.RightPath is not null)
        {
            target.RightPath = incoming.RightPath;
            target.RightLength = incoming.RightLength;
            target.RightModified = incoming.RightModified;
        }
    }

    private static List<FolderFileResult> Collect(string root, bool onlyLeft)
    {
        var files = new List<FolderFileResult>();
        string fullRoot;
        try
        {
            fullRoot = Path.GetFullPath(root);
        }
        catch (Exception exception)
        {
            files.Add(new FolderFileResult
            {
                RelativePath = root,
                Status = FolderFileStatus.Error,
                ErrorMessage = exception.Message,
                SourceIdentical = false
            });
            return files;
        }

        var pending = new Stack<string>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        pending.Push(fullRoot);
        while (pending.Count > 0)
        {
            var directory = pending.Pop();
            if (!seen.Add(directory))
            {
                continue;
            }
            IEnumerable<string> children;
            try
            {
                children = Directory.EnumerateFileSystemEntries(directory);
            }
            catch (Exception exception)
            {
                files.Add(new FolderFileResult
                {
                    RelativePath = SafeRelative(root, directory),
                    Status = FolderFileStatus.Error,
                    ErrorMessage = exception.Message,
                    SourceIdentical = false
                });
                continue;
            }

            foreach (var entry in children)
            {
                if (IsReparsePoint(entry) || !StaysInside(fullRoot, entry))
                {
                    continue;
                }

                if (Directory.Exists(entry))
                {
                    pending.Push(Path.GetFullPath(entry));
                    continue;
                }

                if (!entry.EndsWith(".class", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                var relative = NormalizeRelative(Path.GetRelativePath(fullRoot, entry));
                if (!RelativeStaysInside(relative))
                {
                    continue;
                }
                long length = 0;
                DateTime? modified = null;
                try
                {
                    var info = new FileInfo(entry);
                    length = info.Length;
                    modified = info.LastWriteTime;
                }
                catch (IOException)
                {
                }

                files.Add(onlyLeft
                    ? new FolderFileResult { RelativePath = relative, LeftPath = entry, LeftLength = length, LeftModified = modified }
                    : new FolderFileResult { RelativePath = relative, RightPath = entry, RightLength = length, RightModified = modified });
            }
        }

        return files;
    }

    private static string SafeRelative(string root, string directory)
    {
        try
        {
            return NormalizeRelative(Path.GetRelativePath(root, directory));
        }
        catch
        {
            return directory;
        }
    }
}
