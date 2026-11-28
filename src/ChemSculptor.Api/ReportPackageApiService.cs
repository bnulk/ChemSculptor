using ChemSculptor.Compute;
using ChemSculptor.Reporting;
using ChemSculptor.Reporting.Packaging;

namespace ChemSculptor.Api;

/// <summary>成果包 API 的编排服务。</summary>
public sealed class ReportPackageApiService
{
    private readonly IReportEvidenceSnapshotBuilder _snapshotBuilder;
    private readonly IReportSectionComposer _sectionComposer;
    private readonly IReportPackageAssembler _assembler;
    private readonly ReportPackageAccessor _accessor;
    private readonly ReportPackageStore _store;
    private readonly CalculationWorkspaceOptions _workspaceOptions;

    public ReportPackageApiService(
        IReportEvidenceSnapshotBuilder snapshotBuilder,
        IReportSectionComposer sectionComposer,
        IReportPackageAssembler assembler,
        ReportPackageAccessor accessor,
        ReportPackageStore store,
        CalculationWorkspaceOptions workspaceOptions)
    {
        _snapshotBuilder = snapshotBuilder
            ?? throw new ArgumentNullException(nameof(snapshotBuilder));
        _sectionComposer = sectionComposer
            ?? throw new ArgumentNullException(nameof(sectionComposer));
        _assembler = assembler
            ?? throw new ArgumentNullException(nameof(assembler));
        _accessor = accessor
            ?? throw new ArgumentNullException(nameof(accessor));
        _store = store
            ?? throw new ArgumentNullException(nameof(store));
        _workspaceOptions = workspaceOptions
            ?? throw new ArgumentNullException(nameof(workspaceOptions));
    }

    /// <summary>从根工作流创建成果包。</summary>
    public async Task<PackageCreateResponse> CreateAsync(
        PackageCreateRequest request,
        CancellationToken cancellationToken = default)
    {
        PackageCreateResponse response = new PackageCreateResponse();
        if (request == null
            || string.IsNullOrWhiteSpace(request.RootWorkflowId))
        {
            response.Error = "RootWorkflowId 不能为空。";
            return response;
        }

        string rootWorkflowId = request.RootWorkflowId.Trim();
        string resultId = string.IsNullOrWhiteSpace(request.ResultId)
            ? string.Empty
            : request.ResultId.Trim();
        ReportPackageScope scope =
            ReportPackageScope.CreateCalculationRunArchive(
                rootWorkflowId,
                resultId);
        scope.CalculationConclusion =
            ReportCalculationConclusionStatus.Succeeded;

        ReportPackageRequest reportRequest = new ReportPackageRequest
        {
            RequestId = "package-request-" + Guid.NewGuid().ToString("N"),
            ResultId = resultId,
            Scope = scope,
            Profile = ReportPackageProfile.Archive,
            RequestedAt = DateTimeOffset.UtcNow
        };

        ReportEvidenceSnapshot snapshot =
            await _snapshotBuilder.BuildAsync(
                reportRequest,
                cancellationToken);
        ReportDocument document = _sectionComposer.Compose(snapshot);
        string destination = Path.Combine(
            _workspaceOptions.RootDirectory,
            "packages");
        ReportPackageAssemblyResult assembly =
            await _assembler.AssembleAsync(
                new ReportPackageAssemblyRequest
                {
                    Document = document,
                    Snapshot = snapshot,
                    DestinationDirectory = destination,
                    PackageName = request.PackageName ?? string.Empty,
                    OverwriteExisting = request.OverwriteExisting,
                    CreateZip = true
                },
                cancellationToken);

        if (!assembly.Succeeded)
        {
            response.Error = assembly.Issues
                .FirstOrDefault(issue => issue.Severity
                    == ReportPackageAssemblyIssueSeverity.Error)
                ?.Message
                ?? "成果包组装失败。";
            response.Issues = assembly.Issues
                .Select(issue => issue.Code + ": " + issue.Message)
                .ToList();
            return response;
        }

        ReportPackageRecord record = new ReportPackageRecord
        {
            PackageId = assembly.PackageId,
            RootWorkflowId = snapshot.RootWorkflowId,
            ResultId = document.ResultId,
            Status = assembly.Status,
            PackageDirectory = assembly.PackageDirectory,
            ZipPath = assembly.ZipPath,
            ManifestPath = assembly.ManifestPath,
            ChecksumPath = assembly.ChecksumPath,
            ReportPath = assembly.ReportPath,
            CreatedAt = assembly.Manifest?.CreatedAt ?? document.CreatedAt,
            FileCount = assembly.Manifest?.Files.Count ?? 0,
            VerifiedFileCount = assembly.Manifest?.Files.Count ?? 0,
            StageCount = snapshot.Stages.Count,
            JobCount = snapshot.Jobs.Count,
            TotalBytes = assembly.Manifest?.TotalBytes ?? 0
        };
        _store.Save(record);

        response.Succeeded = true;
        response.PackageId = record.PackageId;
        response.RootWorkflowId = record.RootWorkflowId;
        response.ResultId = record.ResultId;
        response.Status = record.Status.ToString();
        response.FileCount = record.FileCount;
        response.VerifiedFileCount = record.VerifiedFileCount;
        response.StageCount = record.StageCount;
        response.JobCount = record.JobCount;
        response.TotalBytes = record.TotalBytes;
        response.ManifestUrl = BuildManifestUrl(record.PackageId);
        response.ZipUrl = BuildZipUrl(record.PackageId);
        return response;
    }

    public PackageStatusResponse? GetStatus(string idOrRootWorkflowId)
    {
        ReportPackageRecord? record = _store.Find(idOrRootWorkflowId);
        if (record == null)
        {
            return null;
        }

        return new PackageStatusResponse
        {
            PackageId = record.PackageId,
            RootWorkflowId = record.RootWorkflowId,
            ResultId = record.ResultId,
            Status = record.Status.ToString(),
            FileCount = record.FileCount,
            VerifiedFileCount = record.VerifiedFileCount,
            StageCount = record.StageCount,
            JobCount = record.JobCount,
            TotalBytes = record.TotalBytes,
            CreatedAt = record.CreatedAt,
            HasZip = File.Exists(record.ZipPath),
            ManifestUrl = BuildManifestUrl(record.PackageId),
            ZipUrl = BuildZipUrl(record.PackageId)
        };
    }

    public ReportPackageRecord? FindRecord(string idOrRootWorkflowId)
    {
        return _store.Find(idOrRootWorkflowId);
    }

    public Task<ReportPackageManifest?> ReadManifestAsync(
        ReportPackageRecord record,
        CancellationToken cancellationToken)
    {
        return _accessor.ReadManifestAsync(
            record.PackageDirectory,
            cancellationToken);
    }

    public Task<ReportPackageFileContent?> OpenFileAsync(
        ReportPackageRecord record,
        string relativePath,
        CancellationToken cancellationToken)
    {
        return _accessor.OpenFileAsync(
            record.PackageDirectory,
            relativePath,
            cancellationToken);
    }

    public ReportPackageFileContent? OpenZip(ReportPackageRecord record)
    {
        return _accessor.OpenZip(record.ZipPath);
    }

    private static string BuildManifestUrl(string packageId)
    {
        return "/packages/" + Uri.EscapeDataString(packageId) + "/manifest";
    }

    private static string BuildZipUrl(string packageId)
    {
        return "/packages/" + Uri.EscapeDataString(packageId) + "/zip";
    }
}