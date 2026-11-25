using ChemSculptor.InputProcessor.GeometryIntake;

namespace ChemSculptor.Compute;

/// <summary>
/// 量子化学程序适配器。
/// 只负责输入生成、命令构建和输出解析。
/// </summary>
public interface IQuantumProgramAdapter
{
    /// <summary>程序名称。</summary>
    string ProgramName { get; }

    /// <summary>判断该适配器是否能处理指定计算方案。</summary>
    bool CanRun(CalculationSpec spec);

    /// <summary>生成程序输入文件。</summary>
    Task WriteInputAsync(
        CalculationSpec spec,
        CanonicalGeometry geometry,
        string outputPath,
        CancellationToken cancellationToken = default);

    /// <summary>获取当前程序使用的输入文件名称。</summary>
    string GetInputFileName(string jobId);

    /// <summary>
    /// 根据运行上下文获取当前程序允许下载的产物规则。
    /// 规则数量、匹配方式和用途由适配器根据实际运行状态决定。
    /// </summary>
    IReadOnlyList<CalculationArtifactPattern> GetArtifactPatterns(
        CalculationArtifactDiscoveryContext context);

    /// <summary>获取规范参数到程序关键词的翻译记录。</summary>
    IReadOnlyList<ProgramParameterTranslation>
        GetParameterTranslations(CalculationSpec spec);

    /// <summary>
    /// 计算正常结束后执行程序专用后处理。
    /// 通用工作流只调用该入口，不包含程序专用规则。
    /// </summary>
    Task PostProcessAsync(
        CalculationJob job,
        CancellationToken cancellationToken = default);

    /// <summary>构建执行上下文。</summary>
    CalculationExecutionContext BuildExecutionContext(
        CalculationJob job,
        CalculationSpec spec);

    /// <summary>解析程序输出文件。</summary>
    Task<CalculationResult> ParseOutputAsync(
        string outputPath,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// 把通用处理方案翻译为当前计算程序可以执行的方案。
    /// Agent 只生成通用方案，程序模块负责解释为自身的关键词和动作。
    /// </summary>
    Task<ProgramProcessingPlan> TranslateProcessingPlanAsync(
        CalculationJob job,
        CalculationProcessingPlan processingPlan,
        CancellationToken cancellationToken = default);
}

/// <summary>计算程序可选的 NTO 能力。</summary>
public interface INtoProgram
{
    /// <summary>根据源 TDDFT 输入生成 NTO 输入。</summary>
    Task WriteNtoInputAsync(
        NtoInputWriteRequest request,
        CancellationToken cancellationToken = default);

    /// <summary>解析 NTO 输出。</summary>
    Task<NtoTransitionResult> ParseNtoOutputAsync(
        string outputPath,
        NtoSelectedState selectedState,
        CancellationToken cancellationToken = default);
}

/// <summary>
/// 执行后端。
/// 负责本机进程或远程集群的提交、查询、取回和取消。
/// </summary>
public interface IComputeBackend
{
    /// <summary>后端名称。</summary>
    string Name { get; }

    /// <summary>提交作业。</summary>
    Task<string> SubmitAsync(
        CalculationJob job,
        CalculationExecutionContext context,
        CancellationToken cancellationToken = default);

    /// <summary>查询作业状态。</summary>
    Task<CalculationJobState> GetStatusAsync(
        CalculationJob job,
        CancellationToken cancellationToken = default);

    /// <summary>取消作业。</summary>
    Task CancelAsync(
        CalculationJob job,
        CancellationToken cancellationToken = default);
}

/// <summary>
/// 计算队列接口。
/// 当前阶段预留，不实现实际队列。
/// </summary>
public interface ICalculationQueue
{
    /// <summary>当前队列中的作业数量。</summary>
    int Count { get; }

    /// <summary>把作业加入队列。</summary>
    Task EnqueueAsync(
        CalculationJob job,
        CancellationToken cancellationToken = default);

