namespace ChemSculptor.Compute;

/// <summary>服务端已验证文件清单中的文件状态。</summary>
public enum CalculationWorkflowArtifactManifestStatus
{
    /// <summary>文件已通过路径、长度和 SHA-256 校验，可进入后续成果包组装。</summary>
    VerifiedForAssembly,

    /// <summary>按临时文件、缓存或零字节标准流规则排除。</summary>
    ExcludedByPolicy,

    /// <summary>当前作业状态不应产生该文件。</summary>
    NotExpected,

    /// <summary>发现阶段或清单阶段要求该文件，但服务器上不存在。</summary>
    Missing,

    /// <summary>文件存在，但无法稳定读取或不是普通文件。</summary>
    Unreadable,

    /// <summary>文件长度或内容摘要与预期记录不一致。</summary>
    HashMismatch,

    /// <summary>路径越界、绝对路径、链接穿越或其它安全规则拒绝访问。</summary>
    SecurityRejected
}

/// <summary>清单问题严重级别。</summary>
public enum CalculationWorkflowArtifactManifestIssueSeverity
{
    /// <summary>信息性记录。</summary>
    Info,

    /// <summary>需要关注，但不阻止可选文件缺失。</summary>
    Warning,

    /// <summary>必要证据失败或清单本身不可用。</summary>
    Error
}

/// <summary>包内文件的复核状态。</summary>
public enum CalculationWorkflowArtifactPackageVerificationStatus
{
    /// <summary>本次未提供包根目录，未检查包内文件。</summary>
    NotChecked,

    /// <summary>包内文件存在，长度和 SHA-256 与清单一致。</summary>
    Verified,

    /// <summary>包内文件不存在。</summary>
    Missing,

    /// <summary>包内文件无法稳定读取。</summary>
    Unreadable,

    /// <summary>包内文件长度或 SHA-256 与清单不一致。</summary>
    HashMismatch,

    /// <summary>包内路径越界、绝对路径或包含重解析点。</summary>
    SecurityRejected
}

/// <summary>
/// 一个根工作流的服务端已验证文件清单。
/// 本清单证明服务器作业目录中的文件可安全读取并具有稳定摘要，
/// 不表示文件已经复制进成果包。
/// </summary>
public sealed class CalculationWorkflowArtifactManifest
{
    /// <summary>清单模式版本。</summary>
    public string SchemaVersion { get; set; } = "1.0";

    /// <summary>清单策略版本。</summary>
    public string PolicyVersion { get; set; } = "1.0";

    /// <summary>根工作流标识。</summary>
    public string RootWorkflowId { get; set; } = string.Empty;

    /// <summary>作为输入的产物发现快照生成时间。</summary>
    public DateTimeOffset SourceDiscoveryCapturedAt { get; set; }

    /// <summary>本清单生成时间。</summary>
    public DateTimeOffset CapturedAt { get; set; } =
        DateTimeOffset.UtcNow;

    /// <summary>全部文件记录，包括缺失、排除和不应产生的文件。</summary>
    public List<CalculationWorkflowArtifactManifestEntry> Files
    {
        get;
        set;
    } = new List<CalculationWorkflowArtifactManifestEntry>();

    /// <summary>目录级或文件级排除记录。</summary>
    public List<CalculationWorkflowArtifactManifestExclusion> Exclusions
    {
        get;
        set;
    } = new List<CalculationWorkflowArtifactManifestExclusion>();

    /// <summary>发现继承问题和清单复核问题。</summary>
    public List<CalculationWorkflowArtifactManifestIssue> Issues
    {
        get;
        set;
    } = new List<CalculationWorkflowArtifactManifestIssue>();

    /// <summary>用于快速判断清单完整性的汇总。</summary>
    public CalculationWorkflowArtifactManifestSummary Summary
    {
        get;
        set;
    } = new CalculationWorkflowArtifactManifestSummary();
}

/// <summary>清单中的一个逻辑文件记录。</summary>
public sealed class CalculationWorkflowArtifactManifestEntry
{
    /// <summary>继承自发现快照的稳定文件标识。</summary>
    public string ArtifactId { get; set; } = string.Empty;

    /// <summary>阶段标识。</summary>
    public string StageId { get; set; } = string.Empty;

    /// <summary>阶段声明顺序。</summary>
    public int StageOrder { get; set; }

    /// <summary>计算作业标识。</summary>
    public string CalculationJobId { get; set; } = string.Empty;

    /// <summary>恢复或重试尝试序号。</summary>
    public int AttemptNumber { get; set; }

    /// <summary>相对于作业目录的逻辑路径，统一使用正斜杠。</summary>
    public string LogicalPath { get; set; } = string.Empty;

