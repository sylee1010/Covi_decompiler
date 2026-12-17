namespace DecompDiff.Decompiler;

public sealed class ProcessRequest
{
    public required string FileName { get; init; }

    public required IReadOnlyList<string> Arguments { get; init; }

    public required string WorkingDirectory { get; init; }

    public TimeSpan Timeout { get; init; } = TimeSpan.FromSeconds(30);
}

public sealed class ProcessExecution
{
    public bool Started { get; init; }

    public bool TimedOut { get; init; }

    public bool Cancelled { get; init; }

    public int ExitCode { get; init; } = -1;

    public string StandardOutput { get; init; } = "";

    public string StandardError { get; init; } = "";

    public string? StartError { get; init; }

    public TimeSpan Elapsed { get; init; }
}

public interface IProcessExecutor
{
    Task<ProcessExecution> ExecuteAsync(ProcessRequest request, CancellationToken cancellationToken);
}
