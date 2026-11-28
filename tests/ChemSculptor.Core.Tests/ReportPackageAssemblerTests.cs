using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using ChemSculptor.Compute;
using ChemSculptor.Reporting;
using ChemSculptor.Reporting.Packaging;

namespace ChemSculptor.Core.Tests;

/// <summary>成果包组装、清单反查和原子切换测试。</summary>
public class ReportPackageAssemblerTests
{
    private const string RootWorkflowId = "workflow-package";
    private const string JobId = "job-a";
    private const string StageId = "optimization";
    private const string PackageName = "package-test";

    private static readonly DateTimeOffset At =
        new DateTimeOffset(2026, 11, 28, 3, 0, 0, TimeSpan.Zero);

    /// <summary>成功组装应生成目录、报告、清单、校验文件和 ZIP。</summary>
    [Fact]
    public async Task AssemblesDirectoryManifestChecksumsAndZip()
    {
        using TestWorkspace workspace = new TestWorkspace();
        string jobDirectory = workspace.CreateJobDirectory();
        string sourcePath = workspace.WriteFile(
            jobDirectory,
            "run/output.log",
            "authoritative output");
        CalculationWorkflowArtifactManifestEntry entry =
            CreateEntry(
                "artifact-output",
                "run/output.log",
                "process/stages/01-optimization/jobs/attempt-00_job-a/run/output.log",
                sourcePath,
                required: true);
        ReportPackageAssemblyRequest request = CreateRequest(
            workspace,
            jobDirectory,
            new[] { entry });

        ReportPackageAssemblyResult result = await CreateAssembler()
            .AssembleAsync(request);

        Assert.True(result.Succeeded, FlattenIssues(result));
        Assert.Equal(ReportPackageStatus.Complete, result.Status);
        Assert.True(Directory.Exists(result.PackageDirectory));
        Assert.True(File.Exists(result.ReportPath));
        Assert.True(File.Exists(result.ManifestPath));
        Assert.True(File.Exists(result.ChecksumPath));
        Assert.True(File.Exists(result.ZipPath));
        Assert.Empty(Directory.GetDirectories(
            workspace.PackagesDirectory,
            "." + PackageName + ".tmp-*"));
        Assert.Empty(Directory.GetDirectories(
            workspace.PackagesDirectory,
            "." + PackageName + ".backup-*"));

        ReportPackageManifest manifest =
            ReportContractSerializer.Deserialize<ReportPackageManifest>(
                await File.ReadAllTextAsync(result.ManifestPath))!;
        Assert.Equal(ReportPackageStatus.Complete, manifest.Status);
        Assert.Contains(
            manifest.Files,
            file => file.Path == "report.md"
                && file.Role == ReportPackageFileRole.ReportMarkdown);
        Assert.Contains(
            manifest.Files,
            file => file.Path == entry.PackagePath
                && file.Sha256 == entry.Sha256);
        Assert.All(
            manifest.Files,
            file => Assert.True(File.Exists(Path.Combine(
                result.PackageDirectory,
                file.Path.Replace('/', Path.DirectorySeparatorChar)))));

        string[] actualPackagePaths = Directory
            .EnumerateFiles(
                result.PackageDirectory,
                "*",
                SearchOption.AllDirectories)
            .Select(path => Path.GetRelativePath(
                    result.PackageDirectory,
                    path)
                .Replace(Path.DirectorySeparatorChar, '/'))
            .Where(path => path != "manifest.json"
                && path != "checksums.sha256")
            .ToArray();
        Assert.All(
            actualPackagePaths,
            path => Assert.Contains(
                manifest.Files,
                file => file.Path == path));

        string[] checksumLines = File.ReadAllLines(result.ChecksumPath);
        Assert.Contains(
            checksumLines,
            line => line.EndsWith("  report.md", StringComparison.Ordinal));
        Assert.Contains(
            checksumLines,
            line => line.EndsWith(
                "  manifest.json",
                StringComparison.Ordinal));
        Assert.Contains(
            checksumLines,
            line => line.EndsWith("  " + entry.PackagePath,
                StringComparison.Ordinal));

        using ZipArchive archive = ZipFile.OpenRead(result.ZipPath);
        HashSet<string> zipEntries = archive.Entries
            .Select(item => item.FullName)
            .ToHashSet(StringComparer.Ordinal);
        Assert.Contains("manifest.json", zipEntries);
        Assert.Contains("checksums.sha256", zipEntries);
        Assert.Contains("report.md", zipEntries);
        Assert.Contains(entry.PackagePath, zipEntries);
    }

