using System.Text;
using System.Text.RegularExpressions;

namespace DecompDiff.Core.Services;

public enum CodeTokenKind
{
    Text,
    Keyword,
    ControlKeyword,
    String,
    Comment,
    DocComment,
    Number,
    Method,
    Type,
    Identifier
}

public readonly record struct CodeToken(string Text, CodeTokenKind Kind, string MethodName)
{
    public static CodeToken Of(string text, CodeTokenKind kind) => new(text, kind, "");
}

public static partial class CodeSyntax
{
    private static readonly HashSet<string> JavaKeywords = WordSet(
        "abstract", "assert", "boolean", "break", "byte", "case", "catch", "char", "class", "const", "continue",
        "default", "do", "double", "else", "enum", "extends", "final", "finally", "float", "for", "goto", "if",
        "implements", "import", "instanceof", "int", "interface", "long", "native", "new", "package", "private",
        "protected", "public", "return", "short", "static", "strictfp", "super", "switch", "synchronized", "this",
        "throw", "throws", "transient", "try", "void", "volatile", "while", "var", "yield", "record", "sealed",
        "permits", "non-sealed", "true", "false", "null");

    private static readonly HashSet<string> CSharpKeywords = WordSet(
        "abstract", "as", "base", "bool", "break", "byte", "case", "catch", "char", "checked", "class", "const",
        "continue", "decimal", "default", "delegate", "do", "double", "else", "enum", "event", "explicit", "extern",
        "false", "finally", "fixed", "float", "for", "foreach", "goto", "if", "implicit", "in", "int", "interface",
        "internal", "is", "lock", "long", "namespace", "new", "null", "object", "operator", "out", "override",
        "params", "private", "protected", "public", "readonly", "ref", "return", "sbyte", "sealed", "short",
        "sizeof", "stackalloc", "static", "string", "struct", "switch", "this", "throw", "true", "try", "typeof",
        "uint", "ulong", "unchecked", "unsafe", "ushort", "using", "virtual", "void", "volatile", "while",
        "async", "await", "nameof", "when", "where", "yield", "record", "init", "required", "file", "nint",
        "nuint", "var", "dynamic", "get", "set", "add", "remove", "partial");

    private static readonly HashSet<string> StatementKeywords = WordSet(
        "if", "for", "while", "switch", "catch", "foreach", "lock", "using", "fixed", "return", "throw",
        "new", "sizeof", "typeof", "nameof", "synchronized", "assert", "when", "await", "checked", "unchecked",
        "do", "else", "try", "finally");

    private static readonly HashSet<string> SignatureWords = WordSet(
        "public", "private", "protected", "internal", "static", "void", "int", "string", "bool", "byte",
        "long", "short", "char", "float", "double", "decimal", "object", "var", "override", "virtual",
        "abstract", "sealed", "extern", "async", "partial", "unsafe", "readonly", "volatile", "const",
        "final", "synchronized", "native", "strictfp", "default", "unsigned");

    private static readonly HashSet<string> ControlKeywords = WordSet(
        "if", "else", "for", "foreach", "while", "do", "switch", "case", "break", "continue", "return",
        "goto", "throw", "try", "catch", "finally", "yield", "await", "lock", "using", "fixed", "checked",
        "unchecked", "when");

    private static readonly HashSet<string> TypeKindWords = WordSet("class", "interface", "enum", "struct", "record");

    private static readonly HashSet<string> TypeWords = WordSet(
        "void", "int", "string", "bool", "boolean", "byte", "long", "short", "char", "float", "double",
        "decimal", "object", "var", "sbyte", "uint", "ulong", "ushort", "nint", "nuint");

