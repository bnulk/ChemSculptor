namespace ChemSculptor.Reporting;

/// <summary>通用报告章节的稳定标识。</summary>
public static class ReportSectionIds
{
    public const string CaseOverview = "case-overview";
    public const string InputIdentification = "input-identification";
    public const string CalculationSettings = "calculation-settings";
    public const string StageResults = "stage-results";
    public const string ExecutionTimeline = "execution-timeline";
    public const string StageDetails = "stage-details";
    public const string JobStatus = "job-status";
    public const string Validation = "validation";
    public const string Anomalies = "anomalies";
    public const string Recovery = "recovery";
    public const string FileIndex = "file-index";
    public const string ReproductionInfo = "reproduction-info";
    public const string KnownLimitations = "known-limitations";

    /// <summary>默认通用章节标识，按报告默认顺序排列。</summary>
    public static IReadOnlyList<string> All { get; } = new[]
    {
        CaseOverview,
        InputIdentification,
        CalculationSettings,
        StageResults,
        ExecutionTimeline,
        StageDetails,
        JobStatus,
        Validation,
        Anomalies,
        Recovery,
        FileIndex,
        ReproductionInfo,
        KnownLimitations
    };
}

/// <summary>通用章节提供者的契约版本。</summary>
public static class ReportSectionProviderVersions
{
    /// <summary>当前通用章节提供者版本。</summary>
    public const string Current = "1.0";
}

/// <summary>
/// 把一个不可变证据快照转换为一个与渲染格式无关的报告章节。
/// 提供者只能读取快照，不得重新访问计算仓储或服务器文件。
/// </summary>
public interface IReportSectionProvider
{
    /// <summary>稳定的章节标识。</summary>
    string Id { get; }

    /// <summary>默认章节标题。</summary>
    string Title { get; }

    /// <summary>章节默认排序值；数值小的在前。</summary>
    int Order { get; }

    /// <summary>从证据快照构建章节。</summary>
    ReportSection Build(ReportEvidenceSnapshot snapshot);
}
/// <summary>创建默认的通用报告章节提供者集合。</summary>
public static class DefaultReportSectionProviders
{
    /// <summary>按默认章节顺序创建全部通用提供者。</summary>
    public static IReadOnlyList<IReportSectionProvider> Create()
    {
        return new IReportSectionProvider[]
        {
            new CaseOverviewReportSectionProvider(),
            new InputIdentificationReportSectionProvider(),
            new CalculationSettingsReportSectionProvider(),
            new StageResultsReportSectionProvider(),
            new ExecutionTimelineReportSectionProvider(),
            new StageDetailsReportSectionProvider(),
            new JobStatusReportSectionProvider(),
            new ValidationReportSectionProvider(),
            new AnomaliesReportSectionProvider(),
            new RecoveryReportSectionProvider(),
            new FileIndexReportSectionProvider(),
            new ReproductionInfoReportSectionProvider(),
            new KnownLimitationsReportSectionProvider()
        };
    }
}