    /// <summary>必要源文件缺失时不能留下正式包或 ZIP。</summary>
    [Fact]
    public async Task MissingRequiredSourceLeavesNoPackage()
    {
        using TestWorkspace workspace = new TestWorkspace();
        string jobDirectory = workspace.CreateJobDirectory();
        CalculationWorkflowArtifactManifestEntry entry =
            CreateEntryWithoutSource(
                "artifact-missing",
                "run/missing.log",
                "process/stages/01-optimization/jobs/attempt-00_job-a/run/missing.log",
                required: true);
        ReportPackageAssemblyRequest request = CreateRequest(
            workspace,
            jobDirectory,
            new[] { entry });

        ReportPackageAssemblyResult result = await CreateAssembler()
            .AssembleAsync(request);

        Assert.False(result.Succeeded);
        Assert.Contains(
            result.Issues,
            issue => issue.Code
                == ReportPackageAssemblyIssueCodes.SourceNotFound);
        Assert.False(Directory.Exists(
            Path.Combine(workspace.PackagesDirectory, PackageName)));
        Assert.False(File.Exists(
            Path.Combine(workspace.PackagesDirectory, PackageName + ".zip")));
        Assert.Empty(Directory.GetDirectories(workspace.PackagesDirectory));
    }

    /// <summary>必要空文件必须明确失败。</summary>
    [Fact]
    public async Task RequiredEmptyFileFailsAssembly()
    {
        using TestWorkspace workspace = new TestWorkspace();
        string jobDirectory = workspace.CreateJobDirectory();
        string sourcePath = workspace.WriteFile(
            jobDirectory,
            "run/empty.log",
            string.Empty);
        CalculationWorkflowArtifactManifestEntry entry =
            CreateEntry(
                "artifact-empty",
                "run/empty.log",
                "process/stages/01-optimization/jobs/attempt-00_job-a/run/empty.log",
                sourcePath,
                required: true);
        ReportPackageAssemblyRequest request = CreateRequest(
            workspace,
            jobDirectory,
            new[] { entry });

        ReportPackageAssemblyResult result = await CreateAssembler()
            .AssembleAsync(request);

        Assert.False(result.Succeeded);
        Assert.Contains(
            result.Issues,
            issue => issue.Code
                == ReportPackageAssemblyIssueCodes.EmptyFileRequired);
        Assert.False(Directory.Exists(
            Path.Combine(workspace.PackagesDirectory, PackageName)));
    }

    /// <summary>可选空文件应跳过并给出警告。</summary>
    [Fact]
    public async Task OptionalEmptyFileIsSkippedWithWarning()
    {
        using TestWorkspace workspace = new TestWorkspace();
        string jobDirectory = workspace.CreateJobDirectory();
        string sourcePath = workspace.WriteFile(
            jobDirectory,
            "run/optional-empty.log",
            string.Empty);
        CalculationWorkflowArtifactManifestEntry entry =
            CreateEntry(
                "artifact-optional-empty",
                "run/optional-empty.log",
                "process/stages/01-optimization/jobs/attempt-00_job-a/run/optional-empty.log",
                sourcePath,
                required: false);
        ReportPackageAssemblyRequest request = CreateRequest(
            workspace,
            jobDirectory,
            new[] { entry });

        ReportPackageAssemblyResult result = await CreateAssembler()
            .AssembleAsync(request);

        Assert.True(result.Succeeded, FlattenIssues(result));
        Assert.Contains(
            result.Issues,
            issue => issue.Code
                == ReportPackageAssemblyIssueCodes.EmptyFileOptional);
        ReportPackageManifest manifest =
            ReportContractSerializer.Deserialize<ReportPackageManifest>(
                await File.ReadAllTextAsync(result.ManifestPath))!;
        Assert.DoesNotContain(
            manifest.Files,
            file => file.Path == entry.PackagePath);
    }

