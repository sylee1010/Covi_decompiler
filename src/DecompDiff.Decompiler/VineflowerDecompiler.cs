using DecompDiff.Core.Interfaces;
using DecompDiff.Core.Models;
using DecompDiff.Core.Services;

namespace DecompDiff.Decompiler;

public sealed class VineflowerDecompiler : ExternalJarDecompiler
{
    public const string EngineVersion = "1.12.0";
    public const string JarFileName = "vineflower-1.12.0.jar";

    private readonly DecompilerSettings _settings;

    public VineflowerDecompiler(DecompilerSettings settings, IProcessExecutor processes, IWorkLogger? logger = null)
        : base(settings, processes, logger ?? NullWorkLogger.Instance)
    {
        _settings = settings;
    }

    public override string Name => "Vineflower";

    public override string Version => EngineVersion;

    protected override int MinimumJavaMajor => 17;

    protected override string EngineOptionsDescription => "기본 출력";

    protected override string? ResolveJarPath()
    {
        if (!string.IsNullOrWhiteSpace(_settings.VineflowerJarPath))
        {
            return _settings.VineflowerJarPath;
        }

        return ToolPathResolver.Find("tools", "decompiler", JarFileName);
    }

    protected override IReadOnlyList<string> BuildLaunchArguments(string jarPath, string classFilePath, string outputDirectory)
    {
        return
        [
            "-Dfile.encoding=UTF-8",
            "-jar",
            jarPath,
            classFilePath,
            outputDirectory
        ];
    }
}