    public static IReadOnlyList<CodeToken> Tokenize(string line, bool csharp, bool inBlockComment, out bool endInBlockComment)
    {
        var keywords = csharp ? CSharpKeywords : JavaKeywords;
        var tokens = new List<CodeToken>();
        var index = 0;
        var inside = inBlockComment;
        var blockIsDoc = false;
        var previousWord = "";
        while (index < line.Length)
        {
            if (inside)
            {
                var close = line.IndexOf("*/", index, StringComparison.Ordinal);
                var kind = blockIsDoc ? CodeTokenKind.DocComment : CodeTokenKind.Comment;
                if (close < 0)
                {
                    tokens.Add(CodeToken.Of(line[index..], kind));
                    endInBlockComment = true;
                    return tokens;
                }

                tokens.Add(CodeToken.Of(line[index..(close + 2)], kind));
                index = close + 2;
                inside = false;
                blockIsDoc = false;
                continue;
            }

            var character = line[index];
            if (char.IsWhiteSpace(character))
            {
                var start = index;
                while (index < line.Length && char.IsWhiteSpace(line[index]))
                {
                    index++;
                }

                tokens.Add(CodeToken.Of(line[start..index], CodeTokenKind.Text));
                continue;
            }

            if (character == '/' && index + 1 < line.Length && line[index + 1] == '/')
            {
                var kind = index + 2 < line.Length && line[index + 2] == '/'
                    ? CodeTokenKind.DocComment
                    : CodeTokenKind.Comment;
                tokens.Add(CodeToken.Of(line[index..], kind));
                endInBlockComment = false;
                return tokens;
            }

            if (character == '/' && index + 1 < line.Length && line[index + 1] == '*')
            {
                blockIsDoc = index + 2 < line.Length && line[index + 2] == '*';
                inside = true;
                index += 2;
                tokens.Add(CodeToken.Of("/*", blockIsDoc ? CodeTokenKind.DocComment : CodeTokenKind.Comment));
                continue;
            }

            if (csharp && character == '#')
            {
                var start = index;
                index++;
                while (index < line.Length && char.IsLetter(line[index]))
                {
                    index++;
                }

                tokens.Add(CodeToken.Of(line[start..index], CodeTokenKind.Keyword));
                previousWord = "";
                continue;
            }

            if (IsStringStart(line, index, csharp, out var stringLength))
            {
                var token = ReadString(line, index, stringLength);
                tokens.Add(token);
                index += token.Text.Length;
                previousWord = "";
                continue;
            }

            if (char.IsDigit(character) || (character == '.' && index + 1 < line.Length && char.IsDigit(line[index + 1])))
            {
                var start = index;
                if (character == '0' && index + 1 < line.Length && (line[index + 1] == 'x' || line[index + 1] == 'X'))
                {
                    index += 2;
                }

                while (index < line.Length && (char.IsLetterOrDigit(line[index]) || line[index] is '.' or '_'))
                {
                    index++;
                }

                tokens.Add(CodeToken.Of(line[start..index], CodeTokenKind.Number));
                previousWord = "";
                continue;
            }

            if (char.IsLetter(character) || character == '_')
            {
                var start = index;
                index++;
                while (index < line.Length && (char.IsLetterOrDigit(line[index]) || line[index] == '_'))
                {
                    index++;
                }

                var word = line[start..index];
                if (keywords.Contains(word))
                {
                    var kind = ControlKeywords.Contains(word) ? CodeTokenKind.ControlKeyword : CodeTokenKind.Keyword;
                    tokens.Add(CodeToken.Of(word, kind));
                    previousWord = word;
                    continue;
                }

                if (IsCall(line, index))
                {
                    if (previousWord == "new")
                    {
                        tokens.Add(CodeToken.Of(word, CodeTokenKind.Type));
                    }
                    else
                    {
                        tokens.Add(new CodeToken(word, CodeTokenKind.Method, word));
                    }

                    previousWord = word;
                    continue;
                }

                var identifierKind = char.IsUpper(word[0]) ? CodeTokenKind.Type : CodeTokenKind.Identifier;
                tokens.Add(CodeToken.Of(word, identifierKind));
                previousWord = word;
                continue;
            }

            tokens.Add(CodeToken.Of(character.ToString(), CodeTokenKind.Text));
            previousWord = "";
            index++;
        }

        endInBlockComment = inside;
        return tokens;
    }

    public const string HighlightCss = ".kw{color:#0000FF}.ctl{color:#8F08C4}.str{color:#A31515}.com{color:#008000}.doc{color:#608B4E}.num{color:#098658}.met{color:#795E26}.typ{color:#2B91AF}.id{color:#001080}";

    public static void AppendHighlighted(StringBuilder builder, string? text, bool csharp, bool inBlockComment)
    {
        if (string.IsNullOrEmpty(text))
        {
            return;
        }

        foreach (var token in Tokenize(text, csharp, inBlockComment, out _))
        {
            var css = HighlightClass(token.Kind);
            var encoded = System.Net.WebUtility.HtmlEncode(token.Text);
            if (css.Length == 0)
            {
                builder.Append(encoded);
                continue;
            }

            builder.Append("<span class=\"").Append(css).Append("\">").Append(encoded).Append("</span>");
        }
    }