    /// <summary>相对于成果包根目录的稳定路径。</summary>
    public string PackagePath { get; set; } = string.Empty;

    /// <summary>文件角色。</summary>
    public CalculationWorkflowArtifactRole Role { get; set; } =
        CalculationWorkflowArtifactRole.Other;

    /// <summary>发现来源类别。</summary>
    public CalculationWorkflowArtifactSourceKind SourceType { get; set; } =
        CalculationWorkflowArtifactSourceKind.ExistingFile;

    /// <summary>发现来源引用；当前指向所属作业标识。</summary>
    public string SourceReferenceId { get; set; } = string.Empty;

    /// <summary>传输媒体类型。</summary>
    public string MediaType { get; set; } = "application/octet-stream";

    /// <summary>清单状态。</summary>
    public CalculationWorkflowArtifactManifestStatus Status { get; set; } =
        CalculationWorkflowArtifactManifestStatus.NotExpected;

    /// <summary>验证后的文件长度；文件不存在或未验证时为空。</summary>
    public long? Length { get; set; }

    /// <summary>小写十六进制 SHA-256；文件不存在或未验证时为空。</summary>
    public string Sha256 { get; set; } = string.Empty;

    /// <summary>该文件缺失时是否阻止档案被视为完整。</summary>
    public bool RequiredForCompleteness { get; set; }

    /// <summary>文件是否可以由工作流重新生成。</summary>
    public bool Reproducible { get; set; }

    /// <summary>是否允许后续客户端下载该文件。</summary>
    public bool IsDownloadAllowed { get; set; }

    /// <summary>状态原因或复核诊断。</summary>
    public string Message { get; set; } = string.Empty;
}

/// <summary>清单中的显式排除记录。</summary>
public sealed class CalculationWorkflowArtifactManifestExclusion
{
    /// <summary>阶段标识。</summary>
    public string StageId { get; set; } = string.Empty;

    /// <summary>计算作业标识。</summary>
    public string CalculationJobId { get; set; } = string.Empty;

    /// <summary>被排除文件或目录的逻辑路径。</summary>
    public string LogicalPath { get; set; } = string.Empty;

    /// <summary>排除类别。</summary>
    public string Category { get; set; } = string.Empty;

    /// <summary>该记录代表的文件数量。</summary>
    public int FileCount { get; set; }

    /// <summary>可确定的总字节数。</summary>
    public long TotalBytes { get; set; }

    /// <summary>排除原因。</summary>
    public string Reason { get; set; } = string.Empty;

    /// <summary>是否可以重新生成。</summary>
    public bool CanRegenerate { get; set; }

    /// <summary>该排除项是否属于必要条件。</summary>
    public bool RequiredForCompleteness { get; set; }
}

/// <summary>清单级审计问题。</summary>
public sealed class CalculationWorkflowArtifactManifestIssue
{
    /// <summary>稳定问题代码。</summary>
    public string Code { get; set; } = string.Empty;

    /// <summary>问题摘要。</summary>
    public string Message { get; set; } = string.Empty;

    /// <summary>问题严重级别。</summary>
    public CalculationWorkflowArtifactManifestIssueSeverity Severity
    {
        get;
        set;
    } = CalculationWorkflowArtifactManifestIssueSeverity.Error;

    /// <summary>文件标识；无具体文件时为空。</summary>
    public string ArtifactId { get; set; } = string.Empty;

    /// <summary>阶段标识。</summary>
    public string StageId { get; set; } = string.Empty;

    /// <summary>计算作业标识。</summary>
    public string CalculationJobId { get; set; } = string.Empty;

    /// <summary>相对于作业目录的逻辑路径。</summary>
    public string LogicalPath { get; set; } = string.Empty;

    /// <summary>相对于包根目录的路径；仅包复核问题时使用。</summary>
    public string PackagePath { get; set; } = string.Empty;
}

/// <summary>服务端已验证清单的汇总。</summary>
public sealed class CalculationWorkflowArtifactManifestSummary
{
    /// <summary>文件记录数。</summary>
    public int FileCount { get; set; }

    /// <summary>通过长度和 SHA-256 校验的文件数。</summary>
    public int VerifiedCount { get; set; }

    /// <summary>必要文件记录数。</summary>
    public int RequiredFileCount { get; set; }

    /// <summary>通过校验的必要文件数。</summary>
    public int RequiredVerifiedCount { get; set; }

    /// <summary>按策略排除的文件数。</summary>
    public int ExcludedCount { get; set; }

    /// <summary>当前作业状态不应产生的文件数。</summary>
    public int NotExpectedCount { get; set; }

