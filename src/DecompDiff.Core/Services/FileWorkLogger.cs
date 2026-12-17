using System.Text;
using DecompDiff.Core.Interfaces;

namespace DecompDiff.Core.Services;

public sealed class FileWorkLogger : IWorkLogger
{
    private readonly string _path;
    private readonly Lock _gate = new();
    private static readonly Encoding Utf8 = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);

    public FileWorkLogger(string? path = null)
    {
        _path = path ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "DecompDiff",
            "logs",
            $"work-{DateTime.Now:yyyyMMdd}.log");
    }

    public void Info(string message) => Write("INFO", message);

    public void Error(string message) => Write("ERROR", message);

    private void Write(string level, string message)
    {
        try
        {
            var directory = Path.GetDirectoryName(_path);
            if (!string.IsNullOrEmpty(directory))
            {
                Directory.CreateDirectory(directory);
            }

            var line = $"{DateTimeOffset.Now:yyyy-MM-dd HH:mm:ss.fff zzz} [{level}] {message}{Environment.NewLine}";
            lock (_gate)
            {
                File.AppendAllText(_path, line, Utf8);
            }
        }
        catch
        {
            // 로그 기록 실패가 비교 작업을 중단시키면 안 된다.
        }
    }
}