    private static string HighlightClass(CodeTokenKind kind) => kind switch
    {
        CodeTokenKind.Keyword => "kw",
        CodeTokenKind.ControlKeyword => "ctl",
        CodeTokenKind.String => "str",
        CodeTokenKind.Comment => "com",
        CodeTokenKind.DocComment => "doc",
        CodeTokenKind.Number => "num",
        CodeTokenKind.Method => "met",
        CodeTokenKind.Type => "typ",
        CodeTokenKind.Identifier => "id",
        _ => ""
    };

    public static bool[] BlockCommentStarts(IReadOnlyList<string> lines, bool csharp)
    {
        var flags = new bool[lines.Count];
        var inside = false;
        for (var index = 0; index < lines.Count; index++)
        {
            flags[index] = inside;
            Tokenize(lines[index], csharp, inside, out inside);
        }

        return flags;
    }

    public readonly record struct MethodDefinition(int Row, int Column, int Arity);

    public readonly record struct SymbolDefinition(int Row, int Column);

    public static bool IsKeyword(string name) => JavaKeywords.Contains(name) || CSharpKeywords.Contains(name);

    public static IReadOnlyDictionary<string, IReadOnlyList<int>> IndexMethods(IReadOnlyList<string> lines, bool csharp) =>
        IndexMethodDefinitions(lines, csharp).ToDictionary(
            pair => pair.Key,
            pair => (IReadOnlyList<int>)pair.Value.Select(item => item.Row).ToList(),
            StringComparer.Ordinal);

    public static IReadOnlyDictionary<string, IReadOnlyList<MethodDefinition>> IndexMethodDefinitions(IReadOnlyList<string> lines, bool csharp)
    {
        _ = csharp;
        var map = new Dictionary<string, List<MethodDefinition>>(StringComparer.Ordinal);
        for (var index = 0; index < lines.Count; index++)
        {
            foreach (var (name, start, paren) in NamesBeforeParens(lines[index]))
            {
                if (!IsDeclaration(lines[index], name, start)
                    && !(IsAtLineStart(lines[index], start) && PreviousLineOpensSignature(lines, index)))
                {
                    continue;
                }

                if (!map.TryGetValue(name, out var rows))
                {
                    rows = [];
                    map[name] = rows;
                }

                rows.Add(new MethodDefinition(index, start, CountArguments(lines[index], paren)));
            }
        }

        return map.ToDictionary(pair => pair.Key, pair => (IReadOnlyList<MethodDefinition>)pair.Value, StringComparer.Ordinal);
    }

    public static IReadOnlyDictionary<string, IReadOnlyList<SymbolDefinition>> IndexSymbols(IReadOnlyList<string> lines, bool csharp)
    {
        var map = new Dictionary<string, List<SymbolDefinition>>(StringComparer.Ordinal);
        var comments = BlockCommentStarts(lines, csharp);
        for (var index = 0; index < lines.Count; index++)
        {
            var text = lines[index];
            var offset = 0;
            if (comments[index])
            {
                var close = text.IndexOf("*/", StringComparison.Ordinal);
                if (close < 0)
                {
                    continue;
                }

                offset = close + 2;
                text = text[offset..];
            }

            foreach (var (name, start) in DeclaredNames(text))
            {
                if (!map.TryGetValue(name, out var rows))
                {
                    rows = [];
                    map[name] = rows;
                }

                rows.Add(new SymbolDefinition(index, start + offset));
            }
        }

        return map.ToDictionary(pair => pair.Key, pair => (IReadOnlyList<SymbolDefinition>)pair.Value, StringComparer.Ordinal);
    }

    public static bool TryGetCallAt(string line, int column, out int arity)
    {
        arity = -1;
        var word = WordAt(line, column);
        if (word is null || IsKeyword(word.Value.Name) || IsDeclaration(line, word.Value.Name, word.Value.Start))
        {
            return false;
        }

        var paren = CallParen(line, word.Value.Start + word.Value.Length);
        if (paren < 0)
        {
            return false;
        }

        arity = CountArguments(line, paren);
        return true;
    }

