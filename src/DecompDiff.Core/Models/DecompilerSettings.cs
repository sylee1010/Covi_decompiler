using System.Text.Json.Serialization;

namespace DecompDiff.Core.Models;

public sealed class DecompilerSettings
{
    [JsonPropertyName("engine")]
    public string Engine { get; set; } = "cfr";

    [JsonPropertyName("javaPath")]
    public string? JavaPath { get; set; }

    [JsonPropertyName("cfrJarPath")]
    public string? CfrJarPath { get; set; }

    [JsonPropertyName("vineflowerJarPath")]
    public string? VineflowerJarPath { get; set; }

    [JsonPropertyName("timeoutSeconds")]
    public int TimeoutSeconds { get; set; } = 90;

    [JsonPropertyName("allowWindowResize")]
    public bool AllowWindowResize { get; set; }

    public TimeSpan Timeout => TimeSpan.FromSeconds(Math.Clamp(TimeoutSeconds <= 0 ? 90 : TimeoutSeconds, 5, 600));
}
