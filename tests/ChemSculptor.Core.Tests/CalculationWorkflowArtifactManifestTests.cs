using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using ChemSculptor.Compute;

namespace ChemSculptor.Core.Tests;

/// <summary>根工作流服务端文件清单与 SHA-256 复核测试。</summary>
public class CalculationWorkflowArtifactManifestTests
{
    private const string RootWorkflowId = "workflow-manifest";
    private const string StageId = "optimization";
    private const string JobId = "job-manifest";
    private const int StageOrder = 1;

    /// <summary>多文件清单记录角色、媒体类型、必要性、路径和稳定摘要。</summary>
    [Fact]
    public async Task BuildsCompleteManifestWithStableHashes()
    {
        string root = CreateTemporaryRoot();

        try
        {
            WorkspaceManager workspace = CreateWorkspace(root);
            const string geometry = "geometry-data";
            const string checkpoint = "checkpoint-data";
            const string output = "output-data";
            await WriteJobFileAsync(
                workspace,
                "input/geometry.xyz",
                geometry);
            await WriteJobFileAsync(
                workspace,
                "run/checkpoint.chk",
                checkpoint);
            await WriteJobFileAsync(
                workspace,
                "run/output.log",
                output);
            FakeDiscoveryRepository discovery =
                new FakeDiscoveryRepository(CreateSnapshot(
                    CreateEntry(
                        "artifact-output",
                        "run/output.log",
                        CalculationWorkflowArtifactRole.PrimaryOutput,
                        "text/plain; charset=utf-8",
                        output.Length),
                    CreateEntry(
                        "artifact-geometry",
                        "input/geometry.xyz",
                        CalculationWorkflowArtifactRole.GeometryInput,
                        "chemical/x-xyz",
                        geometry.Length),
                    CreateEntry(
                        "artifact-checkpoint",
                        "run/checkpoint.chk",
                        CalculationWorkflowArtifactRole.RestartState,
                        "application/octet-stream",
                        checkpoint.Length,
                        CalculationWorkflowArtifactRequirement.Optional)));
            FileCalculationWorkflowArtifactManifestRepository repository =
                new FileCalculationWorkflowArtifactManifestRepository(
                    workspace,
                    discovery);

            CalculationWorkflowArtifactManifest manifest =
                await repository.BuildAsync(RootWorkflowId);

            Assert.Equal(3, manifest.Files.Count);
            Assert.Equal(
                new[]
                {
                    "input/geometry.xyz",
                    "run/checkpoint.chk",
                    "run/output.log"
                },
                manifest.Files.Select(file => file.LogicalPath));

            CalculationWorkflowArtifactManifestEntry geometryEntry =
                FindFile(manifest, "input/geometry.xyz");
            Assert.Equal(
                CalculationWorkflowArtifactRole.GeometryInput,
                geometryEntry.Role);
            Assert.Equal("chemical/x-xyz", geometryEntry.MediaType);
            Assert.True(geometryEntry.RequiredForCompleteness);
            Assert.Equal(geometry.Length, geometryEntry.Length);
            Assert.Equal(
                ComputeSha256(geometry),
                geometryEntry.Sha256);
            Assert.Equal(
                "process/stages/01-optimization/jobs/"
                    + "attempt-00_job-manifest/input/geometry.xyz",
                geometryEntry.PackagePath);
            Assert.True(geometryEntry.IsDownloadAllowed);
            Assert.Equal(
                CalculationWorkflowArtifactManifestStatus
                    .VerifiedForAssembly,
                geometryEntry.Status);

            CalculationWorkflowArtifactManifestEntry checkpointEntry =
                FindFile(manifest, "run/checkpoint.chk");
            Assert.False(checkpointEntry.RequiredForCompleteness);
            Assert.Equal(
                CalculationWorkflowArtifactSourceKind.ExistingFile,
                checkpointEntry.SourceType);
            Assert.Equal(JobId, checkpointEntry.SourceReferenceId);
            Assert.Equal(3, manifest.Summary.VerifiedCount);
            Assert.Equal(2, manifest.Summary.RequiredVerifiedCount);
            Assert.True(manifest.Summary.IsComplete);
            Assert.Equal(0, manifest.Summary.ErrorCount);

            CalculationWorkflowArtifactManifest? loaded =
                await repository.GetAsync(RootWorkflowId);
            Assert.NotNull(loaded);
            Assert.Equal(
                manifest.Files.Select(file => file.ArtifactId),
                loaded.Files.Select(file => file.ArtifactId));
            Assert.Equal(
                manifest.Files.Select(file => file.Sha256),
                loaded.Files.Select(file => file.Sha256));
            Assert.True(File.Exists(
                workspace.GetWorkflowRunArtifactManifestPath(
                    RootWorkflowId)));
        }
        finally
        {
            DeleteTemporaryRoot(root);
        }
    }

