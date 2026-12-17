using System.Security.Cryptography;

namespace DecompDiff.Core.Services;

public static class Sha256Hasher
{
    public static string Compute(string path)
    {
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        return Convert.ToHexString(SHA256.HashData(stream));
    }
}
