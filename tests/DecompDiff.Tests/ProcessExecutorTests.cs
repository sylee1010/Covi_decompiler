using System.Diagnostics;
using DecompDiff.Decompiler;
using DecompDiff.Tests.Support;

namespace DecompDiff.Tests;

[Collection(JavaProcessCollection.Name)]
public class ProcessExecutorTests
{
    [Fact]
    public async Task Timeout_kills_a_sleeping_java_process()
    {
        var classFile = CompileSleep();
        var classDirectory = Path.GetDirectoryName(classFile)!;
        var started = DateTime.UtcNow;
        var execution = await new ProcessExecutor().ExecuteAsync(new ProcessRequest
        {
            FileName = JavaLocator.Resolve(null),
            Arguments = ["-cp", classDirectory, "Sleepy"],
            WorkingDirectory = classDirectory,
            Timeout = TimeSpan.FromSeconds(2)
        }, CancellationToken.None);

        Assert.True(execution.Started, execution.StartError);
        Assert.True(execution.TimedOut);
        Assert.False(execution.Cancelled);
        Assert.True(DateTime.UtcNow - started < TimeSpan.FromSeconds(12));
    }

    [Fact]
    public async Task Cancellation_kills_a_sleeping_java_process()
    {
        var classFile = CompileSleep();
        var classDirectory = Path.GetDirectoryName(classFile)!;
        using var cancellation = new CancellationTokenSource();
        var running = new ProcessExecutor().ExecuteAsync(new ProcessRequest
        {
            FileName = JavaLocator.Resolve(null),
            Arguments = ["-cp", classDirectory, "Sleepy"],
            WorkingDirectory = classDirectory,
            Timeout = TimeSpan.FromSeconds(30)
        }, cancellation.Token);
        await Task.Delay(400);
        cancellation.Cancel();
        var execution = await running.WaitAsync(TimeSpan.FromSeconds(10));
        Assert.True(execution.Cancelled);
        Assert.False(execution.TimedOut);
    }

    private static string CompileSleep()
    {
        const string source = """
            public class Sleepy {
                public static void main(String[] args) throws Exception {
                    Thread.sleep(20000);
                }
            }
            """;
        var directory = Path.Combine(Path.GetTempPath(), "DecompDiffTests", Guid.NewGuid().ToString("N"));
        var classFile = JavaCompiler.Compile(source, "Sleepy", directory);
        return classFile;
    }
}