    /// <summary>发现后文件被删除时，必要清单项缺失并使清单不完整。</summary>
    [Fact]
    public async Task DeletedRequiredFileMakesManifestIncomplete()
    {
        string root = CreateTemporaryRoot();

        try
        {
            WorkspaceManager workspace = CreateWorkspace(root);
            const string content = "required-output";
            string path = GetJobFilePath(
                workspace,
                "run/output.log");
            await WriteJobFileAsync(
                workspace,
                "run/output.log",
                content);
            File.Delete(path);
            FileCalculationWorkflowArtifactManifestRepository repository =
                CreateManifestRepository(
                    workspace,
                    CreateSnapshot(CreateEntry(
                        "artifact-output",
                        "run/output.log",
                        CalculationWorkflowArtifactRole.PrimaryOutput,
                        "text/plain; charset=utf-8",
                        content.Length)));

            CalculationWorkflowArtifactManifest manifest =
                await repository.BuildAsync(RootWorkflowId);

            CalculationWorkflowArtifactManifestEntry file =
                Assert.Single(manifest.Files);
            Assert.Equal(
                CalculationWorkflowArtifactManifestStatus.Missing,
                file.Status);
            Assert.Null(file.Length);
            Assert.Empty(file.Sha256);
            Assert.False(file.IsDownloadAllowed);
            Assert.False(manifest.Summary.IsComplete);
            Assert.Contains(
                manifest.Issues,
                issue => issue.Code
                    == CalculationWorkflowArtifactManifestIssueCodes
                        .FileMissing);
            Assert.Contains(
                manifest.Issues,
                issue => issue.Code
                    == CalculationWorkflowArtifactManifestIssueCodes
                        .RequiredEvidenceNotVerified);
        }
        finally
        {
            DeleteTemporaryRoot(root);
        }
    }

    /// <summary>必要文件是否降低完整性取决于发现状态，而不是仅看是否已验证。</summary>
    [Theory]
    [InlineData(CalculationWorkflowArtifactDiscoveryStatus.NotExpected, true)]
    [InlineData(CalculationWorkflowArtifactDiscoveryStatus.Present, false)]
    public async Task RequiredEvidenceCompletenessRespectsDiscoveryState(
        CalculationWorkflowArtifactDiscoveryStatus discoveryStatus,
        bool expectedComplete)
    {
        string root = CreateTemporaryRoot();

        try
        {
            WorkspaceManager workspace = CreateWorkspace(root);
            CalculationWorkflowArtifactDiscoveryEntry discoveryEntry =
                CreateEntry(
                    "artifact-required",
                    "run/required.log",
                    CalculationWorkflowArtifactRole.PrimaryOutput,
                    "text/plain",
                    null);
            discoveryEntry.Status = discoveryStatus;
            discoveryEntry.Exists =
                discoveryStatus
                    != CalculationWorkflowArtifactDiscoveryStatus.NotExpected;
            FileCalculationWorkflowArtifactManifestRepository repository =
                CreateManifestRepository(
                    workspace,
                    CreateSnapshot(discoveryEntry));

            CalculationWorkflowArtifactManifest manifest =
                await repository.BuildAsync(RootWorkflowId);

            CalculationWorkflowArtifactManifestEntry file =
                Assert.Single(manifest.Files);
            Assert.Equal(expectedComplete, manifest.Summary.IsComplete);

            if (expectedComplete)
            {
                Assert.Equal(
                    CalculationWorkflowArtifactManifestStatus.NotExpected,
                    file.Status);
                Assert.Equal(1, manifest.Summary.NotExpectedCount);
                Assert.Equal(0, manifest.Summary.ErrorCount);
                Assert.DoesNotContain(
                    manifest.Issues,
                    issue => issue.Code
                        == CalculationWorkflowArtifactManifestIssueCodes
                            .RequiredEvidenceNotVerified);
            }
            else
            {
                Assert.Equal(
                    CalculationWorkflowArtifactManifestStatus.Missing,
                    file.Status);
                Assert.Contains(
                    manifest.Issues,
                    issue => issue.Code
                        == CalculationWorkflowArtifactManifestIssueCodes
                            .RequiredEvidenceNotVerified);
            }
        }
        finally
        {
            DeleteTemporaryRoot(root);
        }
    }

    /// <summary>文件长度与发现快照记录不一致时，摘要验证失败。</summary>
    [Fact]
    public async Task ChangedFileLengthIsRejected()
    {
        string root = CreateTemporaryRoot();

        try
        {
            WorkspaceManager workspace = CreateWorkspace(root);
            await WriteJobFileAsync(
                workspace,
                "run/output.log",
                "abcd");
            FileCalculationWorkflowArtifactManifestRepository repository =
                CreateManifestRepository(
                    workspace,
                    CreateSnapshot(CreateEntry(
                        "artifact-output",
                        "run/output.log",
                        CalculationWorkflowArtifactRole.PrimaryOutput,
                        "text/plain; charset=utf-8",
                        3)));

            CalculationWorkflowArtifactManifest manifest =
                await repository.BuildAsync(RootWorkflowId);

            CalculationWorkflowArtifactManifestEntry file =
                Assert.Single(manifest.Files);
            Assert.Equal(
                CalculationWorkflowArtifactManifestStatus.HashMismatch,
                file.Status);
            Assert.Equal(4, file.Length);
            Assert.False(file.IsDownloadAllowed);
            Assert.Equal(1, manifest.Summary.HashMismatchCount);
            Assert.Contains(
                manifest.Issues,
                issue => issue.Code
                    == CalculationWorkflowArtifactManifestIssueCodes
                        .FileHashMismatch);
        }
        finally
        {
            DeleteTemporaryRoot(root);
        }
    }

