using System.Security.Cryptography;
using DecompDiff.Core.Interfaces;
using DecompDiff.Core.Models;

namespace DecompDiff.Core.Services;

public sealed class ClassFileInspector : IClassFileInspector
{
    public const long DefaultMaxFileSize = 32L * 1024 * 1024;

    private readonly long _maxFileSize;

    public ClassFileInspector()
        : this(DefaultMaxFileSize)
    {
    }

    public ClassFileInspector(long maxFileSize)
    {
        _maxFileSize = maxFileSize;
    }

    public ClassFileInspection Inspect(string? path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return Invalid("파일 경로가 비어 있습니다.");
        }

        string fullPath;
        try
        {
            fullPath = Path.GetFullPath(path);
        }
        catch (Exception exception)
        {
            return Invalid($"파일 경로가 올바르지 않습니다. {exception.Message}");
        }

        if (Directory.Exists(fullPath))
        {
            return Invalid("폴더가 아니라 .class 파일을 선택하세요.", fullPath);
        }

        if (!File.Exists(fullPath))
        {
            return Invalid("파일을 찾을 수 없습니다.", fullPath);
        }

        if (!string.Equals(Path.GetExtension(fullPath), ".class", StringComparison.OrdinalIgnoreCase))
        {
            return Invalid(".class 파일만 비교할 수 있습니다.", fullPath);
        }

        try
        {
            using var stream = new FileStream(fullPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            if (stream.Length == 0)
            {
                return Invalid("파일이 비어 있습니다.", fullPath);
            }

            if (stream.Length > _maxFileSize)
            {
                var limitMb = Math.Max(1, _maxFileSize / 1024 / 1024);
                return Invalid($"Class 파일이 제한 크기({limitMb}MB)를 초과합니다.", fullPath);
            }

            Span<byte> magic = stackalloc byte[4];
            var read = stream.Read(magic);
            if (read < 4 || magic[0] != 0xCA || magic[1] != 0xFE || magic[2] != 0xBA || magic[3] != 0xBE)
            {
                return Invalid("Java Class 파일 형식이 아닙니다. 헤더(CAFEBABE)를 확인하세요.", fullPath);
            }

            stream.Position = 0;
            var hash = Convert.ToHexString(SHA256.HashData(stream));
            return new ClassFileInspection
            {
                IsValid = true,
                FullPath = fullPath,
                FileName = Path.GetFileName(fullPath),
                Length = stream.Length,
                Sha256 = hash
            };
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return Invalid($"파일을 읽을 수 없습니다. {exception.Message}", fullPath);
        }
    }

    private static ClassFileInspection Invalid(string error, string? fullPath = null) => new()
    {
        IsValid = false,
        Error = error,
        FullPath = fullPath ?? "",
        FileName = string.IsNullOrEmpty(fullPath) ? "" : Path.GetFileName(fullPath)
    };
}