    public static int CountArguments(string line, int openParen)
    {
        if (string.IsNullOrEmpty(line) || openParen < 0 || openParen >= line.Length || line[openParen] != '(')
        {
            return -1;
        }

        var depth = 0;
        var angle = 0;
        var commas = 0;
        var any = false;
        var quote = '\0';
        for (var index = openParen; index < line.Length; index++)
        {
            var character = line[index];
            if (quote != '\0')
            {
                if (character == '\\' && index + 1 < line.Length)
                {
                    index++;
                    continue;
                }

                if (character == quote)
                {
                    quote = '\0';
                }

                continue;
            }

            if (character is '"' or '\'')
            {
                quote = character;
                if (depth == 1)
                {
                    any = true;
                }

                continue;
            }

            if (character == '(')
            {
                depth++;
                continue;
            }

            if (character == ')')
            {
                depth--;
                if (depth == 0)
                {
                    return any ? commas + 1 : 0;
                }

                continue;
            }

            if (depth != 1)
            {
                continue;
            }

            if (character == '<')
            {
                angle++;
            }
            else if (character == '>' && angle > 0)
            {
                angle--;
            }
            else if (character == ',' && angle == 0)
            {
                commas++;
                any = true;
            }
            else if (!char.IsWhiteSpace(character))
            {
                any = true;
            }
        }

        return -1;
    }

    public readonly record struct CodeWord(string Name, int Start, int Length);

    public static CodeWord? WordAt(string? line, int column)
    {
        if (string.IsNullOrEmpty(line))
        {
            return null;
        }

        if (column < 0)
        {
            column = 0;
        }

        if (column > line.Length)
        {
            column = line.Length;
        }

        var index = column;
        if (index == line.Length || !IsWordChar(line[index]))
        {
            index--;
        }

        if (index < 0 || !IsWordChar(line[index]))
        {
            return null;
        }

        var start = index;
        while (start > 0 && IsWordChar(line[start - 1]))
        {
            start--;
        }

        var end = index + 1;
        while (end < line.Length && IsWordChar(line[end]))
        {
            end++;
        }

        return new CodeWord(line[start..end], start, end - start);
    }

    public static int DefinitionColumn(string line, string name)
    {
        var fallback = -1;
        foreach (var (found, start, _) in NamesBeforeParens(line))
        {
            if (!string.Equals(found, name, StringComparison.Ordinal))
            {
                continue;
            }

            if (IsDeclaration(line, found, start))
            {
                return start;
            }

            fallback = start;
        }

        return fallback >= 0 ? fallback : line.IndexOf(name, StringComparison.Ordinal);
    }

    public static IReadOnlyList<string> Calls(string line)
    {
        var names = new List<string>();
        foreach (var (name, start, _) in NamesBeforeParens(line))
        {
            if (IsDeclaration(line, name, start))
            {
                continue;
            }

            names.Add(name);
        }

        return names;
    }

    private static bool IsCall(string line, int indexAfterWord) => CallParen(line, indexAfterWord) >= 0;

    private static int CallParen(string line, int indexAfterWord)
    {
        var cursor = indexAfterWord;
        while (cursor < line.Length && char.IsWhiteSpace(line[cursor]))
        {
            cursor++;
        }

        if (cursor < line.Length && line[cursor] == '<')
        {
            var depth = 0;
            for (; cursor < line.Length; cursor++)
            {
                if (line[cursor] == '<')
                {
                    depth++;
                }
                else if (line[cursor] == '>')
                {
                    depth--;
                    if (depth == 0)
                    {
                        cursor++;
                        break;
                    }
                }
            }

            while (cursor < line.Length && char.IsWhiteSpace(line[cursor]))
            {
                cursor++;
            }
        }

        return cursor < line.Length && line[cursor] == '(' ? cursor : -1;
    }

    private static IEnumerable<(string Name, int Start, int Paren)> NamesBeforeParens(string line)
    {
        for (var index = 0; index < line.Length; index++)
        {
            if (line[index] != '(')
            {
                continue;
            }

            var name = NameBefore(line, index);
            if (name.Start >= 0 && !JavaKeywords.Contains(name.Name) && !CSharpKeywords.Contains(name.Name))
            {
                yield return (name.Name, name.Start, index);
            }
        }
    }