    /// <summary>复核阶段能够发现同长度内容修改。</summary>
    [Fact]
    public async Task SameLengthSourceModificationFailsVerification()
    {
        string root = CreateTemporaryRoot();

        try
        {
            WorkspaceManager workspace = CreateWorkspace(root);
            await WriteJobFileAsync(
                workspace,
                "run/output.log",
                "abc");
            FileCalculationWorkflowArtifactManifestRepository repository =
                CreateManifestRepository(
                    workspace,
                    CreateSnapshot(CreateEntry(
                        "artifact-output",
                        "run/output.log",
                        CalculationWorkflowArtifactRole.PrimaryOutput,
                        "text/plain; charset=utf-8",
                        3)));
            CalculationWorkflowArtifactManifest manifest =
                await repository.BuildAsync(RootWorkflowId);
            string originalSha = Assert.Single(manifest.Files).Sha256;

            await WriteJobFileAsync(
                workspace,
                "run/output.log",
                "xyz");
            CalculationWorkflowArtifactManifestVerification verification =
                await repository.VerifyAsync(RootWorkflowId);

            CalculationWorkflowArtifactManifestVerificationEntry file =
                Assert.Single(verification.Files);
            Assert.Equal(
                CalculationWorkflowArtifactManifestStatus.HashMismatch,
                file.SourceStatus);
            Assert.NotEqual(originalSha, file.ActualSha256);
            Assert.False(file.IsDownloadAllowed);
            Assert.False(verification.IsValid);
            Assert.Contains(
                verification.Issues,
                issue => issue.Code
                    == CalculationWorkflowArtifactManifestIssueCodes
                        .FileHashMismatch);
        }
        finally
        {
            DeleteTemporaryRoot(root);
        }
    }

    /// <summary>逻辑路径不能穿越作业目录或使用外部绝对路径。</summary>
    [Theory]
    [InlineData("../../outside.txt")]
    [InlineData("C:/Windows/win.ini")]
    public async Task RejectsUnsafeLogicalPaths(string logicalPath)
    {
        string root = CreateTemporaryRoot();

        try
        {
            WorkspaceManager workspace = CreateWorkspace(root);
            FileCalculationWorkflowArtifactManifestRepository repository =
                CreateManifestRepository(
                    workspace,
                    CreateSnapshot(CreateEntry(
                        "artifact-unsafe",
                        logicalPath,
                        CalculationWorkflowArtifactRole.Other,
                        "text/plain",
                        null)));

            CalculationWorkflowArtifactManifest manifest =
                await repository.BuildAsync(RootWorkflowId);

            CalculationWorkflowArtifactManifestEntry file =
                Assert.Single(manifest.Files);
            Assert.Equal(
                CalculationWorkflowArtifactManifestStatus
                    .SecurityRejected,
                file.Status);
            Assert.Empty(file.PackagePath);
            Assert.False(file.IsDownloadAllowed);
            Assert.Contains(
                manifest.Issues,
                issue => issue.Code
                    == CalculationWorkflowArtifactManifestIssueCodes
                        .LogicalPathInvalid);
        }
        finally
        {
            DeleteTemporaryRoot(root);
        }
    }

    /// <summary>重解析点保留专门的安全问题码，不跟随链接目标。</summary>
    [Fact]
    public async Task ReparsePointRetainsExactIssueCode()
    {
        string root = CreateTemporaryRoot();
        string outside = CreateTemporaryRoot();

        try
        {
            WorkspaceManager workspace = CreateWorkspace(root);
            string outsideFile = Path.Combine(outside, "outside.txt");
            await File.WriteAllTextAsync(outsideFile, "outside");
            string linkPath = GetJobFilePath(
                workspace,
                "run/linked-output.txt");
            Directory.CreateDirectory(
                Path.GetDirectoryName(linkPath)!);

            try
            {
                File.CreateSymbolicLink(linkPath, outsideFile);
            }
            catch (Exception exception) when (
                exception is UnauthorizedAccessException
                || exception is IOException
                || exception is PlatformNotSupportedException)
            {
                return;
            }

            FileCalculationWorkflowArtifactManifestRepository repository =
                CreateManifestRepository(
                    workspace,
                    CreateSnapshot(CreateEntry(
                        "artifact-link",
                        "run/linked-output.txt",
                        CalculationWorkflowArtifactRole.Other,
                        "text/plain",
                        null)));

            CalculationWorkflowArtifactManifest manifest =
                await repository.BuildAsync(RootWorkflowId);

            CalculationWorkflowArtifactManifestEntry file =
                Assert.Single(manifest.Files);
            Assert.Equal(
                CalculationWorkflowArtifactManifestStatus
                    .SecurityRejected,
                file.Status);
            Assert.False(file.IsDownloadAllowed);
            Assert.Contains(
                manifest.Issues,
                issue => issue.Code
                    == CalculationWorkflowArtifactManifestIssueCodes
                        .ReparsePointRejected);
        }
        finally
        {
            DeleteTemporaryRoot(root);
            DeleteTemporaryRoot(outside);
        }
    }

