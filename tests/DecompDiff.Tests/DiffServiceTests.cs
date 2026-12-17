using DecompDiff.Core.Models;
using DecompDiff.Diff;

namespace DecompDiff.Tests;

public class DiffServiceTests
{
    private readonly DiffService _service = new();

    [Fact]
    public void Identical_sources_have_no_changes_and_cover_every_line()
    {
        const string source = "public class A {\r\n    int value;\r\n}\r\n";
        var diff = _service.Compare(source, source, new ComparisonOptions());
        Assert.True(diff.AreIdentical);
        Assert.Empty(diff.Hunks);
        AssertCoverage(source, diff.Rows.Select(row => row.LeftLineNumber));
        AssertCoverage(source, diff.Rows.Select(row => row.RightLineNumber));
    }

    [Fact]
    public void Added_deleted_and_modified_lines_are_classified()
    {
        var diff = _service.Compare("alpha\nbeta\ngamma\n", "alpha\nBETA\ngamma\nextra\n", new ComparisonOptions());
        Assert.False(diff.AreIdentical);
        Assert.Equal(1, diff.ModifiedCount);
        Assert.Equal(1, diff.AddedCount);
        Assert.Equal(0, diff.DeletedCount);
        Assert.Contains(diff.Rows, row => row.Kind == DiffChangeKind.Modified && row.LeftText == "beta" && row.RightText == "BETA");
        Assert.Contains(diff.Rows, row => row.Kind == DiffChangeKind.Added && row.RightText == "extra");
        Assert.Equal(2, diff.Rows.Single(row => row.LeftText == "beta").LeftLineNumber);
        Assert.Equal(4, diff.Rows.Single(row => row.RightText == "extra").RightLineNumber);
    }

    [Fact]
    public void Deleted_block_keeps_the_left_line_number()
    {
        var diff = _service.Compare("one\ntwo\nthree\n", "one\nthree\n", new ComparisonOptions());
        var deleted = Assert.Single(diff.Rows, row => row.Kind == DiffChangeKind.Deleted);
        Assert.Equal("two", deleted.LeftText);
        Assert.Equal(2, deleted.LeftLineNumber);
        Assert.Null(deleted.RightLineNumber);
        Assert.Equal(1, diff.DeletedCount);
    }

    [Fact]
    public void Indentation_option_ignores_leading_space_but_not_string_contents()
    {
        var loose = new ComparisonOptions
        {
            IgnoreTrailingWhitespace = true,
            IgnoreIndentation = true,
            IgnoreBlankLines = true,
            CollapseWhitespaceOutsideLiterals = true
        };
        var indented = _service.Compare("    return \"a  b\";\n", "return \"a  b\";\n", loose);
        Assert.True(indented.AreIdentical);
        Assert.StartsWith("    return", indented.Rows[0].LeftText);

        var literal = _service.Compare("return \"a  b\";\n", "return \"a b\";\n", loose);
        Assert.False(literal.AreIdentical);

        var collapsed = LineNormalizer.BuildKey("call(  \"a  b\",   1)", loose);
        var compact = LineNormalizer.BuildKey("call( \"a  b\", 1)", loose);
        Assert.Equal(collapsed, compact);
        Assert.Contains("a  b", collapsed);
    }

    [Fact]
    public void Blank_line_option_does_not_count_an_extra_blank_line()
    {
        var options = new ComparisonOptions { IgnoreBlankLines = true, IgnoreTrailingWhitespace = true };
        var diff = _service.Compare("alpha\nbeta\n", "alpha\n\nbeta\n", options);
        Assert.True(diff.AreIdentical);
        Assert.Contains(diff.Rows, row => row.RightText.Length == 0 && row.RightLineNumber == 2);
        AssertCoverage("alpha\nbeta\n", diff.Rows.Select(row => row.LeftLineNumber));
        AssertCoverage("alpha\n\nbeta\n", diff.Rows.Select(row => row.RightLineNumber));
    }

    [Fact]
    public void Trailing_whitespace_is_ignored_without_changing_displayed_text()
    {
        var diff = _service.Compare("return 1;   \n", "return 1;\n", new ComparisonOptions { IgnoreTrailingWhitespace = true });
        Assert.True(diff.AreIdentical);
        Assert.Equal("return 1;   ", diff.Rows[0].LeftText);
    }

    [Theory]
    [InlineData("added method body")]
    public void Unified_diff_contains_removed_and_added_markers(string _)
    {
        var diff = _service.Compare("keep\nold\nkeep\n", "keep\nnew\nkeep\n", new ComparisonOptions());
        var text = Core.Services.UnifiedDiffFormatter.Format(diff.Rows, "A.java", "B.java");
        Assert.Contains("-old", text);
        Assert.Contains("+new", text);
        Assert.Contains("--- A.java", text);
    }

    private static void AssertCoverage(string source, IEnumerable<int?> numbers)
    {
        var expected = Enumerable.Range(1, LineNormalizer.SplitLines(source).Count);
        Assert.Equal(expected, numbers.Where(number => number.HasValue).Select(number => number!.Value));
    }
}
