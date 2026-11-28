namespace ChemSculptor.Reporting;

/// <summary>
/// 与渲染格式无关的报告中间表示。
/// 同一文档可以渲染为 Markdown、JSON 或未来的其他格式。
/// </summary>
public sealed class ReportDocument
{
    /// <summary>报告契约模式版本。</summary>
    public string SchemaVersion { get; set; } = ReportContractVersions.Current;

    /// <summary>报告文档标识。</summary>
    public string DocumentId { get; set; } = string.Empty;

    /// <summary>触发文档的成果包请求标识。</summary>
    public string RequestId { get; set; } = string.Empty;

    /// <summary>科学成果标识。</summary>
    public string ResultId { get; set; } = string.Empty;

    /// <summary>文档所依据的成果包范围。</summary>
    public ReportPackageScope? Scope { get; set; }

    /// <summary>文档所依据的证据快照标识。</summary>
    public string SnapshotId { get; set; } = string.Empty;

    /// <summary>文档所依据的证据快照 SHA-256。</summary>
    public string SnapshotSha256 { get; set; } = string.Empty;

    /// <summary>报告标题。</summary>
    public string Title { get; set; } = string.Empty;

    /// <summary>报告用途剖面。</summary>
    public ReportPackageProfile Profile { get; set; } =
        ReportPackageProfile.Standard;

    /// <summary>文档摘要。</summary>
    public string Summary { get; set; } = string.Empty;

    /// <summary>证据完整性。</summary>
    public ReportEvidenceCompleteness Completeness { get; set; } =
        ReportEvidenceCompleteness.Insufficient;

    /// <summary>报告章节。</summary>
    public List<ReportSection> Sections { get; set; } =
        new List<ReportSection>();

    /// <summary>文档生成时间。</summary>
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;

    /// <summary>报告层附加信息。</summary>
    public Dictionary<string, string> Metadata { get; set; } =
        new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
}

/// <summary>报告中的一个章节。</summary>
public sealed class ReportSection
{
    /// <summary>稳定的章节标识。</summary>
    public string Id { get; set; } = string.Empty;

    /// <summary>章节标题。</summary>
    public string Title { get; set; } = string.Empty;

    /// <summary>章节排序值；数值小的在前。</summary>
    public int Order { get; set; }

    /// <summary>章节摘要。</summary>
    public string Summary { get; set; } = string.Empty;

    /// <summary>章节内容块。</summary>
    public List<ReportContentBlock> Blocks { get; set; } =
        new List<ReportContentBlock>();

    /// <summary>章节来源提供者标识。</summary>
    public string ProviderId { get; set; } = string.Empty;

    /// <summary>章节附加信息。</summary>
    public Dictionary<string, string> Metadata { get; set; } =
        new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
}

/// <summary>
/// 报告内容块。
/// 使用统一合同承载不同块类型，避免领域提供者直接输出 Markdown。
/// </summary>
public sealed class ReportContentBlock
{
    /// <summary>稳定的内容块标识。</summary>
    public string Id { get; set; } = string.Empty;

    /// <summary>内容块类别。</summary>
    public ReportContentBlockKind Kind { get; set; } =
        ReportContentBlockKind.Paragraph;

    /// <summary>内容块标题。</summary>
    public string Title { get; set; } = string.Empty;

    /// <summary>正文、公式、说明或附录文本。</summary>
    public string Text { get; set; } = string.Empty;

    /// <summary>键值内容。</summary>
    public Dictionary<string, string> Values { get; set; } =
        new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

    /// <summary>表格列名，按显示顺序保存。</summary>
    public List<string> Columns { get; set; } = new List<string>();

    /// <summary>表格数据行。</summary>
    public List<ReportDataRow> Rows { get; set; } =
        new List<ReportDataRow>();

    /// <summary>与内容块关联的成果包文件。</summary>
    public List<ReportContentFileReference> Files { get; set; } =
        new List<ReportContentFileReference>();

    /// <summary>
    /// 该内容块是否表达科学结论。
    /// 为 true 时必须提供证据引用，否则渲染器不得把它作为科学结论输出。
    /// </summary>
    public bool IsScientificClaim { get; set; }

    /// <summary>支持该内容块的证据引用。</summary>
    public List<ReportEvidenceReference> EvidenceReferences { get; set; } =
        new List<ReportEvidenceReference>();

    /// <summary>内容块附加信息，例如单位、图注和生成参数。</summary>
    public Dictionary<string, string> Metadata { get; set; } =
        new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
}

/// <summary>报告表格中的一行。</summary>
public sealed class ReportDataRow
{
    /// <summary>按列顺序保存的单元格文本。</summary>
    public List<string> Cells { get; set; } = new List<string>();

    /// <summary>
    /// 该行是否包含科学数值。
    /// 为 true 时必须提供证据引用，否则渲染器不得把该行作为科学结果输出。
    /// </summary>
    public bool IsScientificValue { get; set; }

    /// <summary>支持该行数值的证据或工件引用。</summary>
    public List<ReportEvidenceReference> EvidenceReferences { get; set; } =
        new List<ReportEvidenceReference>();

    /// <summary>行附加信息。</summary>
    public Dictionary<string, string> Metadata { get; set; } =
        new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
}

/// <summary>
/// 报告内容或数值所依据的稳定证据引用。
/// 引用必须指向持久化证据、科学数据记录或文件工件，不能使用显示文本代替。
/// </summary>
public sealed class ReportEvidenceReference
{
    /// <summary>稳定证据引用标识，例如 job:job-1 或 artifact:artifact-1。</summary>
    public string EvidenceId { get; set; } = string.Empty;

    /// <summary>证据类别。</summary>
    public string EvidenceType { get; set; } = string.Empty;

    /// <summary>来源记录标识。</summary>
    public string SourceId { get; set; } = string.Empty;

    /// <summary>文件工件标识；不是文件时为空。</summary>
    public string ArtifactId { get; set; } = string.Empty;

    /// <summary>证据位置、包内路径或记录字段。</summary>
    public string Location { get; set; } = string.Empty;

    /// <summary>可选的证据说明。</summary>
    public string Description { get; set; } = string.Empty;
}

/// <summary>报告内容块引用的成果包文件。</summary>
public sealed class ReportContentFileReference
{
    /// <summary>成果包内相对路径。</summary>
    public string PackagePath { get; set; } = string.Empty;

    /// <summary>文件显示名称。</summary>
    public string DisplayName { get; set; } = string.Empty;

    /// <summary>文件媒体类型。</summary>
    public string MediaType { get; set; } = "application/octet-stream";

    /// <summary>文件说明或图注。</summary>
    public string Caption { get; set; } = string.Empty;
}
