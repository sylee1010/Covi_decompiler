using System.Text.RegularExpressions;
using DecompDiff.Core.Interfaces;
using DecompDiff.Core.Models;
using DecompDiff.Core.Services;

namespace DecompDiff.Decompiler;

public sealed partial class CfrDecompiler : ExternalJarDecompiler
{
    public const string EngineVersion = "0.152";
    public const string JarFileName = "cfr-0.152.jar";

    private readonly DecompilerSettings _settings;

    public CfrDecompiler(DecompilerSettings settings, IProcessExecutor processes, IWorkLogger? logger = null)
        : base(settings, processes, logger ?? NullWorkLogger.Instance)
    {
        _settings = settings;
    }

    public override string Name => "CFR";

    public override string Version => EngineVersion;

    protected override int MinimumJavaMajor => 8;

    protected override string EngineOptionsDescription => "--silent true --outputencoding UTF-8 --hideutf false";

    protected override bool ProbeJarOnCheck => true;

    protected override string? ResolveJarPath()
    {
        if (!string.IsNullOrWhiteSpace(_settings.CfrJarPath))
        {
            return _settings.CfrJarPath;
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
            "--outputdir",
            outputDirectory,
            "--outputencoding",
            "UTF-8",
            "--silent",
            "true",
            "--hideutf",
            "false"
        ];
    }

    protected override IReadOnlyList<string> BuildProbeArguments(string jarPath) =>
    [
        "-Dfile.encoding=UTF-8",
        "-jar",
        jarPath,
        "--help"
    ];

    protected override bool ProbeOutputLooksValid(string stdout, string stderr) =>
        (stdout + stderr).Contains("CFR", StringComparison.OrdinalIgnoreCase);

    protected override string ReadVersionFromProbe(string stdout, string stderr)
    {
        var match = CfrVersionPattern().Match(stdout + "\n" + stderr);
        return match.Success ? match.Groups[1].Value : EngineVersion;
    }

    [GeneratedRegex(@"CFR\s+(\d+\.\d+)", RegexOptions.IgnoreCase)]
    private static partial Regex CfrVersionPattern();
}