    /// <summary>可选文件缺失只产生警告，不单独使清单不完整。</summary>
    [Fact]
    public async Task MissingOptionalFileProducesWarningOnly()
    {
        string root = CreateTemporaryRoot();

        try
        {
            WorkspaceManager workspace = CreateWorkspace(root);
            FileCalculationWorkflowArtifactManifestRepository repository =
                CreateManifestRepository(
                    workspace,
                    CreateSnapshot(CreateEntry(
                        "artifact-optional",
                        "run/optional.log",
                        CalculationWorkflowArtifactRole.ConsoleOutput,
                        "text/plain",
                        null,
                        CalculationWorkflowArtifactRequirement.Optional)));

            CalculationWorkflowArtifactManifest manifest =
                await repository.BuildAsync(RootWorkflowId);

            CalculationWorkflowArtifactManifestEntry file =
                Assert.Single(manifest.Files);
            Assert.Equal(
                CalculationWorkflowArtifactManifestStatus.Missing,
                file.Status);
            Assert.True(manifest.Summary.IsComplete);
            Assert.Equal(0, manifest.Summary.ErrorCount);
            Assert.True(manifest.Summary.WarningCount > 0);
            Assert.Contains(
                manifest.Issues,
                issue => issue.Code
                        == CalculationWorkflowArtifactManifestIssueCodes
                            .FileMissing
                    && issue.Severity
                        == CalculationWorkflowArtifactManifestIssueSeverity
                            .Warning);
        }
        finally
        {
            DeleteTemporaryRoot(root);
        }
    }

    /// <summary>清单与包内文件都有长度和 SHA-256 时可以证明二者一致。</summary>
    [Fact]
    public async Task PackageRootVerificationMatchesServerFiles()
    {
        string root = CreateTemporaryRoot();

        try
        {
            WorkspaceManager workspace = CreateWorkspace(root);
            await WriteJobFileAsync(
                workspace,
                "input/geometry.xyz",
                "geometry");
            await WriteJobFileAsync(
                workspace,
                "run/output.log",
                "output");
            FileCalculationWorkflowArtifactManifestRepository repository =
                CreateManifestRepository(
                    workspace,
                    CreateSnapshot(
                        CreateEntry(
                            "artifact-geometry",
                            "input/geometry.xyz",
                            CalculationWorkflowArtifactRole.GeometryInput,
                            "chemical/x-xyz",
                            8),
                        CreateEntry(
                            "artifact-output",
                            "run/output.log",
                            CalculationWorkflowArtifactRole.PrimaryOutput,
                            "text/plain",
                            6)));
            CalculationWorkflowArtifactManifest manifest =
                await repository.BuildAsync(RootWorkflowId);
            string packageRoot = Path.Combine(root, "package");
            Directory.CreateDirectory(packageRoot);
            CopyManifestFilesToPackage(workspace, manifest, packageRoot);

            CalculationWorkflowArtifactManifestVerification verification =
                await repository.VerifyAsync(
                    RootWorkflowId,
                    packageRoot);

            Assert.True(verification.ManifestFound);
            Assert.True(verification.IsValid);
            Assert.Empty(verification.UnexpectedPackageFiles);
            Assert.Equal(2, verification.Summary.SourceVerifiedCount);
            Assert.Equal(2, verification.Summary.PackageVerifiedCount);
            Assert.All(
                verification.Files,
                file =>
                {
                    Assert.Equal(
                        CalculationWorkflowArtifactManifestStatus
                            .VerifiedForAssembly,
                        file.SourceStatus);
                    Assert.Equal(
                        CalculationWorkflowArtifactPackageVerificationStatus
                            .Verified,
                        file.PackageStatus);
                    Assert.True(file.IsDownloadAllowed);
                });
        }
        finally
        {
            DeleteTemporaryRoot(root);
        }
    }

    /// <summary>包内缺少清单文件时复核失败。</summary>
    [Fact]
    public async Task MissingPackageFileFailsVerification()
    {
        string root = CreateTemporaryRoot();

        try
        {
            WorkspaceManager workspace = CreateWorkspace(root);
            await WriteJobFileAsync(
                workspace,
                "run/output.log",
                "output");
            FileCalculationWorkflowArtifactManifestRepository repository =
                CreateManifestRepository(
                    workspace,
                    CreateSnapshot(CreateEntry(
                        "artifact-output",
                        "run/output.log",
                        CalculationWorkflowArtifactRole.PrimaryOutput,
                        "text/plain",
                        6)));
            CalculationWorkflowArtifactManifest manifest =
                await repository.BuildAsync(RootWorkflowId);
            string packageRoot = Path.Combine(root, "package");
            Directory.CreateDirectory(packageRoot);
            CopyManifestFilesToPackage(workspace, manifest, packageRoot);
            string packageFile = GetPackageFilePath(
                packageRoot,
                Assert.Single(manifest.Files).PackagePath);
            File.Delete(packageFile);

            CalculationWorkflowArtifactManifestVerification verification =
                await repository.VerifyAsync(
                    RootWorkflowId,
                    packageRoot);

            CalculationWorkflowArtifactManifestVerificationEntry file =
                Assert.Single(verification.Files);
            Assert.Equal(
                CalculationWorkflowArtifactPackageVerificationStatus.Missing,
                file.PackageStatus);
            Assert.False(file.IsDownloadAllowed);
            Assert.False(verification.IsValid);
            Assert.Contains(
                verification.Issues,
                issue => issue.Code
                    == CalculationWorkflowArtifactManifestIssueCodes
                        .PackageFileMissing);
        }
        finally
        {
            DeleteTemporaryRoot(root);
        }
    }

