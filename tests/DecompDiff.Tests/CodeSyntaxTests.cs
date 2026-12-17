using DecompDiff.App.Services;
using DecompDiff.Core.Services;

namespace DecompDiff.Tests;

public class CodeSyntaxTests
{
    [Fact]
    public void Tokenize_colors_keywords_strings_comments_and_calls()
    {
        var tokens = CodeSyntax.Tokenize("    public void save() { // note", csharp: false, inBlockComment: false, out var still);
        Assert.False(still);
        Assert.Contains(tokens, token => token.Kind == CodeTokenKind.Keyword && token.Text == "public");
        Assert.Contains(tokens, token => token.Kind == CodeTokenKind.Keyword && token.Text == "void");
        Assert.Contains(tokens, token => token.Kind == CodeTokenKind.Method && token.MethodName == "save");
        Assert.Contains(tokens, token => token.Kind == CodeTokenKind.Comment && token.Text.Contains("note", StringComparison.Ordinal));

        var text = CodeSyntax.Tokenize("        return \"안녕\";", csharp: false, inBlockComment: false, out _);
        Assert.Contains(text, token => token.Kind == CodeTokenKind.ControlKeyword && token.Text == "return");
        Assert.Contains(text, token => token.Kind == CodeTokenKind.String && token.Text.Contains("안녕", StringComparison.Ordinal));

        var types = CodeSyntax.Tokenize("        String name = new StringBuilder();", csharp: true, inBlockComment: false, out _);
        Assert.Contains(types, token => token.Kind == CodeTokenKind.Type && token.Text == "String");
        Assert.Contains(types, token => token.Kind == CodeTokenKind.Identifier && token.Text == "name");
        Assert.Contains(types, token => token.Kind == CodeTokenKind.Type && token.Text == "StringBuilder");
        Assert.Contains(types, token => token.Kind == CodeTokenKind.Keyword && token.Text == "new");

        var document = CodeSyntax.Tokenize("    /// 설명", csharp: true, inBlockComment: false, out _);
        Assert.Contains(document, token => token.Kind == CodeTokenKind.DocComment);

        var word = CodeSyntax.WordAt("    save();", 6);
        Assert.Equal("save", word?.Name);
        Assert.Equal(4, word?.Start);
        Assert.Equal("save", CodeSyntax.WordAt("    save();", 8)?.Name);
    }

    [Fact]
    public void ColumnAt_stays_on_the_clicked_word()
    {
        const string text = "    save();";
        var indent = CodeTextMetrics.Width("    ", 13, 1);
        var insideWord = CodeTextMetrics.ColumnAt(text, indent + 2, 2, 13, 1, wrap: false, maxWidth: 800);
        Assert.Equal("save", CodeSyntax.WordAt(text, insideWord)?.Name);

        var nearStart = CodeTextMetrics.ColumnAt(text, 1, 2, 13, 1, wrap: false, maxWidth: 800);
        Assert.True(nearStart < 4);
    }

    [Fact]
    public void Index_finds_declarations_and_skips_calls()
    {
        IReadOnlyList<string> lines =
        [
            "public class Sample {",
            "    public void save(String name) {",
            "        return;",
            "    }",
            "    public void run() {",
            "        save(name);",
            "        list.Add(1);",
            "    }",
            "    public List<String> names() {",
            "        return null;",
            "    }",
            "    public void Foo<T>(T value) {",
            "    }",
            "}"
        ];

        var index = CodeSyntax.IndexMethods(lines, csharp: true);
        Assert.Equal(1, Assert.Single(index["save"]));
        Assert.Equal(8, Assert.Single(index["names"]));
        Assert.Equal(11, Assert.Single(index["Foo"]));
        Assert.False(index.ContainsKey("Add"));
        Assert.False(index.ContainsKey("return"));
        Assert.Equal(["save"], CodeSyntax.Calls(lines[5]));
        Assert.Equal(["Add"], CodeSyntax.Calls(lines[6]));
    }

    [Fact]
    public void Index_finds_wrapped_signatures_and_explicit_implementations()
    {
        IReadOnlyList<string> lines =
        [
            "public static CoviGraphPoolItem",
            "    GetPool(string id) {",
            "        return _instance.CoviGraphPoolItem(id);",
            "    }",
            "    void IFoo.Bar() {",
            "    }"
        ];

        var index = CodeSyntax.IndexMethods(lines, csharp: true);
        Assert.Equal(1, Assert.Single(index["GetPool"]));
        Assert.Equal(4, Assert.Single(index["Bar"]));
        Assert.False(index.ContainsKey("CoviGraphPoolItem"));
    }

    [Fact]
    public void Index_matches_call_arity_and_declared_names()
    {
        IReadOnlyList<string> lines =
        [
            "public class Sample {",
            "    private int count;",
            "    private List<String> names = null;",
            "    public string Name { get; }",
            "    public void save() {",
            "    }",
            "    public void save(boolean flag) {",
            "        int count = 1;",
            "        count = count + 1;",
            "        save(true);",
            "        save(new Foo(1, 2), flag);",
            "    }",
            "}"
        ];

        var methods = CodeSyntax.IndexMethodDefinitions(lines, csharp: false);
        Assert.Equal(0, methods["save"][0].Arity);
        Assert.Equal(1, methods["save"][1].Arity);
        Assert.True(CodeSyntax.TryGetCallAt(lines[9], lines[9].IndexOf("save", StringComparison.Ordinal), out var one));
        Assert.Equal(1, one);
        Assert.False(CodeSyntax.TryGetCallAt(lines[6], lines[6].IndexOf("save", StringComparison.Ordinal), out _));
        Assert.Equal(2, CodeSyntax.CountArguments("save(new Foo(1, 2), flag);", 4));

        var symbols = CodeSyntax.IndexSymbols(lines, csharp: false);
        Assert.Equal(2, symbols["count"].Count);
        Assert.Contains(symbols["count"], item => lines[item.Row].Contains("private int count", StringComparison.Ordinal));
        Assert.Contains(symbols["count"], item => lines[item.Row].Contains("int count = 1", StringComparison.Ordinal));
        Assert.Contains(symbols["names"], item => lines[item.Row].Contains("names", StringComparison.Ordinal));
        Assert.Equal(3, Assert.Single(symbols["Name"]).Row);
        Assert.Equal(6, Assert.Single(symbols["flag"]).Row);
        Assert.Equal(0, Assert.Single(symbols["Sample"]).Row);
        Assert.False(symbols.ContainsKey("save"));
        Assert.DoesNotContain(symbols["count"], item => lines[item.Row].Contains("count = count", StringComparison.Ordinal));
    }
}