    /// <summary>从队列取出一个作业。</summary>
    Task<CalculationJob?> DequeueAsync(CancellationToken cancellationToken = default);
}

/// <summary>
/// 计算调度器。
/// 负责并发控制和作业调度。
/// </summary>
public interface ICalculationScheduler
{
    /// <summary>最大并发数。</summary>
    int MaxConcurrency { get; }

    /// <summary>调度一个计算作业。</summary>
    Task ScheduleAsync(
        CalculationJob job,
        CancellationToken cancellationToken = default);

    /// <summary>查询作业状态。</summary>
    Task<CalculationJobState> GetStatusAsync(
        string jobId,
        CancellationToken cancellationToken = default);

    /// <summary>取消作业。</summary>
    Task CancelAsync(
        string jobId,
        CancellationToken cancellationToken = default);
}

/// <summary>
/// 计算工作区管理接口。
/// </summary>
public interface ICalculationWorkspace
{
    /// <summary>确保几何资产目录存在。</summary>
    Task EnsureGeometryWorkspaceAsync(
        string geometryId,
        CancellationToken cancellationToken = default);

    /// <summary>确保计算作业目录存在。</summary>
    Task EnsureJobWorkspaceAsync(
        string jobId,
        CancellationToken cancellationToken = default);

    /// <summary>获取全部计算作业目录的父目录。</summary>
    string GetJobsDirectory();

    /// <summary>确保根工作流证据目录存在。</summary>
    Task EnsureWorkflowRunWorkspaceAsync(
        string rootWorkflowId,
        CancellationToken cancellationToken = default);

    /// <summary>获取几何资产目录。</summary>
    string GetGeometryDirectory(string geometryId);

    /// <summary>获取作业目录。</summary>
    string GetJobDirectory(string jobId);

    /// <summary>获取输入目录。</summary>
    string GetInputDirectory(string jobId);

    /// <summary>获取运行目录。</summary>
    string GetRunDirectory(string jobId);

    /// <summary>获取结果目录。</summary>
    string GetResultDirectory(string jobId);

    /// <summary>获取根工作流证据目录。</summary>
    string GetWorkflowRunDirectory(string rootWorkflowId);

    /// <summary>获取根工作流证据账本路径。</summary>
    string GetWorkflowRunLedgerPath(string rootWorkflowId);

    /// <summary>获取根工作流全过程产物发现快照路径。</summary>
    string GetWorkflowRunArtifactDiscoveryPath(string rootWorkflowId);

    /// <summary>获取根工作流服务端已验证文件清单路径。</summary>
    string GetWorkflowRunArtifactManifestPath(string rootWorkflowId);

    /// <summary>获取程序输出文件路径。</summary>
    string GetJobOutputPath(string jobId);

    /// <summary>获取作业清单文件路径。</summary>
    string GetJobManifestPath(string jobId);

    /// <summary>获取参数审计文件路径。</summary>
    string GetJobParametersPath(string jobId);

    /// <summary>获取规范化结果文件路径。</summary>
    string GetJobResultPath(string jobId);

    /// <summary>获取通用处理方案文件路径。</summary>
    string GetJobProcessingPlanPath(string jobId);

    /// <summary>获取程序专用处理方案文件路径。</summary>
    string GetJobProgramProcessingPlanPath(string jobId);

    /// <summary>获取结果验证报告文件路径。</summary>
    string GetJobValidationPath(string jobId);
}

/// <summary>
/// 计算作业与结果仓储接口。
/// </summary>
public interface ICalculationRepository
{
    /// <summary>保存作业。</summary>
    Task SaveJobAsync(
        CalculationJob job,
        CancellationToken cancellationToken = default);

    /// <summary>读取作业。</summary>
    Task<CalculationJob?> GetJobAsync(
        string jobId,
        CancellationToken cancellationToken = default);

    /// <summary>保存结果。</summary>
    Task SaveResultAsync(
        CalculationResult result,
        CancellationToken cancellationToken = default);

