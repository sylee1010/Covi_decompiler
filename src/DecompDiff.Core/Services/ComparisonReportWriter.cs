using System.Net;
using System.Text;
using DecompDiff.Core.Interfaces;
using DecompDiff.Core.Models;

namespace DecompDiff.Core.Services;

public sealed class ComparisonReportWriter : IComparisonReportWriter
{
    private static readonly Encoding Utf8 = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);

    public IReadOnlyList<string> GetOutputPaths(string folder, ComparisonExportRequest request)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(folder);
        var names = CreateNames(request);
        var paths = new List<string>();
        if (request.OutcomeA?.Success == true)
        {
            paths.Add(Path.Combine(folder, names.JavaA));
        }

        if (request.OutcomeB?.Success == true)
        {
            paths.Add(Path.Combine(folder, names.JavaB));
        }

        paths.Add(Path.Combine(folder, "comparison-report.html"));
        paths.Add(Path.Combine(folder, "comparison-report.md"));
        paths.Add(Path.Combine(folder, "comparison-report.txt"));
        return paths;
    }

    public ComparisonExportResult Export(string folder, ComparisonExportRequest request)
    {
        if (string.IsNullOrWhiteSpace(folder) || !Directory.Exists(folder))
        {
            return Failure("저장 폴더를 찾을 수 없습니다.");
        }

        try
        {
            var names = CreateNames(request);
            var written = new List<string>();
            if (request.OutcomeA?.Success == true)
            {
                written.Add(WriteJava(folder, names.JavaA, request.OutcomeA.Source));
            }

            if (request.OutcomeB?.Success == true)
            {
                written.Add(WriteJava(folder, names.JavaB, request.OutcomeB.Source));
            }

            var html = BuildHtml(request, names);
            var markdown = BuildMarkdown(request, names);
            var text = BuildText(request, names);
            written.Add(WriteText(folder, "comparison-report.html", html));
            written.Add(WriteText(folder, "comparison-report.md", markdown));
            written.Add(WriteText(folder, "comparison-report.txt", text));
            return new ComparisonExportResult
            {
                Success = true,
                WrittenFiles = written
            };
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            return Failure(exception.Message);
        }
    }

    private static string WriteJava(string folder, string name, string source) => WriteText(folder, name, source);

    private static string WriteText(string folder, string name, string content)
    {
        var path = Path.Combine(folder, name);
        EnsureSafeTarget(path);
        File.WriteAllText(path, content, Utf8);
        return path;
    }

    private static void EnsureSafeTarget(string path)
    {
        if (string.Equals(Path.GetExtension(path), ".class", StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException("결과 저장은 .class 파일을 덮어쓰지 않습니다.");
        }
    }

    private static OutputNames CreateNames(ComparisonExportRequest request)
    {
        var left = SafeName(request.FileA.FileName, "ClassA");
        var right = SafeName(request.FileB.FileName, "ClassB");
        if (string.Equals(left, right, StringComparison.OrdinalIgnoreCase))
        {
            return new OutputNames($"A-{left}.decompiled.java", $"B-{right}.decompiled.java");
        }

        return new OutputNames($"{left}.decompiled.java", $"{right}.decompiled.java");
    }

    private static string SafeName(string? fileName, string fallback)
    {
        var name = Path.GetFileNameWithoutExtension(fileName ?? "");
        if (string.IsNullOrWhiteSpace(name))
        {
            return fallback;
        }

        foreach (var invalid in Path.GetInvalidFileNameChars())
        {
            name = name.Replace(invalid, '_');
        }

        return string.IsNullOrWhiteSpace(name) ? fallback : name;
    }

    private static bool WorkSucceeded(ComparisonExportRequest request)
    {
        return request.OutcomeA?.Success == true
            && request.OutcomeB?.Success == true
            && request.OutcomeA.OriginalUnchanged
            && request.OutcomeB.OriginalUnchanged
            && request.ComparisonCompleted
            && request.Diff is not null
            && string.IsNullOrWhiteSpace(request.WorkError);
    }

    private static string BuildText(ComparisonExportRequest request, OutputNames names)
    {
        var builder = new StringBuilder();
        AppendSummary(builder, request, markdown: false);
        builder.AppendLine();
        builder.AppendLine("=== 통합 Diff ===");
        if (request.Diff is null || !request.ComparisonCompleted)
        {
            builder.AppendLine("비교를 수행하지 않았습니다.");
        }
        else
        {
            builder.AppendLine(UnifiedDiffFormatter.Format(
                request.Diff.Rows,
                names.JavaA,
                names.JavaB));
        }

        return builder.ToString();
    }

    private static string BuildMarkdown(ComparisonExportRequest request, OutputNames names)
    {
        var builder = new StringBuilder();
        builder.AppendLine("# Java Class 비교 보고서");
        builder.AppendLine();
        AppendSummary(builder, request, markdown: true);
        builder.AppendLine();
        builder.AppendLine("## 주요 변경");
        builder.AppendLine();
        if (request.Diff is null || !request.ComparisonCompleted)
        {
            builder.AppendLine("비교를 수행하지 않았습니다.");
            return builder.ToString();
        }

        if (request.Diff.AreIdentical)
        {
            builder.AppendLine("두 디컴파일 결과에 차이점이 없습니다.");
            return builder.ToString();
        }

        foreach (var hunk in request.Diff.Hunks)
        {
            builder.Append("### ").Append(hunk.Number).Append(". ").Append(hunk.KindLabel)
                .Append(" (왼쪽 ").Append(hunk.LeftRange)
                .Append(", 오른쪽 ").Append(hunk.RightRange).AppendLine(")");
            builder.AppendLine();
            var fence = FenceFor(request.Diff.Rows, hunk);
            builder.Append(fence).AppendLine("java");
            AppendHunkBody(builder, request.Diff.Rows, hunk, maxLines: 40);
            builder.AppendLine(fence);
            builder.AppendLine();
        }

        builder.AppendLine("저장된 Java 파일은 디컴파일 원문입니다. 비교 옵션은 차이 판정에만 사용되었습니다.");
        return builder.ToString();
    }

    private static void AppendSummary(StringBuilder builder, ComparisonExportRequest request, bool markdown)
    {
        void Line(string label, string value)
        {
            if (markdown)
            {
                builder.Append("- **").Append(label).Append(":** ").AppendLine(value);
            }
            else
            {
                builder.Append(label).Append(": ").AppendLine(value);
            }
        }

        var outcomeA = request.OutcomeA;
        var outcomeB = request.OutcomeB;
        Line("작업 일시", request.ExecutedAt.ToString("yyyy-MM-dd HH:mm:ss zzz"));
        Line("작업 성공", WorkSucceeded(request) ? "예" : "아니오");
        Line("디컴파일 엔진", FormatEngine(outcomeA, outcomeB));
        Line("엔진 옵션", FirstOptions(outcomeA, outcomeB));
        Line("Java", FormatJava(outcomeA, outcomeB));
        Line("파일 A", DescribeFile(request.FileA, outcomeA));
        Line("파일 B", DescribeFile(request.FileB, outcomeB));
        Line("원본 A 유지", DescribeOriginal(outcomeA));
        Line("원본 B 유지", DescribeOriginal(outcomeB));
        Line("비교 수행", request.ComparisonCompleted ? "예" : "아니오");
        Line("동일 여부", request.Diff is null ? "비교 전" : request.Diff.AreIdentical ? "동일" : "차이 있음");
        Line("추가", (request.Diff?.AddedCount ?? 0).ToString());
        Line("삭제", (request.Diff?.DeletedCount ?? 0).ToString());
        Line("수정", (request.Diff?.ModifiedCount ?? 0).ToString());
        Line("차이 구간", (request.Diff?.Hunks.Count ?? 0).ToString());
        Line("끝 공백 무시", YesNo(request.Options.IgnoreTrailingWhitespace));
        Line("들여쓰기 무시", YesNo(request.Options.IgnoreIndentation));
        Line("빈 줄 무시", YesNo(request.Options.IgnoreBlankLines));
        Line("문자열 밖 공백 축약", YesNo(request.Options.CollapseWhitespaceOutsideLiterals));
        if (!string.IsNullOrWhiteSpace(request.WorkError))
        {
            Line("오류", request.WorkError.Replace(Environment.NewLine, " "));
        }

        if (!string.IsNullOrWhiteSpace(outcomeA?.ErrorMessage))
        {
            Line("파일 A 오류", outcomeA.ErrorMessage.Replace(Environment.NewLine, " "));
        }

        if (!string.IsNullOrWhiteSpace(outcomeB?.ErrorMessage))
        {
            Line("파일 B 오류", outcomeB.ErrorMessage.Replace(Environment.NewLine, " "));
        }

        if (!string.IsNullOrWhiteSpace(outcomeA?.WarningMessage))
        {
            Line("파일 A 경고", outcomeA.WarningMessage.Replace(Environment.NewLine, " "));
        }

        if (!string.IsNullOrWhiteSpace(outcomeB?.WarningMessage))
        {
            Line("파일 B 경고", outcomeB.WarningMessage.Replace(Environment.NewLine, " "));
        }
    }

    private static void AppendHunkBody(StringBuilder builder, IReadOnlyList<DiffRow> rows, DiffHunk hunk, int maxLines)
    {
        var written = 0;
        var omitted = 0;
        for (var index = hunk.StartRow; index <= hunk.EndRow && index < rows.Count; index++)
        {
            var row = rows[index];
            if (!row.CountsAsChange)
            {
                continue;
            }

            if (written >= maxLines)
            {
                omitted++;
                continue;
            }

            if (row.Kind is DiffChangeKind.Deleted or DiffChangeKind.Modified)
            {
                builder.Append("- [L").Append(row.LeftLineNumber).Append("] ").AppendLine(row.LeftText);
                written++;
            }

            if (written >= maxLines)
            {
                omitted++;
                continue;
            }

            if (row.Kind is DiffChangeKind.Added or DiffChangeKind.Modified)
            {
                builder.Append("+ [R").Append(row.RightLineNumber).Append("] ").AppendLine(row.RightText);
                written++;
            }
        }

        if (omitted > 0)
        {
            builder.AppendLine($"... 외 {omitted}줄");
        }
    }

    private static string FenceFor(IReadOnlyList<DiffRow> rows, DiffHunk hunk)
    {
        var fence = "```";
        for (var index = hunk.StartRow; index <= hunk.EndRow && index < rows.Count; index++)
        {
            var row = rows[index];
            if (row.LeftText.Contains("```", StringComparison.Ordinal) || row.RightText.Contains("```", StringComparison.Ordinal))
            {
                fence = "~~~~";
                break;
            }
        }

        return fence;
    }

    private static string BuildHtml(ComparisonExportRequest request, OutputNames names)
    {
        var outcomeA = request.OutcomeA;
        var outcomeB = request.OutcomeB;
        var diff = request.Diff;
        var builder = new StringBuilder();
        builder.AppendLine("<!DOCTYPE html>");
        builder.AppendLine("<html lang=\"ko\">");
        builder.AppendLine("<head>");
        builder.AppendLine("<meta charset=\"utf-8\">");
        builder.AppendLine("<title>Java Class 비교 보고서</title>");
        builder.AppendLine("<style>");
        builder.AppendLine("body{font-family:'Malgun Gothic',sans-serif;margin:24px;color:#1f2328;background:#f6f8fa;}");
        builder.AppendLine("h1{font-size:22px;} table{border-collapse:collapse;width:100%;background:#fff;}");
        builder.AppendLine("td,th{border:1px solid #d0d7de;padding:6px 8px;vertical-align:top;font-family:Consolas,'Cascadia Mono',monospace;font-size:13px;}");
        builder.AppendLine("th{background:#f6f8fa;font-family:'Malgun Gothic',sans-serif;}");
        builder.AppendLine(".meta{background:#fff;border:1px solid #d0d7de;padding:12px 16px;margin-bottom:16px;}");
        builder.AppendLine(".added{background:#dafbe1;} .deleted{background:#ffebe9;} .modified{background:#fff8c5;}");
        builder.AppendLine(CodeSyntax.HighlightCss);
        builder.AppendLine(".ok{color:#0d652d;} .bad{color:#c5221f;}");
        builder.AppendLine("</style></head><body>");
        builder.AppendLine("<h1>Java Class 비교 보고서</h1>");
        builder.AppendLine("<div class=\"meta\">");
        AppendHtmlLine(builder, "작업 일시", request.ExecutedAt.ToString("yyyy-MM-dd HH:mm:ss zzz"));
        AppendHtmlLine(builder, "작업 성공", WorkSucceeded(request) ? "예" : "아니오");
        AppendHtmlLine(builder, "디컴파일 엔진", FormatEngine(outcomeA, outcomeB));
        AppendHtmlLine(builder, "엔진 옵션", FirstOptions(outcomeA, outcomeB));
        AppendHtmlLine(builder, "Java", FormatJava(outcomeA, outcomeB));
        AppendHtmlLine(builder, "파일 A", DescribeFile(request.FileA, outcomeA));
        AppendHtmlLine(builder, "파일 B", DescribeFile(request.FileB, outcomeB));
        AppendHtmlLine(builder, "원본 A 해시", DescribeHash(outcomeA));
        AppendHtmlLine(builder, "원본 B 해시", DescribeHash(outcomeB));
        AppendHtmlLine(builder, "추가", (diff?.AddedCount ?? 0).ToString());
        AppendHtmlLine(builder, "삭제", (diff?.DeletedCount ?? 0).ToString());
        AppendHtmlLine(builder, "수정", (diff?.ModifiedCount ?? 0).ToString());
        AppendHtmlLine(builder, "차이 구간", (diff?.Hunks.Count ?? 0).ToString());
        AppendHtmlLine(builder, "동일 여부", diff is null ? "비교 전" : diff.AreIdentical ? "동일" : "차이 있음");
        if (!string.IsNullOrWhiteSpace(request.WorkError))
        {
            AppendHtmlLine(builder, "오류", request.WorkError);
        }

        if (!string.IsNullOrWhiteSpace(outcomeA?.ErrorMessage))
        {
            AppendHtmlLine(builder, "파일 A 오류", outcomeA.ErrorMessage);
        }

        if (!string.IsNullOrWhiteSpace(outcomeB?.ErrorMessage))
        {
            AppendHtmlLine(builder, "파일 B 오류", outcomeB.ErrorMessage);
        }

        builder.AppendLine("</div>");
        builder.AppendLine("<p>저장된 Java 소스는 디컴파일 원문입니다. 아래 표는 변경된 줄과 주변 한 줄입니다. 문자열 리터럴은 비교 과정에서 제거하지 않습니다.</p>");
        if (diff is null || !request.ComparisonCompleted)
        {
            builder.AppendLine("<p>비교를 수행하지 않았습니다.</p>");
        }
        else if (diff.AreIdentical)
        {
            builder.AppendLine("<p class=\"ok\">두 디컴파일 결과에 차이점이 없습니다.</p>");
        }
        else
        {
            var leftComments = CodeSyntax.BlockCommentStarts(diff.Rows.Select(row => row.LeftText).ToList(), csharp: false);
            var rightComments = CodeSyntax.BlockCommentStarts(diff.Rows.Select(row => row.RightText).ToList(), csharp: false);
            builder.AppendLine("<table>");
            builder.Append("<thead><tr><th>구분</th><th>왼쪽 줄</th><th>")
                .Append(WebUtility.HtmlEncode(names.JavaA))
                .Append("</th><th>오른쪽 줄</th><th>")
                .Append(WebUtility.HtmlEncode(names.JavaB))
                .AppendLine("</th></tr></thead><tbody>");
            foreach (var hunk in diff.Hunks)
            {
                var from = Math.Max(0, hunk.StartRow - 1);
                var to = Math.Min(diff.Rows.Count - 1, hunk.EndRow + 1);
                for (var index = from; index <= to; index++)
                {
                    var row = diff.Rows[index];
                    var css = row.Kind switch
                    {
                        DiffChangeKind.Added => "added",
                        DiffChangeKind.Deleted => "deleted",
                        DiffChangeKind.Modified => "modified",
                        _ => ""
                    };
                    builder.Append("<tr");
                    if (css.Length > 0)
                    {
                        builder.Append(" class=\"").Append(css).Append('"');
                    }

                    builder.Append("><td>").Append(WebUtility.HtmlEncode(row.CountsAsChange ? hunk.KindLabel : "")).Append("</td><td>")
                        .Append(row.LeftLineNumber?.ToString() ?? "").Append("</td><td>");
                    CodeSyntax.AppendHighlighted(builder, row.LeftText, csharp: false, leftComments[index]);
                    builder.Append("</td><td>").Append(row.RightLineNumber?.ToString() ?? "").Append("</td><td>");
                    CodeSyntax.AppendHighlighted(builder, row.RightText, csharp: false, rightComments[index]);
                    builder.AppendLine("</td></tr>");
                }
            }

            builder.AppendLine("</tbody></table>");
        }

        builder.AppendLine("</body></html>");
        return builder.ToString();
    }

    private static void AppendHtmlLine(StringBuilder builder, string label, string value)
    {
        builder.Append("<div><strong>").Append(WebUtility.HtmlEncode(label)).Append(":</strong> ")
            .Append(WebUtility.HtmlEncode(value)).AppendLine("</div>");
    }

    private static string FormatEngine(DecompileOutcome? left, DecompileOutcome? right)
    {
        var outcome = left ?? right;
        if (outcome is null || string.IsNullOrWhiteSpace(outcome.EngineName))
        {
            return "-";
        }

        return $"{outcome.EngineName} {outcome.EngineVersion}".Trim();
    }

    private static string FirstOptions(DecompileOutcome? left, DecompileOutcome? right)
    {
        var value = left?.EngineOptions;
        if (string.IsNullOrWhiteSpace(value))
        {
            value = right?.EngineOptions;
        }

        return string.IsNullOrWhiteSpace(value) ? "-" : value;
    }

    private static string FormatJava(DecompileOutcome? left, DecompileOutcome? right)
    {
        var outcome = left ?? right;
        if (outcome is null || string.IsNullOrWhiteSpace(outcome.JavaVersion) && string.IsNullOrWhiteSpace(outcome.JavaPath))
        {
            return "-";
        }

        return $"{outcome.JavaVersion} ({outcome.JavaPath})".Trim();
    }

    private static string DescribeFile(ClassFileInspection file, DecompileOutcome? outcome)
    {
        var status = outcome switch
        {
            null => "미실행",
            { Cancelled: true } => "취소",
            { Success: true } => "성공",
            _ => "실패"
        };
        var hash = string.IsNullOrWhiteSpace(file.Sha256) ? "-" : file.Sha256;
        return $"{file.FullPath} / {status} / SHA256 {hash}";
    }

    private static string DescribeOriginal(DecompileOutcome? outcome)
    {
        if (outcome is null)
        {
            return "확인 전";
        }

        return outcome.OriginalUnchanged ? "예" : "아니오";
    }

    private static string DescribeHash(DecompileOutcome? outcome)
    {
        if (outcome is null)
        {
            return "-";
        }

        return $"전 {outcome.Sha256Before} / 후 {outcome.Sha256After} / 유지 {(outcome.OriginalUnchanged ? "예" : "아니오")}";
    }

    private static string YesNo(bool value) => value ? "예" : "아니오";

    private static ComparisonExportResult Failure(string message) => new()
    {
        Success = false,
        ErrorMessage = message
    };

    private readonly record struct OutputNames(string JavaA, string JavaB);
}
