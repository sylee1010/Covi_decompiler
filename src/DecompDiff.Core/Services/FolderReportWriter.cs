using System.Net;
using System.Text;
using DecompDiff.Core.Models;

namespace DecompDiff.Core.Services;

public sealed class FolderReportWriter
{
    private static readonly Encoding Utf8 = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);

    public IReadOnlyList<string> GetOutputPaths(string folder, string? fileName = null) =>
    [
        Path.Combine(folder, string.IsNullOrWhiteSpace(fileName) ? "folder-comparison.html" : FolderReportNames.NormalizeUserFileName(fileName))
    ];

    public IReadOnlyList<string> Export(
        string folder,
        FolderComparisonResult result,
        IReadOnlyDictionary<string, IReadOnlyList<DiffRow>>? details = null,
        string? fileName = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(folder);
        Directory.CreateDirectory(folder);
        var path = GetOutputPaths(folder, fileName)[0];
        File.WriteAllText(path, BuildHtml(result, details ?? new Dictionary<string, IReadOnlyList<DiffRow>>()), Utf8);
        return [path];
    }

    private static string BuildHtml(FolderComparisonResult result, IReadOnlyDictionary<string, IReadOnlyList<DiffRow>> details)
    {
        var builder = new StringBuilder();
        builder.AppendLine("<!DOCTYPE html>");
        builder.AppendLine("<html lang=\"ko\"><head><meta charset=\"utf-8\"><title>CS.Decomp 폴더 비교</title>");
        builder.AppendLine("<style>");
        builder.AppendLine("body{font-family:Segoe UI,Malgun Gothic,sans-serif;margin:24px;color:#1f2933;background:#f4f6f8}");
        builder.AppendLine("h1{font-size:22px;margin:0 0 12px}.paths{background:#fff;border:1px solid #d8dee4;border-radius:8px;padding:12px 16px;line-height:1.7}");
        builder.AppendLine(".summary{display:flex;flex-wrap:wrap;gap:14px;margin:16px 0;font-size:16px}");
        builder.AppendLine(".summary strong{font-size:18px}.total{color:#0b2344}.same{color:#0d7a4f}.modified{color:#c2410c}.only-a{color:#c5221f}.only-b{color:#0f766e}.error{color:#9f1239}");
        builder.AppendLine("button{font:inherit;background:#0b2344;color:#fff;border:2px solid #1a9ca8;border-radius:4px;padding:6px 12px;cursor:pointer}");
        builder.AppendLine("table.files{border-collapse:collapse;width:100%;background:#fff}table.files td,table.files th{padding:6px 8px;text-align:left;vertical-align:top}table.files th{background:#f4f6f8;border-bottom:1px solid #e6eaef}");
        builder.AppendLine("tr.identical{display:none}body.show-identical tr.identical{display:table-row}");
        builder.AppendLine("details{background:#fff;border:1px solid #d8dee4;border-radius:8px;margin:12px 0;padding:8px 12px}details.identical{display:none}body.show-identical details.identical{display:block}");
        builder.AppendLine(".tree-panel{position:relative;background:#f7f8fa;border:1px solid #e6e8ec;border-radius:10px;margin:16px 0;padding:8px 8px 12px}");
        builder.AppendLine(".tree-bar{display:flex;justify-content:flex-end;gap:4px;min-height:28px}");
        builder.AppendLine("button.tree-tool{width:26px;height:26px;padding:0;background:#fff;color:#4b5563;border:1px solid #e5e7eb;border-radius:6px;line-height:22px}");
        builder.AppendLine("ul.tree,ul.tree ul{list-style:none;margin:0;padding:0}ul.tree ul{margin-left:7px;padding-left:14px;border-left:1px solid #e4e7eb}");
        builder.AppendLine("ul.tree summary,ul.tree .file-row{display:flex;align-items:center;gap:6px;min-height:28px;padding:2px 8px;border-radius:8px}");
        builder.AppendLine("ul.tree summary{cursor:pointer}ul.tree summary::-webkit-details-marker{display:none}ul.tree summary::marker{content:''}");
        builder.AppendLine(".chev{width:0;height:0;border-top:4px solid transparent;border-bottom:4px solid transparent;border-left:5px solid #6b7280}");
        builder.AppendLine("details.folder[open]>summary>.chev{border:0;border-left:4px solid transparent;border-right:4px solid transparent;border-top:5px solid #6b7280}");
        builder.AppendLine(".chev-gap{width:5px;height:8px;display:inline-block}.tree-name{color:#1f2933;text-decoration:none}");
        builder.AppendLine(".pill{margin-left:auto;border-radius:999px;padding:0 8px;font-size:12px;line-height:18px;font-family:Segoe UI,Malgun Gothic,sans-serif}");
        builder.AppendLine(".pill.only-b{background:#e7f6ee;color:#17803d}.pill.only-a{background:#e8f0fe;color:#0b57d0}.pill.modified{background:#fff6d8;color:#8a5a00}");
        builder.AppendLine(".pill.error{background:#fdecec;color:#c5221f}.pill.same,.pill.total{background:#f3f4f6;color:#6b7280}");
        builder.AppendLine("li.identical{display:none}body.show-identical li.identical{display:block}");
        builder.AppendLine("table.merge{border-collapse:collapse;width:100%;font-family:Consolas,Malgun Gothic,monospace;font-size:12px}table.merge td{padding:1px 8px;white-space:pre-wrap;word-break:break-all}");
        builder.AppendLine("table.merge td.num{width:48px;color:#656d76;text-align:right;background:#f6f8fa}");
        builder.AppendLine("tr.added td.code{background:#d9f8e3}tr.deleted td.code{background:#ffe1e0}tr.modified td.code{background:#fff4cc}");
        builder.AppendLine(CodeSyntax.HighlightCss);
        builder.AppendLine("a{color:#0b57d0}code{white-space:pre-wrap}");
        builder.AppendLine("</style></head><body>");
        builder.AppendLine("<h1>CS.Decomp 폴더 비교</h1>");
        builder.Append("<div class=\"paths\"><div>기준 폴더(A): ").Append(Encode(result.LeftRoot)).AppendLine("</div>");
        builder.Append("<div>비교 폴더(B): ").Append(Encode(result.RightRoot)).AppendLine("</div></div>");
        builder.AppendLine("<div class=\"summary\">");
        Summary(builder, "total", "전체", result.Total);
        Summary(builder, "same", "동일", result.IdenticalCount);
        Summary(builder, "modified", "수정됨", result.ModifiedCount);
        Summary(builder, "only-a", "A에만 존재", result.OnlyInACount);
        Summary(builder, "only-b", "B에만 존재", result.OnlyInBCount);
        Summary(builder, "error", "비교 오류", result.ErrorCount);
        builder.AppendLine("</div>");
        builder.AppendLine("<p><button type=\"button\" id=\"toggle-all\" onclick=\"toggleIdentical()\">전체 보기</button> <button type=\"button\" onclick=\"setDetails(true)\">전체 상세 펼치기</button> <button type=\"button\" onclick=\"setDetails(false)\">전체 상세 접기</button></p>");
        AppendTree(builder, result);
        builder.AppendLine("<table class=\"files\"><thead><tr><th>상대 경로</th><th>상태</th><th>차이점</th><th>바이너리</th><th>오류</th><th>상세</th></tr></thead><tbody>");
        for (var index = 0; index < result.Files.Count; index++)
        {
            var file = result.Files[index];
            var anchor = "diff-" + (index + 1);
            var hidden = file.Status == FolderFileStatus.Identical ? "identical" : "changed";
            builder.Append("<tr class=\"").Append(hidden).Append("\"><td>").Append(Encode(file.RelativePath)).Append("</td><td>");
            builder.Append("<span class=\"").Append(StatusClass(file.Status)).Append("\">").Append(Encode(file.StatusText)).Append("</span></td><td>");
            builder.Append(Encode(DiffLabel(file))).Append("</td><td>").Append(Encode(BinaryLabel(file))).Append("</td><td>");
            builder.Append(Encode(string.IsNullOrWhiteSpace(file.ErrorMessage) ? "-" : file.ErrorMessage)).Append("</td><td>");
            builder.Append("<a href=\"#").Append(anchor).Append("\" onclick=\"openDiff('").Append(anchor).Append("')\">Diff 보기</a></td></tr>");
            builder.AppendLine();
        }

        builder.AppendLine("</tbody></table>");
        for (var index = 0; index < result.Files.Count; index++)
        {
            var file = result.Files[index];
            var anchor = "diff-" + (index + 1);
            var hidden = file.Status == FolderFileStatus.Identical ? " identical" : "";
            builder.Append("<details id=\"").Append(anchor).Append("\" class=\"diff").Append(hidden).Append("\">");
            builder.Append("<summary>").Append(Encode(file.RelativePath)).Append(" · ").Append(Encode(file.StatusText)).AppendLine("</summary>");
            builder.Append("<p>").Append(Encode(AbsenceNote(file))).AppendLine("</p>");
            if (!string.IsNullOrWhiteSpace(file.ErrorMessage))
            {
                builder.Append("<p class=\"error\">").Append(Encode(file.ErrorMessage)).AppendLine("</p>");
            }

            if (details.TryGetValue(file.RelativePath, out var rows) && rows.Count > 0)
            {
                var leftComments = CodeSyntax.BlockCommentStarts(rows.Select(row => row.LeftText).ToList(), csharp: false);
                var rightComments = CodeSyntax.BlockCommentStarts(rows.Select(row => row.RightText).ToList(), csharp: false);
                builder.AppendLine("<table class=\"merge\"><tbody>");
                for (var rowIndex = 0; rowIndex < rows.Count; rowIndex++)
                {
                    var row = rows[rowIndex];
                    builder.Append("<tr class=\"").Append(KindClass(row.Kind)).Append("\"><td class=\"num\">");
                    builder.Append(row.LeftLineNumber?.ToString() ?? "").Append("</td><td class=\"code\">");
                    CodeSyntax.AppendHighlighted(builder, row.LeftText, csharp: false, leftComments[rowIndex]);
                    builder.Append("</td><td class=\"num\">").Append(row.RightLineNumber?.ToString() ?? "").Append("</td><td class=\"code\">");
                    CodeSyntax.AppendHighlighted(builder, row.RightText, csharp: false, rightComments[rowIndex]);
                    builder.AppendLine("</td></tr>");
                }

                builder.AppendLine("</tbody></table>");
            }
            else if (file.Status == FolderFileStatus.Identical)
            {
                builder.AppendLine("<p>바이너리 해시가 같아 소스가 동일합니다. 전체 소스는 리포트에 다시 넣지 않았습니다.</p>");
            }

            builder.AppendLine("</details>");
        }

        builder.AppendLine("<script>");
        builder.AppendLine("function toggleIdentical(){var on=document.body.classList.toggle('show-identical');var button=document.getElementById('toggle-all');if(button){button.textContent=on?'변경만 보기':'전체 보기';}}");
        builder.AppendLine("function setTree(open){document.querySelectorAll('details.folder').forEach(function(el){el.open=open;});}");
        builder.AppendLine("function setDetails(open){document.querySelectorAll('details.diff').forEach(function(el){el.open=open;});}");
        builder.AppendLine("function openDiff(id){var el=document.getElementById(id);if(!el){return;}if(el.classList.contains('identical')){document.body.classList.add('show-identical');var button=document.getElementById('toggle-all');if(button){button.textContent='변경만 보기';}}if(el.tagName==='DETAILS'){el.open=true;}el.scrollIntoView({block:'start'});}");
        builder.AppendLine("</script></body></html>");
        return builder.ToString();
    }

    private const string FolderIcon = "<svg class=\"ico\" width=\"16\" height=\"16\" viewBox=\"0 0 16 16\" aria-hidden=\"true\"><path fill=\"#E8A317\" d=\"M1.4 3.4h4.8l1.2 1.4H14.6v8.2H1.4z\"/><path fill=\"#F6C453\" d=\"M1.4 6.2h13.2v6.8H1.4z\"/></svg>";

    private const string FileIcon = "<svg class=\"ico\" width=\"16\" height=\"16\" viewBox=\"0 0 16 16\" aria-hidden=\"true\"><path fill=\"#9AA3AF\" d=\"M4 1.4h5.1L13 5.2V14.6H4z\"/><path fill=\"#fff\" d=\"M9.1 1.6V5.3H13\"/></svg>";

    private static void AppendTree(StringBuilder builder, FolderComparisonResult result)
    {
        builder.AppendLine("<div class=\"tree-panel\">");
        builder.AppendLine("<div class=\"tree-bar\"><button type=\"button\" class=\"tree-tool\" onclick=\"setTree(true)\" title=\"모두 펼치기\">∨</button><button type=\"button\" class=\"tree-tool\" onclick=\"setTree(false)\" title=\"모두 접기\">∧</button></div>");
        builder.AppendLine("<ul class=\"tree\">");
        AppendTreeNodes(builder, BuildTree(result).Children);
        builder.AppendLine("</ul></div>");
    }

    private static void AppendTreeNodes(StringBuilder builder, IEnumerable<ReportNode> nodes)
    {
        foreach (var node in nodes.OrderBy(child => child.IsFile).ThenBy(child => child.Name, StringComparer.OrdinalIgnoreCase))
        {
            var hidden = node.OnlyIdentical ? " class=\"identical\"" : "";
            if (node.IsFile && node.File is not null)
            {
                var anchor = "diff-" + node.Number;
                var css = StatusClass(node.File.Status);
                builder.Append("<li").Append(hidden).Append("><div class=\"file-row\"><span class=\"chev-gap\"></span>").Append(FileIcon);
                builder.Append("<a class=\"tree-name\" href=\"#").Append(anchor).Append("\" onclick=\"openDiff('").Append(anchor).Append("')\">");
                builder.Append(Encode(node.Name)).Append("</a><span class=\"pill ").Append(css).Append("\">");
                builder.Append(Encode(FolderStatusMarks.Badge(node.File.Status))).AppendLine("</span></div></li>");
                continue;
            }

            builder.Append("<li").Append(hidden).AppendLine("><details class=\"folder\" open><summary><span class=\"chev\"></span>");
            builder.Append(FolderIcon).Append("<span class=\"tree-name\">").Append(Encode(node.Name)).AppendLine("</span></summary><ul>");
            AppendTreeNodes(builder, node.Children);
            builder.AppendLine("</ul></details></li>");
        }
    }

    private static ReportNode BuildTree(FolderComparisonResult result)
    {
        var root = new ReportNode();
        var folders = new Dictionary<string, ReportNode>(StringComparer.OrdinalIgnoreCase);
        for (var index = 0; index < result.Files.Count; index++)
        {
            var file = result.Files[index];
            var parts = file.RelativePath.Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            var parent = root;
            var key = "";
            for (var partIndex = 0; partIndex < parts.Length; partIndex++)
            {
                var part = parts[partIndex];
                if (part.Length == 0)
                {
                    continue;
                }

                var isFile = partIndex == parts.Length - 1;
                key = key.Length == 0 ? part : key + "\\" + part;
                if (isFile)
                {
                    parent.Children.Add(new ReportNode { Name = part, IsFile = true, File = file, Number = index + 1 });
                    continue;
                }

                if (!folders.TryGetValue(key, out var folder))
                {
                    folder = new ReportNode { Name = part };
                    folders[key] = folder;
                    parent.Children.Add(folder);
                }

                parent = folder;
            }
        }

        return root;
    }

    private sealed class ReportNode
    {
        public string Name { get; init; } = "";

        public bool IsFile { get; init; }

        public FolderFileResult? File { get; init; }

        public int Number { get; init; }

        public List<ReportNode> Children { get; } = [];

        public bool OnlyIdentical =>
            IsFile
                ? File?.Status == FolderFileStatus.Identical
                : Children.Count > 0 && Children.All(child => child.OnlyIdentical);
    }

    private static void Summary(StringBuilder builder, string css, string label, int count)
    {
        builder.Append("<span class=\"").Append(css).Append("\">").Append(Encode(label)).Append(" <strong>").Append(count).Append("</strong></span>");
    }

    private static string StatusClass(FolderFileStatus status) => status switch
    {
        FolderFileStatus.Identical => "same",
        FolderFileStatus.Modified => "modified",
        FolderFileStatus.OnlyInA => "only-a",
        FolderFileStatus.OnlyInB => "only-b",
        FolderFileStatus.Error => "error",
        _ => "total"
    };

    private static string DiffLabel(FolderFileResult file) =>
        file.Status is FolderFileStatus.Identical or FolderFileStatus.Modified ? file.ChangeCount.ToString() : "-";

    private static string BinaryLabel(FolderFileResult file)
    {
        if (file.LeftPath is null && file.RightPath is null)
        {
            return "확인 불가";
        }

        if (file.LeftPath is null)
        {
            return "B에만 존재";
        }

        if (file.RightPath is null)
        {
            return "A에만 존재";
        }

        if (string.IsNullOrWhiteSpace(file.LeftHash) || string.IsNullOrWhiteSpace(file.RightHash))
        {
            return "확인 불가";
        }

        return file.BinaryIdentical ? "동일" : "변경";
    }

    private static string AbsenceNote(FolderFileResult file) => file.Status switch
    {
        FolderFileStatus.OnlyInA => "B 폴더에 이 파일이 없습니다.",
        FolderFileStatus.OnlyInB => "A 폴더에 이 파일이 없습니다.",
        FolderFileStatus.Error => "이 파일은 비교 오류입니다.",
        FolderFileStatus.Pending or FolderFileStatus.Running => "이 파일은 아직 비교가 끝나지 않았습니다.",
        _ => "기준 A와 비교 B의 디컴파일 소스입니다."
    };

    private static string KindClass(DiffChangeKind kind) => kind switch
    {
        DiffChangeKind.Added => "added",
        DiffChangeKind.Deleted => "deleted",
        DiffChangeKind.Modified => "modified",
        _ => "unchanged"
    };

    private static string Encode(string? value) => WebUtility.HtmlEncode(value ?? "");
}
