using System.Globalization;
using System.Text;

namespace ChemSculptor.Reporting;

/// <summary>把 ReportDocument 渲染为确定性 Markdown。</summary>
public interface IReportMarkdownRenderer
{
    /// <summary>渲染 Markdown 文本，不访问证据快照或仓储。</summary>
    string Render(ReportDocument document);

    /// <summary>以 UTF-8 无 BOM 写入 report.md。</summary>
    Task RenderToFileAsync(
        ReportDocument document,
        string filePath,
        CancellationToken cancellationToken = default);
}

/// <summary>
/// 确定性 Markdown 渲染器。
/// 只消费 ReportDocument，不包含 Workflow、程序或化学领域分支。
/// </summary>
public sealed class ReportMarkdownRenderer : IReportMarkdownRenderer
{
    private static readonly RenderChapter[] Chapters = new[]
    {
        new RenderChapter(
            "案例概况",
            new[] { ReportSectionIds.CaseOverview }),
        new RenderChapter(
            "1. 输入识别",
            new[] { ReportSectionIds.InputIdentification }),
        new RenderChapter(
            "2. 计算设定",
            new[] { ReportSectionIds.CalculationSettings }),
        new RenderChapter(
            "3. 各阶段结果",
            new[] { ReportSectionIds.StageResults }),
        new RenderChapter(
            "4. 异常与修正",
            new[]
            {
                ReportSectionIds.Anomalies,
                ReportSectionIds.Recovery
            }),
        new RenderChapter(
            "5. 文件位置",
            new[] { ReportSectionIds.FileIndex }),
        new RenderChapter(
            "6. 复现方法",
            new[] { ReportSectionIds.ReproductionInfo }),
        new RenderChapter(
            "7. 局限",
            new[] { ReportSectionIds.KnownLimitations }),
        new RenderChapter(
            "附录 A：执行时间线",
            new[] { ReportSectionIds.ExecutionTimeline }),
        new RenderChapter(
            "附录 B：阶段详情",
            new[] { ReportSectionIds.StageDetails }),
        new RenderChapter(
            "附录 C：作业状态",
            new[] { ReportSectionIds.JobStatus }),
        new RenderChapter(
            "附录 D：验证",
            new[] { ReportSectionIds.Validation })
    };

    /// <inheritdoc />
    public string Render(ReportDocument document)
    {
        if (document == null)
        {
            throw new ArgumentNullException(nameof(document));
        }

        StringBuilder builder = new StringBuilder();
        RenderContext context = new RenderContext();

        WriteFrontMatter(builder, document, context);

        HashSet<string> renderedSectionIds =
            new HashSet<string>(StringComparer.Ordinal);

        foreach (RenderChapter chapter in Chapters)
        {
            List<ReportSection> sections = document.Sections
                .Where(section => chapter.SectionIds.Contains(
                    section.Id,
                    StringComparer.Ordinal))
                .OrderBy(section => section.Order)
                .ThenBy(section => section.Id, StringComparer.Ordinal)
                .ToList();

            if (sections.Count == 0)
            {
                continue;
            }

            WriteLine(builder, "## " + EscapeInline(chapter.Heading));
            WriteLine(builder);

            foreach (ReportSection section in sections)
            {
                renderedSectionIds.Add(section.Id);
                int blockLevel = sections.Count > 1 ? 3 : 2;
                if (sections.Count > 1)
                {
                    WriteLine(builder, "### " + EscapeInline(section.Title));
                    WriteLine(builder);
                }

                RenderBlocks(builder, section, blockLevel, context);
            }
        }

        List<ReportSection> otherSections = document.Sections
            .Where(section => !renderedSectionIds.Contains(section.Id))
            .OrderBy(section => section.Order)
            .ThenBy(section => section.Id, StringComparer.Ordinal)
            .ToList();

        if (otherSections.Count > 0)
        {
            WriteLine(builder, "## 其他章节");
            WriteLine(builder);
            foreach (ReportSection section in otherSections)
            {
                WriteLine(builder, "### " + EscapeInline(
                    string.IsNullOrWhiteSpace(section.Title)
                        ? section.Id
                        : section.Title));
                WriteLine(builder);
                RenderBlocks(builder, section, 4, context);
            }
        }

        WriteEvidenceAudit(builder, context);
        return FinalizeMarkdown(builder.ToString());
    }