    /// <summary>重复包内路径必须在复制前失败。</summary>
    [Fact]
    public async Task DuplicatePackagePathFailsAssembly()
    {
        using TestWorkspace workspace = new TestWorkspace();
        string jobDirectory = workspace.CreateJobDirectory();
        string first = workspace.WriteFile(
            jobDirectory,
            "run/first.log",
            "first");
        string second = workspace.WriteFile(
            jobDirectory,
            "run/second.log",
            "second");
        string packagePath =
            "process/stages/01-optimization/jobs/attempt-00_job-a/run/output.log";
        CalculationWorkflowArtifactManifestEntry entryA =
            CreateEntry(
                "artifact-a",
                "run/first.log",
                packagePath,
                first,
                required: true);
        CalculationWorkflowArtifactManifestEntry entryB =
            CreateEntry(
                "artifact-b",
                "run/second.log",
                packagePath,
                second,
                required: true);
        ReportPackageAssemblyRequest request = CreateRequest(
            workspace,
            jobDirectory,
            new[] { entryA, entryB });

        ReportPackageAssemblyResult result = await CreateAssembler()
            .AssembleAsync(request);

        Assert.False(result.Succeeded);
        Assert.Contains(
            result.Issues,
            issue => issue.Code
                == ReportPackageAssemblyIssueCodes.DuplicatePackagePath);
        Assert.False(Directory.Exists(
            Path.Combine(workspace.PackagesDirectory, PackageName)));
    }

    /// <summary>不同目录下的同名文件应允许，并以完整包内路径区分。</summary>
    [Fact]
    public async Task DuplicateBaseNamesAreAllowedWithWarning()
    {
        using TestWorkspace workspace = new TestWorkspace();
        string jobDirectory = workspace.CreateJobDirectory();
        string first = workspace.WriteFile(
            jobDirectory,
            "run/a/output.log",
            "first");
        string second = workspace.WriteFile(
            jobDirectory,
            "run/b/output.log",
            "second");
        CalculationWorkflowArtifactManifestEntry entryA =
            CreateEntry(
                "artifact-a",
                "run/a/output.log",
                "process/stages/01-optimization/jobs/attempt-00_job-a/a/output.log",
                first,
                required: true);
        CalculationWorkflowArtifactManifestEntry entryB =
            CreateEntry(
                "artifact-b",
                "run/b/output.log",
                "process/stages/01-optimization/jobs/attempt-00_job-a/b/output.log",
                second,
                required: true);
        ReportPackageAssemblyRequest request = CreateRequest(
            workspace,
            jobDirectory,
            new[] { entryA, entryB });

        ReportPackageAssemblyResult result = await CreateAssembler()
            .AssembleAsync(request);

        Assert.True(result.Succeeded, FlattenIssues(result));
        Assert.Contains(
            result.Issues,
            issue => issue.Code
                == ReportPackageAssemblyIssueCodes.DuplicateFileName
                && issue.Severity
                    == ReportPackageAssemblyIssueSeverity.Warning);
        ReportPackageManifest manifest =
            ReportContractSerializer.Deserialize<ReportPackageManifest>(
                await File.ReadAllTextAsync(result.ManifestPath))!;
        Assert.Contains(
            manifest.Files,
            file => file.Path == entryA.PackagePath);
        Assert.Contains(
            manifest.Files,
            file => file.Path == entryB.PackagePath);
    }

