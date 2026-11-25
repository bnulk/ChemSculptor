using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace ChemSculptor.Compute;

/// <summary>
/// 基于产物发现快照和服务器作业目录的服务端已验证清单仓储。
/// 只读取和复核文件，不复制文件、不组装成果包，也不生成包内清单。
/// </summary>
public sealed class FileCalculationWorkflowArtifactManifestRepository
    : ICalculationWorkflowArtifactManifestRepository
{
    private static readonly ConcurrentDictionary<string, SemaphoreSlim>
        PathLocks = new ConcurrentDictionary<string, SemaphoreSlim>(
            StringComparer.OrdinalIgnoreCase);

    private readonly ICalculationWorkspace _workspace;
    private readonly ICalculationWorkflowArtifactDiscoveryRepository _discovery;
    private readonly JsonSerializerOptions _jsonOptions;

    /// <summary>创建使用默认发现仓储的清单仓储。</summary>
    public FileCalculationWorkflowArtifactManifestRepository(
        ICalculationWorkspace workspace)
        : this(
            workspace,
            new FileCalculationWorkflowArtifactDiscoveryRepository(workspace))
    {
    }

    /// <summary>创建使用指定发现仓储的清单仓储。</summary>
    public FileCalculationWorkflowArtifactManifestRepository(
        ICalculationWorkspace workspace,
        ICalculationWorkflowArtifactDiscoveryRepository discovery)
    {
        if (workspace == null)
        {
            throw new ArgumentNullException(nameof(workspace));
        }

        if (discovery == null)
        {
            throw new ArgumentNullException(nameof(discovery));
        }

        _workspace = workspace;
        _discovery = discovery;
        _jsonOptions = new JsonSerializerOptions(
            JsonSerializerDefaults.Web);
        _jsonOptions.WriteIndented = true;
        _jsonOptions.Converters.Add(new JsonStringEnumConverter());
    }

    /// <summary>根据最近一次产物发现快照建立并保存服务端清单。</summary>
    public async Task<CalculationWorkflowArtifactManifest> BuildAsync(
        string rootWorkflowId,
        CancellationToken cancellationToken = default)
    {
        string root = NormalizeRootWorkflowId(rootWorkflowId);
        CalculationWorkflowArtifactManifest manifest =
            new CalculationWorkflowArtifactManifest();
        manifest.RootWorkflowId = root;
        manifest.PolicyVersion =
            CalculationWorkflowArtifactManifestPolicy.Version;

        CalculationWorkflowArtifactDiscoverySnapshot? discovery =
            await _discovery.GetAsync(root, cancellationToken);

        if (discovery == null)
        {
            AddIssue(
                manifest,
                CalculationWorkflowArtifactManifestIssueCodes
                    .DiscoveryMissing,
                "产物发现快照不存在，无法建立服务端清单。",
                CalculationWorkflowArtifactManifestIssueSeverity.Error,
                string.Empty,
                string.Empty,
                string.Empty,
                string.Empty,
                string.Empty);
        }
        else
        {
            manifest.SourceDiscoveryCapturedAt = discovery.CapturedAt;
            CopyDiscoveryIssues(discovery, manifest);

            if (!string.Equals(
                    discovery.RootWorkflowId,
                    root,
                    StringComparison.OrdinalIgnoreCase))
            {
                AddIssue(
                    manifest,
                    CalculationWorkflowArtifactManifestIssueCodes
                        .DiscoveryRootMismatch,
                    "产物发现快照的根工作流标识与请求不一致。",
                    CalculationWorkflowArtifactManifestIssueSeverity.Error,
                    string.Empty,
                    string.Empty,
                    string.Empty,
                    string.Empty,
                    string.Empty);
            }
            else
            {
                for (int index = 0;
                    index < discovery.Files.Count;
                    index++)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    CalculationWorkflowArtifactManifestEntry? entry =
                        await BuildEntryAsync(
                            manifest,
                            discovery.Files[index],
                            cancellationToken);

                    if (entry != null)
                    {
                        manifest.Files.Add(entry);
                    }
                }

                MarkDuplicateIdentities(manifest);
                MarkDuplicatePackagePaths(manifest);
            }
        }

        NormalizeManifest(manifest);
        RecalculateSummary(manifest);
        await SaveAsync(manifest, cancellationToken);
        return manifest;
    }

    /// <summary>读取最近一次服务端已验证清单；不存在时返回 null。</summary>
    public async Task<CalculationWorkflowArtifactManifest?> GetAsync(
        string rootWorkflowId,
        CancellationToken cancellationToken = default)
    {
        string root = NormalizeRootWorkflowId(rootWorkflowId);
        string path = _workspace.GetWorkflowRunArtifactManifestPath(root);
        SemaphoreSlim gate = GetPathGate(path);
        await gate.WaitAsync(cancellationToken);

        try
        {
            if (!File.Exists(path))
            {
                return null;
            }

            string json = await File.ReadAllTextAsync(
                path,
                cancellationToken);
            return JsonSerializer.Deserialize<
                CalculationWorkflowArtifactManifest>(
                    json,
                    _jsonOptions);
        }
        finally
        {
            gate.Release();
        }
    }

    /// <summary>复核清单、服务器文件和可选的已有包根目录。</summary>
    public async Task<CalculationWorkflowArtifactManifestVerification>
        VerifyAsync(
            string rootWorkflowId,
            string? packageRootDirectory = null,
            CancellationToken cancellationToken = default)
    {
        string root = NormalizeRootWorkflowId(rootWorkflowId);
        CalculationWorkflowArtifactManifestVerification verification =
            new CalculationWorkflowArtifactManifestVerification();
        verification.RootWorkflowId = root;

        CalculationWorkflowArtifactManifest? manifest =
            await GetAsync(root, cancellationToken);

        if (manifest == null)
        {
            AddIssue(
                verification,
                CalculationWorkflowArtifactManifestIssueCodes
                    .ManifestMissing,
                "服务端文件清单不存在，无法复核。",
                CalculationWorkflowArtifactManifestIssueSeverity.Error,
                string.Empty,
                string.Empty,
                string.Empty,
                string.Empty,
                string.Empty);
            RecalculateVerificationSummary(verification);
            return verification;
        }

        verification.ManifestFound = true;
        manifest.Files ??= new List<
            CalculationWorkflowArtifactManifestEntry>();
        manifest.Issues ??= new List<
            CalculationWorkflowArtifactManifestIssue>();

        if (!string.Equals(
                manifest.RootWorkflowId,
                root,
                StringComparison.OrdinalIgnoreCase))
        {
            AddIssue(
                verification,
                CalculationWorkflowArtifactManifestIssueCodes
                    .DiscoveryRootMismatch,
                "服务端清单的根工作流标识与请求不一致。",
                CalculationWorkflowArtifactManifestIssueSeverity.Error,
                string.Empty,
                string.Empty,
                string.Empty,
                string.Empty,
                string.Empty);
            RecalculateVerificationSummary(verification);
            return verification;
        }

        bool packageVerificationRequested =
            !string.IsNullOrWhiteSpace(packageRootDirectory);
        string? packageRoot = null;

        if (!string.IsNullOrWhiteSpace(packageRootDirectory))
        {
            try
            {
                packageRoot = Path.GetFullPath(packageRootDirectory)
                    .TrimEnd(
                        Path.DirectorySeparatorChar,
                        Path.AltDirectorySeparatorChar);

                if (!Directory.Exists(packageRoot))
                {
                    AddIssue(
                        verification,
                        CalculationWorkflowArtifactManifestIssueCodes
                            .PackageRootUnavailable,
                        "包根目录不存在。",
                        CalculationWorkflowArtifactManifestIssueSeverity
                            .Error,
                        string.Empty,
                        string.Empty,
                        string.Empty,
                        string.Empty,
                        string.Empty);
                    packageRoot = null;
                }
                else if (IsReparsePoint(packageRoot))
                {
                    AddIssue(
                        verification,
                        CalculationWorkflowArtifactManifestIssueCodes
                            .PackagePathSecurityRejected,
                        "包根目录是重解析点或符号链接。",
                        CalculationWorkflowArtifactManifestIssueSeverity
                            .Error,
                        string.Empty,
                        string.Empty,
                        string.Empty,
                        string.Empty,
                        string.Empty);
                    packageRoot = null;
                }
            }
            catch (Exception exception) when (
                exception is ArgumentException
                || exception is IOException
                || exception is UnauthorizedAccessException)
            {
                AddIssue(
                    verification,
                    CalculationWorkflowArtifactManifestIssueCodes
                        .PackageRootUnavailable,
                    exception.Message,
                    CalculationWorkflowArtifactManifestIssueSeverity.Error,
                    string.Empty,
                    string.Empty,
                    string.Empty,
                    string.Empty,
                    string.Empty);
                packageRoot = null;
            }
        }

        HashSet<string> duplicateArtifactIds =
            FindDuplicateArtifactIds(manifest.Files);
        HashSet<string> duplicatePackagePaths =
            FindDuplicatePackagePaths(manifest.Files);

        for (int index = 0; index < manifest.Files.Count; index++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            CalculationWorkflowArtifactManifestEntry file =
                manifest.Files[index];
            CalculationWorkflowArtifactManifestVerificationEntry result =
                new CalculationWorkflowArtifactManifestVerificationEntry();
            result.ArtifactId = file.ArtifactId;
            result.StageId = file.StageId;
            result.CalculationJobId = file.CalculationJobId;
            result.LogicalPath = file.LogicalPath;
            result.PackagePath = file.PackagePath;
            result.ManifestStatus = file.Status;
            result.ExpectedLength = file.Length;
            result.ExpectedSha256 = file.Sha256;
            bool entryIdentityValid = true;

            if (duplicateArtifactIds.Contains(file.ArtifactId))
            {
                entryIdentityValid = false;
                result.SourceStatus =
                    CalculationWorkflowArtifactManifestStatus
                        .SecurityRejected;
                result.Message = AppendMessage(
                    result.Message,
                    "服务端清单中存在重复文件标识，拒绝复核。");
                AddIssue(
                    verification,
                    CalculationWorkflowArtifactManifestIssueCodes
                        .ArtifactIdentityInvalid,
                    "服务端清单中存在重复文件标识，拒绝复核。",
                    CalculationWorkflowArtifactManifestIssueSeverity.Error,
                    file.ArtifactId,
                    file.StageId,
                    file.CalculationJobId,
                    file.LogicalPath,
                    file.PackagePath);
            }

            if (duplicatePackagePaths.Contains(file.PackagePath))
            {
                entryIdentityValid = false;
                result.SourceStatus =
                    CalculationWorkflowArtifactManifestStatus
                        .SecurityRejected;
                result.Message = AppendMessage(
                    result.Message,
                    "服务端清单中存在重复包内路径，拒绝复核。");
                AddIssue(
                    verification,
                    CalculationWorkflowArtifactManifestIssueCodes
                        .PackagePathDuplicate,
                    "服务端清单中存在重复包内路径，拒绝复核。",
                    CalculationWorkflowArtifactManifestIssueSeverity.Error,
                    file.ArtifactId,
                    file.StageId,
                    file.CalculationJobId,
                    file.LogicalPath,
                    file.PackagePath);
            }

            bool sourceVerified = false;

            if (!entryIdentityValid)
            {
                if (file.RequiredForCompleteness
                    && file.Status
                        != CalculationWorkflowArtifactManifestStatus
                            .NotExpected)
                {
                    AddIssue(
                        verification,
                        CalculationWorkflowArtifactManifestIssueCodes
                            .RequiredEvidenceNotVerified,
                        "必要文件因清单标识重复未通过复核。",
                        CalculationWorkflowArtifactManifestIssueSeverity
                            .Error,
                        file.ArtifactId,
                        file.StageId,
                        file.CalculationJobId,
                        file.LogicalPath,
                        file.PackagePath);
                }
            }
            else if (file.Status
                == CalculationWorkflowArtifactManifestStatus
                    .VerifiedForAssembly)
            {
                if (!TryValidateManifestEntry(
                        file,
                        result,
                        verification))
                {
                    result.SourceStatus =
                        CalculationWorkflowArtifactManifestStatus
                            .SecurityRejected;
                }
                else
                {
                    string jobDirectory = _workspace.GetJobDirectory(
                        file.CalculationJobId);
                    FileVerification source = await VerifyFileAsync(
                        jobDirectory,
                        file.LogicalPath,
                        file.Length,
                        file.Sha256,
                        cancellationToken);
                    ApplySourceVerification(
                        result,
                        source);
                    AddSourceVerificationIssue(
                        verification,
                        file,
                        source);
                    sourceVerified = source.Status
                        == CalculationWorkflowArtifactManifestStatus
                            .VerifiedForAssembly;
                }
            }
            else
            {
                result.SourceStatus = file.Status;

                if (file.RequiredForCompleteness
                    && file.Status
                        != CalculationWorkflowArtifactManifestStatus
                            .NotExpected)
                {
                    AddIssue(
                        verification,
                        CalculationWorkflowArtifactManifestIssueCodes
                            .RequiredEvidenceNotVerified,
                        "必要文件在清单中未通过服务器验证。",
                        CalculationWorkflowArtifactManifestIssueSeverity
                            .Error,
                        file.ArtifactId,
                        file.StageId,
                        file.CalculationJobId,
                        file.LogicalPath,
                        string.Empty);
                }
            }

            if (packageRoot != null && sourceVerified)
            {
                if (!CalculationWorkflowArtifactManifestPolicy
                        .TryResolveUnderRoot(
                            packageRoot,
                            file.PackagePath,
                            out _,
                            out string packagePathError))
                {
                    result.PackageStatus =
                        CalculationWorkflowArtifactPackageVerificationStatus
                            .SecurityRejected;
                    result.Message = AppendMessage(
                        result.Message,
                        packagePathError);
                    AddIssue(
                        verification,
                        CalculationWorkflowArtifactManifestIssueCodes
                            .PackagePathSecurityRejected,
                        "包内路径越界或不安全：" + packagePathError,
                        CalculationWorkflowArtifactManifestIssueSeverity
                            .Error,
                        file.ArtifactId,
                        file.StageId,
                        file.CalculationJobId,
                        file.LogicalPath,
                        file.PackagePath);
                }
                else
                {
                    FileVerification package = await VerifyFileAsync(
                        packageRoot,
                        file.PackagePath,
                        file.Length,
                        file.Sha256,
                        cancellationToken);
                    ApplyPackageVerification(
                        result,
                        package);
                    if (package.Status
                        != CalculationWorkflowArtifactManifestStatus
                            .VerifiedForAssembly)
                    {
                        AddPackageIssue(verification, file, package);
                    }
                }
            }

            result.IsDownloadAllowed = sourceVerified
                && (!packageVerificationRequested
                    || result.PackageStatus
                        == CalculationWorkflowArtifactPackageVerificationStatus
                            .Verified);

            verification.Files.Add(result);
        }

        if (packageRoot != null)
        {
            await VerifyUnexpectedPackageFilesAsync(
                verification,
                manifest,
                packageRoot,
                cancellationToken);
        }

        verification.Files.Sort(
            delegate(
                CalculationWorkflowArtifactManifestVerificationEntry left,
                CalculationWorkflowArtifactManifestVerificationEntry right)
            {
                int stage = string.Compare(
                    left.StageId,
                    right.StageId,
                    StringComparison.OrdinalIgnoreCase);

                if (stage != 0)
                {
                    return stage;
                }

                int job = string.Compare(
                    left.CalculationJobId,
                    right.CalculationJobId,
                    StringComparison.OrdinalIgnoreCase);

                if (job != 0)
                {
                    return job;
                }

                int path = string.Compare(
                    left.LogicalPath,
                    right.LogicalPath,
                    StringComparison.OrdinalIgnoreCase);

                if (path != 0)
                {
                    return path;
                }

                return string.Compare(
                    left.ArtifactId,
                    right.ArtifactId,
                    StringComparison.OrdinalIgnoreCase);
            });
        verification.UnexpectedPackageFiles.Sort(
            delegate(
                CalculationWorkflowArtifactUnexpectedPackageFile left,
                CalculationWorkflowArtifactUnexpectedPackageFile right)
            {
                return string.Compare(
                    left.PackagePath,
                    right.PackagePath,
                    StringComparison.OrdinalIgnoreCase);
            });
        verification.Issues.Sort(CompareManifestIssues);
        RecalculateVerificationSummary(verification);
        verification.IsValid = verification.ManifestFound
            && verification.Summary.ErrorCount == 0
            && verification.Summary.UnexpectedPackageFileCount == 0;
        return verification;
    }

    private async Task<CalculationWorkflowArtifactManifestEntry?>
        BuildEntryAsync(
            CalculationWorkflowArtifactManifest manifest,
            CalculationWorkflowArtifactDiscoveryEntry discoveryEntry,
            CancellationToken cancellationToken)
    {
        CalculationWorkflowArtifactManifestEntry entry =
            new CalculationWorkflowArtifactManifestEntry();
        entry.ArtifactId = discoveryEntry.ArtifactId ?? string.Empty;
        entry.StageId = discoveryEntry.StageId ?? string.Empty;
        entry.StageOrder = discoveryEntry.StageOrder;
        entry.CalculationJobId = discoveryEntry.JobId ?? string.Empty;
        entry.AttemptNumber = discoveryEntry.AttemptNumber;
        entry.Role = discoveryEntry.Role;
        entry.SourceType = discoveryEntry.SourceKind;
        entry.SourceReferenceId = discoveryEntry.JobId ?? string.Empty;
        entry.MediaType = string.IsNullOrWhiteSpace(
            discoveryEntry.MediaType)
            ? "application/octet-stream"
            : discoveryEntry.MediaType;
        entry.RequiredForCompleteness = discoveryEntry.Requirement
            == CalculationWorkflowArtifactRequirement.Required;
        entry.Reproducible =
            CalculationWorkflowArtifactManifestPolicy.IsReproducible(
                discoveryEntry);
        entry.Message = discoveryEntry.Message ?? string.Empty;
        entry.Status = CalculationWorkflowArtifactManifestPolicy
            .MapStatus(discoveryEntry.Status);
        entry.IsDownloadAllowed =
            CalculationWorkflowArtifactManifestPolicy.IsDownloadAllowed(
                entry.Status);

        if (string.IsNullOrWhiteSpace(entry.ArtifactId))
        {
            entry.Status =
                CalculationWorkflowArtifactManifestStatus.SecurityRejected;
            entry.IsDownloadAllowed = false;
            AddIssue(
                manifest,
                CalculationWorkflowArtifactManifestIssueCodes
                    .ArtifactIdentityInvalid,
                "文件标识为空，无法建立稳定清单项。",
                CalculationWorkflowArtifactManifestIssueSeverity.Error,
                entry.ArtifactId,
                entry.StageId,
                entry.CalculationJobId,
                entry.LogicalPath,
                string.Empty);
            AddStatusIssue(manifest, entry);
            return entry;
        }

        if (!CalculationWorkflowArtifactManifestPolicy
                .TryNormalizeLogicalPath(
                    discoveryEntry.LogicalPath ?? string.Empty,
                    out string normalizedPath,
                    out string pathError))
        {
            entry.Status =
                CalculationWorkflowArtifactManifestStatus.SecurityRejected;
            entry.IsDownloadAllowed = false;
            entry.Message = AppendMessage(entry.Message, pathError);
            AddIssue(
                manifest,
                CalculationWorkflowArtifactManifestIssueCodes
                    .LogicalPathInvalid,
                "逻辑路径不安全：" + pathError,
                CalculationWorkflowArtifactManifestIssueSeverity.Error,
                entry.ArtifactId,
                entry.StageId,
                entry.CalculationJobId,
                discoveryEntry.LogicalPath ?? string.Empty,
                string.Empty);
            AddStatusIssue(manifest, entry);
            return entry;
        }

        entry.LogicalPath = normalizedPath;

        if (discoveryEntry.Status
                == CalculationWorkflowArtifactDiscoveryStatus.ExcludedByPolicy
            && discoveryEntry.IsAggregate)
        {
            AddExclusion(manifest, entry, discoveryEntry);

            if (entry.RequiredForCompleteness)
            {
                AddIssue(
                    manifest,
                    CalculationWorkflowArtifactManifestIssueCodes
                        .RequiredEvidenceNotVerified,
                    "必要证据被目录级排除策略排除。",
                    CalculationWorkflowArtifactManifestIssueSeverity.Error,
                    entry.ArtifactId,
                    entry.StageId,
                    entry.CalculationJobId,
                    entry.LogicalPath,
                    string.Empty);
            }

            return null;
        }

        if (!CalculationWorkflowArtifactManifestPolicy
                .TryBuildPackagePath(
                    entry.StageOrder,
                    entry.StageId,
                    entry.AttemptNumber,
                    entry.CalculationJobId,
                    entry.LogicalPath,
                    out string packagePath,
                    out string packageError))
        {
            entry.Status =
                CalculationWorkflowArtifactManifestStatus.SecurityRejected;
            entry.IsDownloadAllowed = false;
            entry.Message = AppendMessage(entry.Message, packageError);
            AddIssue(
                manifest,
                CalculationWorkflowArtifactManifestIssueCodes
                    .PackagePathInvalid,
                "无法生成安全包内路径：" + packageError,
                CalculationWorkflowArtifactManifestIssueSeverity.Error,
                entry.ArtifactId,
                entry.StageId,
                entry.CalculationJobId,
                entry.LogicalPath,
                string.Empty);
            AddStatusIssue(manifest, entry);
            return entry;
        }

        entry.PackagePath = packagePath;

        if (discoveryEntry.Status
            != CalculationWorkflowArtifactDiscoveryStatus.Present)
        {
            if (discoveryEntry.Status
                == CalculationWorkflowArtifactDiscoveryStatus
                    .ExcludedByPolicy)
            {
                entry.Length = null;
                entry.Sha256 = string.Empty;
                entry.IsDownloadAllowed = false;
            }

            AddStatusIssue(manifest, entry);
            return entry;
        }

        string jobDirectory = _workspace.GetJobDirectory(
            entry.CalculationJobId);
        FileVerification source = await VerifyFileAsync(
            jobDirectory,
            entry.LogicalPath,
            discoveryEntry.Length,
            string.Empty,
            cancellationToken);
        entry.Status = source.Status;
        entry.Length = source.ActualLength;
        entry.Sha256 = source.ActualSha256;
        entry.IsDownloadAllowed =
            CalculationWorkflowArtifactManifestPolicy.IsDownloadAllowed(
                source.Status);
        entry.Message = AppendMessage(entry.Message, source.Message);

        if (source.Status
            != CalculationWorkflowArtifactManifestStatus.VerifiedForAssembly)
        {
            AddStatusIssue(
                manifest,
                entry,
                source.IssueCode,
                source.Message);
        }

        return entry;
    }

    private static void AddExclusion(
        CalculationWorkflowArtifactManifest manifest,
        CalculationWorkflowArtifactManifestEntry entry,
        CalculationWorkflowArtifactDiscoveryEntry discoveryEntry)
    {
        CalculationWorkflowArtifactManifestExclusion exclusion =
            new CalculationWorkflowArtifactManifestExclusion();
        exclusion.StageId = entry.StageId;
        exclusion.CalculationJobId = entry.CalculationJobId;
        exclusion.LogicalPath = entry.LogicalPath;
        exclusion.Category = discoveryEntry.ExclusionCategory
            ?? string.Empty;
        exclusion.FileCount = Math.Max(1, discoveryEntry.ExcludedFileCount);
        exclusion.TotalBytes = Math.Max(0, discoveryEntry.Length ?? 0);
        exclusion.Reason = discoveryEntry.Message ?? string.Empty;
        exclusion.CanRegenerate = discoveryEntry.CanRegenerate;
        exclusion.RequiredForCompleteness =
            entry.RequiredForCompleteness;
        manifest.Exclusions.Add(exclusion);
    }

    private static void AddStatusIssue(
        CalculationWorkflowArtifactManifest manifest,
        CalculationWorkflowArtifactManifestEntry entry,
        string? issueCode = null,
        string? message = null)
    {
        if (entry.Status
                == CalculationWorkflowArtifactManifestStatus.VerifiedForAssembly
            || entry.Status
                == CalculationWorkflowArtifactManifestStatus.NotExpected)
        {
            return;
        }

        if (entry.RequiredForCompleteness)
        {
            AddIssue(
                manifest,
                CalculationWorkflowArtifactManifestIssueCodes
                    .RequiredEvidenceNotVerified,
                "必要文件未通过服务端清单验证。",
                CalculationWorkflowArtifactManifestIssueSeverity.Error,
                entry.ArtifactId,
                entry.StageId,
                entry.CalculationJobId,
                entry.LogicalPath,
                entry.PackagePath);

            if (!string.IsNullOrWhiteSpace(issueCode)
                && !string.Equals(
                    issueCode,
                    CalculationWorkflowArtifactManifestIssueCodes
                        .RequiredEvidenceNotVerified,
                    StringComparison.Ordinal))
            {
                AddIssue(
                    manifest,
                    issueCode!,
                    string.IsNullOrWhiteSpace(message)
                        ? ResolveStatusMessage(entry.Status)
                        : message!,
                    CalculationWorkflowArtifactManifestIssueSeverity.Error,
                    entry.ArtifactId,
                    entry.StageId,
                    entry.CalculationJobId,
                    entry.LogicalPath,
                    entry.PackagePath);
            }

            return;
        }

        if (entry.Status
            == CalculationWorkflowArtifactManifestStatus.ExcludedByPolicy)
        {
            return;
        }

        AddIssue(
            manifest,
            string.IsNullOrWhiteSpace(issueCode)
                ? ResolveIssueCode(entry.Status)
                : issueCode!,
            string.IsNullOrWhiteSpace(message)
                ? ResolveStatusMessage(entry.Status)
                : message!,
            CalculationWorkflowArtifactManifestIssueSeverity.Warning,
            entry.ArtifactId,
            entry.StageId,
            entry.CalculationJobId,
            entry.LogicalPath,
            entry.PackagePath);
    }

    private static string ResolveIssueCode(
        CalculationWorkflowArtifactManifestStatus status)
    {
        switch (status)
        {
            case CalculationWorkflowArtifactManifestStatus.Missing:
                return CalculationWorkflowArtifactManifestIssueCodes
                    .FileMissing;
            case CalculationWorkflowArtifactManifestStatus.Unreadable:
                return CalculationWorkflowArtifactManifestIssueCodes
                    .FileUnreadable;
            case CalculationWorkflowArtifactManifestStatus.HashMismatch:
                return CalculationWorkflowArtifactManifestIssueCodes
                    .FileHashMismatch;
            case CalculationWorkflowArtifactManifestStatus.SecurityRejected:
                return CalculationWorkflowArtifactManifestIssueCodes
                    .PathOutsideJob;
            default:
                return CalculationWorkflowArtifactManifestIssueCodes
                    .FileUnreadable;
        }
    }

    private static string ResolveStatusMessage(
        CalculationWorkflowArtifactManifestStatus status)
    {
        switch (status)
        {
            case CalculationWorkflowArtifactManifestStatus.Missing:
                return "文件缺失。";
            case CalculationWorkflowArtifactManifestStatus.Unreadable:
                return "文件无法稳定读取或不是普通文件。";
            case CalculationWorkflowArtifactManifestStatus.HashMismatch:
                return "文件长度或 SHA-256 未通过验证。";
            case CalculationWorkflowArtifactManifestStatus.SecurityRejected:
                return "路径未通过安全检查。";
            default:
                return "文件未通过清单验证。";
        }
    }

    private static bool TryValidateManifestEntry(
        CalculationWorkflowArtifactManifestEntry entry,
        CalculationWorkflowArtifactManifestVerificationEntry result,
        CalculationWorkflowArtifactManifestVerification verification)
    {
        bool valid = true;

        if (string.IsNullOrWhiteSpace(entry.ArtifactId))
        {
            valid = false;
            AddIssue(
                verification,
                CalculationWorkflowArtifactManifestIssueCodes
                    .ArtifactIdentityInvalid,
                "清单文件缺少稳定文件标识。",
                CalculationWorkflowArtifactManifestIssueSeverity.Error,
                entry.ArtifactId,
                entry.StageId,
                entry.CalculationJobId,
                entry.LogicalPath,
                entry.PackagePath);
        }

        if (!CalculationWorkflowArtifactManifestPolicy
                .TryNormalizeLogicalPath(
                    entry.LogicalPath,
                    out _,
                    out string logicalError))
        {
            valid = false;
            result.Message = AppendMessage(
                result.Message,
                logicalError);
            AddIssue(
                verification,
                CalculationWorkflowArtifactManifestIssueCodes
                    .LogicalPathInvalid,
                "清单逻辑路径不安全：" + logicalError,
                CalculationWorkflowArtifactManifestIssueSeverity.Error,
                entry.ArtifactId,
                entry.StageId,
                entry.CalculationJobId,
                entry.LogicalPath,
                entry.PackagePath);
        }

        if (!CalculationWorkflowArtifactManifestPolicy
                .TryNormalizeLogicalPath(
                    entry.PackagePath,
                    out _,
                    out string packageError))
        {
            valid = false;
            result.Message = AppendMessage(
                result.Message,
                packageError);
            AddIssue(
                verification,
                CalculationWorkflowArtifactManifestIssueCodes
                    .PackagePathSecurityRejected,
                "清单包内路径不安全：" + packageError,
                CalculationWorkflowArtifactManifestIssueSeverity.Error,
                entry.ArtifactId,
                entry.StageId,
                entry.CalculationJobId,
                entry.LogicalPath,
                entry.PackagePath);
        }

        if (!CalculationWorkflowArtifactManifestPolicy
                .TryBuildPackagePath(
                    entry.StageOrder,
                    entry.StageId,
                    entry.AttemptNumber,
                    entry.CalculationJobId,
                    entry.LogicalPath,
                    out string expectedPackagePath,
                    out string derivedPackageError))
        {
            valid = false;
            result.Message = AppendMessage(
                result.Message,
                derivedPackageError);
            AddIssue(
                verification,
                CalculationWorkflowArtifactManifestIssueCodes
                    .PackagePathInvalid,
                "无法从清单字段推导包内路径：" + derivedPackageError,
                CalculationWorkflowArtifactManifestIssueSeverity.Error,
                entry.ArtifactId,
                entry.StageId,
                entry.CalculationJobId,
                entry.LogicalPath,
                entry.PackagePath);
        }
        else if (!string.Equals(
                expectedPackagePath,
                entry.PackagePath,
                StringComparison.Ordinal))
        {
            valid = false;
            result.Message = AppendMessage(
                result.Message,
                "清单包内路径与作业、阶段和逻辑路径推导结果不一致。");
            AddIssue(
                verification,
                CalculationWorkflowArtifactManifestIssueCodes
                    .PackagePathInvalid,
                "清单包内路径与作业、阶段和逻辑路径推导结果不一致。",
                CalculationWorkflowArtifactManifestIssueSeverity.Error,
                entry.ArtifactId,
                entry.StageId,
                entry.CalculationJobId,
                entry.LogicalPath,
                entry.PackagePath);
        }

        if (string.IsNullOrWhiteSpace(entry.CalculationJobId))
        {
            valid = false;
            AddIssue(
                verification,
                CalculationWorkflowArtifactManifestIssueCodes
                    .ArtifactIdentityInvalid,
                "清单文件缺少作业标识。",
                CalculationWorkflowArtifactManifestIssueSeverity.Error,
                entry.ArtifactId,
                entry.StageId,
                entry.CalculationJobId,
                entry.LogicalPath,
                entry.PackagePath);
        }

        if (!entry.Length.HasValue
            || entry.Length.Value < 0
            || !CalculationWorkflowArtifactManifestPolicy.IsValidSha256(
                entry.Sha256))
        {
            valid = false;
            AddIssue(
                verification,
                CalculationWorkflowArtifactManifestIssueCodes
                    .FileHashMismatch,
                "清单中的已验证文件缺少长度或 SHA-256。",
                CalculationWorkflowArtifactManifestIssueSeverity.Error,
                entry.ArtifactId,
                entry.StageId,
                entry.CalculationJobId,
                entry.LogicalPath,
                entry.PackagePath);
        }

        return valid;
    }

    private static async Task<FileVerification> VerifyFileAsync(
        string rootDirectory,
        string relativePath,
        long? expectedLength,
        string expectedSha256,
        CancellationToken cancellationToken)
    {
        FileVerification result = new FileVerification();
        result.Status =
            CalculationWorkflowArtifactManifestStatus.SecurityRejected;

        if (!CalculationWorkflowArtifactManifestPolicy
                .TryResolveUnderRoot(
                    rootDirectory,
                    relativePath,
                    out string fullPath,
                    out string pathError))
        {
            result.IssueCode =
                CalculationWorkflowArtifactManifestIssueCodes
                    .PathOutsideJob;
            result.Message = pathError;
            return result;
        }

        CalculationWorkflowArtifactPathProbeResult probe =
            CalculationWorkflowArtifactPathPolicy.Probe(
                rootDirectory,
                fullPath,
                out _,
                out string probeMessage);

        switch (probe)
        {
            case CalculationWorkflowArtifactPathProbeResult.Safe:
                break;
            case CalculationWorkflowArtifactPathProbeResult.Missing:
                result.Status =
                    CalculationWorkflowArtifactManifestStatus.Missing;
                result.IssueCode =
                    CalculationWorkflowArtifactManifestIssueCodes
                        .FileMissing;
                result.Message = "文件不存在。";
                return result;
            case CalculationWorkflowArtifactPathProbeResult.ReparsePoint:
                result.Status =
                    CalculationWorkflowArtifactManifestStatus
                        .SecurityRejected;
                result.IssueCode =
                    CalculationWorkflowArtifactManifestIssueCodes
                        .ReparsePointRejected;
                result.Message = probeMessage;
                return result;
            case CalculationWorkflowArtifactPathProbeResult.OutsideJob:
                result.Status =
                    CalculationWorkflowArtifactManifestStatus
                        .SecurityRejected;
                result.IssueCode =
                    CalculationWorkflowArtifactManifestIssueCodes
                        .PathOutsideJob;
                result.Message = probeMessage;
                return result;
            default:
                result.Status =
                    CalculationWorkflowArtifactManifestStatus.Unreadable;
                result.IssueCode =
                    CalculationWorkflowArtifactManifestIssueCodes
                        .FileUnreadable;
                result.Message = probeMessage;
                return result;
        }

        try
        {
            FileAttributes attributes = File.GetAttributes(fullPath);

            if (attributes.HasFlag(FileAttributes.Directory))
            {
                result.Status =
                    CalculationWorkflowArtifactManifestStatus.Unreadable;
                result.IssueCode =
                    CalculationWorkflowArtifactManifestIssueCodes
                        .FileUnreadable;
                result.Message = "目标不是普通文件。";
                return result;
            }
        }
        catch (FileNotFoundException)
        {
            result.Status =
                CalculationWorkflowArtifactManifestStatus.Missing;
            result.IssueCode =
                CalculationWorkflowArtifactManifestIssueCodes
                    .FileMissing;
            result.Message = "文件不存在。";
            return result;
        }
        catch (DirectoryNotFoundException)
        {
            result.Status =
                CalculationWorkflowArtifactManifestStatus.Missing;
            result.IssueCode =
                CalculationWorkflowArtifactManifestIssueCodes
                    .FileMissing;
            result.Message = "文件不存在。";
            return result;
        }
        catch (Exception exception) when (
            exception is IOException
            || exception is UnauthorizedAccessException
            || exception is ArgumentException)
        {
            result.Status =
                CalculationWorkflowArtifactManifestStatus.Unreadable;
            result.IssueCode =
                CalculationWorkflowArtifactManifestIssueCodes
                    .FileUnreadable;
            result.Message = exception.Message;
            return result;
        }

        StableFileReadResult read = await ReadStableFileAsync(
            fullPath,
            cancellationToken);

        if (!read.IsStable)
        {
            switch (read.Failure)
            {
                case FileReadFailure.Missing:
                    result.Status =
                        CalculationWorkflowArtifactManifestStatus.Missing;
                    result.IssueCode =
                        CalculationWorkflowArtifactManifestIssueCodes
                            .FileMissing;
                    break;
                case FileReadFailure.Unstable:
                    result.Status =
                        CalculationWorkflowArtifactManifestStatus
                            .HashMismatch;
                    result.IssueCode =
                        CalculationWorkflowArtifactManifestIssueCodes
                            .FileChangedDuringRead;
                    break;
                default:
                    result.Status =
                        CalculationWorkflowArtifactManifestStatus.Unreadable;
                    result.IssueCode =
                        CalculationWorkflowArtifactManifestIssueCodes
                            .FileUnreadable;
                    break;
            }

            result.Message = read.Error;
            result.ActualLength = read.Length;
            result.ActualSha256 = read.Sha256;
            return result;
        }

        CalculationWorkflowArtifactPathProbeResult afterProbe =
            CalculationWorkflowArtifactPathPolicy.Probe(
                rootDirectory,
                fullPath,
                out _,
                out string afterMessage);

        if (afterProbe
            != CalculationWorkflowArtifactPathProbeResult.Safe)
        {
            switch (afterProbe)
            {
                case CalculationWorkflowArtifactPathProbeResult.Missing:
                    result.Status =
                        CalculationWorkflowArtifactManifestStatus.Missing;
                    result.IssueCode =
                        CalculationWorkflowArtifactManifestIssueCodes
                            .FileMissing;
                    break;
                case CalculationWorkflowArtifactPathProbeResult.ReparsePoint:
                    result.Status =
                        CalculationWorkflowArtifactManifestStatus
                            .SecurityRejected;
                    result.IssueCode =
                        CalculationWorkflowArtifactManifestIssueCodes
                            .ReparsePointRejected;
                    break;
                case CalculationWorkflowArtifactPathProbeResult.OutsideJob:
                    result.Status =
                        CalculationWorkflowArtifactManifestStatus
                            .SecurityRejected;
                    result.IssueCode =
                        CalculationWorkflowArtifactManifestIssueCodes
                            .PathOutsideJob;
                    break;
                default:
                    result.Status =
                        CalculationWorkflowArtifactManifestStatus.Unreadable;
                    result.IssueCode =
                        CalculationWorkflowArtifactManifestIssueCodes
                            .FileUnreadable;
                    break;
            }

            result.Message = afterMessage;
            return result;
        }

        result.ActualLength = read.Length;
        result.ActualSha256 = read.Sha256;

        if (expectedLength.HasValue
            && expectedLength.Value != read.Length)
        {
            result.Status =
                CalculationWorkflowArtifactManifestStatus.HashMismatch;
            result.IssueCode =
                CalculationWorkflowArtifactManifestIssueCodes
                    .FileHashMismatch;
            result.Message = "文件长度与清单记录不一致。";
            return result;
        }

        if (!string.IsNullOrWhiteSpace(expectedSha256)
            && !string.Equals(
                expectedSha256,
                read.Sha256,
                StringComparison.OrdinalIgnoreCase))
        {
            result.Status =
                CalculationWorkflowArtifactManifestStatus.HashMismatch;
            result.IssueCode =
                CalculationWorkflowArtifactManifestIssueCodes
                    .FileHashMismatch;
            result.Message = "文件 SHA-256 与清单记录不一致。";
            return result;
        }

        result.Status =
            CalculationWorkflowArtifactManifestStatus.VerifiedForAssembly;
        result.Message = string.Empty;
        return result;
    }

    private static async Task<StableFileReadResult> ReadStableFileAsync(
        string fullPath,
        CancellationToken cancellationToken)
    {
        StableFileReadResult result = new StableFileReadResult();

        try
        {
            FileInfo before = new FileInfo(fullPath);

            if (!before.Exists)
            {
                result.Failure = FileReadFailure.Missing;
                result.Error = "文件不存在。";
                return result;
            }

            long lengthBefore = before.Length;
            DateTime lastWriteBefore = before.LastWriteTimeUtc;
            string firstSha256 = await HashFileAsync(
                fullPath,
                cancellationToken);

            FileInfo middle = new FileInfo(fullPath);

            if (!middle.Exists)
            {
                result.Failure = FileReadFailure.Missing;
                result.Error = "文件在读取期间消失。";
                return result;
            }

            long lengthMiddle = middle.Length;
            DateTime lastWriteMiddle = middle.LastWriteTimeUtc;

            if (lengthBefore != lengthMiddle
                || lastWriteBefore != lastWriteMiddle)
            {
                result.Failure = FileReadFailure.Unstable;
                result.Error = "文件在读取期间发生变化。";
                result.Length = lengthMiddle;
                result.Sha256 = firstSha256;
                return result;
            }

            string secondSha256 = await HashFileAsync(
                fullPath,
                cancellationToken);
            FileInfo after = new FileInfo(fullPath);

            if (!after.Exists)
            {
                result.Failure = FileReadFailure.Missing;
                result.Error = "文件在读取期间消失。";
                return result;
            }

            if (lengthBefore != after.Length
                || lastWriteBefore != after.LastWriteTimeUtc
                || !string.Equals(
                    firstSha256,
                    secondSha256,
                    StringComparison.OrdinalIgnoreCase))
            {
                result.Failure = FileReadFailure.Unstable;
                result.Error = "文件在读取期间发生变化。";
                result.Length = after.Length;
                result.Sha256 = secondSha256;
                return result;
            }

            result.IsStable = true;
            result.Length = after.Length;
            result.Sha256 = secondSha256;
            return result;
        }
        catch (FileNotFoundException)
        {
            result.Failure = FileReadFailure.Missing;
            result.Error = "文件不存在。";
            return result;
        }
        catch (DirectoryNotFoundException)
        {
            result.Failure = FileReadFailure.Missing;
            result.Error = "文件不存在。";
            return result;
        }
        catch (UnauthorizedAccessException exception)
        {
            result.Failure = FileReadFailure.Unreadable;
            result.Error = exception.Message;
            return result;
        }
        catch (IOException exception)
        {
            result.Failure = FileReadFailure.Unreadable;
            result.Error = exception.Message;
            return result;
        }
        catch (ArgumentException exception)
        {
            result.Failure = FileReadFailure.Unreadable;
            result.Error = exception.Message;
            return result;
        }
    }

    private static async Task<string> HashFileAsync(
        string fullPath,
        CancellationToken cancellationToken)
    {
        await using FileStream stream = new FileStream(
            fullPath,
            FileMode.Open,
            FileAccess.Read,
            FileShare.Read,
            81920,
            FileOptions.Asynchronous | FileOptions.SequentialScan);
        byte[] hash = await SHA256.HashDataAsync(
            stream,
            cancellationToken);
        return Convert.ToHexString(hash).ToLowerInvariant();
    }

    private static void ApplySourceVerification(
        CalculationWorkflowArtifactManifestVerificationEntry result,
        FileVerification source)
    {
        result.SourceStatus = source.Status;
        result.ActualLength = source.ActualLength;
        result.ActualSha256 = source.ActualSha256;
        result.Message = AppendMessage(result.Message, source.Message);
    }

    private static void ApplyPackageVerification(
        CalculationWorkflowArtifactManifestVerificationEntry result,
        FileVerification package)
    {
        switch (package.Status)
        {
            case CalculationWorkflowArtifactManifestStatus
                .VerifiedForAssembly:
                result.PackageStatus =
                    CalculationWorkflowArtifactPackageVerificationStatus
                        .Verified;
                break;
            case CalculationWorkflowArtifactManifestStatus.Missing:
                result.PackageStatus =
                    CalculationWorkflowArtifactPackageVerificationStatus
                        .Missing;
                break;
            case CalculationWorkflowArtifactManifestStatus.Unreadable:
                result.PackageStatus =
                    CalculationWorkflowArtifactPackageVerificationStatus
                        .Unreadable;
                break;
            case CalculationWorkflowArtifactManifestStatus.HashMismatch:
                result.PackageStatus =
                    CalculationWorkflowArtifactPackageVerificationStatus
                        .HashMismatch;
                break;
            default:
                result.PackageStatus =
                    CalculationWorkflowArtifactPackageVerificationStatus
                        .SecurityRejected;
                break;
        }

        result.PackageSha256 = package.ActualSha256;
        result.Message = AppendMessage(result.Message, package.Message);
    }

    private static void AddSourceVerificationIssue(
        CalculationWorkflowArtifactManifestVerification verification,
        CalculationWorkflowArtifactManifestEntry file,
        FileVerification source)
    {
        if (source.Status
            == CalculationWorkflowArtifactManifestStatus.VerifiedForAssembly)
        {
            return;
        }

        AddIssue(
            verification,
            ResolveFileVerificationIssueCode(source),
            source.Message,
            file.RequiredForCompleteness
                ? CalculationWorkflowArtifactManifestIssueSeverity.Error
                : CalculationWorkflowArtifactManifestIssueSeverity
                    .Warning,
            file.ArtifactId,
            file.StageId,
            file.CalculationJobId,
            file.LogicalPath,
            file.PackagePath);
    }

    private static void AddPackageIssue(
        CalculationWorkflowArtifactManifestVerification verification,
        CalculationWorkflowArtifactManifestEntry file,
        FileVerification package)
    {
        string code;

        switch (package.Status)
        {
            case CalculationWorkflowArtifactManifestStatus.Missing:
                code = CalculationWorkflowArtifactManifestIssueCodes
                    .PackageFileMissing;
                break;
            case CalculationWorkflowArtifactManifestStatus.Unreadable:
                code = CalculationWorkflowArtifactManifestIssueCodes
                    .PackageFileUnreadable;
                break;
            case CalculationWorkflowArtifactManifestStatus.HashMismatch:
                code = CalculationWorkflowArtifactManifestIssueCodes
                    .PackageFileHashMismatch;
                break;
            default:
                code = CalculationWorkflowArtifactManifestIssueCodes
                    .PackagePathSecurityRejected;
                break;
        }

        AddIssue(
            verification,
            code,
            package.Message,
            CalculationWorkflowArtifactManifestIssueSeverity.Error,
            file.ArtifactId,
            file.StageId,
            file.CalculationJobId,
            file.LogicalPath,
            file.PackagePath);
    }

    private static string ResolveFileVerificationIssueCode(
        FileVerification verification)
    {
        if (!string.IsNullOrWhiteSpace(verification.IssueCode))
        {
            return verification.IssueCode;
        }

        return ResolveIssueCode(verification.Status);
    }

    private static async Task VerifyUnexpectedPackageFilesAsync(
        CalculationWorkflowArtifactManifestVerification verification,
        CalculationWorkflowArtifactManifest manifest,
        string packageRoot,
        CancellationToken cancellationToken)
    {
        List<string> files = new List<string>();
        CollectRegularFiles(
            packageRoot,
            string.Empty,
            files,
            verification,
            cancellationToken);
        files.Sort(StringComparer.OrdinalIgnoreCase);

        HashSet<string> expected = new HashSet<string>(
            OperatingSystem.IsWindows()
                ? StringComparer.OrdinalIgnoreCase
                : StringComparer.Ordinal);

        for (int index = 0; index < manifest.Files.Count; index++)
        {
            CalculationWorkflowArtifactManifestEntry file =
                manifest.Files[index];

            if (file.Status
                == CalculationWorkflowArtifactManifestStatus
                    .VerifiedForAssembly)
            {
                expected.Add(file.PackagePath);
            }
        }

        for (int index = 0; index < files.Count; index++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            string relativePath = files[index];

            if (expected.Contains(relativePath))
            {
                continue;
            }

            long length = 0;

            if (CalculationWorkflowArtifactManifestPolicy
                    .TryResolveUnderRoot(
                        packageRoot,
                        relativePath,
                        out string fullPath,
                        out _))
            {
                CalculationWorkflowArtifactPathPolicy.TryGetFileLength(
                    fullPath,
                    out length,
                    out _);
            }

            CalculationWorkflowArtifactUnexpectedPackageFile unexpected =
                new CalculationWorkflowArtifactUnexpectedPackageFile();
            unexpected.PackagePath = relativePath;
            unexpected.Length = length;
            verification.UnexpectedPackageFiles.Add(unexpected);
            AddIssue(
                verification,
                CalculationWorkflowArtifactManifestIssueCodes
                    .UnexpectedPackageFile,
                "包内存在未进入清单的普通文件。",
                CalculationWorkflowArtifactManifestIssueSeverity.Error,
                string.Empty,
                string.Empty,
                string.Empty,
                string.Empty,
                relativePath);
        }
    }

    private static void CollectRegularFiles(
        string directory,
        string prefix,
        List<string> files,
        CalculationWorkflowArtifactManifestVerification verification,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        if (IsReparsePoint(directory))
        {
            AddIssue(
                verification,
                CalculationWorkflowArtifactManifestIssueCodes
                    .PackagePathSecurityRejected,
                "包内目录是重解析点或符号链接。",
                CalculationWorkflowArtifactManifestIssueSeverity.Error,
                string.Empty,
                string.Empty,
                string.Empty,
                string.Empty,
                prefix);
            return;
        }

        if (!CalculationWorkflowArtifactPathPolicy.TryEnumerate(
                directory,
                out List<CalculationWorkflowArtifactPathEntry> entries,
                out string error))
        {
            AddIssue(
                verification,
                CalculationWorkflowArtifactManifestIssueCodes
                    .PackageFileUnreadable,
                "无法枚举包内目录：" + error,
                CalculationWorkflowArtifactManifestIssueSeverity.Error,
                string.Empty,
                string.Empty,
                string.Empty,
                string.Empty,
                prefix);
            return;
        }

        for (int index = 0; index < entries.Count; index++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            CalculationWorkflowArtifactPathEntry entry = entries[index];

            if (!string.IsNullOrWhiteSpace(entry.AttributesError))
            {
                AddIssue(
                    verification,
                    CalculationWorkflowArtifactManifestIssueCodes
                        .PackageFileUnreadable,
                    entry.AttributesError,
                    CalculationWorkflowArtifactManifestIssueSeverity
                        .Error,
                    string.Empty,
                    string.Empty,
                    string.Empty,
                    string.Empty,
                    CombineRelativePath(prefix, entry.Name));
                continue;
            }

            if (entry.IsReparsePoint)
            {
                AddIssue(
                    verification,
                    CalculationWorkflowArtifactManifestIssueCodes
                        .PackagePathSecurityRejected,
                    "包内路径包含重解析点或符号链接。",
                    CalculationWorkflowArtifactManifestIssueSeverity.Error,
                    string.Empty,
                    string.Empty,
                    string.Empty,
                    string.Empty,
                    CombineRelativePath(prefix, entry.Name));
                continue;
            }

            if (entry.IsDirectory)
            {
                CollectRegularFiles(
                    entry.FullPath,
                    CombineRelativePath(prefix, entry.Name),
                    files,
                    verification,
                    cancellationToken);
                continue;
            }

            string relativePath = CombineRelativePath(
                prefix,
                entry.Name);

            if (CalculationWorkflowArtifactManifestPolicy
                    .TryNormalizeLogicalPath(
                        relativePath,
                        out string normalizedPath,
                        out _))
            {
                files.Add(normalizedPath);
            }
        }
    }

    private static string CombineRelativePath(string prefix, string name)
    {
        return string.IsNullOrEmpty(prefix)
            ? name
            : prefix + "/" + name;
    }

    private static bool IsReparsePoint(string path)
    {
        try
        {
            return File.GetAttributes(path)
                .HasFlag(FileAttributes.ReparsePoint);
        }
        catch (Exception exception) when (
            exception is IOException
            || exception is UnauthorizedAccessException
            || exception is ArgumentException)
        {
            return false;
        }
    }

    private static HashSet<string> FindDuplicateArtifactIds(
        IReadOnlyList<CalculationWorkflowArtifactManifestEntry> files)
    {
        return FindDuplicateValues(
            files,
            static entry => entry.ArtifactId,
            StringComparer.OrdinalIgnoreCase);
    }

    private static HashSet<string> FindDuplicatePackagePaths(
        IReadOnlyList<CalculationWorkflowArtifactManifestEntry> files)
    {
        return FindDuplicateValues(
            files,
            static entry => entry.PackagePath,
            OperatingSystem.IsWindows()
                ? StringComparer.OrdinalIgnoreCase
                : StringComparer.Ordinal);
    }

    private static HashSet<string> FindDuplicateValues(
        IReadOnlyList<CalculationWorkflowArtifactManifestEntry> files,
        Func<CalculationWorkflowArtifactManifestEntry, string> selector,
        StringComparer comparer)
    {
        Dictionary<string, int> counts = new Dictionary<string, int>(
            comparer);
        HashSet<string> duplicates = new HashSet<string>(comparer);

        for (int index = 0; index < files.Count; index++)
        {
            string value = selector(files[index]) ?? string.Empty;

            if (string.IsNullOrWhiteSpace(value))
            {
                continue;
            }

            if (counts.TryGetValue(value, out int count))
            {
                counts[value] = count + 1;

                if (count == 1)
                {
                    duplicates.Add(value);
                }
            }
            else
            {
                counts.Add(value, 1);
            }
        }

        return duplicates;
    }

    private static void MarkDuplicateIdentities(
        CalculationWorkflowArtifactManifest manifest)
    {
        Dictionary<string, List<CalculationWorkflowArtifactManifestEntry>>
            entries = new Dictionary<
                string,
                List<CalculationWorkflowArtifactManifestEntry>>(
                StringComparer.OrdinalIgnoreCase);

        for (int index = 0; index < manifest.Files.Count; index++)
        {
            CalculationWorkflowArtifactManifestEntry entry =
                manifest.Files[index];

            if (string.IsNullOrWhiteSpace(entry.ArtifactId))
            {
                continue;
            }

            if (!entries.TryGetValue(
                    entry.ArtifactId,
                    out List<CalculationWorkflowArtifactManifestEntry>? list))
            {
                list = new List<
                    CalculationWorkflowArtifactManifestEntry>();
                entries.Add(entry.ArtifactId, list);
            }

            list.Add(entry);
        }

        foreach (KeyValuePair<
            string,
            List<CalculationWorkflowArtifactManifestEntry>> pair in entries)
        {
            if (pair.Value.Count < 2)
            {
                continue;
            }

            for (int index = 0; index < pair.Value.Count; index++)
            {
                CalculationWorkflowArtifactManifestEntry entry =
                    pair.Value[index];
                RejectEntry(
                    entry,
                    CalculationWorkflowArtifactManifestStatus
                        .SecurityRejected,
                    "文件标识重复，无法建立唯一清单项。");
                AddIssue(
                    manifest,
                    CalculationWorkflowArtifactManifestIssueCodes
                        .ArtifactIdentityInvalid,
                    "文件标识重复。",
                    CalculationWorkflowArtifactManifestIssueSeverity.Error,
                    entry.ArtifactId,
                    entry.StageId,
                    entry.CalculationJobId,
                    entry.LogicalPath,
                    entry.PackagePath);
            }
        }
    }

    private static void MarkDuplicatePackagePaths(
        CalculationWorkflowArtifactManifest manifest)
    {
        Dictionary<string, List<CalculationWorkflowArtifactManifestEntry>>
            entries = new Dictionary<
                string,
                List<CalculationWorkflowArtifactManifestEntry>>(
                OperatingSystem.IsWindows()
                    ? StringComparer.OrdinalIgnoreCase
                    : StringComparer.Ordinal);

        for (int index = 0; index < manifest.Files.Count; index++)
        {
            CalculationWorkflowArtifactManifestEntry entry =
                manifest.Files[index];

            if (string.IsNullOrWhiteSpace(entry.PackagePath))
            {
                continue;
            }

            if (!entries.TryGetValue(
                    entry.PackagePath,
                    out List<CalculationWorkflowArtifactManifestEntry>? list))
            {
                list = new List<
                    CalculationWorkflowArtifactManifestEntry>();
                entries.Add(entry.PackagePath, list);
            }

            list.Add(entry);
        }

        foreach (KeyValuePair<
            string,
            List<CalculationWorkflowArtifactManifestEntry>> pair in entries)
        {
            if (pair.Value.Count < 2)
            {
                continue;
            }

            for (int index = 0; index < pair.Value.Count; index++)
            {
                CalculationWorkflowArtifactManifestEntry entry =
                    pair.Value[index];
                RejectEntry(
                    entry,
                    CalculationWorkflowArtifactManifestStatus
                        .SecurityRejected,
                    "包内路径重复，无法唯一确定文件。");
                AddIssue(
                    manifest,
                    CalculationWorkflowArtifactManifestIssueCodes
                        .PackagePathDuplicate,
                    "包内路径重复。",
                    CalculationWorkflowArtifactManifestIssueSeverity.Error,
                    entry.ArtifactId,
                    entry.StageId,
                    entry.CalculationJobId,
                    entry.LogicalPath,
                    entry.PackagePath);
            }
        }
    }

    private static void RejectEntry(
        CalculationWorkflowArtifactManifestEntry entry,
        CalculationWorkflowArtifactManifestStatus status,
        string message)
    {
        entry.Status = status;
        entry.IsDownloadAllowed = false;
        entry.Length = null;
        entry.Sha256 = string.Empty;
        entry.Message = AppendMessage(entry.Message, message);
    }

    private static void CopyDiscoveryIssues(
        CalculationWorkflowArtifactDiscoverySnapshot discovery,
        CalculationWorkflowArtifactManifest manifest)
    {
        for (int index = 0; index < discovery.Issues.Count; index++)
        {
            CalculationWorkflowArtifactDiscoveryIssue issue =
                discovery.Issues[index];
            AddIssue(
                manifest,
                issue.Code,
                issue.Message,
                MapSeverity(issue.Severity),
                string.Empty,
                issue.StageId,
                issue.JobId,
                issue.LogicalPath,
                string.Empty);
        }
    }

    private static CalculationWorkflowArtifactManifestIssueSeverity
        MapSeverity(
            CalculationWorkflowArtifactDiscoveryIssueSeverity severity)
    {
        switch (severity)
        {
            case CalculationWorkflowArtifactDiscoveryIssueSeverity.Info:
                return CalculationWorkflowArtifactManifestIssueSeverity.Info;
            case CalculationWorkflowArtifactDiscoveryIssueSeverity.Warning:
                return CalculationWorkflowArtifactManifestIssueSeverity
                    .Warning;
            default:
                return CalculationWorkflowArtifactManifestIssueSeverity
                    .Error;
        }
    }

    private static void NormalizeManifest(
        CalculationWorkflowArtifactManifest manifest)
    {
        manifest.Files ??= new List<
            CalculationWorkflowArtifactManifestEntry>();
        manifest.Exclusions ??= new List<
            CalculationWorkflowArtifactManifestExclusion>();
        manifest.Issues ??= new List<
            CalculationWorkflowArtifactManifestIssue>();
        manifest.SchemaVersion = string.IsNullOrWhiteSpace(
            manifest.SchemaVersion)
            ? "1.0"
            : manifest.SchemaVersion;
        manifest.PolicyVersion =
            CalculationWorkflowArtifactManifestPolicy.Version;

        for (int index = 0; index < manifest.Files.Count; index++)
        {
            CalculationWorkflowArtifactManifestEntry entry =
                manifest.Files[index];
            entry.ArtifactId ??= string.Empty;
            entry.StageId ??= string.Empty;
            entry.CalculationJobId ??= string.Empty;
            entry.LogicalPath ??= string.Empty;
            entry.PackagePath ??= string.Empty;
            entry.MediaType = string.IsNullOrWhiteSpace(entry.MediaType)
                ? "application/octet-stream"
                : entry.MediaType;
            entry.SourceReferenceId ??= string.Empty;
            entry.Message ??= string.Empty;
            entry.Sha256 ??= string.Empty;

            entry.IsDownloadAllowed =
                CalculationWorkflowArtifactManifestPolicy.IsDownloadAllowed(
                    entry.Status)
                && entry.Length.HasValue
                && entry.Length.Value >= 0
                && CalculationWorkflowArtifactManifestPolicy
                    .IsValidSha256(entry.Sha256)
                && CalculationWorkflowArtifactManifestPolicy
                    .TryNormalizeLogicalPath(
                        entry.PackagePath,
                        out _,
                        out _);
        }

        manifest.Files.Sort(
            delegate(
                CalculationWorkflowArtifactManifestEntry left,
                CalculationWorkflowArtifactManifestEntry right)
            {
                int stageOrder = left.StageOrder.CompareTo(
                    right.StageOrder);

                if (stageOrder != 0)
                {
                    return stageOrder;
                }

                int stage = string.Compare(
                    left.StageId,
                    right.StageId,
                    StringComparison.OrdinalIgnoreCase);

                if (stage != 0)
                {
                    return stage;
                }

                int attempt = left.AttemptNumber.CompareTo(
                    right.AttemptNumber);

                if (attempt != 0)
                {
                    return attempt;
                }

                int job = string.Compare(
                    left.CalculationJobId,
                    right.CalculationJobId,
                    StringComparison.OrdinalIgnoreCase);

                if (job != 0)
                {
                    return job;
                }

                int path = string.Compare(
                    left.LogicalPath,
                    right.LogicalPath,
                    StringComparison.OrdinalIgnoreCase);

                if (path != 0)
                {
                    return path;
                }

                return string.Compare(
                    left.ArtifactId,
                    right.ArtifactId,
                    StringComparison.OrdinalIgnoreCase);
            });

        manifest.Exclusions.Sort(
            delegate(
                CalculationWorkflowArtifactManifestExclusion left,
                CalculationWorkflowArtifactManifestExclusion right)
            {
                int stage = string.Compare(
                    left.StageId,
                    right.StageId,
                    StringComparison.OrdinalIgnoreCase);

                if (stage != 0)
                {
                    return stage;
                }

                int job = string.Compare(
                    left.CalculationJobId,
                    right.CalculationJobId,
                    StringComparison.OrdinalIgnoreCase);

                if (job != 0)
                {
                    return job;
                }

                int path = string.Compare(
                    left.LogicalPath,
                    right.LogicalPath,
                    StringComparison.OrdinalIgnoreCase);

                if (path != 0)
                {
                    return path;
                }

                return string.Compare(
                    left.Category,
                    right.Category,
                    StringComparison.OrdinalIgnoreCase);
            });
        manifest.Issues.Sort(CompareManifestIssues);
    }

    private static int CompareManifestIssues(
        CalculationWorkflowArtifactManifestIssue left,
        CalculationWorkflowArtifactManifestIssue right)
    {
        int severity = right.Severity.CompareTo(left.Severity);

        if (severity != 0)
        {
            return severity;
        }

        int code = string.Compare(
            left.Code,
            right.Code,
            StringComparison.OrdinalIgnoreCase);

        if (code != 0)
        {
            return code;
        }

        int job = string.Compare(
            left.CalculationJobId,
            right.CalculationJobId,
            StringComparison.OrdinalIgnoreCase);

        if (job != 0)
        {
            return job;
        }

        int path = string.Compare(
            left.LogicalPath,
            right.LogicalPath,
            StringComparison.OrdinalIgnoreCase);

        if (path != 0)
        {
            return path;
        }

        return string.Compare(
            left.PackagePath,
            right.PackagePath,
            StringComparison.OrdinalIgnoreCase);
    }

    private static void RecalculateSummary(
        CalculationWorkflowArtifactManifest manifest)
    {
        CalculationWorkflowArtifactManifestSummary summary =
            manifest.Summary ?? new CalculationWorkflowArtifactManifestSummary();
        summary.FileCount = manifest.Files.Count;
        summary.VerifiedCount = 0;
        summary.RequiredFileCount = 0;
        summary.RequiredVerifiedCount = 0;
        summary.ExcludedCount = 0;
        summary.NotExpectedCount = 0;
        summary.MissingCount = 0;
        summary.UnreadableCount = 0;
        summary.HashMismatchCount = 0;
        summary.SecurityRejectedCount = 0;
        summary.TotalBytes = 0;
        summary.ErrorCount = 0;
        summary.WarningCount = 0;
        bool hasRequiredFailure = false;

        for (int index = 0; index < manifest.Files.Count; index++)
        {
            CalculationWorkflowArtifactManifestEntry entry =
                manifest.Files[index];

            if (entry.RequiredForCompleteness)
            {
                summary.RequiredFileCount++;
            }

            switch (entry.Status)
            {
                case CalculationWorkflowArtifactManifestStatus
                    .VerifiedForAssembly:
                    summary.VerifiedCount++;
                    summary.TotalBytes += entry.Length ?? 0;

                    if (entry.RequiredForCompleteness)
                    {
                        summary.RequiredVerifiedCount++;
                    }

                    break;
                case CalculationWorkflowArtifactManifestStatus
                    .ExcludedByPolicy:
                    summary.ExcludedCount++;
                    break;
                case CalculationWorkflowArtifactManifestStatus.NotExpected:
                    summary.NotExpectedCount++;
                    break;
                case CalculationWorkflowArtifactManifestStatus.Missing:
                    summary.MissingCount++;
                    break;
                case CalculationWorkflowArtifactManifestStatus.Unreadable:
                    summary.UnreadableCount++;
                    break;
                case CalculationWorkflowArtifactManifestStatus.HashMismatch:
                    summary.HashMismatchCount++;
                    break;
                case CalculationWorkflowArtifactManifestStatus
                    .SecurityRejected:
                    summary.SecurityRejectedCount++;
                    break;
            }

            if (entry.RequiredForCompleteness
                && CalculationWorkflowArtifactManifestPolicy
                    .IsRequiredFailure(entry.Status))
            {
                hasRequiredFailure = true;
            }
        }

        for (int index = 0; index < manifest.Exclusions.Count; index++)
        {
            summary.ExcludedCount += Math.Max(
                1,
                manifest.Exclusions[index].FileCount);
        }

        summary.ErrorCount = manifest.Issues.Count(
            issue => issue.Severity
                == CalculationWorkflowArtifactManifestIssueSeverity.Error);
        summary.WarningCount = manifest.Issues.Count(
            issue => issue.Severity
                == CalculationWorkflowArtifactManifestIssueSeverity.Warning);
        summary.IsComplete = !hasRequiredFailure
            && summary.ErrorCount == 0;
        manifest.Summary = summary;
    }

    private static void RecalculateVerificationSummary(
        CalculationWorkflowArtifactManifestVerification verification)
    {
        CalculationWorkflowArtifactVerificationSummary summary =
            verification.Summary
            ?? new CalculationWorkflowArtifactVerificationSummary();
        summary.FileCount = verification.Files.Count;
        summary.SourceVerifiedCount = 0;
        summary.PackageVerifiedCount = 0;
        summary.MissingCount = 0;
        summary.HashMismatchCount = 0;
        summary.SecurityRejectedCount = 0;
        summary.UnexpectedPackageFileCount =
            verification.UnexpectedPackageFiles.Count;

        for (int index = 0; index < verification.Files.Count; index++)
        {
            CalculationWorkflowArtifactManifestVerificationEntry entry =
                verification.Files[index];

            switch (entry.SourceStatus)
            {
                case CalculationWorkflowArtifactManifestStatus
                    .VerifiedForAssembly:
                    summary.SourceVerifiedCount++;
                    break;
                case CalculationWorkflowArtifactManifestStatus.Missing:
                    summary.MissingCount++;
                    break;
                case CalculationWorkflowArtifactManifestStatus.HashMismatch:
                    summary.HashMismatchCount++;
                    break;
                case CalculationWorkflowArtifactManifestStatus
                    .SecurityRejected:
                    summary.SecurityRejectedCount++;
                    break;
            }

            switch (entry.PackageStatus)
            {
                case CalculationWorkflowArtifactPackageVerificationStatus
                    .Verified:
                    summary.PackageVerifiedCount++;
                    break;
                case CalculationWorkflowArtifactPackageVerificationStatus
                    .Missing:
                    summary.MissingCount++;
                    break;
                case CalculationWorkflowArtifactPackageVerificationStatus
                    .HashMismatch:
                    summary.HashMismatchCount++;
                    break;
                case CalculationWorkflowArtifactPackageVerificationStatus
                    .SecurityRejected:
                    summary.SecurityRejectedCount++;
                    break;
            }
        }

        summary.ErrorCount = verification.Issues.Count(
            issue => issue.Severity
                == CalculationWorkflowArtifactManifestIssueSeverity.Error);
        summary.WarningCount = verification.Issues.Count(
            issue => issue.Severity
                == CalculationWorkflowArtifactManifestIssueSeverity.Warning);
        verification.Summary = summary;
    }

    private async Task SaveAsync(
        CalculationWorkflowArtifactManifest manifest,
        CancellationToken cancellationToken)
    {
        string path = _workspace.GetWorkflowRunArtifactManifestPath(
            manifest.RootWorkflowId);
        SemaphoreSlim gate = GetPathGate(path);
        await gate.WaitAsync(cancellationToken);

        try
        {
            string? directory = Path.GetDirectoryName(path);

            if (!string.IsNullOrWhiteSpace(directory))
            {
                Directory.CreateDirectory(directory);
            }

            string json = JsonSerializer.Serialize(
                manifest,
                _jsonOptions);
            string temporaryPath = path
                + "."
                + Guid.NewGuid().ToString("N")
                + CalculationWorkspacePaths.JsonTemporaryFileSuffix;

            try
            {
                await File.WriteAllTextAsync(
                    temporaryPath,
                    json,
                    cancellationToken);
                File.Move(temporaryPath, path, true);
            }
            finally
            {
                if (File.Exists(temporaryPath))
                {
                    File.Delete(temporaryPath);
                }
            }
        }
        finally
        {
            gate.Release();
        }
    }

    private static SemaphoreSlim GetPathGate(string path)
    {
        string fullPath = Path.GetFullPath(path);
        return PathLocks.GetOrAdd(
            fullPath,
            static _ => new SemaphoreSlim(1, 1));
    }

    private static string NormalizeRootWorkflowId(
        string rootWorkflowId)
    {
        if (string.IsNullOrWhiteSpace(rootWorkflowId))
        {
            throw new ArgumentException(
                "根工作流标识不能为空。",
                nameof(rootWorkflowId));
        }

        return rootWorkflowId.Trim();
    }

    private static void AddIssue(
        CalculationWorkflowArtifactManifest manifest,
        string code,
        string message,
        CalculationWorkflowArtifactManifestIssueSeverity severity,
        string artifactId,
        string stageId,
        string jobId,
        string logicalPath,
        string packagePath)
    {
        CalculationWorkflowArtifactManifestIssue issue =
            new CalculationWorkflowArtifactManifestIssue();
        issue.Code = code;
        issue.Message = message;
        issue.Severity = severity;
        issue.ArtifactId = artifactId;
        issue.StageId = stageId;
        issue.CalculationJobId = jobId;
        issue.LogicalPath = logicalPath;
        issue.PackagePath = packagePath;
        manifest.Issues.Add(issue);
    }

    private static void AddIssue(
        CalculationWorkflowArtifactManifestVerification verification,
        string code,
        string message,
        CalculationWorkflowArtifactManifestIssueSeverity severity,
        string artifactId,
        string stageId,
        string jobId,
        string logicalPath,
        string packagePath)
    {
        CalculationWorkflowArtifactManifestIssue issue =
            new CalculationWorkflowArtifactManifestIssue();
        issue.Code = code;
        issue.Message = message;
        issue.Severity = severity;
        issue.ArtifactId = artifactId;
        issue.StageId = stageId;
        issue.CalculationJobId = jobId;
        issue.LogicalPath = logicalPath;
        issue.PackagePath = packagePath;
        verification.Issues.Add(issue);
    }

    private static string AppendMessage(string? existing, string? addition)
    {
        if (string.IsNullOrWhiteSpace(existing))
        {
            return addition ?? string.Empty;
        }

        if (string.IsNullOrWhiteSpace(addition))
        {
            return existing;
        }

        if (string.Equals(
                existing,
                addition,
                StringComparison.Ordinal))
        {
            return existing;
        }

        return existing + " " + addition;
    }

    private enum FileReadFailure
    {
        None,
        Missing,
        Unreadable,
        Unstable
    }

    private sealed class StableFileReadResult
    {
        public bool IsStable { get; set; }

        public long Length { get; set; }

        public string Sha256 { get; set; } = string.Empty;

        public string Error { get; set; } = string.Empty;

        public FileReadFailure Failure { get; set; } =
            FileReadFailure.None;
    }

    private sealed class FileVerification
    {
        public CalculationWorkflowArtifactManifestStatus Status { get; set; } =
            CalculationWorkflowArtifactManifestStatus.SecurityRejected;

        public long? ActualLength { get; set; }

        public string ActualSha256 { get; set; } = string.Empty;

        public string IssueCode { get; set; } = string.Empty;

        public string Message { get; set; } = string.Empty;
    }
}
