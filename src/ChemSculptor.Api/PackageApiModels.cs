using ChemSculptor.Reporting;
using ChemSculptor.Reporting.Packaging;

namespace ChemSculptor.Api;

/// <summary>创建成果包请求。</summary>
public sealed class PackageCreateRequest
{
    /// <summary>根工作流标识；创建成果包的主要入口。</summary>
    public string RootWorkflowId { get; set; } = string.Empty;

    /// <summary>可选科学成果标识。</summary>
    public string ResultId { get; set; } = string.Empty;

    /// <summary>可选成果包目录名称。</summary>
    public string PackageName { get; set; } = string.Empty;

    /// <summary>是否覆盖已经存在的包。</summary>
    public bool OverwriteExisting { get; set; }
}

/// <summary>创建成果包响应。</summary>
public sealed class PackageCreateResponse
{
    public bool Succeeded { get; set; }

    public string PackageId { get; set; } = string.Empty;

    public string RootWorkflowId { get; set; } = string.Empty;

    public string ResultId { get; set; } = string.Empty;

    public string Status { get; set; } = string.Empty;

    public int FileCount { get; set; }

    public int VerifiedFileCount { get; set; }

    public int StageCount { get; set; }

    public int JobCount { get; set; }

    public long TotalBytes { get; set; }

    public string ManifestUrl { get; set; } = string.Empty;

    public string ZipUrl { get; set; } = string.Empty;

    public string Error { get; set; } = string.Empty;

    public List<string> Issues { get; set; } = new List<string>();
}

/// <summary>成果包状态响应。</summary>
public sealed class PackageStatusResponse
{
    public string PackageId { get; set; } = string.Empty;

    public string RootWorkflowId { get; set; } = string.Empty;

    public string ResultId { get; set; } = string.Empty;

    public string Status { get; set; } = string.Empty;

    public int FileCount { get; set; }

    public int VerifiedFileCount { get; set; }

    public int StageCount { get; set; }

    public int JobCount { get; set; }

    public long TotalBytes { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    public bool HasZip { get; set; }

    public string ManifestUrl { get; set; } = string.Empty;

    public string ZipUrl { get; set; } = string.Empty;
}

public sealed class ReportPackageRecord
{
    public string PackageId { get; set; } = string.Empty;

    public string RootWorkflowId { get; set; } = string.Empty;

    public string ResultId { get; set; } = string.Empty;

    public ReportPackageStatus Status { get; set; } = ReportPackageStatus.Draft;

    public string PackageDirectory { get; set; } = string.Empty;

    public string ZipPath { get; set; } = string.Empty;

    public string ManifestPath { get; set; } = string.Empty;

    public string ChecksumPath { get; set; } = string.Empty;

    public string ReportPath { get; set; } = string.Empty;

    public DateTimeOffset CreatedAt { get; set; }

    public int FileCount { get; set; }

    public int VerifiedFileCount { get; set; }

    public int StageCount { get; set; }

    public int JobCount { get; set; }

    public long TotalBytes { get; set; }
}

public sealed class ReportPackageStore
{
    private readonly object _gate = new object();
    private readonly Dictionary<string, ReportPackageRecord> _byId =
        new Dictionary<string, ReportPackageRecord>(StringComparer.Ordinal);

    public void Save(ReportPackageRecord record)
    {
        lock (_gate)
        {
            _byId[record.PackageId] = record;
        }
    }

    public ReportPackageRecord? Find(string idOrRootWorkflowId)
    {
        if (string.IsNullOrWhiteSpace(idOrRootWorkflowId))
        {
            return null;
        }

        lock (_gate)
        {
            if (_byId.TryGetValue(idOrRootWorkflowId, out ReportPackageRecord? record))
            {
                return record;
            }

            return _byId.Values
                .Where(item => string.Equals(
                    item.RootWorkflowId,
                    idOrRootWorkflowId,
                    StringComparison.Ordinal))
                .OrderByDescending(item => item.CreatedAt)
                .ThenByDescending(item => item.PackageId, StringComparer.Ordinal)
                .FirstOrDefault();
        }
    }
}