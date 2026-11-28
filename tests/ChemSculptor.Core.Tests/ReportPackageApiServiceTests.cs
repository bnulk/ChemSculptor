using System.IO.Compression;
using ChemSculptor.Api;
using ChemSculptor.Compute;
using ChemSculptor.Reporting;
using ChemSculptor.Reporting.Packaging;

namespace ChemSculptor.Core.Tests;

/// <summary>成果包 API 服务和目录访问测试。</summary>
public class ReportPackageApiServiceTests
{
    private const string RootWorkflowId = "workflow-api";
    private const string ResultId = "result-api";
    private const string PackageName = "api-package";

    /// <summary>创建后必须能用 PackageId 或 RootWorkflowId 查询。</summary>
    [Fact]
    public async Task CreatePackageCanBeQueriedByPackageIdOrRootWorkflow()
    {
        using ApiTestWorkspace workspace = new ApiTestWorkspace();
        FakeSnapshotBuilder snapshotBuilder = new FakeSnapshotBuilder();
        FakeSectionComposer sectionComposer = new FakeSectionComposer();
        FakePackageAssembler assembler = new FakePackageAssembler();
        ReportPackageStore store = new ReportPackageStore();
        ReportPackageAccessor accessor = new ReportPackageAccessor();
        ReportPackageApiService service = new ReportPackageApiService(
            snapshotBuilder,
            sectionComposer,
            assembler,
            accessor,
            store,
            new CalculationWorkspaceOptions
            {
                RootDirectory = workspace.RootDirectory
            });

        PackageCreateResponse response = await service.CreateAsync(
            new PackageCreateRequest
            {
                RootWorkflowId = RootWorkflowId,
                ResultId = ResultId,
                PackageName = PackageName
            });

        Assert.True(response.Succeeded, response.Error);
        Assert.StartsWith("package-", response.PackageId);
        Assert.Equal(RootWorkflowId, response.RootWorkflowId);
        Assert.Equal(ResultId, response.ResultId);
        Assert.Equal("Complete", response.Status);
        Assert.True(response.FileCount >= 2);
        Assert.Equal(1, response.StageCount);
        Assert.Equal(1, response.JobCount);

        PackageStatusResponse? byPackage =
            service.GetStatus(response.PackageId);
        PackageStatusResponse? byRoot =
            service.GetStatus(RootWorkflowId);
        Assert.NotNull(byPackage);
        Assert.NotNull(byRoot);
        Assert.Equal(response.PackageId, byRoot!.PackageId);
        Assert.True(byPackage!.HasZip);

        ReportPackageRecord record = service.FindRecord(response.PackageId)!;
        ReportPackageManifest? manifest =
            await service.ReadManifestAsync(record, default);
        Assert.NotNull(manifest);
        Assert.Contains(
            manifest!.Files,
            file => file.Path == "report.md");

        ReportPackageFileContent? report = await service.OpenFileAsync(
            record,
            "report.md",
            default);
        Assert.NotNull(report);
        using (report!.Content)
        {
            using StreamReader reader = new StreamReader(report.Content);
            string text = await reader.ReadToEndAsync();
            Assert.Contains("API package report", text);
        }

        ReportPackageFileContent? traversal = await service.OpenFileAsync(
            record,
            "../escape.txt",
            default);
        Assert.Null(traversal);

        ReportPackageFileContent? zip = service.OpenZip(record);
        Assert.NotNull(zip);
        zip!.Content.Dispose();
        Assert.True(File.Exists(record.ZipPath));
    }

    private sealed class FakeSnapshotBuilder
        : IReportEvidenceSnapshotBuilder
    {
        public Task<ReportEvidenceSnapshot> BuildAsync(
            ReportPackageRequest request,
            CancellationToken cancellationToken = default)
        {
            ReportEvidenceSnapshot snapshot = new ReportEvidenceSnapshot
            {
                SnapshotId = "snapshot-api",
                SnapshotSha256 = new string('a', 64),
                RequestId = request.RequestId,
                ResultId = ResultId,
                RootWorkflowId = RootWorkflowId,
                Scope = request.Scope,
                Request = request,
                Completeness = ReportEvidenceCompleteness.Complete,
                ScientificConclusionStatus =
                    ReportEvidenceSectionStatus.Complete,
                HasCalculationHistory = true,
                CalculationHistoryStatus =
                    ReportEvidenceSectionStatus.Complete,
                CreatedAt = new DateTimeOffset(
                    2026,
                    11,
                    28,
                    4,
                    0,
                    0,
                    TimeSpan.Zero)
            };
            snapshot.Stages.Add(new CalculationWorkflowStageEvidence
            {
                StageId = "optimization",
                StageType = "optimization",
                Order = 1,
                Status = CalculationWorkflowStageStatus.Completed
            });
            snapshot.Jobs.Add(new ReportJobEvidence
            {
                JobId = "job-a",
                StageId = "optimization"
            });
            return Task.FromResult(snapshot);
        }
    }

