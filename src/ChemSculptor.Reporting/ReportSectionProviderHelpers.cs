using System.Globalization;
using ChemSculptor.Compute;
using ChemSculptor.ScientificData.Models;

namespace ChemSculptor.Reporting;

internal static class ReportSectionProviderHelpers
{
    private static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;

    public static ReportSection CreateSection(
        string id,
        string title,
        int order,
        string summary,
        IEnumerable<ReportContentBlock> blocks)
    {
        return new ReportSection
        {
            Id = id,
            Title = title,
            Order = order,
            Summary = summary ?? string.Empty,
            Blocks = blocks?.ToList() ?? new List<ReportContentBlock>()
        };
    }

    public static ReportContentBlock Paragraph(
        string id,
        string title,
        string text)
    {
        return new ReportContentBlock
        {
            Id = id,
            Kind = ReportContentBlockKind.Paragraph,
            Title = title ?? string.Empty,
            Text = text ?? string.Empty
        };
    }

    public static ReportContentBlock KeyValueGrid(
        string id,
        string title,
        IEnumerable<KeyValuePair<string, string>> values)
    {
        Dictionary<string, string> dictionary =
            new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (KeyValuePair<string, string> pair in values)
        {
            dictionary[pair.Key] = pair.Value ?? string.Empty;
        }

        return new ReportContentBlock
        {
            Id = id,
            Kind = ReportContentBlockKind.KeyValueGrid,
            Title = title ?? string.Empty,
            Values = dictionary
        };
    }

    public static ReportContentBlock Table(
        string id,
        string title,
        IEnumerable<string> columns,
        IEnumerable<ReportDataRow> rows)
    {
        return new ReportContentBlock
        {
            Id = id,
            Kind = ReportContentBlockKind.Table,
            Title = title ?? string.Empty,
            Columns = columns?.ToList() ?? new List<string>(),
            Rows = rows?.ToList() ?? new List<ReportDataRow>()
        };
    }

    public static ReportContentBlock MissingData(
        string id,
        string title,
        string message)
    {
        return new ReportContentBlock
        {
            Id = id,
            Kind = ReportContentBlockKind.MissingData,
            Title = title ?? string.Empty,
            Text = message ?? string.Empty
        };
    }

    public static ReportContentBlock Callout(
        string id,
        string title,
        string message)
    {
        return new ReportContentBlock
        {
            Id = id,
            Kind = ReportContentBlockKind.Callout,
            Title = title ?? string.Empty,
            Text = message ?? string.Empty
        };
    }

    public static ReportDataRow Row(params string?[] cells)
    {
        return new ReportDataRow
        {
            Cells = cells
                .Select(cell => cell ?? string.Empty)
                .ToList()
        };
    }

    public static ReportDataRow ScientificRow(
        IEnumerable<ReportEvidenceReference> references,
        params string?[] cells)
    {
        ReportDataRow row = Row(cells);
        row.IsScientificValue = true;
        row.EvidenceReferences = references
            .Where(reference => reference != null)
            .OrderBy(reference => reference.EvidenceId, StringComparer.Ordinal)
            .ToList();
        return row;
    }

    public static ReportEvidenceReference Evidence(
        string evidenceId,
        string evidenceType,
        string sourceId = "",
        string artifactId = "",
        string location = "")
    {
        return new ReportEvidenceReference
        {
            EvidenceId = evidenceId ?? string.Empty,
            EvidenceType = evidenceType ?? string.Empty,
            SourceId = sourceId ?? string.Empty,
            ArtifactId = artifactId ?? string.Empty,
            Location = location ?? string.Empty
        };
    }

    public static ReportEvidenceReference SnapshotReference(
        ReportEvidenceSnapshot snapshot)
    {
        return Evidence(
            "snapshot:" + snapshot.SnapshotId,
            "EvidenceSnapshot",
            snapshot.SnapshotId);
    }

    public static ReportEvidenceReference ScientificResultReference(
        string resultId)
    {
        return Evidence(
            "scientific-result:" + resultId,
            "ScientificResult",
            resultId);
    }

    public static ReportEvidenceReference JobReference(string jobId)
    {
        return Evidence("job:" + jobId, "CalculationJob", jobId);
    }

    public static ReportEvidenceReference ResultReference(string jobId)
    {
        return Evidence("result:" + jobId, "CalculationResult", jobId);
    }

    public static ReportEvidenceReference ValidationReference(string jobId)
    {
        return Evidence("validation:" + jobId, "Validation", jobId);
    }

    public static ReportEvidenceReference ParameterAuditReference(
        string jobId)
    {
        return Evidence("audit:" + jobId, "ParameterAudit", jobId);
    }

    public static ReportEvidenceReference PointReference(string pointId)
    {
        return Evidence("point:" + pointId, "ScientificPoint", pointId);
    }

