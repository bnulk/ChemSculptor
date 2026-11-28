using ChemSculptor.Anomaly.Models;
using ChemSculptor.Compute;

namespace ChemSculptor.Reporting.Domains;

/// <summary>
/// 领域报告使用的持久化或已冻结结果集合。
/// 通用报告层不引用这些类型；只有领域章节提供者消费它们。
/// </summary>
public sealed class ReportDomainEvidenceSet
{
    /// <summary>所属根工作流标识。</summary>
    public string RootWorkflowId { get; set; } = string.Empty;

    /// <summary>几何优化结果。</summary>
    public List<OptimizationResult> Optimizations { get; } =
        new List<OptimizationResult>();

    /// <summary>波函数稳定性检查结果。</summary>
    public List<ReportStabilityEvidence> StabilityChecks { get; } =
        new List<ReportStabilityEvidence>();

    /// <summary>振动分析结果。</summary>
    public List<FrequencyAnalysisResult> Frequencies { get; } =
        new List<FrequencyAnalysisResult>();

    /// <summary>TDDFT 结果。</summary>
    public List<TddftCalculationResult> TddftResults { get; } =
        new List<TddftCalculationResult>();

    /// <summary>吸收光谱工作流结果。</summary>
    public List<AbsorptionSpectrumSubmissionResult> AbsorptionSpectra { get; } =
        new List<AbsorptionSpectrumSubmissionResult>();

    /// <summary>NTO 工作流结果。</summary>
    public List<NtoWorkflowResult> NtoResults { get; } =
        new List<NtoWorkflowResult>();

    /// <summary>NTO 权重证据；当前 NTO 输出解析器尚未填充时可以为空。</summary>
    public List<NtoWeightEvidence> NtoWeights { get; } =
        new List<NtoWeightEvidence>();
}

/// <summary>带作业和阶段归属的波函数稳定性结果。</summary>
public sealed class ReportStabilityEvidence
{
    /// <summary>稳定性检查作业标识。</summary>
    public string JobId { get; set; } = string.Empty;

    /// <summary>稳定性检查阶段标识。</summary>
    public string StageId { get; set; } = string.Empty;

    /// <summary>稳定性检查结果。</summary>
    public WavefunctionStabilityResult Result { get; set; } =
        new WavefunctionStabilityResult();
}

/// <summary>NTO 权重证据。</summary>
public sealed class NtoWeightEvidence
{
    /// <summary>对应的 NTO 状态标识。</summary>
    public string StateId { get; set; } = string.Empty;

    /// <summary>对应的激发态序号。</summary>
    public int StateIndex { get; set; }

    /// <summary>权重值。</summary>
    public double Weight { get; set; }

    /// <summary>权重来源标识。</summary>
    public string SourceId { get; set; } = string.Empty;

    /// <summary>可选的权重说明。</summary>
    public string Note { get; set; } = string.Empty;
}