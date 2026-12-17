using System.Diagnostics;
using System.Text;

namespace DecompDiff.Decompiler;

public sealed class ProcessExecutor : IProcessExecutor
{
    private static readonly Encoding Utf8 = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);

    public async Task<ProcessExecution> ExecuteAsync(ProcessRequest request, CancellationToken cancellationToken)
    {
        var stopwatch = Stopwatch.StartNew();
        if (cancellationToken.IsCancellationRequested)
        {
            return new ProcessExecution
            {
                Cancelled = true,
                Elapsed = stopwatch.Elapsed
            };
        }

        var startInfo = new ProcessStartInfo
        {
            FileName = request.FileName,
            WorkingDirectory = request.WorkingDirectory,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = Utf8,
            StandardErrorEncoding = Utf8
        };

        foreach (var argument in request.Arguments)
        {
            startInfo.ArgumentList.Add(argument);
        }

        Process? process = null;
        try
        {
            process = new Process { StartInfo = startInfo, EnableRaisingEvents = true };
            if (!process.Start())
            {
                return new ProcessExecution
                {
                    Started = false,
                    StartError = "프로세스 시작이 거부되었습니다.",
                    Elapsed = stopwatch.Elapsed
                };
            }
        }
        catch (Exception exception) when (exception is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            process?.Dispose();
            return new ProcessExecution
            {
                Started = false,
                StartError = exception.Message,
                Elapsed = stopwatch.Elapsed
            };
        }

        var stdoutTask = process.StandardOutput.ReadToEndAsync();
        var stderrTask = process.StandardError.ReadToEndAsync();
        var timedOut = false;
        var cancelled = false;
        using var timeoutSource = new CancellationTokenSource(request.Timeout);
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, timeoutSource.Token);
        try
        {
            await process.WaitForExitAsync(linked.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            cancelled = cancellationToken.IsCancellationRequested;
            timedOut = !cancelled;
            TryKill(process);
        }

        var stdout = await ReadAvailableAsync(stdoutTask).ConfigureAwait(false);
        var stderr = await ReadAvailableAsync(stderrTask).ConfigureAwait(false);
        var exitCode = -1;
        try
        {
            if (process.HasExited)
            {
                exitCode = process.ExitCode;
            }
        }
        catch (InvalidOperationException)
        {
        }

        process.Dispose();
        stopwatch.Stop();
        return new ProcessExecution
        {
            Started = true,
            TimedOut = timedOut,
            Cancelled = cancelled,
            ExitCode = exitCode,
            StandardOutput = stdout,
            StandardError = stderr,
            Elapsed = stopwatch.Elapsed
        };
    }

    private static async Task<string> ReadAvailableAsync(Task<string> readTask)
    {
        try
        {
            return await readTask.WaitAsync(TimeSpan.FromSeconds(5)).ConfigureAwait(false);
        }
        catch
        {
            return "";
        }
    }

    private static void TryKill(Process process)
    {
        try
        {
            if (!process.HasExited)
            {
                process.Kill(entireProcessTree: true);
            }
        }
        catch (Exception exception) when (exception is InvalidOperationException or System.ComponentModel.Win32Exception)
        {
        }

        try
        {
            process.WaitForExit(3000);
        }
        catch (InvalidOperationException)
        {
        }
    }
}