    private static IEnumerable<(string Name, int Start)> DeclaredNames(string line)
    {
        var pieces = ScanPieces(line);
        for (var index = 0; index < pieces.Count; index++)
        {
            var name = pieces[index].Text;
            if (!IsWordPiece(name) || IsKeyword(name))
            {
                continue;
            }

            if (TypeKindWords.Contains(PreviousWord(pieces, index)))
            {
                yield return (name, pieces[index].Start);
                continue;
            }

            if (index + 1 < pieces.Count && pieces[index + 1].Text is "(" or "<" or ".")
            {
                continue;
            }

            if (!IsDeclarationFollower(pieces, index) || !HasTypeBefore(pieces, index))
            {
                continue;
            }

            yield return (name, pieces[index].Start);
        }
    }

    private static List<(string Text, int Start)> ScanPieces(string line)
    {
        var pieces = new List<(string Text, int Start)>();
        var index = 0;
        while (index < line.Length)
        {
            var character = line[index];
            if (char.IsWhiteSpace(character))
            {
                index++;
                continue;
            }

            if (character == '/' && index + 1 < line.Length && line[index + 1] == '/')
            {
                break;
            }

            if (character == '/' && index + 1 < line.Length && line[index + 1] == '*')
            {
                var close = line.IndexOf("*/", index + 2, StringComparison.Ordinal);
                index = close < 0 ? line.Length : close + 2;
                continue;
            }

            if (character is '"' or '\'')
            {
                index = SkipLiteral(line, index);
                continue;
            }

            if (char.IsLetter(character) || character == '_')
            {
                var start = index;
                index++;
                while (index < line.Length && (char.IsLetterOrDigit(line[index]) || line[index] == '_'))
                {
                    index++;
                }

                pieces.Add((line[start..index], start));
                continue;
            }

            pieces.Add((character.ToString(), index));
            index++;
        }

        return pieces;
    }

    private static int SkipLiteral(string line, int index)
    {
        var quote = line[index];
        var cursor = index + 1;
        while (cursor < line.Length)
        {
            if (line[cursor] == '\\' && cursor + 1 < line.Length)
            {
                cursor += 2;
                continue;
            }

            cursor++;
            if (line[cursor - 1] == quote)
            {
                break;
            }
        }

        return cursor;
    }

    private static bool IsDeclarationFollower(IReadOnlyList<(string Text, int Start)> pieces, int nameIndex)
    {
        if (nameIndex + 1 >= pieces.Count)
        {
            return true;
        }

        var next = pieces[nameIndex + 1].Text;
        return next is "=" or ";" or "," or ")" or "{" or "in";
    }

    private static bool HasTypeBefore(IReadOnlyList<(string Text, int Start)> pieces, int nameIndex)
    {
        var index = nameIndex - 1;
        if (index >= 0 && pieces[index].Text == ".")
        {
            return false;
        }

        while (index >= 0)
        {
            var text = pieces[index].Text;
            if (text is "?" or "]" or "[")
            {
                index--;
                continue;
            }

            if (text == ">")
            {
                var depth = 1;
                index--;
                while (index >= 0 && depth > 0)
                {
                    if (pieces[index].Text == ">")
                    {
                        depth++;
                    }
                    else if (pieces[index].Text == "<")
                    {
                        depth--;
                    }

                    index--;
                }

                continue;
            }

            return IsWordPiece(text) && IsTypeName(text);
        }

        return false;
    }

    private static string PreviousWord(IReadOnlyList<(string Text, int Start)> pieces, int nameIndex)
    {
        for (var index = nameIndex - 1; index >= 0; index--)
        {
            if (IsWordPiece(pieces[index].Text))
            {
                return pieces[index].Text;
            }
        }

        return "";
    }

    private static bool IsWordPiece(string text) => text.Length > 0 && (char.IsLetter(text[0]) || text[0] == '_');

    private static bool IsTypeName(string word) => TypeWords.Contains(word) || char.IsUpper(word[0]);

    private static (string Name, int Start) NameBefore(string line, int paren)
    {
        var index = paren - 1;
        while (index >= 0 && char.IsWhiteSpace(line[index]))
        {
            index--;
        }

        if (index >= 0 && line[index] == '>')
        {
            var depth = 1;
            index--;
            while (index >= 0 && depth > 0)
            {
                if (line[index] == '>')
                {
                    depth++;
                }
                else if (line[index] == '<')
                {
                    depth--;
                }

                index--;
            }

            while (index >= 0 && char.IsWhiteSpace(line[index]))
            {
                index--;
            }
        }

        var end = index;
        while (index >= 0 && (char.IsLetterOrDigit(line[index]) || line[index] == '_'))
        {
            index--;
        }

        var start = index + 1;
        if (start > end)
        {
            return ("", -1);
        }

        return (line[start..(end + 1)], start);
    }