    /// <summary>读取结果。</summary>
    Task<CalculationResult?> GetResultAsync(
        string jobId,
        CancellationToken cancellationToken = default);

    /// <summary>保存通用处理方案。</summary>
    Task SaveProcessingPlanAsync(
        CalculationProcessingPlan plan,
        CancellationToken cancellationToken = default);

    /// <summary>保存程序专用处理方案。</summary>
    Task SaveProgramProcessingPlanAsync(
        ProgramProcessingPlan plan,
        CancellationToken cancellationToken = default);

    /// <summary>保存结果验证报告。</summary>
    Task SaveValidationAsync(
        CalculationValidationReport report,
        string jobId,
        CancellationToken cancellationToken = default);

    /// <summary>读取结果验证报告。</summary>
    Task<CalculationValidationReport?> GetValidationAsync(
        string jobId,
        CancellationToken cancellationToken = default);

    /// <summary>保存参数审计。</summary>
    Task SaveParameterAuditAsync(
        CalculationParameterAudit audit,
        CancellationToken cancellationToken = default);

    /// <summary>读取参数审计。</summary>
    Task<CalculationParameterAudit?> GetParameterAuditAsync(
        string jobId,
        CancellationToken cancellationToken = default);

}

/// <summary>
/// 根工作流作业清单查询接口。
/// 以账本为索引读取全部作业尝试，并审计清单缺失、孤立目录和阶段引用。
/// </summary>
public interface ICalculationWorkflowInventoryRepository
{
    /// <summary>按根工作流枚举和筛选全部作业。</summary>
    Task<CalculationWorkflowJobInventory> QueryAsync(
        CalculationWorkflowJobInventoryQuery query,
        CancellationToken cancellationToken = default);
}

/// <summary>
/// 根工作流因果关系图构建接口。
/// 只读取账本和作业清单，不读取计算文件，不按时间戳推断因果。
/// </summary>
public interface ICalculationWorkflowCausalityRepository
{
    /// <summary>按根工作流构建并持久化因果关系图快照。</summary>
    Task<CalculationWorkflowCausalityGraph> BuildAsync(
        string rootWorkflowId,
        CancellationToken cancellationToken = default);

    /// <summary>读取最近一次因果关系图；不存在时返回 null。</summary>
    Task<CalculationWorkflowCausalityGraph?> GetAsync(
        string rootWorkflowId,
        CancellationToken cancellationToken = default);
}

/// <summary>
/// 根工作流全过程产物发现接口。
/// 只枚举持久化候选文件及其状态，不复制文件，也不计算摘要。
/// </summary>
public interface ICalculationWorkflowArtifactDiscoveryRepository
{
    /// <summary>按根工作流建立并保存产物发现快照。</summary>
    Task<CalculationWorkflowArtifactDiscoverySnapshot> DiscoverAsync(
        string rootWorkflowId,
        CancellationToken cancellationToken = default);

    /// <summary>读取最近一次产物发现快照；不存在时返回 null。</summary>
    Task<CalculationWorkflowArtifactDiscoverySnapshot?> GetAsync(
        string rootWorkflowId,
        CancellationToken cancellationToken = default);
}

/// <summary>
/// 根工作流服务端已验证文件清单接口。
/// 负责读取产物发现快照、重新读取文件并计算稳定 SHA-256；不复制文件。
/// </summary>
public interface ICalculationWorkflowArtifactManifestRepository
{
    /// <summary>根据最近一次产物发现快照建立并保存服务端已验证清单。</summary>
    Task<CalculationWorkflowArtifactManifest> BuildAsync(
        string rootWorkflowId,
        CancellationToken cancellationToken = default);

    /// <summary>读取最近一次服务端已验证清单；不存在时返回 null。</summary>
    Task<CalculationWorkflowArtifactManifest?> GetAsync(
        string rootWorkflowId,
        CancellationToken cancellationToken = default);

