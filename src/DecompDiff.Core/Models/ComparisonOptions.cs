namespace DecompDiff.Core.Models;

/// <summary>
/// 비교 판정에만 적용되는 옵션이다. 화면에 보이는 원문과 저장되는 Java 소스는 바꾸지 않는다.
/// </summary>
public sealed class ComparisonOptions
{
    public bool IgnoreTrailingWhitespace { get; set; } = true;

    public bool IgnoreIndentation { get; set; }

    public bool IgnoreBlankLines { get; set; }

    public bool CollapseWhitespaceOutsideLiterals { get; set; }

    public ComparisonOptions Clone() => new()
    {
        IgnoreTrailingWhitespace = IgnoreTrailingWhitespace,
        IgnoreIndentation = IgnoreIndentation,
        IgnoreBlankLines = IgnoreBlankLines,
        CollapseWhitespaceOutsideLiterals = CollapseWhitespaceOutsideLiterals
    };
}