    /// <summary>包内同长度内容修改必须按 SHA-256 不一致处理。</summary>
    [Fact]
    public async Task SameLengthPackageModificationUsesHashMismatchCode()
    {
        string root = CreateTemporaryRoot();

        try
        {
            WorkspaceManager workspace = CreateWorkspace(root);
            await WriteJobFileAsync(
                workspace,
                "run/output.log",
                "abc");
            FileCalculationWorkflowArtifactManifestRepository repository =
                CreateManifestRepository(
                    workspace,
                    CreateSnapshot(CreateEntry(
                        "artifact-output",
                        "run/output.log",
                        CalculationWorkflowArtifactRole.PrimaryOutput,
                        "text/plain",
                        3)));
            CalculationWorkflowArtifactManifest manifest =
                await repository.BuildAsync(RootWorkflowId);
            string packageRoot = Path.Combine(root, "package");
            Directory.CreateDirectory(packageRoot);
            CopyManifestFilesToPackage(workspace, manifest, packageRoot);
            CalculationWorkflowArtifactManifestEntry entry =
                Assert.Single(manifest.Files);
            string packageFile = GetPackageFilePath(
                packageRoot,
                entry.PackagePath);
            await File.WriteAllTextAsync(packageFile, "xyz");

            CalculationWorkflowArtifactManifestVerification verification =
                await repository.VerifyAsync(
                    RootWorkflowId,
                    packageRoot);

            CalculationWorkflowArtifactManifestVerificationEntry file =
                Assert.Single(verification.Files);
            Assert.Equal(
                CalculationWorkflowArtifactPackageVerificationStatus
                    .HashMismatch,
                file.PackageStatus);
            Assert.Contains(
                verification.Issues,
                issue => issue.Code
                        == CalculationWorkflowArtifactManifestIssueCodes
                            .PackageFileHashMismatch
                    && issue.ArtifactId == entry.ArtifactId);
            Assert.DoesNotContain(
                verification.Issues,
                issue => issue.Code
                        == CalculationWorkflowArtifactManifestIssueCodes
                            .PackagePathSecurityRejected
                    && issue.ArtifactId == entry.ArtifactId);
        }
        finally
        {
            DeleteTemporaryRoot(root);
        }
    }

    /// <summary>包根目录中的额外普通文件被记录为相对路径。</summary>
    [Fact]
    public async Task ExtraPackageFileIsReportedWithoutLeadingSlash()
    {
        string root = CreateTemporaryRoot();

        try
        {
            WorkspaceManager workspace = CreateWorkspace(root);
            await WriteJobFileAsync(
                workspace,
                "run/output.log",
                "output");
            FileCalculationWorkflowArtifactManifestRepository repository =
                CreateManifestRepository(
                    workspace,
                    CreateSnapshot(CreateEntry(
                        "artifact-output",
                        "run/output.log",
                        CalculationWorkflowArtifactRole.PrimaryOutput,
                        "text/plain",
                        6)));
            CalculationWorkflowArtifactManifest manifest =
                await repository.BuildAsync(RootWorkflowId);
            string packageRoot = Path.Combine(root, "package");
            Directory.CreateDirectory(packageRoot);
            CopyManifestFilesToPackage(workspace, manifest, packageRoot);
            await File.WriteAllTextAsync(
                Path.Combine(packageRoot, "extra.txt"),
                "unexpected");

            CalculationWorkflowArtifactManifestVerification verification =
                await repository.VerifyAsync(
                    RootWorkflowId,
                    packageRoot);

            CalculationWorkflowArtifactUnexpectedPackageFile unexpected =
                Assert.Single(verification.UnexpectedPackageFiles);
            Assert.Equal("extra.txt", unexpected.PackagePath);
            Assert.Equal(1, verification.Summary.UnexpectedPackageFileCount);
            Assert.False(verification.IsValid);
            Assert.Contains(
                verification.Issues,
                issue => issue.Code
                    == CalculationWorkflowArtifactManifestIssueCodes
                        .UnexpectedPackageFile);
        }
        finally
        {
            DeleteTemporaryRoot(root);
        }
    }

