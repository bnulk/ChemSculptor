namespace ChemSculptor.Reporting.Packaging;

/// <summary>成果包组装请求。</summary>
public sealed class ReportPackageAssemblyRequest
{
    /// <summary>最终报告文档。</summary>
    public ReportDocument Document { get; set; } = new ReportDocument();

    /// <summary>报告所依据的冻结证据快照。</summary>
    public ReportEvidenceSnapshot Snapshot { get; set; } =
        new ReportEvidenceSnapshot();

    /// <summary>正式包和 ZIP 所在的父目录。</summary>
    public string DestinationDirectory { get; set; } = string.Empty;

    /// <summary>正式包目录名称；为空时按范围自动生成。</summary>
    public string PackageName { get; set; } = string.Empty;

    /// <summary>是否覆盖已有正式包。</summary>
    public bool OverwriteExisting { get; set; }

    /// <summary>是否在目录包切换成功后生成 ZIP。</summary>
    public bool CreateZip { get; set; } = true;

    /// <summary>报告 Markdown 文件名。</summary>
    public string ReportFileName { get; set; } = "report.md";

    /// <summary>
    /// 可选的权威源文件映射：ArtifactId → 服务器绝对文件路径。
    /// 未提供时按快照作业目录和文件清单 LogicalPath 解析。
    /// </summary>
    public Dictionary<string, string> SourceFilesByArtifactId { get; set; } =
        new Dictionary<string, string>(StringComparer.Ordinal);
}

/// <summary>成果包组装问题级别。</summary>
public enum ReportPackageAssemblyIssueSeverity
{
    Warning,
    Error
}

/// <summary>成果包组装问题。</summary>
public sealed class ReportPackageAssemblyIssue
{
    /// <summary>稳定问题码。</summary>
    public string Code { get; set; } = string.Empty;

    /// <summary>问题级别。</summary>
    public ReportPackageAssemblyIssueSeverity Severity { get; set; } =
        ReportPackageAssemblyIssueSeverity.Error;

    /// <summary>相关文件工件标识。</summary>
    public string ArtifactId { get; set; } = string.Empty;

    /// <summary>相关包内路径。</summary>
    public string PackagePath { get; set; } = string.Empty;

    /// <summary>问题说明。</summary>
    public string Message { get; set; } = string.Empty;
}

/// <summary>成果包组装结果。</summary>
public sealed class ReportPackageAssemblyResult
{
    /// <summary>是否成功生成正式包。</summary>
    public bool Succeeded { get; set; }

    /// <summary>成果包标识。</summary>
    public string PackageId { get; set; } = string.Empty;

    /// <summary>正式包目录。</summary>
    public string PackageDirectory { get; set; } = string.Empty;

    /// <summary>ZIP 文件路径；未创建时为空。</summary>
    public string ZipPath { get; set; } = string.Empty;

    /// <summary>包清单路径。</summary>
    public string ManifestPath { get; set; } = string.Empty;

    /// <summary>校验清单路径。</summary>
    public string ChecksumPath { get; set; } = string.Empty;

    /// <summary>报告 Markdown 路径。</summary>
    public string ReportPath { get; set; } = string.Empty;

    /// <summary>最终成果包状态。</summary>
    public ReportPackageStatus Status { get; set; } = ReportPackageStatus.Draft;

    /// <summary>成功生成时写出的清单。</summary>
    public ReportPackageManifest? Manifest { get; set; }

    /// <summary>组装问题。</summary>
    public List<ReportPackageAssemblyIssue> Issues { get; set; } =
        new List<ReportPackageAssemblyIssue>();

    /// <summary>是否成功且没有错误。</summary>
    public bool HasErrors
    {
        get
        {
            return Issues.Any(
                issue => issue.Severity
                    == ReportPackageAssemblyIssueSeverity.Error);
        }
    }
}
/// <summary>成果包组装问题码。</summary>
public static class ReportPackageAssemblyIssueCodes
{
    public const string InvalidRequest = "package.request.invalid";
    public const string DestinationInvalid = "package.destination.invalid";
    public const string PackageNameInvalid = "package.name.invalid";
    public const string ExistingPackage = "package.existing";
    public const string ScopeInvalid = "package.scope.invalid";
    public const string ManifestMissing = "package.manifest.missing";
    public const string RequiredArtifactNotVerified = "package.artifact.required.not_verified";
    public const string ArtifactNotDownloadable = "package.artifact.not_downloadable";
    public const string SourceNotFound = "package.file.source.not_found";
    public const string SourceOutsideRoot = "package.file.source.outside_root";
    public const string SourceReparsePoint = "package.file.source.reparse_point";
    public const string SourceLengthMismatch = "package.file.length_mismatch";
    public const string SourceChanged = "package.file.changed";
    public const string EmptyFileRequired = "package.file.empty.required";
    public const string EmptyFileOptional = "package.file.empty.optional";
    public const string PackagePathInvalid = "package.path.invalid";
    public const string DuplicatePackagePath = "package.path.duplicate";
    public const string DuplicateFileName = "package.file.name.duplicate";
    public const string FileHashMismatch = "package.file.hash_mismatch";
    public const string ManifestWriteFailed = "package.manifest.write_failed";
    public const string ChecksumWriteFailed = "package.checksum.write_failed";
    public const string PackageValidationFailed = "package.validation.failed";
    public const string ZipFailed = "package.zip.failed";
    public const string AssemblyFailed = "package.assembly.failed";
}