    /// <inheritdoc />
    public async Task RenderToFileAsync(
        ReportDocument document,
        string filePath,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(filePath))
        {
            throw new ArgumentException("报告文件路径不能为空。", nameof(filePath));
        }

        string markdown = Render(document);
        string? directory = Path.GetDirectoryName(filePath);
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        await File.WriteAllTextAsync(
            filePath,
            markdown,
            new UTF8Encoding(encoderShouldEmitUTF8Identifier: false),
            cancellationToken);
    }

    private static void WriteFrontMatter(
        StringBuilder builder,
        ReportDocument document,
        RenderContext context)
    {
        string title = string.IsNullOrWhiteSpace(document.Title)
            ? "计算报告"
            : document.Title.Trim();
        WriteLine(builder, "# " + EscapeInline(title));
        WriteLine(builder);

        if (!string.IsNullOrWhiteSpace(document.Summary))
        {
            string summaryEvidence = GetMetadata(
                document,
                "report.summary.evidence");
            if (string.IsNullOrWhiteSpace(summaryEvidence))
            {
                context.UnsupportedContent.Add(
                    "document/summary：报告摘要缺少证据引用。");
                WriteLine(builder, "> 报告摘要缺少证据引用，未作为科学结论输出。");
            }
            else
            {
                WriteBlockQuote(builder, document.Summary);
                WriteLine(builder);
                WriteLine(builder, "> 证据引用："
                    + CodeSpan(summaryEvidence));
            }

            WriteLine(builder);
        }

        WriteLine(builder, "| 字段 | 值 |");
        WriteLine(builder, "|---|---|");
        WriteTableRow(builder, "文档 ID", document.DocumentId);
        WriteTableRow(builder, "请求 ID", document.RequestId);
        WriteTableRow(builder, "科学成果 ID", document.ResultId);
        WriteTableRow(builder, "快照 ID", document.SnapshotId);
        WriteTableRow(builder, "快照 SHA-256", document.SnapshotSha256);
        WriteTableRow(builder, "报告剖面", document.Profile.ToString());
        WriteTableRow(builder, "证据完整性", document.Completeness.ToString());
        WriteTableRow(
            builder,
            "证据时间截面",
            ReportSectionProviderHelpers.FormatDate(document.CreatedAt));
        WriteLine(builder);
    }

    private static void WriteTableRow(
        StringBuilder builder,
        string key,
        string? value)
    {
        WriteLine(
            builder,
            "| " + EscapeTableCell(key) + " | "
                + EscapeTableCell(value) + " |");
    }

    private static void RenderBlocks(
        StringBuilder builder,
        ReportSection section,
        int headingLevel,
        RenderContext context)
    {
        foreach (ReportContentBlock block in section.Blocks)
        {
            RenderBlock(builder, section, block, headingLevel, context);
        }
    }

    private static void RenderBlock(
        StringBuilder builder,
        ReportSection section,
        ReportContentBlock block,
        int headingLevel,
        RenderContext context)
    {
        if (block == null)
        {
            return;
        }

        int level = Math.Min(6, Math.Max(2, headingLevel));
        string headingPrefix = new string('#', level);
        bool hasTitle = block.Kind != ReportContentBlockKind.Heading
            && !string.IsNullOrWhiteSpace(block.Title);

        if (hasTitle)
        {
            WriteLine(builder, headingPrefix + " " + EscapeInline(block.Title));
            WriteLine(builder);
        }

        switch (block.Kind)
        {
            case ReportContentBlockKind.Table:
            case ReportContentBlockKind.ArtifactTable:
                RenderTable(builder, section, block, context);
                WriteBlockEvidence(builder, block);
                break;

            case ReportContentBlockKind.KeyValueGrid:
                RenderKeyValueGrid(builder, block);
                WriteBlockEvidence(builder, block);
                break;

            case ReportContentBlockKind.Figure:
                RenderFigure(builder, block);
                WriteBlockEvidence(builder, block);
                break;

            case ReportContentBlockKind.Formula:
                RenderFormula(builder, block);
                WriteBlockEvidence(builder, block);
                break;

            case ReportContentBlockKind.Callout:
                RenderCallout(builder, block);
                WriteBlockEvidence(builder, block);
                break;

            case ReportContentBlockKind.MissingData:
                RenderMissingData(builder, block);
                WriteBlockEvidence(builder, block);
                break;

            case ReportContentBlockKind.RawAppendix:
                RenderRawAppendix(builder, block);
                WriteBlockEvidence(builder, block);
                break;

            case ReportContentBlockKind.Heading:
                WriteLine(builder, headingPrefix + " "
                    + EscapeInline(string.IsNullOrWhiteSpace(block.Title)
                        ? block.Text
                        : block.Title));
                WriteLine(builder);
                break;

            default:
                RenderParagraph(builder, section, block, context);
                break;
        }

        WriteLine(builder);
    }

    private static void RenderParagraph(
        StringBuilder builder,
        ReportSection section,
        ReportContentBlock block,
        RenderContext context)
    {
        if (block.IsScientificClaim
            && (block.EvidenceReferences == null
                || block.EvidenceReferences.Count == 0))
        {
            context.UnsupportedContent.Add(
                section.Id + "/" + block.Id + "：科学陈述缺少证据引用。");
            WriteLine(builder, "> 未引用证据的科学陈述已省略。");
            return;
        }

        if (string.IsNullOrWhiteSpace(block.Text))
        {
            return;
        }

        WriteLine(builder, NormalizeParagraph(block.Text));
        WriteBlockEvidence(builder, block);
    }

    private static void RenderKeyValueGrid(
        StringBuilder builder,
        ReportContentBlock block)
    {
        if (block.Values == null || block.Values.Count == 0)
        {
            WriteLine(builder, "> 未提供键值数据。");
            return;
        }

        WriteLine(builder, "| 字段 | 值 |");
        WriteLine(builder, "|---|---|");
        foreach (KeyValuePair<string, string> pair in block.Values
            .OrderBy(pair => pair.Key, StringComparer.Ordinal))
        {
            WriteTableRow(builder, pair.Key, pair.Value);
        }
    }

    private static void RenderTable(
        StringBuilder builder,
        ReportSection section,
        ReportContentBlock block,
        RenderContext context)
    {
        if (block.Columns == null || block.Columns.Count == 0)
        {
            WriteLine(builder, "> 表格没有列定义。");
            return;
        }

        List<ReportDataRow> rows = block.Rows ?? new List<ReportDataRow>();
        bool includeEvidenceColumn = rows.Any(
            row => row.EvidenceReferences != null
                && row.EvidenceReferences.Count > 0)
            || rows.Any(row => row.IsScientificValue);

        string header = "| "
            + string.Join(
                " | ",
                block.Columns.Select(EscapeTableCell))
            + (includeEvidenceColumn ? " | 证据引用" : string.Empty)
            + " |";
        string separator = "|"
            + string.Join(
                "|",
                block.Columns.Select(_ => "---"))
            + (includeEvidenceColumn ? "|---" : string.Empty)
            + "|";

        WriteLine(builder, header);
        WriteLine(builder, separator);

        int omitted = 0;
        foreach (ReportDataRow row in rows)
        {
            if (row == null)
            {
                continue;
            }

            List<ReportEvidenceReference> references =
                row.EvidenceReferences ?? new List<ReportEvidenceReference>();

            if (row.IsScientificValue)
            {
                context.ScientificValueRows++;
                if (references.Count == 0)
                {
                    context.OmittedValueRows++;
                    context.UnsupportedContent.Add(
                        section.Id + "/" + block.Id
                        + "：科学数值行缺少证据引用。");
                    omitted++;
                    continue;
                }

                context.CitedValueRows++;
            }

            List<string> cells = NormalizeCells(
                row.Cells,
                block.Columns.Count);
            string line = "| "
                + string.Join(" | ", cells.Select(EscapeTableCell));
            if (includeEvidenceColumn)
            {
                line += " | " + EscapeTableCell(
                    FormatReferences(references));
            }

            line += " |";
            WriteLine(builder, line);
        }

        if (omitted > 0)
        {
            WriteLine(builder, "> 未引用证据的科学数值行已省略："
                + omitted.ToString(CultureInfo.InvariantCulture)
                + "。");
        }
    }

    private static List<string> NormalizeCells(
        List<string>? cells,
        int columnCount)
    {
        List<string> normalized = new List<string>(columnCount);
        for (int index = 0; index < columnCount; index++)
        {
            string value = cells != null && index < cells.Count
                ? cells[index]
                : string.Empty;
            normalized.Add(value ?? string.Empty);
        }

        return normalized;
    }

    private static void RenderFigure(
        StringBuilder builder,
        ReportContentBlock block)
    {
        if (block.Files == null || block.Files.Count == 0)
        {
            WriteLine(builder, "> 图形内容没有关联文件。");
            return;
        }

        foreach (ReportContentFileReference file in block.Files
            .OrderBy(file => file.PackagePath, StringComparer.Ordinal))
        {
            string label = string.IsNullOrWhiteSpace(file.Caption)
                ? file.DisplayName
                : file.Caption;
            string alt = EscapeInline(label);
            if (file.MediaType?.StartsWith(
                    "image/",
                    StringComparison.OrdinalIgnoreCase) == true)
            {
                WriteLine(builder, "!["
                    + alt
                    + "](<"
                    + file.PackagePath
                    + ">)");
            }
            else
            {
                WriteLine(builder, "["
                    + alt
                    + "](<"
                    + file.PackagePath
                    + ">)");
            }

            if (!string.IsNullOrWhiteSpace(file.Caption))
            {
                WriteLine(builder);
                WriteLine(builder, "*" + EscapeInline(file.Caption) + "*");
            }

            WriteLine(builder);
        }
    }

    private static void RenderFormula(
        StringBuilder builder,
        ReportContentBlock block)
    {
        if (string.IsNullOrWhiteSpace(block.Text))
        {
            return;
        }

        WriteLine(builder, "$$");
        WriteLine(builder, NormalizeText(block.Text));
        WriteLine(builder, "$$");
    }

    private static void RenderCallout(
        StringBuilder builder,
        ReportContentBlock block)
    {
        if (!string.IsNullOrWhiteSpace(block.Text))
        {
            WriteBlockQuote(builder, block.Text);
        }
    }

    private static void RenderMissingData(
        StringBuilder builder,
        ReportContentBlock block)
    {
        WriteLine(builder, "> **缺失数据**");
        if (!string.IsNullOrWhiteSpace(block.Text))
        {
            WriteBlockQuote(builder, block.Text);
        }
    }

    private static void RenderRawAppendix(
        StringBuilder builder,
        ReportContentBlock block)
    {
        WriteLine(builder, "~~~text");
        WriteLine(builder, NormalizeText(block.Text));
        WriteLine(builder, "~~~");
    }

    private static void WriteBlockEvidence(
        StringBuilder builder,
        ReportContentBlock block)
    {
        if (block.EvidenceReferences == null
            || block.EvidenceReferences.Count == 0)
        {
            return;
        }

        WriteLine(builder);
        WriteLine(builder, "证据引用："
            + FormatReferences(block.EvidenceReferences));
    }

    private static string FormatReferences(
        IEnumerable<ReportEvidenceReference>? references)
    {
        if (references == null)
        {
            return string.Empty;
        }

        List<string> values = references
            .Where(reference => reference != null)
            .Select(reference =>
            {
                if (!string.IsNullOrWhiteSpace(reference.EvidenceId))
                {
                    return reference.EvidenceId.Trim();
                }

                if (!string.IsNullOrWhiteSpace(reference.ArtifactId))
                {
                    return "artifact:" + reference.ArtifactId.Trim();
                }

                if (!string.IsNullOrWhiteSpace(reference.SourceId))
                {
                    return reference.SourceId.Trim();
                }

                return string.Empty;
            })
            .Where(value => !string.IsNullOrWhiteSpace(value))
            .Distinct(StringComparer.Ordinal)
            .OrderBy(value => value, StringComparer.Ordinal)
            .Select(CodeSpan)
            .ToList();

        return string.Join("、", values);
    }

    private static void WriteEvidenceAudit(
        StringBuilder builder,
        RenderContext context)
    {
        WriteLine(builder, "## 附录 E：证据引用审计");
        WriteLine(builder);
        WriteLine(builder, "| 项目 | 数量 |");
        WriteLine(builder, "|---|---:|");
        WriteLine(builder, "| 科学数值行 | "
            + context.ScientificValueRows.ToString(
                CultureInfo.InvariantCulture)
            + " |");
        WriteLine(builder, "| 已引用 | "
            + context.CitedValueRows.ToString(
                CultureInfo.InvariantCulture)
            + " |");
        WriteLine(builder, "| 未引用并省略 | "
            + context.OmittedValueRows.ToString(
                CultureInfo.InvariantCulture)
            + " |");

        if (context.UnsupportedContent.Count > 0)
        {
            WriteLine(builder);
            WriteLine(builder, "### 未作为科学结论输出的内容");
            WriteLine(builder);
            foreach (string item in context.UnsupportedContent
                .Distinct(StringComparer.Ordinal)
                .OrderBy(value => value, StringComparer.Ordinal))
            {
                WriteLine(builder, "- " + EscapeInline(item));
            }
        }
    }

    private static void WriteBlockQuote(
        StringBuilder builder,
        string text)
    {
        string normalized = NormalizeText(text);
        foreach (string line in normalized.Split('\n'))
        {
            WriteLine(builder, "> " + line.TrimEnd());
        }
    }

    private static string NormalizeParagraph(string? value)
    {
        return NormalizeText(value ?? string.Empty).TrimEnd();
    }

    private static string EscapeInline(string? value)
    {
        string normalized = NormalizeText(value ?? string.Empty)
            .Replace("\n", " ", StringComparison.Ordinal)
            .Trim();
        return normalized.Replace("|", "\\|", StringComparison.Ordinal);
    }

    private static string EscapeTableCell(string? value)
    {
        string normalized = NormalizeText(value ?? string.Empty)
            .Replace("\n", "<br>", StringComparison.Ordinal)
            .Trim();
        return normalized.Replace("|", "\\|", StringComparison.Ordinal);
    }

    private static string CodeSpan(string? value)
    {
        char marker = (char)96;
        return marker + EscapeInline(value) + marker;
    }

    private static string NormalizeText(string value)
    {
        return value
            .Replace("\r\n", "\n", StringComparison.Ordinal)
            .Replace('\r', '\n')
            .Trim();
    }

    private static string FinalizeMarkdown(string markdown)
    {
        string normalized = NormalizeText(markdown);
        string[] lines = normalized.Split('\n');
        for (int index = 0; index < lines.Length; index++)
        {
            lines[index] = lines[index].TrimEnd(' ', '\t');
        }

        string result = string.Join("\n", lines).Trim('\n');
        return result + "\n";
    }

    private static string GetMetadata(
        ReportDocument document,
        string key)
    {
        if (document.Metadata != null
            && document.Metadata.TryGetValue(key, out string? value))
        {
            return value ?? string.Empty;
        }

        return string.Empty;
    }

    private static void WriteLine(StringBuilder builder, string? text = null)
    {
        builder.Append(text ?? string.Empty);
        builder.Append('\n');
    }

    private sealed class RenderChapter
    {
        public RenderChapter(string heading, string[] sectionIds)
        {
            Heading = heading;
            SectionIds = sectionIds;
        }

        public string Heading { get; }

        public string[] SectionIds { get; }
    }

    private sealed class RenderContext
    {
        public int ScientificValueRows { get; set; }

        public int CitedValueRows { get; set; }

        public int OmittedValueRows { get; set; }

        public List<string> UnsupportedContent { get; } =
            new List<string>();
    }
}