    /// <summary>复核清单、服务器文件和可选的已有包根目录。</summary>
    Task<CalculationWorkflowArtifactManifestVerification> VerifyAsync(
        string rootWorkflowId,
        string? packageRootDirectory = null,
        CancellationToken cancellationToken = default);
}

/// <summary>
/// 根工作流证据账本仓储。
/// 提供按 RootWorkflowId 读取、保存、登记阶段和附加作业的原子操作。
/// </summary>
public interface ICalculationWorkflowEvidenceLedgerRepository
{
    /// <summary>读取账本；不存在时返回 null。</summary>
    Task<CalculationWorkflowEvidenceLedger?> GetAsync(
        string rootWorkflowId,
        CancellationToken cancellationToken = default);

    /// <summary>保存完整账本。</summary>
    Task SaveAsync(
        CalculationWorkflowEvidenceLedger ledger,
        CancellationToken cancellationToken = default);

    /// <summary>登记或更新一个阶段。</summary>
    Task<CalculationWorkflowStageEvidence> EnsureStageAsync(
        string rootWorkflowId,
        CalculationWorkflowStageEvidence stage,
        CancellationToken cancellationToken = default);

    /// <summary>把作业尝试登记到指定阶段。</summary>
    Task AttachJobAsync(
        string rootWorkflowId,
        string stageId,
        CalculationJob job,
        CancellationToken cancellationToken = default);
}

/// <summary>
/// 计算参数校验器。
/// </summary>
public interface ICalculationParameterValidator
{
    /// <summary>校验计算方案。</summary>
    Task<CalculationValidationReport> ValidateAsync(
        CalculationSpec spec,
        CancellationToken cancellationToken = default);
}

/// <summary>
/// 科学风险评估器。
/// </summary>
public interface IScientificRiskEvaluator
{
    /// <summary>评估计算方案的科学风险。</summary>
    Task<RiskAssessment> EvaluateAsync(
        CalculationSpec spec,
        CancellationToken cancellationToken = default);
}

/// <summary>
/// 人工审批服务。
/// 预留参数确认、风险确认和恢复审批。
/// </summary>
public interface IApprovalService
{
    /// <summary>创建审批问题。</summary>
    Task<CalculationQuestion> RequestApprovalAsync(
        CalculationJob job,
        RiskAssessment riskAssessment,
        CancellationToken cancellationToken = default);

    /// <summary>提交审批决定。</summary>
    Task SubmitDecisionAsync(
        ApprovalDecision decision,
        CancellationToken cancellationToken = default);
}

/// <summary>
/// 计算计划器。
/// 负责把用户请求转换为计算方案和待确认问题。
/// </summary>
public interface ICalculationPlanner
{
    /// <summary>生成计算计划。</summary>
    Task<CalculationPlan> PlanAsync(
        CalculationRequest request,
        CancellationToken cancellationToken = default);
}

/// <summary>
/// 单点计算服务。
/// 负责串联计算作业的创建、执行、解析和结果查询。
/// </summary>
public interface ISinglePointCalculationService
{
    /// <summary>提交单点计算。</summary>
    Task<SinglePointCalculationSubmissionResult> SubmitAsync(
        CalculationRequest request,
        CancellationToken cancellationToken = default);

    /// <summary>查询计算作业。</summary>
    Task<CalculationJob?> GetJobAsync(
        string jobId,
        CancellationToken cancellationToken = default);

    /// <summary>查询计算结果。</summary>
    Task<CalculationResult?> GetResultAsync(
        string jobId,
        CancellationToken cancellationToken = default);

    /// <summary>查询结果验证报告。</summary>
    Task<CalculationValidationReport?> GetValidationAsync(
        string jobId,
        CancellationToken cancellationToken = default);

