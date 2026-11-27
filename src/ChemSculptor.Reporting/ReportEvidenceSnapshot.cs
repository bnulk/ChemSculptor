using ChemSculptor.Compute;
using ChemSculptor.ScientificData.Models;

namespace ChemSculptor.Reporting;

/// <summary>
/// 报告生成所依据的持久化证据快照。
/// 快照生成后不得从计算输出或实时作业状态重新填充字段。
/// </summary>
public sealed class ReportEvidenceSnapshot
{
    /// <summary>报告契约模式版本。</summary>
    public string SchemaVersion { get; set; } = ReportContractVersions.Current;

    /// <summary>快照标识。</summary>
    public string SnapshotId { get; set; } = string.Empty;

    /// <summary>触发快照的成果包请求标识。</summary>
    public string RequestId { get; set; } = string.Empty;

    /// <summary>科学成果标识。</summary>
    public string ResultId { get; set; } = string.Empty;

    /// <summary>根工作流标识；无法确定时为空。</summary>
    public string RootWorkflowId { get; set; } = string.Empty;

    /// <summary>冻结的成果包范围；旧证据快照可以为空。</summary>
    public ReportPackageScope? Scope { get; set; }

    /// <summary>冻结的报告请求。</summary>
    public ReportPackageRequest Request { get; set; } =
        new ReportPackageRequest();

    /// <summary>冻结的科学成果；缺失时为空。</summary>
    public ScientificResult? ScientificResult { get; set; }

    /// <summary>科学结论证据状态；科学成果缺失时为 Incomplete。</summary>
    public ReportEvidenceSectionStatus ScientificConclusionStatus
    {
        get;
        set;
    } = ReportEvidenceSectionStatus.Unknown;

    /// <summary>是否冻结到了可用于生成计算历史报告的工作流证据。</summary>
    public bool HasCalculationHistory { get; set; }

    /// <summary>计算历史证据状态。</summary>
    public ReportEvidenceSectionStatus CalculationHistoryStatus
    {
        get;
        set;
    } = ReportEvidenceSectionStatus.Unknown;

    /// <summary>冻结的根工作流证据账本；缺失时为空。</summary>
    public CalculationWorkflowEvidenceLedger? WorkflowLedger { get; set; }

    /// <summary>按声明顺序冻结的全部工作流阶段。</summary>
    public List<CalculationWorkflowStageEvidence> Stages { get; set; } =
        new List<CalculationWorkflowStageEvidence>();

    /// <summary>冻结的因果关系图；不存在时为空。</summary>
    public CalculationWorkflowCausalityGraph? Causality { get; set; }

    /// <summary>冻结的服务端文件清单；不存在时为空。</summary>
    public CalculationWorkflowArtifactManifest? ArtifactManifest { get; set; }

    /// <summary>
    /// 从已校验文件清单投影出的文件证据。
    /// 仅包含 VerifiedForAssembly 的文件，不代表文件已经复制进成果包。
    /// </summary>
    public List<ReportArtifactEvidence> Artifacts { get; set; } =
        new List<ReportArtifactEvidence>();

    /// <summary>科学成果关联作业的冻结证据。</summary>
    public List<ReportJobEvidence> Jobs { get; set; } =
        new List<ReportJobEvidence>();

    /// <summary>证据来源指纹，用于判断快照基于哪些持久化记录。</summary>
    public List<ReportSourceFingerprint> SourceFingerprints { get; set; } =
        new List<ReportSourceFingerprint>();

    /// <summary>证据查找和完整性检查发现的问题。</summary>
    public List<ReportEvidenceIssue> Issues { get; set; } =
        new List<ReportEvidenceIssue>();

    /// <summary>证据整体完整性。</summary>
    public ReportEvidenceCompleteness Completeness { get; set; } =
        ReportEvidenceCompleteness.Insufficient;

    /// <summary>快照创建时间。</summary>
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;

    /// <summary>规范快照 JSON 的 SHA-256；尚未计算时为空。</summary>
    public string SnapshotSha256 { get; set; } = string.Empty;
}

/// <summary>一个关联计算作业及其持久化证据。</summary>
public sealed class ReportJobEvidence
{
    /// <summary>计算作业标识；作业清单缺失时仍保留账本或关系图中的索引标识。</summary>
    public string JobId { get; set; } = string.Empty;

    /// <summary>该作业在报告中的角色，例如 original、recovery 或 source。</summary>
    public string Relationship { get; set; } = string.Empty;

    /// <summary>该作业在报告中的全部稳定角色，按字典序排列。</summary>
    public List<string> Relationships { get; set; } = new List<string>();

    /// <summary>所属阶段标识；无法确定时为空。</summary>
    public string StageId { get; set; } = string.Empty;

    /// <summary>是否已登记在根工作流账本中。</summary>
    public bool IsIndexed { get; set; }

    /// <summary>父作业标识；原始作业为空。</summary>
    public string ParentJobId { get; set; } = string.Empty;

    /// <summary>恢复或重试尝试序号。</summary>
    public int AttemptNumber { get; set; }