    private static bool IsDeclaration(string line, string name, int start)
    {
        if (start < 0 || JavaKeywords.Contains(name) || CSharpKeywords.Contains(name))
        {
            return false;
        }

        var before = line[..start];
        if (before.Contains('=') || before.Contains(';'))
        {
            return false;
        }

        if (start > 0 && line[start - 1] == '.' && !LooksLikeSignature(before))
        {
            return false;
        }

        var words = IdentifierPattern().Matches(before).Select(match => match.Value).ToList();
        if (words.Count == 0 || StatementKeywords.Contains(words[^1]))
        {
            return false;
        }

        return true;
    }

    private static bool IsAtLineStart(string line, int start)
    {
        for (var index = 0; index < start; index++)
        {
            if (!char.IsWhiteSpace(line[index]))
            {
                return false;
            }
        }

        return true;
    }

    private static bool PreviousLineOpensSignature(IReadOnlyList<string> lines, int index)
    {
        for (var cursor = index - 1; cursor >= 0 && index - cursor <= 3; cursor--)
        {
            var text = lines[cursor].Trim();
            if (text.Length == 0)
            {
                continue;
            }

            if (text.EndsWith(';') || text.EndsWith('{') || text.EndsWith('}') || text.EndsWith('('))
            {
                return false;
            }

            return LooksLikeSignature(text);
        }

        return false;
    }

    private static bool LooksLikeSignature(string text)
    {
        var words = IdentifierPattern().Matches(text).Select(match => match.Value).ToList();
        if (words.Count == 0 || StatementKeywords.Contains(words[^1]))
        {
            return false;
        }

        return words.Any(word => SignatureWords.Contains(word) || char.IsUpper(word[0]));
    }

    private static bool IsStringStart(string line, int index, bool csharp, out int markLength)
    {
        if (line[index] == '"')
        {
            markLength = index + 2 < line.Length && line[index + 1] == '"' && line[index + 2] == '"' ? 3 : 1;
            return true;
        }

        if (line[index] == '\'')
        {
            markLength = 1;
            return true;
        }

        if (csharp && line[index] == '@' && index + 1 < line.Length && line[index + 1] == '"')
        {
            markLength = 2;
            return true;
        }

        if (csharp && line[index] == '$' && index + 1 < line.Length && (line[index + 1] == '"' || (line[index + 1] == '@' && index + 2 < line.Length && line[index + 2] == '"')))
        {
            markLength = line[index + 1] == '@' ? 3 : 2;
            return true;
        }

        markLength = 0;
        return false;
    }

    private static CodeToken ReadString(string line, int index, int markLength)
    {
        var cursor = index + markLength;
        var verbatim = markLength >= 2 && line[index] == '@' || (markLength == 3 && line[index] == '$');
        var raw = markLength == 3 && line[index] == '"';
        if (line[index] == '\'')
        {
            while (cursor < line.Length)
            {
                if (line[cursor] == '\\' && cursor + 1 < line.Length)
                {
                    cursor += 2;
                    continue;
                }

                cursor++;
                if (line[cursor - 1] == '\'')
                {
                    break;
                }
            }

            return CodeToken.Of(line[index..cursor], CodeTokenKind.String);
        }

        if (raw)
        {
            var close = line.IndexOf("\"\"\"", cursor, StringComparison.Ordinal);
            cursor = close < 0 ? line.Length : close + 3;
            return CodeToken.Of(line[index..cursor], CodeTokenKind.String);
        }

        while (cursor < line.Length)
        {
            if (verbatim && line[cursor] == '"' && cursor + 1 < line.Length && line[cursor + 1] == '"')
            {
                cursor += 2;
                continue;
            }

            if (!verbatim && line[cursor] == '\\' && cursor + 1 < line.Length)
            {
                cursor += 2;
                continue;
            }

            cursor++;
            if (line[cursor - 1] == '"')
            {
                break;
            }
        }

        return CodeToken.Of(line[index..cursor], CodeTokenKind.String);
    }

    private static bool IsWordChar(char character) => char.IsLetterOrDigit(character) || character == '_';

    private static HashSet<string> WordSet(params string[] words) => new(words, StringComparer.Ordinal);

    [GeneratedRegex(@"[A-Za-z_][A-Za-z0-9_]*", RegexOptions.CultureInvariant)]
    private static partial Regex IdentifierPattern();
}