    /// <summary>取消计算作业。</summary>
    Task<bool> CancelAsync(
        string jobId,
        CancellationToken cancellationToken = default);

}

/// <summary>
/// 几何优化计算服务。
/// 负责串联优化作业的创建、执行、解析和结果查询。
/// </summary>
public interface IOptimizationCalculationService
{
    /// <summary>提交几何优化。</summary>
    Task<OptimizationSubmissionResult> SubmitAsync(
        OptimizationRequest request,
        CancellationToken cancellationToken = default);

    /// <summary>查询计算作业。</summary>
    Task<CalculationJob?> GetJobAsync(
        string jobId,
        CancellationToken cancellationToken = default);

    /// <summary>查询几何优化结果。</summary>
    Task<OptimizationResult?> GetResultAsync(
        string jobId,
        CancellationToken cancellationToken = default);

    /// <summary>查询结果验证报告。</summary>
    Task<CalculationValidationReport?> GetValidationAsync(
        string jobId,
        CancellationToken cancellationToken = default);

    /// <summary>取消计算作业。</summary>
    Task<bool> CancelAsync(
        string jobId,
        CancellationToken cancellationToken = default);
}

/// <summary>联合优化频率计算服务。</summary>
public interface IOptimizationFrequencyCalculationService
{
    /// <summary>提交一次联合优化频率计算。</summary>
    Task<OptimizationFrequencySubmissionResult> SubmitAsync(
        OptimizationFrequencyRequest request,
        CancellationToken cancellationToken = default);

    /// <summary>查询计算作业。</summary>
    Task<CalculationJob?> GetJobAsync(
        string jobId,
        CancellationToken cancellationToken = default);

    /// <summary>查询联合结果。</summary>
    Task<OptimizationFrequencyCalculationSkillResult?>
        GetResultAsync(
            string jobId,
            CancellationToken cancellationToken = default);
}

/// <summary>
/// TDDFT 单点计算服务。
/// 负责创建 TDDFT 作业、执行 TDDFT 单点工作流并查询结果。
/// </summary>
public interface ITddftCalculationService
{
    /// <summary>提交 TDDFT 单点计算。</summary>
    Task<TddftSubmissionResult> SubmitAsync(
        TddftCalculationRequest request,
        CancellationToken cancellationToken = default);

    /// <summary>查询计算作业。</summary>
    Task<CalculationJob?> GetJobAsync(
        string jobId,
        CancellationToken cancellationToken = default);

    /// <summary>查询 TDDFT 计算结果。</summary>
    Task<TddftCalculationResult?> GetResultAsync(
        string jobId,
        CancellationToken cancellationToken = default);
}

/// <summary>
/// 吸收光谱工作流服务。
/// 负责按模式编排几何优化、冻结约束优化和 TDDFT 单点计算。
/// </summary>
public interface IAbsorptionSpectrumWorkflowService
{
    /// <summary>执行吸收光谱工作流。</summary>
    Task<AbsorptionSpectrumSubmissionResult> SubmitAsync(
        AbsorptionSpectrumRequest request,
        CancellationToken cancellationToken = default);
}

/// <summary>NTO 工作流服务。</summary>
public interface INtoWorkflowService
{
    /// <summary>执行 NTO 状态选择和派生作业编排。</summary>
    Task<NtoWorkflowResult> SubmitAsync(
        NtoRequest request,
        CancellationToken cancellationToken = default);
}

/// <summary>吸收光谱科学数据归档接口。</summary>
public interface IAbsorptionSpectrumResultRecorder
{
    /// <summary>保存吸收光谱科学成果。</summary>
    Task<AbsorptionSpectrumArchiveResult> RecordAsync(
        AbsorptionSpectrumArchiveRequest request,
        CancellationToken cancellationToken = default);
}

/// <summary>吸收光谱异常恢复扩展框架。</summary>
public interface IAbsorptionSpectrumRecoveryFramework
{
    /// <summary>根据失败上下文生成恢复计划或返回未实现。</summary>
    Task<AbsorptionSpectrumRecoveryPlan> PlanAsync(
        AbsorptionSpectrumRecoveryContext context,
        CancellationToken cancellationToken = default);
}
