using System.Globalization;
using ChemSculptor.Anomaly.Models;
using ChemSculptor.Compute;

namespace ChemSculptor.Reporting.Domains;

internal sealed class StabilityReportSectionProvider
    : IReportDomainSectionProvider
{
    public string Id => ReportDomainSectionIds.Stability;

    public string Title => "波函数稳定性";

    public int Order => 2200;

    public bool AppliesTo(
        ReportEvidenceSnapshot snapshot,
        ReportDomainEvidenceSet evidence)
    {
        return evidence.StabilityChecks.Count > 0
            || snapshot.Stages.Any(stage =>
                stage.StageId.Contains(
                    "stability",
                    StringComparison.OrdinalIgnoreCase)
                || stage.StageType.Contains(
                    "stability",
                    StringComparison.OrdinalIgnoreCase));
    }

    public ReportSection Build(
        ReportEvidenceSnapshot snapshot,
        ReportDomainEvidenceSet evidence)
    {
        List<ReportContentBlock> blocks = new List<ReportContentBlock>();

        if (evidence.StabilityChecks.Count > 0)
        {
            List<ReportStabilityEvidence> checks = evidence.StabilityChecks
                .OrderBy(item => item.JobId, StringComparer.Ordinal)
                .ThenBy(item => item.StageId, StringComparer.Ordinal)
                .ToList();

            blocks.Add(DomainReportProviderHelpers.Table(
                "domain-stability.summary",
                "稳定性摘要",
                new[]
                {
                    "JobId",
                    "阶段",
                    "状态",
                    "不稳定类型",
                    "当前多重度",
                    "目标多重度",
                    "研究目标",
                    "输出文件",
                    "摘要"
                },
                checks.Select(item => DomainReportProviderHelpers.ScientificRow(
                    References(item.JobId, item.StageId),
                    item.JobId,
                    item.StageId,
                    item.Result.Status.ToString(),
                    item.Result.InstabilityKind,
                    item.Result.CurrentMultiplicity.ToString(
                        CultureInfo.InvariantCulture),
                    item.Result.TargetMultiplicity?.ToString(
                        CultureInfo.InvariantCulture) ?? string.Empty,
                    item.Result.ElectronicStateObjective.ToString(),
                    DomainReportProviderHelpers.DisplayFileName(
                        item.Result.OutputFilePath),
                    item.Result.Summary))));

            List<ReportDataRow> eigenRows = checks
                .SelectMany(item => item.Result.Eigenvectors
                    .OrderBy(eigenvector => eigenvector.Index)
                    .Select(eigenvector =>
                        DomainReportProviderHelpers.ScientificRow(
                            References(item.JobId, item.StageId),
                            item.JobId,
                            eigenvector.Index.ToString(
                                CultureInfo.InvariantCulture),
                            eigenvector.StateName,
                            eigenvector.Multiplicity.ToString(
                                CultureInfo.InvariantCulture),
                            eigenvector.Eigenvalue.ToString(
                                "G10",
                                CultureInfo.InvariantCulture),
                            eigenvector.SpinSquared.ToString(
                                "G10",
                                CultureInfo.InvariantCulture),
                            eigenvector.Transitions.Count.ToString(
                                CultureInfo.InvariantCulture))))
                .ToList();

            if (eigenRows.Count > 0)
            {
                blocks.Add(DomainReportProviderHelpers.Table(
                    "domain-stability.eigenvectors",
                    "稳定性本征向量",
                    new[]
                    {
                        "JobId",
                        "序号",
                        "电子态",
                        "多重度",
                        "本征值",
                        "S²",
                        "跃迁数"
                    },
                    eigenRows));
            }

            List<ReportDataRow> transitionRows = checks
                .SelectMany(item => item.Result.Eigenvectors
                    .OrderBy(eigenvector => eigenvector.Index)
                    .SelectMany(eigenvector => eigenvector.Transitions
                        .OrderBy(transition => transition.FromOrbital)
                        .ThenBy(transition => transition.ToOrbital)
                        .Select(transition =>
                            DomainReportProviderHelpers.ScientificRow(
                                References(item.JobId, item.StageId),
                                item.JobId,
                                eigenvector.Index.ToString(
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
                    "domain-stability.transitions",
                    "稳定性跃迁分量",
                    new[] { "JobId", "本征向量", "起始轨道", "目标轨道", "系数" },
                    transitionRows));
            }
        }
        else
        {
            List<DomainStageRow> stages = snapshot.Stages
                .Where(stage => stage.StageId.Contains(
                        "stability",
                        StringComparison.OrdinalIgnoreCase)
                    || stage.StageType.Contains(
                        "stability",
                        StringComparison.OrdinalIgnoreCase))
                .OrderBy(stage => stage.Order)
                .Select(stage => new DomainStageRow
                {
                    Stage = stage
                })
                .ToList();

            blocks.Add(DomainReportProviderHelpers.Table(
                "domain-stability.stages",
                "稳定性阶段",
                new[] { "阶段", "类型", "状态", "开始", "结束", "跳过原因" },
                stages.Select(item => DomainReportProviderHelpers.Row(
                    item.Stage.StageId,
                    item.Stage.StageType,
                    item.Stage.Status.ToString(),
                    DomainReportProviderHelpers.FormatDate(
                        item.Stage.StartedAt),
                    DomainReportProviderHelpers.FormatDate(
                        item.Stage.CompletedAt),
                    item.Stage.SkippedReason))));
        }

        if (blocks.Count == 0)
        {
            blocks.Add(DomainReportProviderHelpers.MissingData(
                "domain-stability.missing",
                "稳定性结果",
                "没有找到波函数稳定性检查证据。"));
        }

        return DomainReportProviderHelpers.CreateSection(
            Id,
            Title,
            Order,
            "展示波函数稳定性状态、不稳定类型和本征向量证据。",
            blocks);
    }

    private static IReadOnlyList<ReportEvidenceReference> References(
        string jobId,
        string stageId)
    {
        List<ReportEvidenceReference> references =
            new List<ReportEvidenceReference>
            {
                DomainReportProviderHelpers.StabilityReference(jobId)
            };
        if (!string.IsNullOrWhiteSpace(jobId))
        {
            references.Add(DomainReportProviderHelpers.JobReference(jobId));
        }

        if (!string.IsNullOrWhiteSpace(stageId))
        {
            references.Add(DomainReportProviderHelpers.Evidence(
                "stage:" + stageId,
                "WorkflowStage",
                stageId));
        }

        return references;
    }

    private sealed class DomainStageRow
    {
        public CalculationWorkflowStageEvidence Stage { get; set; } =
            new CalculationWorkflowStageEvidence();
    }
}