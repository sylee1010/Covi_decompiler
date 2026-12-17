using System.Diagnostics;
using System.Text;

namespace DecompDiff.Tests.Support;

internal static class JavaCompiler
{
    private static readonly Encoding Utf8 = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);

    public static string CompileFile(string javaFile, string workingDirectory)
    {
        var source = File.ReadAllText(javaFile, Utf8).TrimStart('\uFEFF');
        var className = Path.GetFileNameWithoutExtension(javaFile);
        return Compile(source, className, workingDirectory);
    }

    public static string Compile(string source, string className, string workingDirectory)
    {
        Directory.CreateDirectory(workingDirectory);
        var text = source.TrimStart('\uFEFF').Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n');
        var packageName = ReadPackage(text);
        var sourceDirectory = string.IsNullOrEmpty(packageName)
            ? Path.Combine(workingDirectory, "src")
            : Path.Combine(workingDirectory, "src", packageName.Replace('.', Path.DirectorySeparatorChar));
        Directory.CreateDirectory(sourceDirectory);
        var javaPath = Path.Combine(sourceDirectory, className + ".java");
        File.WriteAllText(javaPath, text.Replace("\n", "\r\n", StringComparison.Ordinal), Utf8);

        var outputDirectory = Path.Combine(workingDirectory, "classes");
        Directory.CreateDirectory(outputDirectory);
        var startInfo = new ProcessStartInfo
        {
            FileName = "javac",
            RedirectStandardError = true,
            RedirectStandardOutput = true,
            UseShellExecute = false,
            CreateNoWindow = true
        };
        startInfo.ArgumentList.Add("-encoding");
        startInfo.ArgumentList.Add("UTF-8");
        startInfo.ArgumentList.Add("-g");
        startInfo.ArgumentList.Add("-d");
        startInfo.ArgumentList.Add(outputDirectory);
        startInfo.ArgumentList.Add(javaPath);
        using var process = Process.Start(startInfo) ?? throw new InvalidOperationException("javac를 시작하지 못했습니다.");
        var error = process.StandardError.ReadToEnd();
        process.WaitForExit();
        if (process.ExitCode != 0)
        {
            throw new InvalidOperationException(error);
        }

        return Directory.GetFiles(outputDirectory, className + ".class", SearchOption.AllDirectories).Single();
    }

    private static string ReadPackage(string source)
    {
        foreach (var line in source.Split('\n'))
        {
            var trimmed = line.Trim();
            if (trimmed.StartsWith("package ", StringComparison.Ordinal) && trimmed.EndsWith(';'))
            {
                return trimmed["package ".Length..].Trim().TrimEnd(';').Trim();
            }
        }

        return "";
    }
}