    /// <summary>复核阶段重新发现手工篡改的重复文件标识。</summary>
    [Fact]
    public async Task VerifyDetectsDuplicateArtifactIdentity()
    {
        string root = CreateTemporaryRoot();

        try
        {
            WorkspaceManager workspace = CreateWorkspace(root);
            await WriteJobFileAsync(
                workspace,
                "input/geometry.xyz",
                "geometry");
            await WriteJobFileAsync(
                workspace,
                "run/output.log",
                "output");
            FileCalculationWorkflowArtifactManifestRepository repository =
                CreateManifestRepository(
                    workspace,
                    CreateSnapshot(
                        CreateEntry(
                            "artifact-a",
                            "input/geometry.xyz",
                            CalculationWorkflowArtifactRole.GeometryInput,
                            "chemical/x-xyz",
                            8),
                        CreateEntry(
                            "artifact-b",
                            "run/output.log",
                            CalculationWorkflowArtifactRole.PrimaryOutput,
                            "text/plain",
                            6)));
            CalculationWorkflowArtifactManifest manifest =
                await repository.BuildAsync(RootWorkflowId);
            manifest.Files[1].ArtifactId = manifest.Files[0].ArtifactId;
            await SaveManifestAsync(workspace, manifest);

            CalculationWorkflowArtifactManifestVerification verification =
                await repository.VerifyAsync(RootWorkflowId);

            Assert.Equal(
                2,
                verification.Issues.Count(
                    issue => issue.Code
                        == CalculationWorkflowArtifactManifestIssueCodes
                            .ArtifactIdentityInvalid));
            Assert.All(
                verification.Files,
                file =>
                {
                    Assert.Equal(
                        CalculationWorkflowArtifactManifestStatus
                            .SecurityRejected,
                        file.SourceStatus);
                    Assert.False(file.IsDownloadAllowed);
                });
            Assert.False(verification.IsValid);
        }
        finally
        {
            DeleteTemporaryRoot(root);
        }
    }

    /// <summary>复核阶段重新发现手工篡改的重复包内路径。</summary>
    [Fact]
    public async Task VerifyDetectsDuplicatePackagePath()
    {
        string root = CreateTemporaryRoot();

        try
        {
            WorkspaceManager workspace = CreateWorkspace(root);
            await WriteJobFileAsync(
                workspace,
                "input/geometry.xyz",
                "geometry");
            await WriteJobFileAsync(
                workspace,
                "run/output.log",
                "output");
            FileCalculationWorkflowArtifactManifestRepository repository =
                CreateManifestRepository(
                    workspace,
                    CreateSnapshot(
                        CreateEntry(
                            "artifact-a",
                            "input/geometry.xyz",
                            CalculationWorkflowArtifactRole.GeometryInput,
                            "chemical/x-xyz",
                            8),
                        CreateEntry(
                            "artifact-b",
                            "run/output.log",
                            CalculationWorkflowArtifactRole.PrimaryOutput,
                            "text/plain",
                            6)));
            CalculationWorkflowArtifactManifest manifest =
                await repository.BuildAsync(RootWorkflowId);
            manifest.Files[1].PackagePath =
                manifest.Files[0].PackagePath;
            await SaveManifestAsync(workspace, manifest);

            CalculationWorkflowArtifactManifestVerification verification =
                await repository.VerifyAsync(RootWorkflowId);

            Assert.Equal(
                2,
                verification.Issues.Count(
                    issue => issue.Code
                        == CalculationWorkflowArtifactManifestIssueCodes
                            .PackagePathDuplicate));
            Assert.All(
                verification.Files,
                file =>
                {
                    Assert.Equal(
                        CalculationWorkflowArtifactManifestStatus
                            .SecurityRejected,
                        file.SourceStatus);
                    Assert.False(file.IsDownloadAllowed);
                });
            Assert.False(verification.IsValid);
        }
        finally
        {
            DeleteTemporaryRoot(root);
        }
    }

    /// <summary>空 SHA-256 不被信任，也不会继续读取服务器文件。</summary>
    [Fact]
    public async Task BlankManifestShaFailsWithoutReadingSource()
    {
        string root = CreateTemporaryRoot();

        try
        {
            WorkspaceManager workspace = CreateWorkspace(root);
            await WriteJobFileAsync(
                workspace,
                "run/output.log",
                "output");
            FileCalculationWorkflowArtifactManifestRepository repository =
                CreateManifestRepository(
                    workspace,
                    CreateSnapshot(CreateEntry(
                        "artifact-output",
                        "run/output.log",
                        CalculationWorkflowArtifactRole.PrimaryOutput,
                        "text/plain",
                        6)));
            CalculationWorkflowArtifactManifest manifest =
                await repository.BuildAsync(RootWorkflowId);
            CalculationWorkflowArtifactManifestEntry entry =
                Assert.Single(manifest.Files);
            entry.Sha256 = string.Empty;
            await SaveManifestAsync(workspace, manifest);
            File.Delete(GetJobFilePath(
                workspace,
                "run/output.log"));

            CalculationWorkflowArtifactManifestVerification verification =
                await repository.VerifyAsync(RootWorkflowId);

            CalculationWorkflowArtifactManifestVerificationEntry file =
                Assert.Single(verification.Files);
            Assert.Equal(
                CalculationWorkflowArtifactManifestStatus
                    .SecurityRejected,
                file.SourceStatus);
            Assert.False(file.IsDownloadAllowed);
            Assert.Contains(
                verification.Issues,
                issue => issue.Code
                    == CalculationWorkflowArtifactManifestIssueCodes
                        .FileHashMismatch);
            Assert.DoesNotContain(
                verification.Issues,
                issue => issue.Code
                    == CalculationWorkflowArtifactManifestIssueCodes
                        .FileMissing);
        }
        finally
        {
            DeleteTemporaryRoot(root);
        }
    }