    /// <summary>目录穿越路径必须在复制前失败。</summary>
    [Fact]
    public async Task DirectoryTraversalPackagePathFailsAssembly()
    {
        using TestWorkspace workspace = new TestWorkspace();
        string jobDirectory = workspace.CreateJobDirectory();
        string sourcePath = workspace.WriteFile(
            jobDirectory,
            "run/output.log",
            "data");
        CalculationWorkflowArtifactManifestEntry entry =
            CreateEntry(
                "artifact-traversal",
                "run/output.log",
                "../escape.log",
                sourcePath,
                required: true);
        ReportPackageAssemblyRequest request = CreateRequest(
            workspace,
            jobDirectory,
            new[] { entry });

        ReportPackageAssemblyResult result = await CreateAssembler()
            .AssembleAsync(request);

        Assert.False(result.Succeeded);
        Assert.Contains(
            result.Issues,
            issue => issue.Code
                == ReportPackageAssemblyIssueCodes.PackagePathInvalid);
        Assert.False(Directory.Exists(
            Path.Combine(workspace.PackagesDirectory, PackageName)));
        Assert.False(File.Exists(
            Path.Combine(workspace.RootDirectory, "escape.log")));
    }

    /// <summary>覆盖组装失败时旧正式包必须保留。</summary>
    [Fact]
    public async Task FailedOverwriteKeepsPreviousPackage()
    {
        using TestWorkspace workspace = new TestWorkspace();
        string jobDirectory = workspace.CreateJobDirectory();
        string sourcePath = workspace.WriteFile(
            jobDirectory,
            "run/output.log",
            "first version");
        CalculationWorkflowArtifactManifestEntry firstEntry =
            CreateEntry(
                "artifact-output",
                "run/output.log",
                "process/stages/01-optimization/jobs/attempt-00_job-a/run/output.log",
                sourcePath,
                required: true);
        ReportPackageAssemblyRequest firstRequest = CreateRequest(
            workspace,
            jobDirectory,
            new[] { firstEntry });
        ReportPackageAssemblyResult first = await CreateAssembler()
            .AssembleAsync(firstRequest);
        Assert.True(first.Succeeded, FlattenIssues(first));

        File.Delete(sourcePath);
        ReportPackageAssemblyRequest secondRequest = CreateRequest(
            workspace,
            jobDirectory,
            new[] { firstEntry },
            overwrite: true);
        ReportPackageAssemblyResult second = await CreateAssembler()
            .AssembleAsync(secondRequest);

        Assert.False(second.Succeeded);
        Assert.True(File.Exists(first.ReportPath));
        Assert.True(File.Exists(first.ManifestPath));
        Assert.Equal(
            "first version",
            await File.ReadAllTextAsync(Path.Combine(
                first.PackageDirectory,
                firstEntry.PackagePath.Replace(
                    '/',
                    Path.DirectorySeparatorChar))));
    }

    /// <summary>成功覆盖应替换正式包，不残留临时或备份目录。</summary>
    [Fact]
    public async Task SuccessfulOverwriteReplacesPackageAndCleansTemporary()
    {
        using TestWorkspace workspace = new TestWorkspace();
        string jobDirectory = workspace.CreateJobDirectory();
        string sourcePath = workspace.WriteFile(
            jobDirectory,
            "run/output.log",
            "first version");
        CalculationWorkflowArtifactManifestEntry firstEntry =
            CreateEntry(
                "artifact-output",
                "run/output.log",
                "process/stages/01-optimization/jobs/attempt-00_job-a/run/output.log",
                sourcePath,
                required: true);
        ReportPackageAssemblyRequest firstRequest = CreateRequest(
            workspace,
            jobDirectory,
            new[] { firstEntry });
        ReportPackageAssemblyResult first = await CreateAssembler()
            .AssembleAsync(firstRequest);
        Assert.True(first.Succeeded, FlattenIssues(first));

        await File.WriteAllTextAsync(sourcePath, "second version");
        CalculationWorkflowArtifactManifestEntry secondEntry =
            CreateEntry(
                "artifact-output",
                "run/output.log",
                firstEntry.PackagePath,
                sourcePath,
                required: true);
        ReportPackageAssemblyRequest secondRequest = CreateRequest(
            workspace,
            jobDirectory,
            new[] { secondEntry },
            overwrite: true);
        ReportPackageAssemblyResult second = await CreateAssembler()
            .AssembleAsync(secondRequest);

        Assert.True(second.Succeeded, FlattenIssues(second));
        Assert.Equal(
            "second version",
            await File.ReadAllTextAsync(Path.Combine(
                second.PackageDirectory,
                secondEntry.PackagePath.Replace(
                    '/',
                    Path.DirectorySeparatorChar))));
        Assert.Empty(Directory.GetDirectories(
            workspace.PackagesDirectory,
            "." + PackageName + ".tmp-*"));
        Assert.Empty(Directory.GetDirectories(
            workspace.PackagesDirectory,
            "." + PackageName + ".backup-*"));
    }

