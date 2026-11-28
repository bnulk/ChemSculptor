using System.Globalization;
using System.Text;
using ChemSculptor.Compute;
using ChemSculptor.Reporting;

namespace ChemSculptor.Reporting.Packaging;

/// <summary>
/// 成果包组装器。
/// 先在临时目录完成全部复制、报告、清单和校验，再原子切换为正式目录和 ZIP。
/// </summary>
public sealed class ReportPackageAssembler : IReportPackageAssembler
{
    private readonly IReportMarkdownRenderer _renderer;

    public ReportPackageAssembler(IReportMarkdownRenderer renderer)
    {
        _renderer = renderer ?? throw new ArgumentNullException(nameof(renderer));
    }

    public async Task<ReportPackageAssemblyResult> AssembleAsync(
        ReportPackageAssemblyRequest request,
        CancellationToken cancellationToken = default)
    {
        ReportPackageAssemblyResult result = new ReportPackageAssemblyResult();
        string? temporaryDirectory = null;
        string? backupDirectory = null;
        string? backupZipPath = null;
        string? temporaryZip = null;
        bool packageInstalled = false;
        bool zipCreated = false;
        bool completed = false;
        string finalDirectory = string.Empty;
        string finalZipPath = string.Empty;

        try
        {
            if (request == null)
            {
                AddError(result, ReportPackageAssemblyIssueCodes.InvalidRequest,
                    "成果包组装请求不能为空。", string.Empty, string.Empty);
                return result;
            }

            if (request.Document == null || request.Snapshot == null)
            {
                AddError(result, ReportPackageAssemblyIssueCodes.InvalidRequest,
                    "报告文档和证据快照不能为空。", string.Empty, string.Empty);
                return result;
            }

            cancellationToken.ThrowIfCancellationRequested();

            if (!TryPrepareDestination(
                    request,
                    result,
                    out string destinationDirectory,
                    out string packageName,
                    out finalDirectory,
                    out finalZipPath))
            {
                return result;
            }

            if (!ReportPackagePathPolicy.TryValidateRelativePath(
                    request.ReportFileName,
                    out string reportFileName,
                    out string reportPathError))
            {
                AddError(result, ReportPackageAssemblyIssueCodes.PackagePathInvalid,
                    "报告文件路径无效：" + reportPathError,
                    string.Empty, request.ReportFileName);
                return result;
            }

            if (!string.IsNullOrEmpty(Path.GetDirectoryName(reportFileName)))
            {
                AddError(result, ReportPackageAssemblyIssueCodes.PackagePathInvalid,
                    "报告文件必须位于包根目录。", string.Empty, reportFileName);
                return result;
            }

            if (string.Equals(reportFileName, "manifest.json",
                    StringComparison.OrdinalIgnoreCase)
                || string.Equals(reportFileName,
                    ReportPackageChecksumFile.FileName,
                    StringComparison.OrdinalIgnoreCase))
            {
                AddError(result, ReportPackageAssemblyIssueCodes.PackagePathInvalid,
                    "报告文件名与生成的清单文件冲突。", string.Empty, reportFileName);
                return result;
            }

            if (File.Exists(finalDirectory) && !request.OverwriteExisting)
            {
                AddError(result, ReportPackageAssemblyIssueCodes.ExistingPackage,
                    "已有同名成果包目录，未允许覆盖。", string.Empty, packageName);
                return result;
            }

            if (request.CreateZip
                && File.Exists(finalZipPath)
                && !request.OverwriteExisting)
            {
                AddError(result, ReportPackageAssemblyIssueCodes.ExistingPackage,
                    "已有同名成果包 ZIP，未允许覆盖。", string.Empty, packageName + ".zip");
                return result;
            }

            if (request.Document.Scope?.Kind
                    == ReportPackageScopeKind.CalculationRunArchive
                && request.Snapshot.ArtifactManifest == null)
            {
                AddError(result, ReportPackageAssemblyIssueCodes.ManifestMissing,
                    "全过程档案缺少完整文件清单，不能组装。",
                    string.Empty, string.Empty);
                return result;
            }

            temporaryDirectory = Path.Combine(
                destinationDirectory,
                "." + packageName + ".tmp-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(temporaryDirectory);

            string reportFullPath = Path.Combine(
                temporaryDirectory,
                reportFileName.Replace('/', Path.DirectorySeparatorChar));
            string markdown = _renderer.Render(request.Document);
            await File.WriteAllTextAsync(
                reportFullPath,
                markdown,
                new UTF8Encoding(encoderShouldEmitUTF8Identifier: false),
                cancellationToken);

            ReportPackageFile reportFile = await CreateGeneratedFile(
                temporaryDirectory,
                reportFileName,
                ReportPackageFileRole.ReportMarkdown,
                "text/markdown; charset=utf-8",
                request.Document.DocumentId,
                required: true,
                cancellationToken);
            List<ReportPackageFile> packageFiles = new List<ReportPackageFile>
            {
                reportFile
            };

            bool incomplete = request.Document.Completeness
                    != ReportEvidenceCompleteness.Complete
                || request.Snapshot.Completeness
                    != ReportEvidenceCompleteness.Complete
                || request.Snapshot.ArtifactManifest?.Summary.IsComplete
                    == false;
            bool copied = await CopyAuthoritativeFilesAsync(
                request,
                temporaryDirectory,
                packageFiles,
                result,
                cancellationToken);
            incomplete |= !copied;

            if (result.HasErrors)
            {
                CleanupTemporary(temporaryDirectory);
                return result;
            }

            ReportPackageStatus status = DetermineStatus(
                request,
                result,
                incomplete);
            string packageId = BuildPackageId(request, packageFiles);
            ReportPackageManifest manifest = CreateManifest(
                request,
                packageFiles,
                packageId,
                status);
            manifest.Warnings = result.Issues
                .Where(issue => issue.Severity
                    == ReportPackageAssemblyIssueSeverity.Warning)
                .Select(issue => issue.Code + ": " + issue.Message)
                .Distinct(StringComparer.Ordinal)
                .OrderBy(value => value, StringComparer.Ordinal)
                .ToList();
            string manifestPath = Path.Combine(
                temporaryDirectory,
                "manifest.json");
            await WriteManifestAsync(
                manifestPath,
                manifest,
                cancellationToken);

            List<ReportPackageFile> checksumFiles = new List<ReportPackageFile>(
                packageFiles)
            {
                await CreateGeneratedFile(
                    temporaryDirectory,
                    "manifest.json",
                    ReportPackageFileRole.Other,
                    "application/json",
                    packageId,
                    required: true,
                    cancellationToken)
            };

            string checksumPath = Path.Combine(
                temporaryDirectory,
                ReportPackageChecksumFile.FileName);
            await ReportPackageChecksumFile.WriteAsync(
                checksumPath,
                checksumFiles,
                cancellationToken);

            await VerifyTemporaryPackageAsync(
                temporaryDirectory,
                manifest,
                reportFileName,
                result,
                cancellationToken);
            if (result.HasErrors)
            {
                CleanupTemporary(temporaryDirectory);
                return result;
            }

            if (Directory.Exists(finalDirectory))
            {
                backupDirectory = Path.Combine(
                    destinationDirectory,
                    "." + packageName + ".backup-" + Guid.NewGuid().ToString("N"));
                Directory.Move(finalDirectory, backupDirectory);
            }

            Directory.Move(temporaryDirectory, finalDirectory);
            temporaryDirectory = null;
            packageInstalled = true;

            if (request.CreateZip)
            {
                temporaryZip = finalZipPath + ".tmp-" + Guid.NewGuid().ToString("N");
                await ReportPackageZipBuilder.CreateAsync(
                    finalDirectory,
                    temporaryZip,
                    request.Document.CreatedAt,
                    cancellationToken);
                await VerifyZipAsync(temporaryZip, result, cancellationToken);
                if (result.HasErrors)
                {
                    throw new InvalidOperationException("ZIP 校验失败。");
                }

                if (File.Exists(finalZipPath))
                {
                    backupZipPath = finalZipPath + ".backup-"
                        + Guid.NewGuid().ToString("N");
                    File.Move(finalZipPath, backupZipPath);
                }

                File.Move(temporaryZip, finalZipPath);
                temporaryZip = null;
                zipCreated = true;
            }

            if (backupDirectory != null)
            {
                TryDeleteDirectory(backupDirectory);
                backupDirectory = null;
            }

            if (backupZipPath != null)
            {
                TryDeleteFile(backupZipPath);
                backupZipPath = null;
            }

            completed = true;

            result.Succeeded = true;
            result.PackageId = packageId;
            result.PackageDirectory = finalDirectory;
            result.ZipPath = request.CreateZip ? finalZipPath : string.Empty;
            result.ManifestPath = Path.Combine(finalDirectory, "manifest.json");
            result.ChecksumPath = Path.Combine(finalDirectory,
                ReportPackageChecksumFile.FileName);
            result.ReportPath = Path.Combine(finalDirectory, reportFileName);
            result.Status = status;
            result.Manifest = manifest;
            return result;
        }
        catch (OperationCanceledException)
        {
            AddError(result, ReportPackageAssemblyIssueCodes.AssemblyFailed,
                "成果包组装被取消。", string.Empty, string.Empty);
            return result;
        }
        catch (Exception exception)
        {
            AddError(result, ReportPackageAssemblyIssueCodes.AssemblyFailed,
                "成果包组装失败：" + exception.Message,
                string.Empty, string.Empty);
            return result;
        }
        finally
        {
            if (!completed)
            {
                if (temporaryDirectory != null)
                {
                    CleanupTemporary(temporaryDirectory);
                }

                if (temporaryZip != null)
                {
                    TryDeleteFile(temporaryZip);
                }

                if (packageInstalled)
                {
                    TryDeleteDirectory(finalDirectory);
                }

                if (backupDirectory != null
                    && Directory.Exists(backupDirectory))
                {
                    try
                    {
                        if (Directory.Exists(finalDirectory))
                        {
                            Directory.Delete(finalDirectory, recursive: true);
                        }

                        Directory.Move(backupDirectory, finalDirectory);
                        backupDirectory = null;
                    }
                    catch
                    {
                        // 回滚失败时保留备份目录，避免删除唯一完整副本。
                    }
                }

                if (zipCreated)
                {
                    TryDeleteFile(finalZipPath);
                }

                if (backupZipPath != null)
                {
                    try
                    {
                        if (File.Exists(finalZipPath))
                        {
                            File.Delete(finalZipPath);
                        }

                        if (File.Exists(backupZipPath))
                        {
                            File.Move(backupZipPath, finalZipPath);
                        }

                        backupZipPath = null;
                    }
                    catch
                    {
                        // 回滚失败时保留 ZIP 备份。
                    }
                }
            }
        }
    }

    private static bool TryPrepareDestination(
        ReportPackageAssemblyRequest request,
        ReportPackageAssemblyResult result,
        out string destinationDirectory,
        out string packageName,
        out string finalDirectory,
        out string finalZipPath)
    {
        destinationDirectory = string.Empty;
        packageName = string.Empty;
        finalDirectory = string.Empty;
        finalZipPath = string.Empty;

        if (string.IsNullOrWhiteSpace(request.DestinationDirectory))
        {
            AddError(result, ReportPackageAssemblyIssueCodes.DestinationInvalid,
                "成果包目标目录不能为空。", string.Empty, string.Empty);
            return false;
        }

        try
        {
            destinationDirectory = Path.GetFullPath(
                request.DestinationDirectory.Trim());
            Directory.CreateDirectory(destinationDirectory);
        }
        catch (Exception exception)
        {
            AddError(result, ReportPackageAssemblyIssueCodes.DestinationInvalid,
                "成果包目标目录无效：" + exception.Message,
                string.Empty, request.DestinationDirectory);
            return false;
        }

        string candidateName = request.PackageName;
        if (string.IsNullOrWhiteSpace(candidateName))
        {
            candidateName = request.Document.Scope?.Kind
                    == ReportPackageScopeKind.CalculationRunArchive
                ? "calculation-run-" + request.Snapshot.RootWorkflowId
                : "scientific-point-" + request.Snapshot.ResultId;
        }

        if (!ReportPackagePathPolicy.TryNormalizePackageName(
                candidateName,
                out packageName,
                out string nameError))
        {
            AddError(result, ReportPackageAssemblyIssueCodes.PackageNameInvalid,
                "成果包名称无效：" + nameError,
                string.Empty, candidateName);
            return false;
        }

        finalDirectory = Path.Combine(destinationDirectory, packageName);
        finalZipPath = finalDirectory + ".zip";
        return true;
    }

    private static async Task<bool> CopyAuthoritativeFilesAsync(
        ReportPackageAssemblyRequest request,
        string temporaryDirectory,
        List<ReportPackageFile> packageFiles,
        ReportPackageAssemblyResult result,
        CancellationToken cancellationToken)
    {
        CalculationWorkflowArtifactManifest? manifest =
            request.Snapshot.ArtifactManifest;
        if (manifest == null)
        {
            return true;
        }

        HashSet<string> packagePaths =
            new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        Dictionary<string, string> fileNames =
            new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        foreach (CalculationWorkflowArtifactManifestEntry entry
            in manifest.Files.OrderBy(
                item => item.PackagePath,
                StringComparer.Ordinal))
        {
            cancellationToken.ThrowIfCancellationRequested();

            if (entry.Status
                != CalculationWorkflowArtifactManifestStatus
                    .VerifiedForAssembly)
            {
                if (entry.RequiredForCompleteness)
                {
                    AddError(
                        result,
                        ReportPackageAssemblyIssueCodes
                            .RequiredArtifactNotVerified,
                        "必要文件未通过服务端清单校验，不能组装。",
                        entry.ArtifactId,
                        entry.PackagePath);
                }
                else
                {
                    AddWarning(
                        result,
                        ReportPackageAssemblyIssueCodes
                            .RequiredArtifactNotVerified,
                        "可选文件未通过服务端清单校验，已跳过。",
                        entry.ArtifactId,
                        entry.PackagePath);
                }

                continue;
            }

            if (!entry.IsDownloadAllowed)
            {
                if (entry.RequiredForCompleteness)
                {
                    AddError(
                        result,
                        ReportPackageAssemblyIssueCodes.ArtifactNotDownloadable,
                        "必要文件不允许下载。",
                        entry.ArtifactId,
                        entry.PackagePath);
                }
                else
                {
                    AddWarning(
                        result,
                        ReportPackageAssemblyIssueCodes.ArtifactNotDownloadable,
                        "可选文件不允许下载，已跳过。",
                        entry.ArtifactId,
                        entry.PackagePath);
                }

                continue;
            }

            if (!ReportPackagePathPolicy.TryValidateRelativePath(
                    entry.PackagePath,
                    out string packagePath,
                    out string pathError))
            {
                AddError(
                    result,
                    ReportPackageAssemblyIssueCodes.PackagePathInvalid,
                    "文件包内路径无效：" + pathError,
                    entry.ArtifactId,
                    entry.PackagePath);
                continue;
            }

            if (string.Equals(packagePath, "manifest.json",
                    StringComparison.OrdinalIgnoreCase)
                || string.Equals(packagePath,
                    ReportPackageChecksumFile.FileName,
                    StringComparison.OrdinalIgnoreCase))
            {
                AddError(
                    result,
                    ReportPackageAssemblyIssueCodes.PackagePathInvalid,
                    "文件包内路径与生成的包清单或校验文件冲突。",
                    entry.ArtifactId,
                    packagePath);
                continue;
            }

            if (!packagePaths.Add(packagePath))
            {
                AddError(
                    result,
                    ReportPackageAssemblyIssueCodes.DuplicatePackagePath,
                    "两个文件生成了相同的包内路径。",
                    entry.ArtifactId,
                    packagePath);
                continue;
            }

            string fileName = Path.GetFileName(packagePath);
            if (fileNames.TryGetValue(fileName, out string? previousPath)
                && !string.Equals(
                    previousPath,
                    packagePath,
                    StringComparison.OrdinalIgnoreCase))
            {
                AddWarning(
                    result,
                    ReportPackageAssemblyIssueCodes.DuplicateFileName,
                    "不同目录下存在同名文件；完整包内路径仍然唯一。",
                    entry.ArtifactId,
                    packagePath);
            }
            else
            {
                fileNames[fileName] = packagePath;
            }

            SourceFileResolution source = ResolveSourceFile(
                request,
                entry,
                result);
            if (!source.Succeeded)
            {
                continue;
            }

            if (!ReportPackagePathPolicy.TryGetFileLength(
                    source.FullPath,
                    out long sourceLength,
                    out string lengthError))
            {
                AddError(
                    result,
                    ReportPackageAssemblyIssueCodes.SourceNotFound,
                    "无法读取源文件长度：" + lengthError,
                    entry.ArtifactId,
                    packagePath);
                continue;
            }

            if (sourceLength == 0)
            {
                if (entry.RequiredForCompleteness)
                {
                    AddError(
                        result,
                        ReportPackageAssemblyIssueCodes.EmptyFileRequired,
                        "必要文件为空，不能组装。",
                        entry.ArtifactId,
                        packagePath);
                }
                else
                {
                    AddWarning(
                        result,
                        ReportPackageAssemblyIssueCodes.EmptyFileOptional,
                        "可选文件为空，已跳过。",
                        entry.ArtifactId,
                        packagePath);
                }

                continue;
            }

            if (entry.Length.HasValue && entry.Length.Value != sourceLength)
            {
                AddError(
                    result,
                    ReportPackageAssemblyIssueCodes.SourceLengthMismatch,
                    "源文件长度与已验证清单不一致。",
                    entry.ArtifactId,
                    packagePath);
                continue;
            }

            if (string.IsNullOrWhiteSpace(entry.Sha256))
            {
                AddError(
                    result,
                    ReportPackageAssemblyIssueCodes.FileHashMismatch,
                    "已验证文件缺少 SHA-256。",
                    entry.ArtifactId,
                    packagePath);
                continue;
            }

            string targetPath = Path.Combine(
                temporaryDirectory,
                packagePath.Replace('/', Path.DirectorySeparatorChar));
            string? targetDirectory = Path.GetDirectoryName(targetPath);
            if (!string.IsNullOrEmpty(targetDirectory))
            {
                Directory.CreateDirectory(targetDirectory);
            }

            try
            {
                File.Copy(source.FullPath, targetPath, overwrite: false);
            }
            catch (Exception exception)
            {
                AddError(
                    result,
                    ReportPackageAssemblyIssueCodes.SourceChanged,
                    "复制源文件失败：" + exception.Message,
                    entry.ArtifactId,
                    packagePath);
                continue;
            }

            string copiedHash = await ReportPackagePathPolicy
                .ComputeSha256Async(targetPath, cancellationToken);
            if (!string.Equals(
                    copiedHash,
                    entry.Sha256,
                    StringComparison.OrdinalIgnoreCase))
            {
                TryDeleteFile(targetPath);
                AddError(
                    result,
                    ReportPackageAssemblyIssueCodes.FileHashMismatch,
                    "复制后的文件 SHA-256 与已验证清单不一致。",
                    entry.ArtifactId,
                    packagePath);
                continue;
            }

            packageFiles.Add(new ReportPackageFile
            {
                Path = packagePath,
                Role = MapRole(entry.Role),
                MediaType = string.IsNullOrWhiteSpace(entry.MediaType)
                    ? "application/octet-stream"
                    : entry.MediaType,
                Length = sourceLength,
                Sha256 = copiedHash,
                SourceReferenceId = entry.ArtifactId,
                IsRequired = entry.RequiredForCompleteness
            });
        }

        return !result.HasErrors;
    }

    private static SourceFileResolution ResolveSourceFile(
        ReportPackageAssemblyRequest request,
        CalculationWorkflowArtifactManifestEntry entry,
        ReportPackageAssemblyResult result)
    {
        if (request.SourceFilesByArtifactId.TryGetValue(
                entry.ArtifactId,
                out string? mappedPath))
        {
            if (string.IsNullOrWhiteSpace(mappedPath))
            {
                AddError(
                    result,
                    ReportPackageAssemblyIssueCodes.SourceNotFound,
                    "源文件映射为空。",
                    entry.ArtifactId,
                    entry.PackagePath);
                return SourceFileResolution.Failed();
            }

            string fullMappedPath = Path.GetFullPath(mappedPath);
            if (!File.Exists(fullMappedPath))
            {
                AddError(
                    result,
                    ReportPackageAssemblyIssueCodes.SourceNotFound,
                    "映射的源文件不存在。",
                    entry.ArtifactId,
                    entry.PackagePath);
                return SourceFileResolution.Failed();
            }

            string? parent = Path.GetDirectoryName(fullMappedPath);
            if (!string.IsNullOrEmpty(parent)
                && ReportPackagePathPolicy.HasReparsePoint(
                    parent,
                    fullMappedPath,
                    out string mappedReparseError))
            {
                AddError(
                    result,
                    ReportPackageAssemblyIssueCodes.SourceReparsePoint,
                    "源文件路径不安全：" + mappedReparseError,
                    entry.ArtifactId,
                    entry.PackagePath);
                return SourceFileResolution.Failed();
            }

            return SourceFileResolution.Success(fullMappedPath);
        }

        ReportJobEvidence? job = request.Snapshot.Jobs
            .FirstOrDefault(item => string.Equals(
                item.JobId,
                entry.CalculationJobId,
                StringComparison.Ordinal));
        string jobDirectory = job?.JobDirectory
            ?? job?.Job?.WorkspaceDirectory
            ?? string.Empty;
        if (string.IsNullOrWhiteSpace(jobDirectory))
        {
            AddError(
                result,
                ReportPackageAssemblyIssueCodes.SourceNotFound,
                "找不到文件所属作业目录。",
                entry.ArtifactId,
                entry.PackagePath);
            return SourceFileResolution.Failed();
        }

        string candidate = Path.Combine(
            jobDirectory,
            entry.LogicalPath.Replace('/', Path.DirectorySeparatorChar));
        if (!ReportPackagePathPolicy.TryResolveWithinRoot(
                jobDirectory,
                candidate,
                out string fullPath,
                out string rootError))
        {
            AddError(
                result,
                ReportPackageAssemblyIssueCodes.SourceOutsideRoot,
                "源文件路径不安全：" + rootError,
                entry.ArtifactId,
                entry.PackagePath);
            return SourceFileResolution.Failed();
        }

        if (ReportPackagePathPolicy.HasReparsePoint(
                jobDirectory,
                fullPath,
                out string jobReparseError))
        {
            AddError(
                result,
                ReportPackageAssemblyIssueCodes.SourceReparsePoint,
                "源文件路径不安全：" + jobReparseError,
                entry.ArtifactId,
                entry.PackagePath);
            return SourceFileResolution.Failed();
        }

        if (!File.Exists(fullPath))
        {
            AddError(
                result,
                ReportPackageAssemblyIssueCodes.SourceNotFound,
                "源文件不存在。",
                entry.ArtifactId,
                entry.PackagePath);
            return SourceFileResolution.Failed();
        }

        return SourceFileResolution.Success(fullPath);
    }

    private static async Task<ReportPackageFile> CreateGeneratedFile(
        string rootDirectory,
        string relativePath,
        ReportPackageFileRole role,
        string mediaType,
        string sourceReferenceId,
        bool required,
        CancellationToken cancellationToken)
    {
        string fullPath = Path.Combine(
            rootDirectory,
            relativePath.Replace('/', Path.DirectorySeparatorChar));
        FileInfo info = new FileInfo(fullPath);
        string hash = await ReportPackagePathPolicy.ComputeSha256Async(
            fullPath,
            cancellationToken);
        return new ReportPackageFile
        {
            Path = relativePath,
            Role = role,
            MediaType = mediaType,
            Length = info.Length,
            Sha256 = hash,
            SourceReferenceId = sourceReferenceId,
            IsRequired = required
        };
    }

    private static ReportPackageStatus DetermineStatus(
        ReportPackageAssemblyRequest request,
        ReportPackageAssemblyResult result,
        bool incomplete)
    {
        bool complete = !incomplete
            && request.Document.Completeness
                == ReportEvidenceCompleteness.Complete;

        if (complete && request.Document.Scope == null)
        {
            complete = false;
        }

        if (complete)
        {
            ReportPackageScopeValidationResult validation =
                ReportPackageScopeValidator.Validate(
                    request.Document.Scope,
                    ReportPackageStatus.Complete,
                    request.Document.ResultId,
                    request.Snapshot.RootWorkflowId);
            if (!validation.IsValid)
            {
                complete = false;
                foreach (ReportEvidenceIssue issue in validation.Issues)
                {
                    AddWarning(
                        result,
                        ReportPackageAssemblyIssueCodes.ScopeInvalid,
                        issue.Message,
                        issue.ReferenceId,
                        string.Empty);
                }
            }
        }

        if (!complete)
        {
            AddWarning(
                result,
                ReportPackageAssemblyIssueCodes.PackageValidationFailed,
                "成果包已生成，但证据范围或可选文件不完整，状态标记为 Partial。",
                string.Empty,
                string.Empty);
        }

        return complete
            ? ReportPackageStatus.Complete
            : ReportPackageStatus.Partial;
    }

    private static string BuildPackageId(
        ReportPackageAssemblyRequest request,
        List<ReportPackageFile> files)
    {
        StringBuilder builder = new StringBuilder();
        builder.Append(request.Document.DocumentId);
        builder.Append('|');
        builder.Append(request.Snapshot.SnapshotSha256);
        foreach (ReportPackageFile file in files
            .OrderBy(item => item.Path, StringComparer.Ordinal))
        {
            builder.Append('|');
            builder.Append(file.Path);
            builder.Append('|');
            builder.Append(file.Sha256);
        }

        return "package-" + ReportPackagePathPolicy
            .ComputeSha256(builder.ToString())
            .Substring(0, 32);
    }

    private static ReportPackageManifest CreateManifest(
        ReportPackageAssemblyRequest request,
        List<ReportPackageFile> files,
        string packageId,
        ReportPackageStatus status)
    {
        List<ReportPackageFile> ordered = files
            .OrderBy(file => file.Path, StringComparer.Ordinal)
            .ToList();
        return new ReportPackageManifest
        {
            PackageId = packageId,
            RequestId = request.Document.RequestId,
            ResultId = request.Document.ResultId,
            Scope = request.Document.Scope,
            SnapshotId = request.Document.SnapshotId,
            ReportDocumentId = request.Document.DocumentId,
            Status = status,
            Completeness = request.Document.Completeness,
            Files = ordered,
            ChecksumManifestPath = ReportPackageChecksumFile.FileName,
            TotalBytes = ordered.Sum(file => file.Length),
            CreatedAt = request.Document.CreatedAt
        };
    }

    private static async Task WriteManifestAsync(
        string path,
        ReportPackageManifest manifest,
        CancellationToken cancellationToken)
    {
        string json = ReportContractSerializer.Serialize(manifest)
            .Replace("\r\n", "\n", StringComparison.Ordinal)
            .Replace('\r', '\n');
        await File.WriteAllTextAsync(
            path,
            json,
            new UTF8Encoding(encoderShouldEmitUTF8Identifier: false),
            cancellationToken);
    }

    private static async Task VerifyTemporaryPackageAsync(
        string temporaryDirectory,
        ReportPackageManifest manifest,
        string reportFileName,
        ReportPackageAssemblyResult result,
        CancellationToken cancellationToken)
    {
        if (manifest.Status != ReportPackageStatus.Complete
            && manifest.Status != ReportPackageStatus.Partial)
        {
            AddError(
                result,
                ReportPackageAssemblyIssueCodes.PackageValidationFailed,
                "包清单状态不是 Complete 或 Partial。",
                string.Empty,
                "manifest.json");
        }

        Dictionary<string, ReportPackageFile> expectedFiles =
            new Dictionary<string, ReportPackageFile>(
                StringComparer.OrdinalIgnoreCase);
        foreach (ReportPackageFile file in manifest.Files)
        {
            if (!ReportPackagePathPolicy.TryValidateRelativePath(
                    file.Path,
                    out string normalizedPath,
                    out string pathError))
            {
                AddError(
                    result,
                    ReportPackageAssemblyIssueCodes.PackagePathInvalid,
                    "清单文件路径无效：" + pathError,
                    file.SourceReferenceId,
                    file.Path);
                continue;
            }

            if (!expectedFiles.TryAdd(normalizedPath, file))
            {
                AddError(
                    result,
                    ReportPackageAssemblyIssueCodes.DuplicatePackagePath,
                    "清单包含重复的包内路径。",
                    file.SourceReferenceId,
                    normalizedPath);
                continue;
            }

            string fullPath = Path.Combine(
                temporaryDirectory,
                normalizedPath.Replace('/', Path.DirectorySeparatorChar));
            if (!File.Exists(fullPath))
            {
                AddError(
                    result,
                    ReportPackageAssemblyIssueCodes.PackageValidationFailed,
                    "清单中的文件在临时包内不存在。",
                    file.SourceReferenceId,
                    normalizedPath);
                continue;
            }

            long length = new FileInfo(fullPath).Length;
            if (length != file.Length)
            {
                AddError(
                    result,
                    ReportPackageAssemblyIssueCodes.PackageValidationFailed,
                    "清单文件长度与实际文件不一致。",
                    file.SourceReferenceId,
                    normalizedPath);
            }

            string hash = await ReportPackagePathPolicy.ComputeSha256Async(
                fullPath,
                cancellationToken);
            if (!string.Equals(
                    hash,
                    file.Sha256,
                    StringComparison.OrdinalIgnoreCase))
            {
                AddError(
                    result,
                    ReportPackageAssemblyIssueCodes.FileHashMismatch,
                    "清单文件 SHA-256 与实际文件不一致。",
                    file.SourceReferenceId,
                    normalizedPath);
            }
        }

        if (!expectedFiles.ContainsKey(reportFileName))
        {
            AddError(
                result,
                ReportPackageAssemblyIssueCodes.PackageValidationFailed,
                "清单没有登记报告 Markdown。",
                string.Empty,
                reportFileName);
        }

        string checksumPath = Path.Combine(
            temporaryDirectory,
            ReportPackageChecksumFile.FileName);
        if (!File.Exists(checksumPath))
        {
            AddError(
                result,
                ReportPackageAssemblyIssueCodes.ChecksumWriteFailed,
                "checksums.sha256 不存在。",
                string.Empty,
                ReportPackageChecksumFile.FileName);
            return;
        }

        string checksumText = await File.ReadAllTextAsync(
            checksumPath,
            cancellationToken);
        Dictionary<string, string> checksumHashes =
            ParseChecksumFile(checksumText, result);

        HashSet<string> expectedChecksumPaths =
            new HashSet<string>(
                expectedFiles.Keys,
                StringComparer.OrdinalIgnoreCase)
            {
                "manifest.json"
            };

        foreach (string path in expectedChecksumPaths)
        {
            if (!checksumHashes.ContainsKey(path))
            {
                AddError(
                    result,
                    ReportPackageAssemblyIssueCodes.PackageValidationFailed,
                    "checksums.sha256 缺少文件登记。",
                    string.Empty,
                    path);
            }
        }

        foreach (string path in checksumHashes.Keys)
        {
            if (!expectedChecksumPaths.Contains(path))
            {
                AddError(
                    result,
                    ReportPackageAssemblyIssueCodes.PackageValidationFailed,
                    "checksums.sha256 登记了清单之外的文件。",
                    string.Empty,
                    path);
            }
        }

        foreach (KeyValuePair<string, string> pair in checksumHashes)
        {
            string fullPath = Path.Combine(
                temporaryDirectory,
                pair.Key.Replace('/', Path.DirectorySeparatorChar));
            if (!File.Exists(fullPath))
            {
                AddError(
                    result,
                    ReportPackageAssemblyIssueCodes.PackageValidationFailed,
                    "校验文件登记的文件不存在。",
                    string.Empty,
                    pair.Key);
                continue;
            }

            string actualHash = await ReportPackagePathPolicy
                .ComputeSha256Async(fullPath, cancellationToken);
            if (!string.Equals(
                    actualHash,
                    pair.Value,
                    StringComparison.OrdinalIgnoreCase))
            {
                AddError(
                    result,
                    ReportPackageAssemblyIssueCodes.FileHashMismatch,
                    "校验文件中的 SHA-256 与实际文件不一致。",
                    string.Empty,
                    pair.Key);
            }
        }

        HashSet<string> actualPaths = Directory
            .EnumerateFiles(
                temporaryDirectory,
                "*",
                SearchOption.AllDirectories)
            .Select(path => Path.GetRelativePath(temporaryDirectory, path)
                .Replace(Path.DirectorySeparatorChar, '/'))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (string actualPath in actualPaths)
        {
            if (string.Equals(
                    actualPath,
                    ReportPackageChecksumFile.FileName,
                    StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            if (!expectedChecksumPaths.Contains(actualPath))
            {
                AddError(
                    result,
                    ReportPackageAssemblyIssueCodes.PackageValidationFailed,
                    "包内存在清单之外的文件。",
                    string.Empty,
                    actualPath);
            }
        }
    }

    private static Dictionary<string, string> ParseChecksumFile(
        string text,
        ReportPackageAssemblyResult result)
    {
        Dictionary<string, string> hashes =
            new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        string[] lines = text
            .Replace("\r\n", "\n", StringComparison.Ordinal)
            .Replace('\r', '\n')
            .Split('\n', StringSplitOptions.RemoveEmptyEntries);

        foreach (string line in lines)
        {
            int separator = line.IndexOf("  ", StringComparison.Ordinal);
            if (separator != 64 || line.Length <= separator + 2)
            {
                AddError(
                    result,
                    ReportPackageAssemblyIssueCodes.ChecksumWriteFailed,
                    "checksums.sha256 行格式无效。",
                    string.Empty,
                    string.Empty);
                continue;
            }

            string hash = line.Substring(0, 64);
            string path = line.Substring(separator + 2);
            if (!ReportPackagePathPolicy.TryValidateRelativePath(
                    path,
                    out string normalized,
                    out string pathError))
            {
                AddError(
                    result,
                    ReportPackageAssemblyIssueCodes.PackagePathInvalid,
                    "校验文件中的路径无效：" + pathError,
                    string.Empty,
                    path);
                continue;
            }

            if (!hashes.TryAdd(normalized, hash))
            {
                AddError(
                    result,
                    ReportPackageAssemblyIssueCodes.PackageValidationFailed,
                    "checksums.sha256 包含重复路径。",
                    string.Empty,
                    normalized);
            }
        }

        return hashes;
    }

    private static async Task VerifyZipAsync(
        string zipPath,
        ReportPackageAssemblyResult result,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using System.IO.Compression.ZipArchive archive =
            System.IO.Compression.ZipFile.OpenRead(zipPath);
        if (archive.Entries.Count == 0)
        {
            AddError(
                result,
                ReportPackageAssemblyIssueCodes.ZipFailed,
                "ZIP 不包含任何文件。",
                string.Empty,
                string.Empty);
            return;
        }

        HashSet<string> paths =
            new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (System.IO.Compression.ZipArchiveEntry entry
            in archive.Entries)
        {
            if (!ReportPackagePathPolicy.TryValidateRelativePath(
                    entry.FullName,
                    out string normalized,
                    out string pathError))
            {
                AddError(
                    result,
                    ReportPackageAssemblyIssueCodes.ZipFailed,
                    "ZIP 条目路径无效：" + pathError,
                    string.Empty,
                    entry.FullName);
                continue;
            }

            if (!paths.Add(normalized))
            {
                AddError(
                    result,
                    ReportPackageAssemblyIssueCodes.ZipFailed,
                    "ZIP 包含重复条目。",
                    string.Empty,
                    normalized);
            }
        }

        if (!paths.Contains("manifest.json")
            || !paths.Contains(ReportPackageChecksumFile.FileName))
        {
            AddError(
                result,
                ReportPackageAssemblyIssueCodes.ZipFailed,
                "ZIP 缺少 manifest.json 或 checksums.sha256。",
                string.Empty,
                string.Empty);
        }

        await Task.CompletedTask;
    }

    private static ReportPackageFileRole MapRole(
        CalculationWorkflowArtifactRole role)
    {
        return role switch
        {
            CalculationWorkflowArtifactRole.SourceInput
                or CalculationWorkflowArtifactRole.GeometryInput
                or CalculationWorkflowArtifactRole.ProgramInput
                => ReportPackageFileRole.InputArtifact,
            CalculationWorkflowArtifactRole.PrimaryOutput
                or CalculationWorkflowArtifactRole.PostProcessOutput
                or CalculationWorkflowArtifactRole.ScientificData
                or CalculationWorkflowArtifactRole.Narrative
                => ReportPackageFileRole.OutputArtifact,
            CalculationWorkflowArtifactRole.RestartState
                => ReportPackageFileRole.RestartArtifact,
            CalculationWorkflowArtifactRole.Report
                => ReportPackageFileRole.ReportMarkdown,
            CalculationWorkflowArtifactRole.Manifest
                => ReportPackageFileRole.Other,
            CalculationWorkflowArtifactRole.Checksum
                => ReportPackageFileRole.ChecksumManifest,
            _ => ReportPackageFileRole.Other
        };
    }

    private static void AddError(
        ReportPackageAssemblyResult result,
        string code,
        string message,
        string artifactId,
        string packagePath)
    {
        result.Issues.Add(new ReportPackageAssemblyIssue
        {
            Code = code,
            Severity = ReportPackageAssemblyIssueSeverity.Error,
            Message = message,
            ArtifactId = artifactId,
            PackagePath = packagePath
        });
    }

    private static void AddWarning(
        ReportPackageAssemblyResult result,
        string code,
        string message,
        string artifactId,
        string packagePath)
    {
        result.Issues.Add(new ReportPackageAssemblyIssue
        {
            Code = code,
            Severity = ReportPackageAssemblyIssueSeverity.Warning,
            Message = message,
            ArtifactId = artifactId,
            PackagePath = packagePath
        });
    }

    private static void CleanupTemporary(string? directory)
    {
        TryDeleteDirectory(directory);
    }

    private static void TryDeleteDirectory(string? directory)
    {
        if (string.IsNullOrWhiteSpace(directory)
            || !Directory.Exists(directory))
        {
            return;
        }

        try
        {
            Directory.Delete(directory, recursive: true);
        }
        catch
        {
            // 清理失败不能掩盖原始组装错误。
        }
    }

    private static void TryDeleteFile(string? path)
    {
        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
        {
            return;
        }

        try
        {
            File.Delete(path);
        }
        catch
        {
            // 清理失败不能掩盖原始组装错误。
        }
    }

    private sealed class SourceFileResolution
    {
        public bool Succeeded { get; private set; }

        public string FullPath { get; private set; } = string.Empty;

        public static SourceFileResolution Success(string fullPath)
        {
            return new SourceFileResolution
            {
                Succeeded = true,
                FullPath = fullPath
            };
        }

        public static SourceFileResolution Failed()
        {
            return new SourceFileResolution();
        }
    }
}