    /// <summary>空文件标识在复核时被拒绝。</summary>
    [Fact]
    public async Task BlankArtifactIdentityFailsVerification()
    {
        string root = CreateTemporaryRoot();

        try
        {
            WorkspaceManager workspace = CreateWorkspace(root);
            await WriteJobFileAsync(
                workspace,
                "run/output.log",
                "output");
            FileCalculationWorkflowArtifactManifestRepository repository =
                CreateManifestRepository(
                    workspace,
                    CreateSnapshot(CreateEntry(
                        "artifact-output",
                        "run/output.log",
                        CalculationWorkflowArtifactRole.PrimaryOutput,
                        "text/plain",
                        6)));
            CalculationWorkflowArtifactManifest manifest =
                await repository.BuildAsync(RootWorkflowId);
            Assert.Single(manifest.Files).ArtifactId = string.Empty;
            await SaveManifestAsync(workspace, manifest);

            CalculationWorkflowArtifactManifestVerification verification =
                await repository.VerifyAsync(RootWorkflowId);

            CalculationWorkflowArtifactManifestVerificationEntry file =
                Assert.Single(verification.Files);
            Assert.Equal(
                CalculationWorkflowArtifactManifestStatus
                    .SecurityRejected,
                file.SourceStatus);
            Assert.False(file.IsDownloadAllowed);
            Assert.Contains(
                verification.Issues,
                issue => issue.Code
                    == CalculationWorkflowArtifactManifestIssueCodes
                        .ArtifactIdentityInvalid);
        }
        finally
        {
            DeleteTemporaryRoot(root);
        }
    }

    /// <summary>即使包内路径本身安全，也必须能由清单字段唯一推导。</summary>
    [Fact]
    public async Task TamperedSafePackagePathFailsConsistencyCheck()
    {
        string root = CreateTemporaryRoot();

        try
        {
            WorkspaceManager workspace = CreateWorkspace(root);
            await WriteJobFileAsync(
                workspace,
                "run/output.log",
                "output");
            FileCalculationWorkflowArtifactManifestRepository repository =
                CreateManifestRepository(
                    workspace,
                    CreateSnapshot(CreateEntry(
                        "artifact-output",
                        "run/output.log",
                        CalculationWorkflowArtifactRole.PrimaryOutput,
                        "text/plain",
                        6)));
            CalculationWorkflowArtifactManifest manifest =
                await repository.BuildAsync(RootWorkflowId);
            CalculationWorkflowArtifactManifestEntry entry =
                Assert.Single(manifest.Files);
            entry.PackagePath =
                "process/stages/01-optimization/jobs/"
                + "attempt-00_job-manifest/run/renamed.log";
            await SaveManifestAsync(workspace, manifest);

            CalculationWorkflowArtifactManifestVerification verification =
                await repository.VerifyAsync(RootWorkflowId);

            CalculationWorkflowArtifactManifestVerificationEntry file =
                Assert.Single(verification.Files);
            Assert.Equal(
                CalculationWorkflowArtifactManifestStatus
                    .SecurityRejected,
                file.SourceStatus);
            Assert.False(file.IsDownloadAllowed);
            Assert.Contains(
                verification.Issues,
                issue => issue.Code
                    == CalculationWorkflowArtifactManifestIssueCodes
                        .PackagePathInvalid);
        }
        finally
        {
            DeleteTemporaryRoot(root);
        }
    }

    /// <summary>持久化 JSON 中伪造的下载许可不会被复核结果信任。</summary>
    [Fact]
    public async Task ForgedDownloadPermissionIsNotTrusted()
    {
        string root = CreateTemporaryRoot();

        try
        {
            WorkspaceManager workspace = CreateWorkspace(root);
            await WriteJobFileAsync(
                workspace,
                "run/output.log",
                "output");
            FileCalculationWorkflowArtifactManifestRepository repository =
                CreateManifestRepository(
                    workspace,
                    CreateSnapshot(CreateEntry(
                        "artifact-output",
                        "run/output.log",
                        CalculationWorkflowArtifactRole.PrimaryOutput,
                        "text/plain",
                        6)));
            CalculationWorkflowArtifactManifest manifest =
                await repository.BuildAsync(RootWorkflowId);
            Assert.Single(manifest.Files).IsDownloadAllowed = true;
            await SaveManifestAsync(workspace, manifest);
            File.Delete(GetJobFilePath(
                workspace,
                "run/output.log"));

            CalculationWorkflowArtifactManifestVerification verification =
                await repository.VerifyAsync(RootWorkflowId);

            CalculationWorkflowArtifactManifestVerificationEntry file =
                Assert.Single(verification.Files);
            Assert.False(file.IsDownloadAllowed);
            Assert.Equal(
                CalculationWorkflowArtifactManifestStatus.Missing,
                file.SourceStatus);
        }
        finally
        {
            DeleteTemporaryRoot(root);
        }
    }

    private static FileCalculationWorkflowArtifactManifestRepository
        CreateManifestRepository(
            WorkspaceManager workspace,
            CalculationWorkflowArtifactDiscoverySnapshot snapshot)
    {
        return new FileCalculationWorkflowArtifactManifestRepository(
            workspace,
            new FakeDiscoveryRepository(snapshot));
    }

    private static CalculationWorkflowArtifactDiscoverySnapshot
        CreateSnapshot(
            params CalculationWorkflowArtifactDiscoveryEntry[] files)
    {
        CalculationWorkflowArtifactDiscoverySnapshot snapshot =
            new CalculationWorkflowArtifactDiscoverySnapshot();
        snapshot.RootWorkflowId = RootWorkflowId;
        snapshot.CapturedAt = new DateTimeOffset(
            2026,
            11,
            25,
            0,
            0,
            0,
            TimeSpan.Zero);
        snapshot.Files.AddRange(files);
        return snapshot;
    }