    private static ReportPackageAssembler CreateAssembler()
    {
        return new ReportPackageAssembler(new ReportMarkdownRenderer());
    }

    private static ReportPackageAssemblyRequest CreateRequest(
        TestWorkspace workspace,
        string jobDirectory,
        CalculationWorkflowArtifactManifestEntry[] entries,
        bool overwrite = false)
    {
        ReportPackageScope scope =
            ReportPackageScope.CreateCalculationRunArchive(
                RootWorkflowId,
                "result-package");
        scope.CalculationConclusion =
            ReportCalculationConclusionStatus.Succeeded;
        ReportDocument document = new ReportDocument
        {
            DocumentId = "document-package",
            RequestId = "request-package",
            ResultId = "result-package",
            Scope = scope,
            SnapshotId = "snapshot-package",
            SnapshotSha256 = new string('a', 64),
            Title = "Package test report",
            Summary = string.Empty,
            Profile = ReportPackageProfile.Archive,
            Completeness = ReportEvidenceCompleteness.Complete,
            CreatedAt = At,
            Sections = new List<ReportSection>
            {
                new ReportSection
                {
                    Id = "case-overview",
                    Title = "案例概况",
                    Order = 100,
                    Blocks = new List<ReportContentBlock>
                    {
                        new ReportContentBlock
                        {
                            Id = "case-overview.summary",
                            Kind = ReportContentBlockKind.Paragraph,
                            Title = "摘要",
                            Text = "Package assembly test."
                        }
                    }
                }
            }
        };
        document.Metadata["report.summary.evidence"] =
            "snapshot:snapshot-package";

        CalculationWorkflowArtifactManifest manifest =
            new CalculationWorkflowArtifactManifest
            {
                RootWorkflowId = RootWorkflowId,
                CapturedAt = At,
                SourceDiscoveryCapturedAt = At
            };
        manifest.Files.AddRange(entries);
        manifest.Summary.FileCount = entries.Length;
        manifest.Summary.VerifiedCount = entries.Length;
        manifest.Summary.RequiredFileCount =
            entries.Count(item => item.RequiredForCompleteness);
        manifest.Summary.RequiredVerifiedCount =
            entries.Count(item => item.RequiredForCompleteness
                && item.Status
                    == CalculationWorkflowArtifactManifestStatus
                        .VerifiedForAssembly);
        manifest.Summary.TotalBytes = entries.Sum(item => item.Length ?? 0);
        manifest.Summary.IsComplete = true;

        CalculationJob job = new CalculationJob
        {
            JobId = JobId,
            RootWorkflowId = RootWorkflowId,
            WorkspaceDirectory = jobDirectory,
            RunDirectory = Path.Combine(jobDirectory, "run"),
            State = CalculationJobState.Parsed,
            Spec = new CalculationSpec
            {
                TaskType = CalculationTaskType.Optimization,
                Program = "ProgramX",
                Method = "MethodX",
                Basis = "BasisX"
            }
        };
        ReportEvidenceSnapshot snapshot = new ReportEvidenceSnapshot
        {
            SnapshotId = "snapshot-package",
            SnapshotSha256 = new string('a', 64),
            RequestId = "request-package",
            ResultId = "result-package",
            RootWorkflowId = RootWorkflowId,
            Scope = scope,
            Request = new ReportPackageRequest
            {
                RequestId = "request-package",
                ResultId = "result-package",
                Scope = scope,
                RequestedAt = At
            },
            Completeness = ReportEvidenceCompleteness.Complete,
            ScientificConclusionStatus =
                ReportEvidenceSectionStatus.Complete,
            HasCalculationHistory = true,
            CalculationHistoryStatus =
                ReportEvidenceSectionStatus.Complete,
            ArtifactManifest = manifest,
            CreatedAt = At
        };
        snapshot.Jobs.Add(new ReportJobEvidence
        {
            JobId = JobId,
            StageId = StageId,
            JobDirectory = jobDirectory,
            RunDirectory = Path.Combine(jobDirectory, "run"),
            Job = job,
            ManifestStatus = CalculationWorkflowJobManifestStatus.Present
        });

        return new ReportPackageAssemblyRequest
        {
            Document = document,
            Snapshot = snapshot,
            DestinationDirectory = workspace.PackagesDirectory,
            PackageName = PackageName,
            OverwriteExisting = overwrite,
            CreateZip = true
        };
    }