    /// <summary>缺失文件数。</summary>
    public int MissingCount { get; set; }

    /// <summary>不可读文件数。</summary>
    public int UnreadableCount { get; set; }

    /// <summary>长度或摘要不一致的文件数。</summary>
    public int HashMismatchCount { get; set; }

    /// <summary>安全拒绝的文件数。</summary>
    public int SecurityRejectedCount { get; set; }

    /// <summary>已验证文件的总字节数。</summary>
    public long TotalBytes { get; set; }

    /// <summary>错误级问题数。</summary>
    public int ErrorCount { get; set; }

    /// <summary>警告级问题数。</summary>
    public int WarningCount { get; set; }

    /// <summary>全部必要文件是否都已通过校验，且没有错误级问题。</summary>
    public bool IsComplete { get; set; }
}

/// <summary>清单复核时一个文件的服务端与包内检查结果。</summary>
public sealed class CalculationWorkflowArtifactManifestVerificationEntry
{
    /// <summary>文件标识。</summary>
    public string ArtifactId { get; set; } = string.Empty;

    /// <summary>阶段标识。</summary>
    public string StageId { get; set; } = string.Empty;

    /// <summary>计算作业标识。</summary>
    public string CalculationJobId { get; set; } = string.Empty;

    /// <summary>相对于作业目录的逻辑路径。</summary>
    public string LogicalPath { get; set; } = string.Empty;

    /// <summary>相对于成果包根目录的路径。</summary>
    public string PackagePath { get; set; } = string.Empty;

    /// <summary>清单中记录的原始状态。</summary>
    public CalculationWorkflowArtifactManifestStatus ManifestStatus
    {
        get;
        set;
    } = CalculationWorkflowArtifactManifestStatus.NotExpected;

    /// <summary>当前服务器文件的复核状态。</summary>
    public CalculationWorkflowArtifactManifestStatus SourceStatus
    {
        get;
        set;
    } = CalculationWorkflowArtifactManifestStatus.NotExpected;

    /// <summary>当前包内文件的复核状态。</summary>
    public CalculationWorkflowArtifactPackageVerificationStatus PackageStatus
    {
        get;
        set;
    } = CalculationWorkflowArtifactPackageVerificationStatus.NotChecked;

    /// <summary>清单记录的长度。</summary>
    public long? ExpectedLength { get; set; }

    /// <summary>当前服务器文件长度。</summary>
    public long? ActualLength { get; set; }

    /// <summary>清单记录的 SHA-256。</summary>
    public string ExpectedSha256 { get; set; } = string.Empty;

    /// <summary>当前服务器文件 SHA-256。</summary>
    public string ActualSha256 { get; set; } = string.Empty;

    /// <summary>当前包内文件 SHA-256。</summary>
    public string PackageSha256 { get; set; } = string.Empty;

    /// <summary>
    /// 本次复核是否允许客户端下载该文件。
    /// 只有清单项有效、服务器文件复核通过，且提供了包根目录时包内文件也复核通过，才为 true。
    /// </summary>
    public bool IsDownloadAllowed { get; set; }

    /// <summary>复核消息。</summary>
    public string Message { get; set; } = string.Empty;
}

/// <summary>包根目录中未进入清单的普通文件。</summary>
public sealed class CalculationWorkflowArtifactUnexpectedPackageFile
{
    /// <summary>相对于包根目录的路径。</summary>
    public string PackagePath { get; set; } = string.Empty;

    /// <summary>文件长度。</summary>
    public long Length { get; set; }
}

/// <summary>一次清单复核的完整结果。</summary>
public sealed class CalculationWorkflowArtifactManifestVerification
{
    /// <summary>复核模式版本。</summary>
    public string SchemaVersion { get; set; } = "1.0";

    /// <summary>根工作流标识。</summary>
    public string RootWorkflowId { get; set; } = string.Empty;

    /// <summary>复核时间。</summary>
    public DateTimeOffset VerifiedAt { get; set; } =
        DateTimeOffset.UtcNow;

    /// <summary>是否找到并成功读取服务端清单。</summary>
    public bool ManifestFound { get; set; }

    /// <summary>清单、服务器文件和可选包根目录是否全部一致。</summary>
    public bool IsValid { get; set; }

    /// <summary>逐文件复核结果。</summary>
    public List<CalculationWorkflowArtifactManifestVerificationEntry> Files
    {
        get;
        set;
    } = new List<CalculationWorkflowArtifactManifestVerificationEntry>();

    /// <summary>包根目录中未进入清单的普通文件。</summary>
    public List<CalculationWorkflowArtifactUnexpectedPackageFile>
        UnexpectedPackageFiles { get; set; } =
            new List<CalculationWorkflowArtifactUnexpectedPackageFile>();

