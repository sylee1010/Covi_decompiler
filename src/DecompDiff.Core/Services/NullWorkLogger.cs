using DecompDiff.Core.Interfaces;

namespace DecompDiff.Core.Services;

public sealed class NullWorkLogger : IWorkLogger
{
    public static NullWorkLogger Instance { get; } = new();

    public void Info(string message)
    {
    }

    public void Error(string message)
    {
    }
}
