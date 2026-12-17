namespace DecompDiff.Core.Models;

public sealed record DecompileOutcome
{
    public bool Success { get; init; }

    public string Source { get; init; } = "";

    public string ErrorMessage { get; init; } = "";

    public string WarningMessage { get; init; } = "";

    public string EngineName { get; init; } = "";

    public string EngineVersion { get; init; } = "";

    public string JavaPath { get; init; } = "";

    public string JavaVersion { get; init; } = "";

    public string EngineJarPath { get; init; } = "";

    public string EngineOptions { get; init; } = "";

    public int ExitCode { get; init; }

    public string StandardError { get; init; } = "";

    public TimeSpan Elapsed { get; init; }

    public bool TimedOut { get; init; }

    public bool Cancelled { get; init; }

    public string Sha256Before { get; init; } = "";

    public string Sha256After { get; init; } = "";

    public bool OriginalUnchanged { get; init; } = true;
}

public sealed record RuntimeCheckResult
{
    public bool JavaFound { get; init; }

    public bool EngineFound { get; init; }

    public bool CanRun { get; init; }

    public string JavaPath { get; init; } = "";

    public string JavaVersion { get; init; } = "";

    public int JavaMajor { get; init; }

    public string EngineName { get; init; } = "";

    public string EngineVersion { get; init; } = "";

    public string EngineJarPath { get; init; } = "";

    public string Message { get; init; } = "";
}