    public static ReportEvidenceReference ArtifactReference(
        CalculationWorkflowArtifactManifestEntry file)
    {
        return Evidence(
            "artifact:" + file.ArtifactId,
            "Artifact",
            file.CalculationJobId,
            file.ArtifactId,
            file.PackagePath);
    }

    public static ReportEvidenceReference ManifestReference(
        string rootWorkflowId)
    {
        return Evidence(
            "manifest:" + rootWorkflowId,
            "ArtifactManifest",
            rootWorkflowId);
    }

    public static ReportEvidenceReference SourceReference(
        string sourceType,
        string sourceId)
    {
        return Evidence(
            "source:" + sourceType + ":" + sourceId,
            sourceType,
            sourceId);
    }

    public static string FormatDate(DateTimeOffset? value)
    {
        return value.HasValue
            ? value.Value.ToUniversalTime().ToString("O", Invariant)
            : string.Empty;
    }

    public static string FormatNumber(double? value)
    {
        return value.HasValue
            ? value.Value.ToString("0.############", Invariant)
            : string.Empty;
    }

    public static string FormatInt(int? value)
    {
        return value.HasValue
            ? value.Value.ToString(Invariant)
            : string.Empty;
    }

    public static string FormatLength(long? value)
    {
        return value.HasValue
            ? value.Value.ToString(Invariant)
            : string.Empty;
    }

    public static string FormatBool(bool? value)
    {
        return value.HasValue
            ? (value.Value ? "true" : "false")
            : string.Empty;
    }

    public static string Join(params string?[] values)
    {
        return string.Join(
            " / ",
            values
                .Where(value => !string.IsNullOrWhiteSpace(value))
                .Select(value => value!.Trim()));
    }

    public static string DisplayFileName(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return string.Empty;
        }

        string normalized = value.Trim();
        int slash = normalized.LastIndexOfAny(new[] { '/', '\\' });
        return slash >= 0 && slash < normalized.Length - 1
            ? normalized.Substring(slash + 1)
            : normalized;
    }

    public static string AtomCount(CalculationPoint? point)
    {
        return point?.Geometry?.Atoms == null
            ? "0"
            : point.Geometry.Atoms.Count.ToString(Invariant);
    }

    public static string PointKind(CalculationPoint? point)
    {
        return point == null
            ? string.Empty
            : point.Kind.ToString();
    }

    public static string ElectronicState(CalculationPoint? point)
    {
        if (point?.ElectronicState == null)
        {
            return string.Empty;
        }

        return Join(
            point.ElectronicState.Kind.ToString(),
            "q=" + point.ElectronicState.Charge.ToString(Invariant),
            "m=" + point.ElectronicState.Multiplicity.ToString(Invariant),
            point.ElectronicState.StateLabel);
    }

    public static string JobResultStatus(ReportJobEvidence evidence)
    {
        if (evidence.Result == null)
        {
            return "ResultMissing";
        }

        if (evidence.Result.FailureKind != CalculationFailureKind.None)
        {
            return evidence.Result.FailureKind.ToString();
        }

        return evidence.Result.NormalTermination
            ? "NormalTermination"
            : "AbnormalTermination";
    }

    public static int DiagnosticCount(ReportJobEvidence evidence)
    {
        int count = evidence.Job?.Diagnostics?.Count ?? 0;
        count += evidence.Result?.Diagnostics?.Count ?? 0;
        return count;
    }

    public static IEnumerable<CalculationWorkflowArtifactManifestEntry>
        ManifestFiles(ReportEvidenceSnapshot snapshot)
    {
        return snapshot.ArtifactManifest?.Files
            ?? new List<CalculationWorkflowArtifactManifestEntry>();
    }

    public static SortedDictionary<string, int> StageOrders(
        ReportEvidenceSnapshot snapshot)
    {
        SortedDictionary<string, int> orders =
            new SortedDictionary<string, int>(StringComparer.Ordinal);

        foreach (CalculationWorkflowStageEvidence stage in snapshot.Stages)
        {
            orders[stage.StageId] = stage.Order;
        }

        if (snapshot.ArtifactManifest != null)
        {
            foreach (CalculationWorkflowArtifactManifestEntry file
                in snapshot.ArtifactManifest.Files)
            {
                if (string.IsNullOrWhiteSpace(file.StageId)
                    || orders.ContainsKey(file.StageId))
                {
                    continue;
                }

                orders[file.StageId] = file.StageOrder;
            }
        }

        return orders;
    }

    public static int StageOrder(
        string? stageId,
        IReadOnlyDictionary<string, int> orders)
    {
        return !string.IsNullOrEmpty(stageId)
            && orders.TryGetValue(stageId, out int order)
                ? order
                : int.MaxValue;
    }
}