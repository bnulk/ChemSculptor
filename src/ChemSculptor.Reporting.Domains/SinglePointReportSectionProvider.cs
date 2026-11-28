using System.Globalization;
using ChemSculptor.Compute;

namespace ChemSculptor.Reporting.Domains;

internal sealed class SinglePointReportSectionProvider
    : IReportDomainSectionProvider
{
    public string Id => ReportDomainSectionIds.SinglePoint;

    public string Title => "单点计算结果";

    public int Order => 2000;

    public bool AppliesTo(
        ReportEvidenceSnapshot snapshot,
        ReportDomainEvidenceSet evidence)
    {
        return snapshot.Jobs.Any(job =>
            job.Job?.Spec?.TaskType == CalculationTaskType.SinglePoint
            && job.Result != null);
    }

    public ReportSection Build(
        ReportEvidenceSnapshot snapshot,
        ReportDomainEvidenceSet evidence)
    {
        List<ReportJobEvidence> jobs = snapshot.Jobs
            .Where(job => job.Job?.Spec?.TaskType
                    == CalculationTaskType.SinglePoint
                && job.Result != null)
            .OrderBy(job => job.StageId, StringComparer.Ordinal)
            .ThenBy(job => job.JobId, StringComparer.Ordinal)
            .ToList();

        List<ReportDataRow> rows = jobs
            .Select(job => DomainReportProviderHelpers.ScientificRow(
                References(job),
                job.JobId,
                job.StageId,
                job.Job?.Spec?.Program ?? string.Empty,
                job.Job?.Spec?.Method ?? string.Empty,
                job.Job?.Spec?.Basis ?? string.Empty,
                (job.Job?.Spec?.Charge ?? 0).ToString(
                    CultureInfo.InvariantCulture),
                (job.Job?.Spec?.Multiplicity ?? 0).ToString(
                    CultureInfo.InvariantCulture),
                DomainReportProviderHelpers.FormatNumber(job.Result?.Energy),
                job.Result?.EnergyUnit ?? string.Empty,
                DomainReportProviderHelpers.FormatBool(
                    job.Result?.NormalTermination),
                DomainReportProviderHelpers.FormatBool(
                    job.Result?.ScfConverged),
                DomainReportProviderHelpers.FormatInt(
                    job.Result?.ScfIterations),
                job.Validation?.Status.ToString() ?? string.Empty))
            .ToList();

        List<ReportContentBlock> blocks = new List<ReportContentBlock>();
        if (rows.Count > 0)
        {
            blocks.Add(DomainReportProviderHelpers.Table(
                "domain-single-point.results",
                "单点结果",
                new[]
                {
                    "JobId",
                    "阶段",
                    "程序",
                    "方法",
                    "基组",
                    "电荷",
                    "多重度",
                    "能量",
                    "单位",
                    "正常结束",
                    "SCF 收敛",
                    "SCF 迭代",
                    "验证"
                },
                rows));
        }
        else
        {
            blocks.Add(DomainReportProviderHelpers.MissingData(
                "domain-single-point.missing",
                "单点结果",
                "没有找到单点计算结果。"));
        }

        return DomainReportProviderHelpers.CreateSection(
            Id,
            Title,
            Order,
            "展示单点能量、SCF 状态和结果验证。",
            blocks);
    }

    private static IReadOnlyList<ReportEvidenceReference> References(
        ReportJobEvidence job)
    {
        List<ReportEvidenceReference> references =
            new List<ReportEvidenceReference>
            {
                DomainReportProviderHelpers.JobReference(job.JobId)
            };
        if (job.Result != null)
        {
            references.Add(
                DomainReportProviderHelpers.ResultReference(job.JobId));
        }

        if (job.Validation != null)
        {
            references.Add(
                DomainReportProviderHelpers.ValidationReference(job.JobId));
        }

        return references;
    }
}