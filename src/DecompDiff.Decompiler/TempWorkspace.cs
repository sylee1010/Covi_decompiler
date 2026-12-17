namespace DecompDiff.Decompiler;

public static class TempWorkspace
{
    public static string Create()
    {
        var path = Path.Combine(Path.GetTempPath(), "DecompDiff", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(path);
        return path;
    }

    public static bool TryDelete(string? path)
    {
        if (string.IsNullOrWhiteSpace(path) || !Directory.Exists(path))
        {
            return true;
        }

        for (var attempt = 0; attempt < 3; attempt++)
        {
            try
            {
                Directory.Delete(path, recursive: true);
                return true;
            }
            catch (IOException) when (attempt < 2)
            {
                Thread.Sleep(150);
            }
            catch (UnauthorizedAccessException) when (attempt < 2)
            {
                Thread.Sleep(150);
            }
            catch (IOException)
            {
                return false;
            }
            catch (UnauthorizedAccessException)
            {
                return false;
            }
        }

        return !Directory.Exists(path);
    }
}
