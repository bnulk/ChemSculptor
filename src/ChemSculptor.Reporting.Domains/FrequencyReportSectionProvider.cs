using System.Globalization;
using ChemSculptor.Compute;

namespace ChemSculptor.Reporting.Domains;

internal sealed class FrequencyReportSectionProvider
    : IReportDomainSectionProvider
{
    public string Id => ReportDomainSectionIds.Frequency;

    public string Title => "振动分析";

    public int Order => 2300;

    public bool AppliesTo(
        ReportEvidenceSnapshot snapshot,
        ReportDomainEvidenceSet evidence)
    {
        return evidence.Frequencies.Count > 0
            || snapshot.Jobs.Any(job =>
                job.Job?.Spec?.TaskType == CalculationTaskType.Frequency
                || job.Job?.Spec?.TaskType
                    == CalculationTaskType.OptimizationFrequency);
    }

    public ReportSection Build(
        ReportEvidenceSnapshot snapshot,
        ReportDomainEvidenceSet evidence)
    {
        List<ReportContentBlock> blocks = new List<ReportContentBlock>();

        if (evidence.Frequencies.Count > 0)
        {
            List<FrequencyAnalysisResult> results = evidence.Frequencies
                .OrderBy(item => item.JobId, StringComparer.Ordinal)
                .ToList();

            blocks.Add(DomainReportProviderHelpers.Table(
                "domain-frequency.summary",
                "振动分析摘要",
                new[]
                {
                    "JobId",
                    "程序",
                    "方法",
                    "基组",
                    "正常结束",
                    "原子数",
                    "线型",
                    "期望模式数",
                    "实际模式数",
                    "虚频数",
                    "最低频率",
                    "是否为极小点",
                    "ZPE",
                    "热焓校正",
                    "Gibbs 校正"
                },
                results.Select(item => DomainReportProviderHelpers.ScientificRow(
                    References(item.JobId),
                    item.JobId,
                    item.Program,
                    item.Method,
                    item.Basis,
                    DomainReportProviderHelpers.FormatBool(
                        item.NormalTermination),
                    DomainReportProviderHelpers.FormatInt(item.AtomCount),
                    DomainReportProviderHelpers.FormatBool(item.IsLinear),
                    DomainReportProviderHelpers.FormatInt(
                        item.ExpectedFrequencyCount),
                    item.Frequencies.Count.ToString(
                        CultureInfo.InvariantCulture),
                    item.ImaginaryFrequencyCount.ToString(
                        CultureInfo.InvariantCulture),
                    DomainReportProviderHelpers.FormatNumber(
                        item.MinimumFrequency),
                    DomainReportProviderHelpers.FormatBool(item.IsMinimum),
                    DomainReportProviderHelpers.FormatNumber(
                        item.ZeroPointCorrection),
                    DomainReportProviderHelpers.FormatNumber(
                        item.ThermalCorrectionToEnthalpy),
                    DomainReportProviderHelpers.FormatNumber(
                        item.ThermalCorrectionToGibbs)))));

            List<ReportDataRow> frequencyRows = results
                .SelectMany(result => result.Frequencies
                    .Select((value, index) =>
                        DomainReportProviderHelpers.ScientificRow(
                            References(result.JobId),
                            result.JobId,
                            (index + 1).ToString(
                                CultureInfo.InvariantCulture),
                            value.ToString("G10", CultureInfo.InvariantCulture),
                            value < 0 ? "虚频" : "实频")))
                .ToList();

            if (frequencyRows.Count > 0)
            {
                blocks.Add(DomainReportProviderHelpers.Table(
                    "domain-frequency.modes",
                    "振动模式",
                    new[] { "JobId", "模式", "频率", "类型" },
                    frequencyRows));
            }

            List<ReportDataRow> diagnostics = results
                .SelectMany(result => result.Diagnostics
                    .Select(diagnostic =>
                        DomainReportProviderHelpers.Row(
                            result.JobId,
                            diagnostic.Severity.ToString(),
                            diagnostic.Code,
                            diagnostic.Message)))
                .ToList();

            if (diagnostics.Count > 0)
            {
                blocks.Add(DomainReportProviderHelpers.Table(
                    "domain-frequency.diagnostics",
                    "振动分析诊断",
                    new[] { "JobId", "级别", "代码", "说明" },
                    diagnostics));
            }
        }
        else
        {
            List<ReportDataRow> rows = snapshot.Jobs
                .Where(job =>
                    job.Job?.Spec?.TaskType == CalculationTaskType.Frequency
                    || job.Job?.Spec?.TaskType
                        == CalculationTaskType.OptimizationFrequency)
                .OrderBy(job => job.JobId, StringComparer.Ordinal)
                .Select(job => DomainReportProviderHelpers.ScientificRow(
                    References(job.JobId),
                    job.JobId,
                    job.StageId,
                    job.Job?.Spec?.TaskType.ToString() ?? string.Empty,
                    job.Job?.State.ToString() ?? string.Empty,
                    job.Validation?.Status.ToString() ?? string.Empty,
                    "详细频率结果尚未附加到报告证据。"))
                .ToList();

            blocks.Add(DomainReportProviderHelpers.Table(
                "domain-frequency.fallback",
                "振动分析作业",
                new[] { "JobId", "阶段", "任务", "状态", "验证", "说明" },
                rows));
        }

        if (blocks.Count == 0)
        {
            blocks.Add(DomainReportProviderHelpers.MissingData(
                "domain-frequency.missing",
                "振动分析结果",
                "没有找到振动分析证据。"));
        }

        return DomainReportProviderHelpers.CreateSection(
            Id,
            Title,
            Order,
            "展示振动模式、虚频、热化学校正和验证证据。",
            blocks);
    }

    private static IReadOnlyList<ReportEvidenceReference> References(
        string jobId)
    {
        return new[]
        {
            DomainReportProviderHelpers.JobReference(jobId),
            DomainReportProviderHelpers.FrequencyReference(jobId)
        };
    }
}