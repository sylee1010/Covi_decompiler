using System.Text;
using DecompDiff.Core.Interfaces;
using DecompDiff.Core.Models;
using DecompDiff.Core.Services;

namespace DecompDiff.Decompiler;

public abstract class ExternalJarDecompiler : IDecompilerEngine
{
    private readonly DecompilerSettings _settings;
    private readonly IProcessExecutor _processes;
    private readonly IWorkLogger _logger;
    private RuntimeCheckResult? _cachedCheck;
    private static readonly Encoding Utf8 = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);

    protected ExternalJarDecompiler(DecompilerSettings settings, IProcessExecutor processes, IWorkLogger logger)
    {
        _settings = settings;
        _processes = processes;
        _logger = logger;
    }

    public abstract string Name { get; }

    public abstract string Version { get; }

    protected abstract int MinimumJavaMajor { get; }

    protected abstract string EngineOptionsDescription { get; }

    protected abstract string? ResolveJarPath();

    protected abstract IReadOnlyList<string> BuildLaunchArguments(string jarPath, string classFilePath, string outputDirectory);

    protected virtual bool ProbeJarOnCheck => false;

    protected virtual IReadOnlyList<string>? BuildProbeArguments(string jarPath) => null;

    protected virtual bool ProbeOutputLooksValid(string stdout, string stderr) => true;

    protected virtual string ReadVersionFromProbe(string stdout, string stderr) => Version;

    public void ResetRuntimeCache() => _cachedCheck = null;

    public async Task<RuntimeCheckResult> CheckRuntimeAsync(CancellationToken cancellationToken)
    {
        if (_cachedCheck is { CanRun: true })
        {
            return _cachedCheck;
        }

        var result = await ProbeAsync(cancellationToken).ConfigureAwait(false);
        if (result.CanRun)
        {
            _cachedCheck = result;
        }

        return result;
    }

    public async Task<DecompileOutcome> DecompileAsync(
        string classFilePath,
        IProgress<string>? progress,
        CancellationToken cancellationToken)
    {
        if (cancellationToken.IsCancellationRequested)
        {
            return CancelledOutcome(null);
        }

        var check = await CheckRuntimeAsync(cancellationToken).ConfigureAwait(false);
        if (!check.CanRun)
        {
            return FromCheckFailure(check);
        }

        string before;
        try
        {
            before = Sha256Hasher.Compute(classFilePath);
        }
        catch (Exception exception)
        {
            return Failure(check, $"Class 파일을 읽지 못했습니다. {exception.Message}");
        }

        var temp = TempWorkspace.Create();
        try
        {
            progress?.Report($"{Path.GetFileName(classFilePath)} 디컴파일 중");
            var execution = await _processes.ExecuteAsync(new ProcessRequest
            {
                FileName = check.JavaPath,
                Arguments = BuildLaunchArguments(check.EngineJarPath, Path.GetFullPath(classFilePath), temp),
                WorkingDirectory = temp,
                Timeout = _settings.Timeout
            }, cancellationToken).ConfigureAwait(false);

            var after = SafeHash(classFilePath);
            var unchanged = HashEquals(before, after);
            if (execution.Cancelled)
            {
                return CancelledOutcome(check, before, after, unchanged);
            }

            if (execution.TimedOut)
            {
                var message = $"디컴파일 제한 시간({_settings.Timeout.TotalSeconds:0}초)을 초과하여 프로세스를 종료했습니다.";
                _logger.Error($"{Name} 시간 초과: {classFilePath}");
                return Failure(check, message, before, after, unchanged, timedOut: true, exitCode: execution.ExitCode, stderr: execution.StandardError);
            }

            if (!execution.Started)
            {
                var message = $"Java 프로세스를 시작하지 못했습니다. Java 런타임 경로를 확인하세요. {execution.StartError}";
                _logger.Error($"{Name} 시작 실패: {message}");
                return Failure(check, message, before, after, unchanged, exitCode: execution.ExitCode, stderr: execution.StandardError);
            }

            var source = TryReadSource(temp, classFilePath);
            var stderr = execution.StandardError ?? "";
            var stdout = execution.StandardOutput ?? "";
            if (source is null || ContainsLoadFailure(stderr) || ContainsLoadFailure(stdout) || !LooksLikeJava(source))
            {
                var detail = FirstText(stderr, stdout, "디컴파일 결과가 생성되지 않았습니다.");
                _logger.Error($"{Name} 실패: {classFilePath}{Environment.NewLine}{Trim(detail)}");
                return Failure(
                    check,
                    "디컴파일에 실패했습니다." + Environment.NewLine + Trim(detail),
                    before,
                    after,
                    unchanged,
                    exitCode: execution.ExitCode,
                    stderr: stderr);
            }

            var warning = "";
            if (!unchanged)
            {
                warning = "원본 Class 파일의 해시가 디컴파일 전후에 달라졌습니다.";
                _logger.Error($"{warning} {classFilePath}");
            }
            else if (!string.IsNullOrWhiteSpace(stderr))
            {
                warning = Trim(stderr);
            }

            _logger.Info($"{Name} 성공: {classFilePath} ({execution.Elapsed.TotalMilliseconds:0}ms, 원본 유지={unchanged})");
            return new DecompileOutcome
            {
                Success = true,
                Source = source,
                WarningMessage = warning,
                EngineName = Name,
                EngineVersion = check.EngineVersion,
                JavaPath = check.JavaPath,
                JavaVersion = check.JavaVersion,
                EngineJarPath = check.EngineJarPath,
                EngineOptions = EngineOptionsDescription,
                ExitCode = execution.ExitCode,
                StandardError = Trim(stderr),
                Elapsed = execution.Elapsed,
                Sha256Before = before,
                Sha256After = after,
                OriginalUnchanged = unchanged
            };
        }
        finally
        {
            if (!TempWorkspace.TryDelete(temp))
            {
                _logger.Error($"임시 폴더를 삭제하지 못했습니다. 위치: {temp}");
            }
        }
    }

    private async Task<RuntimeCheckResult> ProbeAsync(CancellationToken cancellationToken)
    {
        var javaPath = JavaLocator.Resolve(_settings.JavaPath);
        var versionExecution = await _processes.ExecuteAsync(new ProcessRequest
        {
            FileName = javaPath,
            Arguments = ["-version"],
            WorkingDirectory = Path.GetTempPath(),
            Timeout = TimeSpan.FromSeconds(20)
        }, cancellationToken).ConfigureAwait(false);

        var versionText = versionExecution.StandardError + Environment.NewLine + versionExecution.StandardOutput;
        if (!versionExecution.Started || string.IsNullOrWhiteSpace(versionText))
        {
            var detail = string.Join(" ", new[] { versionExecution.StartError, versionExecution.StandardError }.Where(static text => !string.IsNullOrWhiteSpace(text)));
            return new RuntimeCheckResult
            {
                JavaFound = false,
                EngineName = Name,
                EngineVersion = Version,
                JavaPath = javaPath,
                Message = "Java 런타임을 찾지 못했거나 실행하지 못했습니다. "
                    + $"기대한 경로: {JavaLocator.ExpectedBundledPath()}. "
                    + $"시도한 경로: {javaPath}. {detail}"
            };
        }

        var display = JavaVersionParser.DisplayVersion(versionText);
        var major = JavaVersionParser.Major(versionText);
        if (major <= 0)
        {
            return new RuntimeCheckResult
            {
                JavaFound = false,
                JavaPath = javaPath,
                EngineName = Name,
                EngineVersion = Version,
                Message = "Java 버전을 확인하지 못했습니다. java -version 출력을 확인하세요."
            };
        }

        if (major < MinimumJavaMajor)
        {
            return new RuntimeCheckResult
            {
                JavaFound = true,
                JavaPath = javaPath,
                JavaVersion = display,
                JavaMajor = major,
                EngineName = Name,
                EngineVersion = Version,
                Message = $"{Name} {Version}은 Java {MinimumJavaMajor} 이상에서만 실행할 수 있습니다. 현재 Java 버전은 {display}입니다."
            };
        }

        var jarPath = ResolveJarPath();
        if (jarPath is null || !IsJarFile(jarPath))
        {
            return new RuntimeCheckResult
            {
                JavaFound = true,
                EngineFound = false,
                JavaPath = javaPath,
                JavaVersion = display,
                JavaMajor = major,
                EngineName = Name,
                EngineVersion = Version,
                EngineJarPath = jarPath ?? "",
                Message = $"{Name} 디컴파일 엔진을 찾지 못했습니다. tools/decompiler 또는 설정 파일의 jar 경로를 확인하세요. {jarPath}"
            };
        }

        var engineVersion = Version;
        if (ProbeJarOnCheck)
        {
            var probeArguments = BuildProbeArguments(jarPath);
            if (probeArguments is not null)
            {
                var probe = await _processes.ExecuteAsync(new ProcessRequest
                {
                    FileName = javaPath,
                    Arguments = probeArguments,
                    WorkingDirectory = Path.GetTempPath(),
                    Timeout = TimeSpan.FromSeconds(20)
                }, cancellationToken).ConfigureAwait(false);
                if (!probe.Started || probe.TimedOut || !ProbeOutputLooksValid(probe.StandardOutput, probe.StandardError))
                {
                    return new RuntimeCheckResult
                    {
                        JavaFound = true,
                        EngineFound = true,
                        JavaPath = javaPath,
                        JavaVersion = display,
                        JavaMajor = major,
                        EngineName = Name,
                        EngineVersion = Version,
                        EngineJarPath = jarPath,
                        Message = $"{Name} 엔진을 실행하지 못했습니다. Java와 jar 파일을 확인하세요.{Environment.NewLine}{Trim(FirstText(probe.StandardError, probe.StandardOutput, probe.StartError ?? ""))}"
                    };
                }

                engineVersion = ReadVersionFromProbe(probe.StandardOutput, probe.StandardError);
                if (string.IsNullOrWhiteSpace(engineVersion))
                {
                    engineVersion = Version;
                }
            }
        }

        return new RuntimeCheckResult
        {
            JavaFound = true,
            EngineFound = true,
            CanRun = true,
            JavaPath = javaPath,
            JavaVersion = display,
            JavaMajor = major,
            EngineName = Name,
            EngineVersion = engineVersion,
            EngineJarPath = Path.GetFullPath(jarPath),
            Message = $"{Name} {engineVersion} · Java {display} · {javaPath}"
        };
    }

    private static string? TryReadSource(string outputDirectory, string classFilePath)
    {
        if (!Directory.Exists(outputDirectory))
        {
            return null;
        }

        var expected = Path.GetFileNameWithoutExtension(classFilePath) + ".java";
        var files = Directory.GetFiles(outputDirectory, "*.java", SearchOption.AllDirectories)
            .OrderBy(path => string.Equals(Path.GetFileName(path), expected, StringComparison.OrdinalIgnoreCase) ? 0 : 1)
            .ThenBy(path => path, StringComparer.OrdinalIgnoreCase)
            .ToList();
        if (files.Count == 0)
        {
            return null;
        }

        if (files.Count == 1)
        {
            return File.ReadAllText(files[0], Utf8);
        }

        var builder = new StringBuilder();
        for (var index = 0; index < files.Count; index++)
        {
            if (index > 0)
            {
                builder.AppendLine();
                builder.Append("// ----- ").AppendLine(Path.GetFileName(files[index]));
            }

            builder.Append(File.ReadAllText(files[index], Utf8));
            if (!builder.ToString().EndsWith('\n'))
            {
                builder.AppendLine();
            }
        }

        return builder.ToString();
    }

    private static bool LooksLikeJava(string source)
    {
        return source.Contains("class ", StringComparison.Ordinal)
            || source.Contains("interface ", StringComparison.Ordinal)
            || source.Contains("enum ", StringComparison.Ordinal)
            || source.Contains("record ", StringComparison.Ordinal)
            || source.Contains("@interface ", StringComparison.Ordinal);
    }

    private static bool ContainsLoadFailure(string? text)
    {
        if (string.IsNullOrEmpty(text))
        {
            return false;
        }

        return text.Contains("Can't load the class specified", StringComparison.OrdinalIgnoreCase)
            || text.Contains("CannotLoadClassException", StringComparison.OrdinalIgnoreCase)
            || text.Contains("UnsupportedClassVersionError", StringComparison.OrdinalIgnoreCase);
    }

    private static string SafeHash(string path)
    {
        try
        {
            return Sha256Hasher.Compute(path);
        }
        catch
        {
            return "";
        }
    }

    private static bool HashEquals(string before, string after) =>
        before.Length > 0 && string.Equals(before, after, StringComparison.OrdinalIgnoreCase);

    private DecompileOutcome CancelledOutcome(
        RuntimeCheckResult? check,
        string before = "",
        string after = "",
        bool unchanged = true) => new()
    {
        Cancelled = true,
        ErrorMessage = "디컴파일 작업을 취소했습니다.",
        EngineName = Name,
        EngineVersion = check?.EngineVersion ?? Version,
        JavaPath = check?.JavaPath ?? "",
        JavaVersion = check?.JavaVersion ?? "",
        EngineJarPath = check?.EngineJarPath ?? "",
        EngineOptions = EngineOptionsDescription,
        Sha256Before = before,
        Sha256After = after,
        OriginalUnchanged = unchanged
    };

    private DecompileOutcome FromCheckFailure(RuntimeCheckResult check) => new()
    {
        Success = false,
        ErrorMessage = check.Message,
        EngineName = Name,
        EngineVersion = check.EngineVersion,
        JavaPath = check.JavaPath,
        JavaVersion = check.JavaVersion,
        EngineJarPath = check.EngineJarPath,
        EngineOptions = EngineOptionsDescription
    };

    private DecompileOutcome Failure(
        RuntimeCheckResult check,
        string message,
        string before = "",
        string after = "",
        bool unchanged = true,
        bool timedOut = false,
        int exitCode = -1,
        string? stderr = null) => new()
    {
        Success = false,
        ErrorMessage = message,
        EngineName = Name,
        EngineVersion = check.EngineVersion,
        JavaPath = check.JavaPath,
        JavaVersion = check.JavaVersion,
        EngineJarPath = check.EngineJarPath,
        EngineOptions = EngineOptionsDescription,
        ExitCode = exitCode,
        StandardError = Trim(stderr),
        TimedOut = timedOut,
        Sha256Before = before,
        Sha256After = after,
        OriginalUnchanged = unchanged
    };

    private static bool IsJarFile(string? path)
    {
        if (string.IsNullOrWhiteSpace(path) || path.IndexOfAny(['"', '\r', '\n']) >= 0)
        {
            return false;
        }

        try
        {
            return path.EndsWith(".jar", StringComparison.OrdinalIgnoreCase) && File.Exists(path) && !Directory.Exists(path);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    protected static string Trim(string? text, int max = 4000)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return "";
        }

        var trimmed = text.Trim();
        return trimmed.Length <= max ? trimmed : trimmed[..max] + Environment.NewLine + "... (이하 생략)";
    }

    private static string FirstText(string? first, string? second, string fallback)
    {
        if (!string.IsNullOrWhiteSpace(first))
        {
            return first;
        }

        if (!string.IsNullOrWhiteSpace(second))
        {
            return second;
        }

        return fallback;
    }
}