    /// <summary>作业清单状态；没有清单上下文时为 null。</summary>
    public CalculationWorkflowJobManifestStatus? ManifestStatus { get; set; }

    /// <summary>预期作业目录。</summary>
    public string JobDirectory { get; set; } = string.Empty;

    /// <summary>本次运行目录。</summary>
    public string RunDirectory { get; set; } = string.Empty;

    /// <summary>计算作业记录；缺失时为空。</summary>
    public CalculationJob? Job { get; set; }

    /// <summary>规范化计算结果；缺失时为空。</summary>
    public CalculationResult? Result { get; set; }

    /// <summary>计算结果验证报告；缺失时为空。</summary>
    public CalculationValidationReport? Validation { get; set; }

    /// <summary>参数审计；缺失时为空。</summary>
    public CalculationParameterAudit? ParameterAudit { get; set; }
}

/// <summary>报告证据中的一个稳定区段状态。</summary>
public enum ReportEvidenceSectionStatus
{
    /// <summary>尚未评估或旧快照没有该字段。</summary>
    Unknown,

    /// <summary>该区段证据完整。</summary>
    Complete,

    /// <summary>该区段仍有缺失或无法确认的证据。</summary>
    Incomplete,

    /// <summary>当前报告范围不要求该区段。</summary>
    NotApplicable
}

/// <summary>
/// 从服务端已验证清单投影出的文件证据。
/// 只描述可进入后续组装的服务器文件，不表示已经复制。
/// </summary>
public sealed class ReportArtifactEvidence
{
    /// <summary>稳定文件标识。</summary>
    public string ArtifactId { get; set; } = string.Empty;

    /// <summary>所属阶段标识。</summary>
    public string StageId { get; set; } = string.Empty;

    /// <summary>阶段声明顺序。</summary>
    public int StageOrder { get; set; }

    /// <summary>产生该文件的计算作业标识。</summary>
    public string CalculationJobId { get; set; } = string.Empty;

    /// <summary>恢复或重试尝试序号。</summary>
    public int AttemptNumber { get; set; }

    /// <summary>文件角色。</summary>
    public CalculationWorkflowArtifactRole Role { get; set; } =
        CalculationWorkflowArtifactRole.Other;

    /// <summary>相对于作业目录的逻辑路径。</summary>
    public string RelativePath { get; set; } = string.Empty;

    /// <summary>相对于成果包根目录的稳定路径。</summary>
    public string PackagePath { get; set; } = string.Empty;

    /// <summary>文件字节数。</summary>
    public long? Length { get; set; }

    /// <summary>传输媒体类型。</summary>
    public string MediaType { get; set; } = "application/octet-stream";

    /// <summary>文件内容的 SHA-256。</summary>
    public string Sha256 { get; set; } = string.Empty;

    /// <summary>文件来源类别。</summary>
    public CalculationWorkflowArtifactSourceKind SourceType { get; set; } =
        CalculationWorkflowArtifactSourceKind.ExistingFile;

    /// <summary>来源记录引用标识。</summary>
    public string SourceReferenceId { get; set; } = string.Empty;

    /// <summary>文件缺失时是否阻止档案被视为完整。</summary>
    public bool RequiredForCompleteness { get; set; }

    /// <summary>文件是否可以由工作流重新生成。</summary>
    public bool Reproducible { get; set; }

    /// <summary>是否允许客户端下载；只有已校验文件才会进入本投影。</summary>
    public bool IsDownloadAllowed { get; set; }

    /// <summary>清单状态；本投影固定为 VerifiedForAssembly。</summary>
    public CalculationWorkflowArtifactManifestStatus Status { get; set; } =
        CalculationWorkflowArtifactManifestStatus.VerifiedForAssembly;
}

/// <summary>一项持久化证据来源及其摘要。</summary>
public sealed class ReportSourceFingerprint
{
    /// <summary>来源类别，例如 scientific-result、job 或 validation。</summary>
    public string SourceType { get; set; } = string.Empty;

    /// <summary>来源记录标识。</summary>
    public string SourceId { get; set; } = string.Empty;

    /// <summary>来源内容 SHA-256；无法计算时为空。</summary>
    public string Sha256 { get; set; } = string.Empty;

    /// <summary>来源记录读取时间。</summary>
    public DateTimeOffset CapturedAt { get; set; } = DateTimeOffset.UtcNow;
}

/// <summary>快照生成期间发现的一项证据问题。</summary>
public sealed class ReportEvidenceIssue
{
    /// <summary>稳定问题代码。</summary>
    public string Code { get; set; } = string.Empty;

    /// <summary>问题级别。</summary>
    public ReportEvidenceIssueSeverity Severity { get; set; } =
        ReportEvidenceIssueSeverity.Warning;

    /// <summary>相关来源或记录标识。</summary>
    public string ReferenceId { get; set; } = string.Empty;

    /// <summary>问题说明。</summary>
    public string Message { get; set; } = string.Empty;

    /// <summary>该问题是否阻止生成有意义的报告。</summary>
    public bool IsBlocking { get; set; }
}