    private static CalculationWorkflowArtifactManifestEntry CreateEntry(
        string artifactId,
        string logicalPath,
        string packagePath,
        string sourcePath,
        bool required)
    {
        byte[] bytes = File.ReadAllBytes(sourcePath);
        return new CalculationWorkflowArtifactManifestEntry
        {
            ArtifactId = artifactId,
            StageId = StageId,
            StageOrder = 1,
            CalculationJobId = JobId,
            AttemptNumber = 0,
            LogicalPath = logicalPath,
            PackagePath = packagePath,
            Role = CalculationWorkflowArtifactRole.PrimaryOutput,
            SourceType = CalculationWorkflowArtifactSourceKind.ExistingFile,
            SourceReferenceId = artifactId,
            MediaType = "text/plain",
            Status = CalculationWorkflowArtifactManifestStatus
                .VerifiedForAssembly,
            Length = bytes.Length,
            Sha256 = Convert.ToHexString(
                    SHA256.HashData(bytes))
                .ToLowerInvariant(),
            RequiredForCompleteness = required,
            Reproducible = false,
            IsDownloadAllowed = true
        };
    }

    private static CalculationWorkflowArtifactManifestEntry
        CreateEntryWithoutSource(
            string artifactId,
            string logicalPath,
            string packagePath,
            bool required)
    {
        return new CalculationWorkflowArtifactManifestEntry
        {
            ArtifactId = artifactId,
            StageId = StageId,
            StageOrder = 1,
            CalculationJobId = JobId,
            AttemptNumber = 0,
            LogicalPath = logicalPath,
            PackagePath = packagePath,
            Role = CalculationWorkflowArtifactRole.PrimaryOutput,
            SourceType = CalculationWorkflowArtifactSourceKind.ExistingFile,
            SourceReferenceId = artifactId,
            MediaType = "text/plain",
            Status = CalculationWorkflowArtifactManifestStatus
                .VerifiedForAssembly,
            Length = 10,
            Sha256 = new string('b', 64),
            RequiredForCompleteness = required,
            Reproducible = false,
            IsDownloadAllowed = true
        };
    }

    private static string FlattenIssues(
        ReportPackageAssemblyResult result)
    {
        return string.Join(
            "\n",
            result.Issues.Select(issue =>
                issue.Code + ": " + issue.Message));
    }

    private sealed class TestWorkspace : IDisposable
    {
        public TestWorkspace()
        {
            RootDirectory = Path.Combine(
                Path.GetTempPath(),
                "chemsculptor-package-tests-" + Guid.NewGuid().ToString("N"));
            PackagesDirectory = Path.Combine(RootDirectory, "packages");
            Directory.CreateDirectory(PackagesDirectory);
        }

        public string RootDirectory { get; }

        public string PackagesDirectory { get; }

        public string CreateJobDirectory()
        {
            string directory = Path.Combine(RootDirectory, "jobs", JobId);
            Directory.CreateDirectory(directory);
            return directory;
        }

        public string WriteFile(
            string jobDirectory,
            string relativePath,
            string content)
        {
            string path = Path.Combine(
                jobDirectory,
                relativePath.Replace('/', Path.DirectorySeparatorChar));
            string? directory = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(directory))
            {
                Directory.CreateDirectory(directory);
            }

            File.WriteAllText(
                path,
                content,
                new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
            return path;
        }

        public void Dispose()
        {
            if (Directory.Exists(RootDirectory))
            {
                Directory.Delete(RootDirectory, recursive: true);
            }
        }
    }
}