    /// <summary>复核期间发现的问题。</summary>
    public List<CalculationWorkflowArtifactManifestIssue> Issues
    {
        get;
        set;
    } = new List<CalculationWorkflowArtifactManifestIssue>();

    /// <summary>复核结果汇总。</summary>
    public CalculationWorkflowArtifactVerificationSummary Summary
    {
        get;
        set;
    } = new CalculationWorkflowArtifactVerificationSummary();
}

/// <summary>清单复核汇总。</summary>
public sealed class CalculationWorkflowArtifactVerificationSummary
{
    /// <summary>文件记录数。</summary>
    public int FileCount { get; set; }

    /// <summary>服务器文件复核通过数。</summary>
    public int SourceVerifiedCount { get; set; }

    /// <summary>包内文件复核通过数。</summary>
    public int PackageVerifiedCount { get; set; }

    /// <summary>文件缺失数。</summary>
    public int MissingCount { get; set; }

    /// <summary>摘要不一致数。</summary>
    public int HashMismatchCount { get; set; }

    /// <summary>安全拒绝数。</summary>
    public int SecurityRejectedCount { get; set; }

    /// <summary>包内未进入清单的文件数。</summary>
    public int UnexpectedPackageFileCount { get; set; }

    /// <summary>错误级问题数。</summary>
    public int ErrorCount { get; set; }

    /// <summary>警告级问题数。</summary>
    public int WarningCount { get; set; }
}

/// <summary>服务端文件清单使用的稳定问题码。</summary>
public static class CalculationWorkflowArtifactManifestIssueCodes
{
    /// <summary>作为输入的产物发现快照不存在。</summary>
    public const string DiscoveryMissing =
        "artifacts.manifest.discovery.missing";

    /// <summary>发现快照与请求的根工作流不一致。</summary>
    public const string DiscoveryRootMismatch =
        "artifacts.manifest.discovery.root_mismatch";

    /// <summary>文件标识为空或重复。</summary>
    public const string ArtifactIdentityInvalid =
        "artifacts.manifest.identity.invalid";

    /// <summary>逻辑路径不是安全的规范相对路径。</summary>
    public const string LogicalPathInvalid =
        "artifacts.manifest.logical_path.invalid";

    /// <summary>无法生成安全的包内相对路径。</summary>
    public const string PackagePathInvalid =
        "artifacts.manifest.package_path.invalid";

    /// <summary>两个文件生成了重复的包内路径。</summary>
    public const string PackagePathDuplicate =
        "artifacts.manifest.package_path.duplicate";

    /// <summary>文件位于作业目录之外。</summary>
    public const string PathOutsideJob =
        "artifacts.manifest.path.outside_job";

    /// <summary>路径包含重解析点或符号链接。</summary>
    public const string ReparsePointRejected =
        "artifacts.manifest.path.reparse_point";

    /// <summary>文件不存在。</summary>
    public const string FileMissing =
        "artifacts.manifest.file.missing";

    /// <summary>文件无法读取或不是普通文件。</summary>
    public const string FileUnreadable =
        "artifacts.manifest.file.unreadable";

    /// <summary>文件长度或 SHA-256 与预期不一致。</summary>
    public const string FileHashMismatch =
        "artifacts.manifest.file.hash_mismatch";

    /// <summary>读取期间文件发生变化。</summary>
    public const string FileChangedDuringRead =
        "artifacts.manifest.file.changed_during_read";

    /// <summary>必要文件未通过校验，清单不完整。</summary>
    public const string RequiredEvidenceNotVerified =
        "artifacts.manifest.required.not_verified";

    /// <summary>服务端清单不存在，无法复核。</summary>
    public const string ManifestMissing =
        "artifacts.manifest.missing";

    /// <summary>包根目录不存在或无法使用。</summary>
    public const string PackageRootUnavailable =
        "artifacts.package.root.unavailable";

    /// <summary>包内路径越界、绝对路径或包含重解析点。</summary>
    public const string PackagePathSecurityRejected =
        "artifacts.package.path.security_rejected";

    /// <summary>包内文件缺失。</summary>
    public const string PackageFileMissing =
        "artifacts.package.file.missing";

    /// <summary>包内文件无法读取。</summary>
    public const string PackageFileUnreadable =
        "artifacts.package.file.unreadable";

    /// <summary>包内文件长度或 SHA-256 与清单不一致。</summary>
    public const string PackageFileHashMismatch =
        "artifacts.package.file.hash_mismatch";

    /// <summary>包内存在未进入清单的普通文件。</summary>
    public const string UnexpectedPackageFile =
        "artifacts.package.file.unexpected";
}
