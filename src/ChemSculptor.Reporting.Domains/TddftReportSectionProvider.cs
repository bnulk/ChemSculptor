using System.Globalization;
using ChemSculptor.Compute;

namespace ChemSculptor.Reporting.Domains;

internal sealed class TddftReportSectionProvider
    : IReportDomainSectionProvider
{
    public string Id => ReportDomainSectionIds.Tddft;

    public string Title => "TDDFT 激发态";

    public int Order => 2400;

    public bool AppliesTo(
        ReportEvidenceSnapshot snapshot,
        ReportDomainEvidenceSet evidence)
    {
        return evidence.TddftResults.Count > 0
            || snapshot.Jobs.Any(job =>
                job.Job?.Spec?.TaskType == CalculationTaskType.TdDft);
    }

    public ReportSection Build(
        ReportEvidenceSnapshot snapshot,
        ReportDomainEvidenceSet evidence)
    {
        List<ReportContentBlock> blocks = new List<ReportContentBlock>();
        List<TddftCalculationResult> results = evidence.TddftResults
            .OrderBy(item => item.JobId, StringComparer.Ordinal)
            .ToList();

        if (results.Count > 0)
        {
            blocks.Add(DomainReportProviderHelpers.Table(
                "domain-tddft.summary",
                "TDDFT 摘要",
                new[]
                {
                    "JobId",
                    "程序",
                    "方法",
                    "基组",
                    "正常结束",
                    "基态能量",
                    "激发态数",
                    "输出文件"
                },
                results.Select(item => DomainReportProviderHelpers.ScientificRow(
                    References(item.JobId),
                    item.JobId,
                    item.Program,
                    item.Method,
                    item.Basis,
                    DomainReportProviderHelpers.FormatBool(
                        item.NormalTermination),
                    DomainReportProviderHelpers.FormatNumber(
                        item.GroundStateEnergy),
                    item.ExcitedStates.Count.ToString(
                        CultureInfo.InvariantCulture),
                    DomainReportProviderHelpers.DisplayFileName(
                        item.OutputFilePath)))));

            List<ReportDataRow> stateRows = results
                .SelectMany(result => result.ExcitedStates
                    .OrderBy(state => state.StateIndex)
                    .Select(state =>
                        DomainReportProviderHelpers.ScientificRow(
                            References(result.JobId),
                            result.JobId,
                            state.StateIndex.ToString(
                                CultureInfo.InvariantCulture),
                            state.StateLabel,
                            state.EnergyEv.ToString(
                                "G10",
                                CultureInfo.InvariantCulture),
                            state.WavelengthNm.ToString(
                                "G10",
                                CultureInfo.InvariantCulture),
                            state.OscillatorStrength.ToString(
                                "G10",
                                CultureInfo.InvariantCulture),
                            state.S2.ToString(
                                "G10",
                                CultureInfo.InvariantCulture),
                            state.Transitions.Count.ToString(
                                CultureInfo.InvariantCulture))))
                .ToList();

            if (stateRows.Count > 0)
            {
                blocks.Add(DomainReportProviderHelpers.Table(
                    "domain-tddft.states",
                    "激发态",
                    new[]
                    {
                        "JobId",
                        "状态",
                        "标签",
                        "激发能/eV",
                        "波长/nm",
                        "振子强度",
                        "S²",
                        "跃迁数"
                    },
                    stateRows));
            }

            List<ReportDataRow> transitionRows = results
                .SelectMany(result => result.ExcitedStates
                    .OrderBy(state => state.StateIndex)
                    .SelectMany(state => state.Transitions
                        .OrderBy(transition => transition.FromOrbital)
                        .ThenBy(transition => transition.ToOrbital)
                        .Select(transition =>
                            DomainReportProviderHelpers.ScientificRow(
                                References(result.JobId),
                                result.JobId,
                                state.StateIndex.ToString(
                                    CultureInfo.InvariantCulture),
                                transition.FromOrbital.ToString(
                                    CultureInfo.InvariantCulture),
                                transition.ToOrbital.ToString(
                                    CultureInfo.InvariantCulture),
                                transition.Coefficient.ToString(
                                    "G10",
                                    CultureInfo.InvariantCulture)))))
                .ToList();

            if (transitionRows.Count > 0)
            {
                blocks.Add(DomainReportProviderHelpers.Table(
                    "domain-tddft.transitions",
                    "轨道跃迁贡献",
                    new[] { "JobId", "状态", "起始轨道", "目标轨道", "系数" },
                    transitionRows));
            }
        }
        else
        {
            List<ReportDataRow> rows = snapshot.Jobs
                .Where(job => job.Job?.Spec?.TaskType
                    == CalculationTaskType.TdDft)
                .OrderBy(job => job.JobId, StringComparer.Ordinal)
                .Select(job => DomainReportProviderHelpers.ScientificRow(
                    References(job.JobId),
                    job.JobId,
                    job.StageId,
                    job.Job?.State.ToString() ?? string.Empty,
                    job.Validation?.Status.ToString() ?? string.Empty,
                    "详细 TDDFT 激发态结果尚未附加到报告证据。"))
                .ToList();

            blocks.Add(DomainReportProviderHelpers.Table(
                "domain-tddft.fallback",
                "TDDFT 作业",
                new[] { "JobId", "阶段", "状态", "验证", "说明" },
                rows));
        }

        if (blocks.Count == 0)
        {
            blocks.Add(DomainReportProviderHelpers.MissingData(
                "domain-tddft.missing",
                "TDDFT 结果",
                "没有找到 TDDFT 激发态证据。"));
        }

        return DomainReportProviderHelpers.CreateSection(
            Id,
            Title,
            Order,
            "展示基态能量、激发态波长、振子强度和轨道跃迁贡献。",
            blocks);
    }

    private static IReadOnlyList<ReportEvidenceReference> References(
        string jobId)
    {
        return new[]
        {
            DomainReportProviderHelpers.JobReference(jobId),
            DomainReportProviderHelpers.TddftReference(jobId)
        };
    }
}