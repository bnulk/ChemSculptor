using System.Globalization;
using ChemSculptor.Compute;
using ChemSculptor.ScientificData.Models;

namespace ChemSculptor.Reporting.Domains;

internal sealed class OptimizationReportSectionProvider
    : IReportDomainSectionProvider
{
    public string Id => ReportDomainSectionIds.Optimization;

    public string Title => "几何优化";

    public int Order => 2100;

    public bool AppliesTo(
        ReportEvidenceSnapshot snapshot,
        ReportDomainEvidenceSet evidence)
    {
        return evidence.Optimizations.Count > 0
            || snapshot.Jobs.Any(job =>
                job.Job?.Spec?.TaskType == CalculationTaskType.Optimization
                || job.Job?.Spec?.TaskType
                    == CalculationTaskType.OptimizationFrequency)
            || snapshot.ScientificResult?.Metadata.ContainsKey("finalEnergy")
                == true;
    }

    public ReportSection Build(
        ReportEvidenceSnapshot snapshot,
        ReportDomainEvidenceSet evidence)
    {
        List<ReportContentBlock> blocks = new List<ReportContentBlock>();

        if (evidence.Optimizations.Count > 0)
        {
            AddOptimizationEvidence(blocks, evidence.Optimizations);
        }
        else
        {
            AddOptimizationFallback(blocks, snapshot);
        }

        if (blocks.Count == 0)
        {
            blocks.Add(DomainReportProviderHelpers.MissingData(
                "domain-optimization.missing",
                "优化结果",
                "没有找到优化能量、收敛指标或最终几何。"));
        }

        return DomainReportProviderHelpers.CreateSection(
            Id,
            Title,
            Order,
            "展示优化能量、收敛指标、最终几何和优化作业证据。",
            blocks);
    }

    private static void AddOptimizationEvidence(
        List<ReportContentBlock> blocks,
        List<OptimizationResult> optimizations)
    {
        List<ReportDataRow> summaryRows = optimizations
            .OrderBy(item => item.JobId, StringComparer.Ordinal)
            .Select(item => DomainReportProviderHelpers.ScientificRow(
                References(item.JobId),
                item.JobId,
                item.Program,
                item.Method,
                item.Basis,
                item.Charge.ToString(CultureInfo.InvariantCulture),
                item.Multiplicity.ToString(CultureInfo.InvariantCulture),
                DomainReportProviderHelpers.FormatBool(item.NormalTermination),
                DomainReportProviderHelpers.FormatBool(
                    item.OptimizationConverged),
                item.StepCount.ToString(CultureInfo.InvariantCulture),
                DomainReportProviderHelpers.FormatNumber(item.FinalEnergy),
                item.EnergyUnit,
                item.FailureKind.ToString()))
            .ToList();

        blocks.Add(DomainReportProviderHelpers.Table(
            "domain-optimization.summary",
            "优化摘要",
            new[]
            {
                "JobId",
                "程序",
                "方法",
                "基组",
                "电荷",
                "多重度",
                "正常结束",
                "优化收敛",
                "步数",
                "最终能量",
                "单位",
                "失败类别"
            },
            summaryRows));

        List<ReportDataRow> convergenceRows = new List<ReportDataRow>();
        foreach (OptimizationResult result in optimizations
            .OrderBy(item => item.JobId, StringComparer.Ordinal))
        {
            OptimizationConvergence? convergence = result.FinalConvergence;
            if (convergence == null)
            {
                continue;
            }

            AddConvergenceRow(
                convergenceRows,
                result.JobId,
                "最大力",
                convergence.MaximumForce,
                convergence.MaximumForceThreshold,
                convergence.MaximumForceConverged);
            AddConvergenceRow(
                convergenceRows,
                result.JobId,
                "均方根力",
                convergence.RmsForce,
                convergence.RmsForceThreshold,
                convergence.RmsForceConverged);
            AddConvergenceRow(
                convergenceRows,
                result.JobId,
                "最大位移",
                convergence.MaximumDisplacement,
                convergence.MaximumDisplacementThreshold,
                convergence.MaximumDisplacementConverged);
            AddConvergenceRow(
                convergenceRows,
                result.JobId,
                "均方根位移",
                convergence.RmsDisplacement,
                convergence.RmsDisplacementThreshold,
                convergence.RmsDisplacementConverged);
        }

        if (convergenceRows.Count > 0)
        {
            blocks.Add(DomainReportProviderHelpers.Table(
                "domain-optimization.convergence",
                "最终收敛指标",
                new[] { "JobId", "指标", "值", "阈值", "达标" },
                convergenceRows));
        }

        List<ReportDataRow> geometryRows = optimizations
            .OrderBy(item => item.JobId, StringComparer.Ordinal)
            .SelectMany(result => result.FinalGeometry.Atoms
                .OrderBy(atom => atom.Index)
                .Select(atom => DomainReportProviderHelpers.ScientificRow(
                    References(result.JobId),
                    result.JobId,
                    atom.Index.ToString(CultureInfo.InvariantCulture),
                    atom.Element,
                    atom.X.ToString("F8", CultureInfo.InvariantCulture),
                    atom.Y.ToString("F8", CultureInfo.InvariantCulture),
                    atom.Z.ToString("F8", CultureInfo.InvariantCulture))))
            .ToList();

        if (geometryRows.Count > 0)
        {
            blocks.Add(DomainReportProviderHelpers.Table(
                "domain-optimization.final-geometry",
                "最终几何",
                new[] { "JobId", "原子", "元素", "X", "Y", "Z" },
                geometryRows));
        }
    }

    private static void AddConvergenceRow(
        List<ReportDataRow> rows,
        string jobId,
        string name,
        double? value,
        double? threshold,
        bool? converged)
    {
        rows.Add(DomainReportProviderHelpers.ScientificRow(
            References(jobId),
            jobId,
            name,
            DomainReportProviderHelpers.FormatNumber(value),
            DomainReportProviderHelpers.FormatNumber(threshold),
            DomainReportProviderHelpers.FormatBool(converged)));
    }

    private static void AddOptimizationFallback(
        List<ReportContentBlock> blocks,
        ReportEvidenceSnapshot snapshot)
    {
        ScientificResult? result = snapshot.ScientificResult;
        if (result == null)
        {
            return;
        }

        string jobId = GetMetadata(result, "jobId");
        List<KeyValuePair<string, string>> values =
            new List<KeyValuePair<string, string>>
            {
                Pair("JobId", jobId),
                Pair("程序", GetMetadata(result, "program")),
                Pair("方法", GetMetadata(result, "method")),
                Pair("基组", GetMetadata(result, "basis")),
                Pair("步数", GetMetadata(result, "stepCount")),
                Pair("最终能量", GetMetadata(result, "finalEnergy"))
            };

        ReportContentBlock summary = DomainReportProviderHelpers.KeyValueGrid(
            "domain-optimization.fallback-summary",
            "优化摘要",
            values);
        summary.EvidenceReferences.Add(
            DomainReportProviderHelpers.Evidence(
                "scientific-result:" + result.Id,
                "ScientificResult",
                result.Id));
        blocks.Add(summary);

        blocks.Add(DomainReportProviderHelpers.MissingData(
            "domain-optimization.fallback-convergence",
            "收敛指标",
            "当前科学成果只保存了优化摘要，没有保存逐项收敛指标。"));

        CalculationPoint? point = result.PointSet.Points
            .OrderBy(item => item.Id, StringComparer.Ordinal)
            .FirstOrDefault(item => item.Geometry.Atoms.Count > 0);
        if (point == null)
        {
            return;
        }

        List<ReportDataRow> rows = point.Geometry.Atoms
            .OrderBy(atom => atom.Index)
            .Select(atom => DomainReportProviderHelpers.ScientificRow(
                new[]
                {
                    DomainReportProviderHelpers.Evidence(
                        "point:" + point.Id,
                        "ScientificPoint",
                        point.Id)
                },
                point.Id,
                atom.Index.ToString(CultureInfo.InvariantCulture),
                atom.Element,
                atom.X.ToString("F8", CultureInfo.InvariantCulture),
                atom.Y.ToString("F8", CultureInfo.InvariantCulture),
                atom.Z.ToString("F8", CultureInfo.InvariantCulture)))
            .ToList();

        blocks.Add(DomainReportProviderHelpers.Table(
            "domain-optimization.fallback-geometry",
            "最终几何",
            new[] { "PointId", "原子", "元素", "X", "Y", "Z" },
            rows));
    }

    private static IReadOnlyList<ReportEvidenceReference> References(
        string jobId)
    {
        return new[]
        {
            DomainReportProviderHelpers.JobReference(jobId),
            DomainReportProviderHelpers.OptimizationReference(jobId)
        };
    }

    private static KeyValuePair<string, string> Pair(
        string key,
        string? value)
    {
        return new KeyValuePair<string, string>(
            key,
            value ?? string.Empty);
    }

    private static string GetMetadata(
        ScientificResult result,
        string key)
    {
        return result.Metadata.TryGetValue(key, out string? value)
            ? value ?? string.Empty
            : string.Empty;
    }
}