using System.Text;
using System.Text.Json;
using DecompDiff.Core.Models;

namespace DecompDiff.Core.Services;

public static class DecompilerSettingsStore
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        WriteIndented = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true
    };

    public static string DefaultPath { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "DecompDiff",
        "settings.json");

    public static DecompilerSettings Load(string? path = null, bool applyEnvironment = true)
    {
        var settings = new DecompilerSettings();
        var settingsPath = string.IsNullOrWhiteSpace(path) ? DefaultPath : path;
        if (string.IsNullOrWhiteSpace(path))
        {
            CopyLegacySettings();
        }
        try
        {
            if (File.Exists(settingsPath))
            {
                var json = File.ReadAllText(settingsPath, Encoding.UTF8);
                settings = JsonSerializer.Deserialize<DecompilerSettings>(json, JsonOptions) ?? new DecompilerSettings();
            }
        }
        catch
        {
            settings = new DecompilerSettings();
        }

        if (applyEnvironment)
        {
            ApplyEnvironment(settings);
        }

        return settings;
    }

    public static void Save(DecompilerSettings settings, string? path = null)
    {
        var settingsPath = string.IsNullOrWhiteSpace(path) ? DefaultPath : path;
        var directory = Path.GetDirectoryName(settingsPath);
        if (!string.IsNullOrWhiteSpace(directory))
        {
            Directory.CreateDirectory(directory);
        }

        var json = JsonSerializer.Serialize(settings, JsonOptions);
        File.WriteAllText(settingsPath, json, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
    }

    private static void CopyLegacySettings()
    {
        if (File.Exists(DefaultPath))
        {
            return;
        }

        var legacy = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "JavaClassDiff",
            "settings.json");
        if (!File.Exists(legacy))
        {
            return;
        }

        var directory = Path.GetDirectoryName(DefaultPath);
        if (!string.IsNullOrWhiteSpace(directory))
        {
            Directory.CreateDirectory(directory);
        }

        File.Copy(legacy, DefaultPath);
    }

    private static string? ReadSetting(string name) =>
        Environment.GetEnvironmentVariable("DECOMP_DIFF_" + name)
        ?? Environment.GetEnvironmentVariable("JAVACLASS_DIFF_" + name);

    private static void ApplyEnvironment(DecompilerSettings settings)
    {
        var engine = ReadSetting("ENGINE");
        if (!string.IsNullOrWhiteSpace(engine))
        {
            settings.Engine = engine;
        }

        var java = ReadSetting("JAVA");
        if (!string.IsNullOrWhiteSpace(java))
        {
            settings.JavaPath = java;
        }

        var cfr = ReadSetting("CFR");
        if (!string.IsNullOrWhiteSpace(cfr))
        {
            settings.CfrJarPath = cfr;
        }

        var vineflower = ReadSetting("VINEFLOWER");
        if (!string.IsNullOrWhiteSpace(vineflower))
        {
            settings.VineflowerJarPath = vineflower;
        }
    }
}