    private sealed class FakeSectionComposer : IReportSectionComposer
    {
        public ReportDocument Compose(ReportEvidenceSnapshot snapshot)
        {
            return new ReportDocument
            {
                DocumentId = "document-api",
                RequestId = snapshot.RequestId,
                ResultId = snapshot.ResultId,
                Scope = snapshot.Scope,
                SnapshotId = snapshot.SnapshotId,
                SnapshotSha256 = snapshot.SnapshotSha256,
                Title = "API package report",
                Profile = ReportPackageProfile.Archive,
                Summary = string.Empty,
                Completeness = snapshot.Completeness,
                CreatedAt = snapshot.CreatedAt
            };
        }
    }

    private sealed class FakePackageAssembler : IReportPackageAssembler
    {
        public Task<ReportPackageAssemblyResult> AssembleAsync(
            ReportPackageAssemblyRequest request,
            CancellationToken cancellationToken = default)
        {
            string packageDirectory = Path.Combine(
                request.DestinationDirectory,
                request.PackageName);
            Directory.CreateDirectory(packageDirectory);
            string reportPath = Path.Combine(packageDirectory, "report.md");
            string payloadPath = Path.Combine(
                packageDirectory,
                "process",
                "stages",
                "01-optimization",
                "jobs",
                "attempt-00_job-a",
                "run",
                "output.log");
            Directory.CreateDirectory(Path.GetDirectoryName(payloadPath)!);
            File.WriteAllText(reportPath, "API package report");
            File.WriteAllText(payloadPath, "authoritative output");

            string payloadHash = Convert.ToHexString(
                    System.Security.Cryptography.SHA256.HashData(
                        File.ReadAllBytes(payloadPath)))
                .ToLowerInvariant();
            ReportPackageManifest manifest = new ReportPackageManifest
            {
                PackageId = "package-api",
                RequestId = request.Document.RequestId,
                ResultId = request.Document.ResultId,
                Scope = request.Document.Scope,
                SnapshotId = request.Document.SnapshotId,
                ReportDocumentId = request.Document.DocumentId,
                Status = ReportPackageStatus.Complete,
                Completeness = ReportEvidenceCompleteness.Complete,
                CreatedAt = request.Document.CreatedAt,
                Files = new List<ReportPackageFile>
                {
                    new ReportPackageFile
                    {
                        Path = "report.md",
                        Role = ReportPackageFileRole.ReportMarkdown,
                        MediaType = "text/markdown",
                        Length = new FileInfo(reportPath).Length,
                        Sha256 = Convert.ToHexString(
                                System.Security.Cryptography.SHA256.HashData(
                                    File.ReadAllBytes(reportPath)))
                            .ToLowerInvariant(),
                        IsRequired = true
                    },
                    new ReportPackageFile
                    {
                        Path = "process/stages/01-optimization/jobs/"
                            + "attempt-00_job-a/run/output.log",
                        Role = ReportPackageFileRole.OutputArtifact,
                        MediaType = "text/plain",
                        Length = new FileInfo(payloadPath).Length,
                        Sha256 = payloadHash,
                        IsRequired = true
                    }
                }
            };
            manifest.TotalBytes = manifest.Files.Sum(file => file.Length);
            string manifestPath = Path.Combine(packageDirectory, "manifest.json");
            File.WriteAllText(
                manifestPath,
                ReportContractSerializer.Serialize(manifest));
            string checksumPath = Path.Combine(
                packageDirectory,
                "checksums.sha256");
            File.WriteAllText(
                checksumPath,
                manifest.Files[0].Sha256 + "  report.md\n"
                + manifest.Files[1].Sha256 + "  " + manifest.Files[1].Path + "\n");
            string zipPath = packageDirectory + ".zip";
            ZipFile.CreateFromDirectory(packageDirectory, zipPath);

            return Task.FromResult(new ReportPackageAssemblyResult
            {
                Succeeded = true,
                PackageId = "package-api",
                PackageDirectory = packageDirectory,
                ZipPath = zipPath,
                ManifestPath = manifestPath,
                ChecksumPath = checksumPath,
                ReportPath = reportPath,
                Status = ReportPackageStatus.Complete,
                Manifest = manifest
            });
        }
    }

    private sealed class ApiTestWorkspace : IDisposable
    {
        public ApiTestWorkspace()
        {
            RootDirectory = Path.Combine(
                Path.GetTempPath(),
                "chemsculptor-api-tests-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(RootDirectory);
        }

        public string RootDirectory { get; }

        public void Dispose()
        {
            if (Directory.Exists(RootDirectory))
            {
                Directory.Delete(RootDirectory, recursive: true);
            }
        }
    }
}