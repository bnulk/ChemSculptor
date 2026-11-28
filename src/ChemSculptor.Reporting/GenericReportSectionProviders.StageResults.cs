using System.Globalization;
using ChemSculptor.Compute;

namespace ChemSculptor.Reporting;

/// <summary>
/// 按阶段和作业尝试列出科学结果、收敛状态、验证和证据引用。
/// 该章节是通用 Workflow 结果的主要阅读入口。
/// </summary>
internal sealed class StageResultsReportSectionProvider
    : IReportSectionProvider
{
    public string Id => ReportSectionIds.StageResults;

    public string Title => "各阶段结果";

    public int Order => 350;

    public ReportSection Build(ReportEvidenceSnapshot snapshot)
    {
        List<ReportContentBlock> blocks = new List<ReportContentBlock>();
        IReadOnlyDictionary<string, int> stageOrders =
            ReportSectionProviderHelpers.StageOrders(snapshot);

        List<CalculationWorkflowStageEvidence> stages = snapshot.Stages
            .OrderBy(stage => stage.Order)
            .ThenBy(stage => stage.StageId, StringComparer.Ordinal)
            .ToList();

        if (stages.Count > 0)
        {
            List<ReportDataRow> stageRows = stages
                .Select(stage =>
                {
                    int jobCount = stage.JobAttemptIds?
                        .Distinct(StringComparer.Ordinal).Count() ?? 0;
                    int failedJobs = snapshot.Jobs.Count(
                        job => string.Equals(
                                job.StageId,
                                stage.StageId,
                                StringComparison.Ordinal)
                            && (job.Job?.State == CalculationJobState.Failed
                                || job.Job?.State
                                    == CalculationJobState.Canceled));
                    int validatedJobs = snapshot.Jobs.Count(
                        job => string.Equals(
                                job.StageId,
                                stage.StageId,
                                StringComparison.Ordinal)
                            && job.Validation?.Passed == true);

                    return ReportSectionProviderHelpers.Row(
                        stage.Order.ToString(CultureInfo.InvariantCulture),
                        stage.StageId,
                        stage.Status.ToString(),
                        ReportSectionProviderHelpers.FormatDate(
                            stage.StartedAt),
                        ReportSectionProviderHelpers.FormatDate(
                            stage.CompletedAt),
                        jobCount.ToString(CultureInfo.InvariantCulture),
                        failedJobs.ToString(CultureInfo.InvariantCulture),
                        validatedJobs.ToString(CultureInfo.InvariantCulture));
                })
                .ToList();

            blocks.Add(ReportSectionProviderHelpers.Table(
                "stage-results.stages",
                "阶段结果汇总",
                new[]
                {
                    "顺序",
                    "阶段",
                    "状态",
                    "开始",
                    "结束",
                    "作业数",
                    "失败/取消",
                    "验证通过"
                },
                stageRows));
        }

        List<ReportJobEvidence> jobs = snapshot.Jobs
            .OrderBy(
                job => ReportSectionProviderHelpers.StageOrder(
                    job.StageId,
                    stageOrders))
            .ThenBy(job => job.AttemptNumber)
            .ThenBy(job => job.JobId, StringComparer.Ordinal)
            .ToList();

        if (jobs.Count > 0)
        {
            List<ReportDataRow> resultRows = jobs
                .Select(job => CreateJobResultRow(job, stageOrders))
                .ToList();

            blocks.Add(ReportSectionProviderHelpers.Table(
                "stage-results.jobs",
                "阶段作业结果",
                new[]
                {
                    "顺序",
                    "阶段",
                    "JobId",
                    "尝试",
                    "状态",
                    "程序",
                    "方法",
                    "基组",
                    "能量",
                    "单位",
                    "正常结束",
                    "SCF 收敛",
                    "SCF 迭代",
                    "验证"
                },
                resultRows));
        }

        if (blocks.Count == 0)
        {
            blocks.Add(ReportSectionProviderHelpers.MissingData(
                "stage-results.missing",
                "阶段结果",
                "没有找到阶段、作业或规范化结果证据。"));
        }

        return ReportSectionProviderHelpers.CreateSection(
            Id,
            Title,
            Order,
            "按阶段列出作业结果、收敛状态、验证状态和证据引用。",
            blocks);
    }

    private static ReportDataRow CreateJobResultRow(
        ReportJobEvidence job,
        IReadOnlyDictionary<string, int> stageOrders)
    {
        List<ReportEvidenceReference> references =
            new List<ReportEvidenceReference>
            {
                ReportSectionProviderHelpers.JobReference(job.JobId)
            };

        if (job.Result != null)
        {
            references.Add(
                ReportSectionProviderHelpers.ResultReference(job.JobId));
        }

        if (job.Validation != null)
        {
            references.Add(
                ReportSectionProviderHelpers.ValidationReference(job.JobId));
        }

        if (job.ParameterAudit != null)
        {
            references.Add(
                ReportSectionProviderHelpers.ParameterAuditReference(
                    job.JobId));
        }

        string[] cells =
        {
            ReportSectionProviderHelpers.StageOrder(
                    job.StageId,
                    stageOrders)
                .ToString(CultureInfo.InvariantCulture),
            job.StageId,
            job.JobId,
            job.AttemptNumber.ToString(CultureInfo.InvariantCulture),
            job.Job?.State.ToString() ?? "Missing",
            job.Job?.Spec?.Program ?? string.Empty,
            job.Job?.Spec?.Method ?? string.Empty,
            job.Job?.Spec?.Basis ?? string.Empty,
            ReportSectionProviderHelpers.FormatNumber(job.Result?.Energy),
            job.Result?.EnergyUnit ?? string.Empty,
            ReportSectionProviderHelpers.FormatBool(
                job.Result?.NormalTermination),
            ReportSectionProviderHelpers.FormatBool(
                job.Result?.ScfConverged),
            ReportSectionProviderHelpers.FormatInt(
                job.Result?.ScfIterations),
            job.Validation?.Status.ToString() ?? "Missing"
        };

        if (job.Result == null)
        {
            ReportDataRow row = ReportSectionProviderHelpers.Row(cells);
            row.EvidenceReferences = references;
            return row;
        }

        return ReportSectionProviderHelpers.ScientificRow(
            references,
            cells);
    }
}