    private static CalculationWorkflowArtifactDiscoveryEntry CreateEntry(
        string artifactId,
        string logicalPath,
        CalculationWorkflowArtifactRole role,
        string mediaType,
        long? length,
        CalculationWorkflowArtifactRequirement requirement =
            CalculationWorkflowArtifactRequirement.Required)
    {
        CalculationWorkflowArtifactDiscoveryEntry entry =
            new CalculationWorkflowArtifactDiscoveryEntry();
        entry.ArtifactId = artifactId;
        entry.StageId = StageId;
        entry.StageOrder = StageOrder;
        entry.JobId = JobId;
        entry.AttemptNumber = 0;
        entry.LogicalPath = logicalPath;
        entry.Role = role;
        entry.Requirement = requirement;
        entry.Status = CalculationWorkflowArtifactDiscoveryStatus.Present;
        entry.SourceKind = CalculationWorkflowArtifactSourceKind.ExistingFile;
        entry.MediaType = mediaType;
        entry.Length = length;
        entry.Exists = true;
        return entry;
    }

    private static CalculationWorkflowArtifactManifestEntry FindFile(
        CalculationWorkflowArtifactManifest manifest,
        string logicalPath)
    {
        return Assert.Single(
            manifest.Files,
            file => string.Equals(
                file.LogicalPath,
                logicalPath,
                StringComparison.Ordinal));
    }

    private static WorkspaceManager CreateWorkspace(string root)
    {
        CalculationWorkspaceOptions options =
            new CalculationWorkspaceOptions();
        options.RootDirectory = root;
        return new WorkspaceManager(options);
    }

    private static string CreateTemporaryRoot()
    {
        string root = Path.Combine(
            Path.GetTempPath(),
            "ChemSculptor-artifact-manifest-"
                + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        return root;
    }

    private static void DeleteTemporaryRoot(string root)
    {
        if (!string.IsNullOrWhiteSpace(root) && Directory.Exists(root))
        {
            Directory.Delete(root, true);
        }
    }

    private static async Task WriteJobFileAsync(
        WorkspaceManager workspace,
        string logicalPath,
        string content)
    {
        string path = GetJobFilePath(workspace, logicalPath);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        await File.WriteAllTextAsync(path, content);
    }

    private static string GetJobFilePath(
        WorkspaceManager workspace,
        string logicalPath)
    {
        return Path.Combine(
            workspace.GetJobDirectory(JobId),
            logicalPath.Replace(
                '/',
                Path.DirectorySeparatorChar));
    }

    private static string GetPackageFilePath(
        string packageRoot,
        string packagePath)
    {
        return Path.Combine(
            packageRoot,
            packagePath.Replace(
                '/',
                Path.DirectorySeparatorChar));
    }

    private static void CopyManifestFilesToPackage(
        WorkspaceManager workspace,
        CalculationWorkflowArtifactManifest manifest,
        string packageRoot)
    {
        for (int index = 0; index < manifest.Files.Count; index++)
        {
            CalculationWorkflowArtifactManifestEntry file =
                manifest.Files[index];
            string source = GetJobFilePath(
                workspace,
                file.LogicalPath);
            string destination = GetPackageFilePath(
                packageRoot,
                file.PackagePath);
            Directory.CreateDirectory(
                Path.GetDirectoryName(destination)!);
            File.Copy(source, destination, true);
        }
    }

    private static string ComputeSha256(string content)
    {
        byte[] hash = SHA256.HashData(
            Encoding.UTF8.GetBytes(content));
        return Convert.ToHexString(hash).ToLowerInvariant();
    }

    private static async Task SaveManifestAsync(
        WorkspaceManager workspace,
        CalculationWorkflowArtifactManifest manifest)
    {
        JsonSerializerOptions options = new JsonSerializerOptions(
            JsonSerializerDefaults.Web);
        options.WriteIndented = true;
        options.Converters.Add(new JsonStringEnumConverter());
        string json = JsonSerializer.Serialize(manifest, options);
        string path = workspace.GetWorkflowRunArtifactManifestPath(
            RootWorkflowId);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        await File.WriteAllTextAsync(path, json);
    }

    private sealed class FakeDiscoveryRepository
        : ICalculationWorkflowArtifactDiscoveryRepository
    {
        private readonly CalculationWorkflowArtifactDiscoverySnapshot
            _snapshot;

        public FakeDiscoveryRepository(
            CalculationWorkflowArtifactDiscoverySnapshot snapshot)
        {
            _snapshot = snapshot;
        }

        public Task<CalculationWorkflowArtifactDiscoverySnapshot>
            DiscoverAsync(
                string rootWorkflowId,
                CancellationToken cancellationToken = default)
        {
            throw new NotSupportedException();
        }

        public Task<CalculationWorkflowArtifactDiscoverySnapshot?>
            GetAsync(
                string rootWorkflowId,
                CancellationToken cancellationToken = default)
        {
            return Task.FromResult<
                CalculationWorkflowArtifactDiscoverySnapshot?>(_snapshot);
        }
    }
}
