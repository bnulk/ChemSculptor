using System.Globalization;

namespace ChemSculptor.Reporting.Domains;

internal static class DomainReportProviderHelpers
{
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

    public static ReportEvidenceReference OptimizationReference(string jobId)
    {
        return Evidence(
            "optimization:" + jobId,
            "OptimizationResult",
            jobId);
    }

    public static ReportEvidenceReference FrequencyReference(string jobId)
    {
        return Evidence(
            "frequency:" + jobId,
            "FrequencyAnalysisResult",
            jobId);
    }

    public static ReportEvidenceReference TddftReference(string jobId)
    {
        return Evidence("tddft:" + jobId, "TddftCalculationResult", jobId);
    }

    public static ReportEvidenceReference StabilityReference(string jobId)
    {
        return Evidence(
            "stability:" + jobId,
            "WavefunctionStabilityResult",
            jobId);
    }

    public static ReportEvidenceReference AbsorptionReference(string resultId)
    {
        return Evidence(
            "absorption:" + resultId,
            "AbsorptionSpectrumResult",
            resultId);
    }

    public static ReportEvidenceReference NtoReference(string sourceJobId)
    {
        return Evidence("nto:" + sourceJobId, "NtoWorkflowResult", sourceJobId);
    }

    public static ReportEvidenceReference ArtifactReference(
        string artifactId,
        string jobId,
        string location)
    {
        return Evidence(
            "artifact:" + artifactId,
            "Artifact",
            jobId,
            artifactId,
            location);
    }

    public static string FormatDate(DateTimeOffset? value)
    {
        return value.HasValue
            ? value.Value.ToUniversalTime().ToString("O", CultureInfo.InvariantCulture)
            : string.Empty;
    }

    public static string FormatNumber(double? value)
    {
        return value.HasValue
            ? value.Value.ToString("0.############", CultureInfo.InvariantCulture)
            : string.Empty;
    }

    public static string FormatInt(int? value)
    {
        return value.HasValue
            ? value.Value.ToString(CultureInfo.InvariantCulture)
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
}