using System.Globalization;
using ChemSculptor.Compute;
using ChemSculptor.ScientificData.Models;

namespace ChemSculptor.Reporting;

internal sealed class CaseOverviewReportSectionProvider
    : IReportSectionProvider
{
    public string Id => ReportSectionIds.CaseOverview;

    public string Title => "案例概况";

    public int Order => 100;

    public ReportSection Build(ReportEvidenceSnapshot snapshot)
    {
        List<ReportContentBlock> blocks = new List<ReportContentBlock>();
        bool hasScientificSummary = !string.IsNullOrWhiteSpace(
            snapshot.ScientificResult?.Summary);
        string summary = hasScientificSummary
            ? snapshot.ScientificResult!.Summary
            : !string.IsNullOrWhiteSpace(snapshot.WorkflowLedger?.Goal)
                ? snapshot.WorkflowLedger!.Goal
                : "报告仅包含已持久化的科学成果和计算过程证据。";

        ReportContentBlock summaryBlock =
            ReportSectionProviderHelpers.Paragraph(
                "case-overview.summary",
                "案例摘要",
                summary);
        if (hasScientificSummary)
        {
            summaryBlock.IsScientificClaim = true;
            summaryBlock.EvidenceReferences.Add(
                ReportSectionProviderHelpers.ScientificResultReference(
                    snapshot.ResultId));
        }
        else
        {
            summaryBlock.EvidenceReferences.Add(
                ReportSectionProviderHelpers.SnapshotReference(snapshot));
        }

        blocks.Add(summaryBlock);

        ReportContentBlock identityBlock =
            ReportSectionProviderHelpers.KeyValueGrid(
            "case-overview.identity",
            "报告身份",
            new[]
            {
                Pair("报告请求", snapshot.RequestId),
                Pair("科学成果", snapshot.ResultId),
                Pair("根工作流", snapshot.RootWorkflowId),
                Pair(
                    "包范围",
                    snapshot.Scope == null
                        ? string.Empty
                        : snapshot.Scope.Kind.ToString()),
                Pair(
                    "科学结论",
                    snapshot.ScientificConclusionStatus.ToString()),
                Pair(
                    "计算历史",
                    snapshot.HasCalculationHistory
                        ? snapshot.CalculationHistoryStatus.ToString()
                        : "Missing"),
                Pair("证据完整性", snapshot.Completeness.ToString()),
                Pair("快照标识", snapshot.SnapshotId),
                Pair(
                    "快照时间",
                    ReportSectionProviderHelpers.FormatDate(
                        snapshot.CreatedAt)),
                Pair("工作流目标", snapshot.WorkflowLedger?.Goal ?? string.Empty),
                Pair("会话", snapshot.WorkflowLedger?.SessionId ?? string.Empty),
                Pair(
                    "科学点数量",
                    (snapshot.ScientificResult?.PointSet?.Points?.Count ?? 0)
                        .ToString(CultureInfo.InvariantCulture)),
                Pair(
                    "作业数量",
                    snapshot.Jobs.Count.ToString(CultureInfo.InvariantCulture)),
                Pair(
                    "文件数量",
                    (snapshot.ArtifactManifest?.Files?.Count ?? 0)
                        .ToString(CultureInfo.InvariantCulture)),
                Pair(
                    "证据问题",
                    snapshot.Issues.Count.ToString(CultureInfo.InvariantCulture))
            });
        identityBlock.EvidenceReferences.Add(
            ReportSectionProviderHelpers.SnapshotReference(snapshot));
        blocks.Add(identityBlock);

        if (snapshot.ScientificResult == null)
        {
            blocks.Add(ReportSectionProviderHelpers.MissingData(
                "case-overview.scientific-result",
                "科学成果",
                "请求的科学成果不存在；本报告只能说明计算历史，不能给出最终科学结论。"));
        }

        return ReportSectionProviderHelpers.CreateSection(
            Id,
            Title,
            Order,
            snapshot.ScientificResult == null
                ? "仅包含计算历史，科学结论不完整。"
                : "汇总报告范围、证据完整性和核心计数。",
            blocks);
    }

    private static KeyValuePair<string, string> Pair(
        string key,
        string? value)
    {
        return new KeyValuePair<string, string>(
            key,
            value ?? string.Empty);
    }
}

internal sealed class InputIdentificationReportSectionProvider
    : IReportSectionProvider
{
    private static readonly HashSet<CalculationWorkflowArtifactRole>
        InputRoles = new HashSet<CalculationWorkflowArtifactRole>
        {
            CalculationWorkflowArtifactRole.JobManifest,
            CalculationWorkflowArtifactRole.SourceInput,
            CalculationWorkflowArtifactRole.GeometryInput,
            CalculationWorkflowArtifactRole.ProgramInput
        };

    public string Id => ReportSectionIds.InputIdentification;

    public string Title => "输入识别";

    public int Order => 200;

    public ReportSection Build(ReportEvidenceSnapshot snapshot)
    {
        List<ReportContentBlock> blocks = new List<ReportContentBlock>();
        List<CalculationPoint> points = snapshot.ScientificResult?
            .PointSet?.Points ?? new List<CalculationPoint>();

        if (points.Count > 0)
        {
            List<ReportDataRow> rows = points
                .OrderBy(point => point.Id, StringComparer.Ordinal)
                .Select(point =>
                {
                    List<ReportEvidenceReference> references =
                        new List<ReportEvidenceReference>
                        {
                            ReportSectionProviderHelpers.PointReference(
                                point.Id)
                        };
                    if (!string.IsNullOrWhiteSpace(
                        point.CalculationJobId))
                    {
                        references.Add(
                            ReportSectionProviderHelpers.JobReference(
                                point.CalculationJobId));
                    }

                    return ReportSectionProviderHelpers.ScientificRow(
                        references,
                        point.Id,
                        point.Name,
                        ReportSectionProviderHelpers.PointKind(point),
                        point.Status.ToString(),
                        point.CalculationJobId,
                        ReportSectionProviderHelpers.AtomCount(point),
                        point.ElectronicState?.Charge.ToString(
                            CultureInfo.InvariantCulture) ?? string.Empty,
                        point.ElectronicState?.Multiplicity.ToString(
                            CultureInfo.InvariantCulture) ?? string.Empty,
                        ReportSectionProviderHelpers.ElectronicState(point),
                        point.Geometry?.CanonicalHash ?? string.Empty);
                })
                .ToList();

            blocks.Add(ReportSectionProviderHelpers.Table(
                "input-identification.points",
                "科学点输入",
                new[]
                {
                    "PointId",
                    "名称",
                    "类型",
                    "状态",
                    "来源作业",
                    "原子数",
                    "电荷",
                    "多重度",
                    "电子态",
                    "几何摘要"
                },
                rows));
        }

        List<CalculationWorkflowArtifactManifestEntry> inputFiles =
            ReportSectionProviderHelpers.ManifestFiles(snapshot)
                .Where(file => InputRoles.Contains(file.Role))
                .OrderBy(file => file.StageOrder)
                .ThenBy(file => file.CalculationJobId, StringComparer.Ordinal)
                .ThenBy(file => file.AttemptNumber)
                .ThenBy(file => file.LogicalPath, StringComparer.Ordinal)
                .ThenBy(file => file.ArtifactId, StringComparer.Ordinal)
                .ToList();

        if (inputFiles.Count > 0)
        {
            blocks.Add(ReportSectionProviderHelpers.Table(
                "input-identification.files",
                "输入文件证据",
                new[]
                {
                    "ArtifactId",
                    "阶段",
                    "作业",
                    "尝试",
                    "角色",
                    "文件",
                    "媒体类型",
                    "字节数",
                    "SHA-256",
                    "状态"
                },
                inputFiles.Select(file =>
                    ReportSectionProviderHelpers.ScientificRow(
                        new[]
                        {
                            ReportSectionProviderHelpers.ArtifactReference(
                                file)
                        },
                        file.ArtifactId,
                        file.StageId,
                        file.CalculationJobId,
                        file.AttemptNumber.ToString(
                            CultureInfo.InvariantCulture),
                        file.Role.ToString(),
                        file.PackagePath,
                        file.MediaType,
                        ReportSectionProviderHelpers.FormatLength(
                            file.Length),
                        file.Sha256,
                        file.Status.ToString()))));
        }

        if (points.Count == 0 && inputFiles.Count == 0)
        {
            List<ReportDataRow> fallback = snapshot.Jobs
                .Where(job => job.Job != null)
                .OrderBy(job => job.JobId, StringComparer.Ordinal)
                .Select(job => ReportSectionProviderHelpers.Row(
                    job.JobId,
                    job.StageId,
                    ReportSectionProviderHelpers.DisplayFileName(
                        job.Job!.SourceInputFilePath),
                    ReportSectionProviderHelpers.DisplayFileName(
                        job.Job.InputFilePath),
                    ReportSectionProviderHelpers.DisplayFileName(
                        job.Job.OutputFilePath)))
                .ToList();

            if (fallback.Count > 0)
            {
                blocks.Add(ReportSectionProviderHelpers.Table(
                    "input-identification.job-files",
                    "作业输入线索",
                    new[]
                    {
                        "JobId",
                        "阶段",
                        "来源输入",
                        "程序输入",
                        "主要输出"
                    },
                    fallback));
            }
        }

        if (blocks.Count == 0)
        {
            blocks.Add(ReportSectionProviderHelpers.MissingData(
                "input-identification.missing",
                "输入证据",
                "没有找到科学点、输入文件清单或可识别的作业输入线索。"));
        }

        return ReportSectionProviderHelpers.CreateSection(
            Id,
            Title,
            Order,
            "识别科学点输入和程序输入文件。",
            blocks);
    }
}

internal sealed class CalculationSettingsReportSectionProvider
    : IReportSectionProvider
{
    public string Id => ReportSectionIds.CalculationSettings;

    public string Title => "计算设置";

    public int Order => 300;

    public ReportSection Build(ReportEvidenceSnapshot snapshot)
    {
        List<ReportContentBlock> blocks = new List<ReportContentBlock>();
        List<ReportJobEvidence> jobs = snapshot.Jobs
            .OrderBy(job => job.StageId, StringComparer.Ordinal)
            .ThenBy(job => job.AttemptNumber)
            .ThenBy(job => job.JobId, StringComparer.Ordinal)
            .ToList();

        if (jobs.Count > 0)
        {
            blocks.Add(ReportSectionProviderHelpers.Table(
                "calculation-settings.jobs",
                "作业计算设置",
                new[]
                {
                    "JobId",
                    "阶段",
                    "任务类型",
                    "程序",
                    "方法",
                    "基组",
                    "电荷",
                    "多重度",
                    "环境",
                    "目标态",
                    "参数数"
                },
                jobs.Select(job =>
                {
                    CalculationSpec? spec = job.Job?.Spec;
                    List<ReportEvidenceReference> references =
                        new List<ReportEvidenceReference>
                        {
                            ReportSectionProviderHelpers.JobReference(
                                job.JobId)
                        };
                    if (job.ParameterAudit != null)
                    {
                        references.Add(
                            ReportSectionProviderHelpers
                                .ParameterAuditReference(job.JobId));
                    }

                    return ReportSectionProviderHelpers.ScientificRow(
                        references,
                        job.JobId,
                        job.StageId,
                        spec?.TaskType.ToString()
                            ?? job.Job?.Spec?.TaskType.ToString()
                            ?? string.Empty,
                        spec?.Program ?? string.Empty,
                        spec?.Method ?? string.Empty,
                        spec?.Basis ?? string.Empty,
                        spec?.Charge.ToString(CultureInfo.InvariantCulture)
                            ?? string.Empty,
                        spec?.Multiplicity.ToString(
                            CultureInfo.InvariantCulture) ?? string.Empty,
                        spec?.Solvent ?? string.Empty,
                        spec == null
                            ? string.Empty
                            : ReportSectionProviderHelpers.Join(
                                spec.TargetStateLabel,
                                spec.TargetMultiplicity.HasValue
                                    ? "target-m="
                                        + spec.TargetMultiplicity.Value
                                            .ToString(CultureInfo.InvariantCulture)
                                    : string.Empty),
                        (spec?.Parameters?.Count ?? 0)
                            .ToString(CultureInfo.InvariantCulture));
                })));
        }

        List<ReportDataRow> parameterRows = new List<ReportDataRow>();
        foreach (ReportJobEvidence job in jobs)
        {
            CalculationParameterAudit? audit = job.ParameterAudit;
            if (audit == null)
            {
                continue;
            }

            foreach (ResolvedCalculationParameter parameter in audit
                .ResolvedParameters
                .OrderBy(item => item.Key, StringComparer.Ordinal))
            {
                parameterRows.Add(ReportSectionProviderHelpers.ScientificRow(
                    new[]
                    {
                        ReportSectionProviderHelpers.ParameterAuditReference(
                            job.JobId)
                    },
                    job.JobId,
                    parameter.Key,
                    parameter.Value,
                    parameter.Source.ToString(),
                    parameter.Confidence.ToString(
                        "0.###",
                        CultureInfo.InvariantCulture),
                    parameter.RiskLevel.ToString(),
                    ReportSectionProviderHelpers.FormatBool(
                        parameter.RequiresApproval),
                    parameter.TranslatedKeyword));
            }

            foreach (ProgramParameterTranslation keyword in audit
                .ProgramKeywords
                .OrderBy(item => item.Key, StringComparer.Ordinal)
                .ThenBy(item => item.RawKeyword, StringComparer.Ordinal))
            {
                parameterRows.Add(ReportSectionProviderHelpers.ScientificRow(
                    new[]
                    {
                        ReportSectionProviderHelpers.ParameterAuditReference(
                            job.JobId)
                    },
                    job.JobId,
                    keyword.Key,
                    keyword.Value,
                    "ProgramKeyword",
                    string.Empty,
                    string.Empty,
                    string.Empty,
                    ReportSectionProviderHelpers.Join(
                        keyword.RawKeyword,
                        keyword.TranslatorName,
                        keyword.TranslatorVersion)));
            }
        }

        if (parameterRows.Count > 0)
        {
            blocks.Add(ReportSectionProviderHelpers.Table(
                "calculation-settings.parameters",
                "参数审计",
                new[]
                {
                    "JobId",
                    "参数",
                    "值",
                    "来源",
                    "置信度",
                    "风险",
                    "需要审批",
                    "翻译/版本"
                },
                parameterRows));
        }

        if (blocks.Count == 0)
        {
            blocks.Add(ReportSectionProviderHelpers.MissingData(
                "calculation-settings.missing",
                "计算设置",
                "没有找到作业规范、方法、基组或参数审计记录。"));
        }

        return ReportSectionProviderHelpers.CreateSection(
            Id,
            Title,
            Order,
            "汇总与具体程序无关的计算规范和参数审计。",
            blocks);
    }
}

internal sealed class ExecutionTimelineReportSectionProvider
    : IReportSectionProvider
{
    public string Id => ReportSectionIds.ExecutionTimeline;

    public string Title => "执行时间线";

    public int Order => 400;

    public ReportSection Build(ReportEvidenceSnapshot snapshot)
    {
        List<TimelineEvent> events = new List<TimelineEvent>();
        HashSet<string> indexedJobs = new HashSet<string>(StringComparer.Ordinal);

        foreach (CalculationWorkflowStageEvidence stage in snapshot.Stages)
        {
            AddEvent(
                events,
                stage.StartedAt,
                "StageStarted",
                10,
                stage.StageId,
                string.Empty,
                stage.Status.ToString(),
                stage.StageType);
            AddEvent(
                events,
                stage.CompletedAt,
                "StageCompleted",
                20,
                stage.StageId,
                string.Empty,
                stage.Status.ToString(),
                stage.SkippedReason);
        }

        foreach (CalculationWorkflowJobAttemptEvidence attempt
            in snapshot.WorkflowLedger?.JobAttempts
                ?? new List<CalculationWorkflowJobAttemptEvidence>())
        {
            indexedJobs.Add(attempt.CalculationJobId);
            AddEvent(
                events,
                attempt.CreatedAt,
                "JobCreated",
                30,
                attempt.StageId,
                attempt.CalculationJobId,
                attempt.State.ToString(),
                attempt.TaskType.ToString());
            AddEvent(
                events,
                attempt.StartedAt,
                "JobStarted",
                40,
                attempt.StageId,
                attempt.CalculationJobId,
                attempt.State.ToString(),
                attempt.Program);
            AddEvent(
                events,
                attempt.CompletedAt,
                "JobCompleted",
                50,
                attempt.StageId,
                attempt.CalculationJobId,
                attempt.State.ToString(),
                attempt.CorrectionPlanId);
        }

        foreach (ReportJobEvidence job in snapshot.Jobs)
        {
            if (indexedJobs.Contains(job.JobId))
            {
                continue;
            }

            AddEvent(
                events,
                job.Job?.CreatedAt,
                "JobCreated",
                30,
                job.StageId,
                job.JobId,
                job.Job?.State.ToString() ?? string.Empty,
                job.Job?.Spec?.TaskType.ToString() ?? string.Empty);
            AddEvent(
                events,
                job.Job?.StartedAt,
                "JobStarted",
                40,
                job.StageId,
                job.JobId,
                job.Job?.State.ToString() ?? string.Empty,
                job.Job?.Spec?.Program ?? string.Empty);
            AddEvent(
                events,
                job.Job?.CompletedAt,
                "JobCompleted",
                50,
                job.StageId,
                job.JobId,
                job.Job?.State.ToString() ?? string.Empty,
                job.Job?.CorrectionPlanId ?? string.Empty);
        }

        List<TimelineEvent> ordered = events
            .OrderBy(item => item.Timestamp)
            .ThenBy(item => item.KindOrder)
            .ThenBy(item => item.StageId, StringComparer.Ordinal)
            .ThenBy(item => item.JobId, StringComparer.Ordinal)
            .ThenBy(item => item.Kind, StringComparer.Ordinal)
            .ToList();

        List<ReportContentBlock> blocks = new List<ReportContentBlock>();
        if (ordered.Count == 0)
        {
            blocks.Add(ReportSectionProviderHelpers.MissingData(
                "execution-timeline.missing",
                "执行时间线",
                "账本和作业记录都没有可用的时间戳。"));
        }
        else
        {
            blocks.Add(ReportSectionProviderHelpers.Table(
                "execution-timeline.events",
                "执行事件",
                new[]
                {
                    "时间",
                    "事件",
                    "阶段",
                    "作业",
                    "状态",
                    "说明"
                },
                ordered.Select(item => ReportSectionProviderHelpers.Row(
                    ReportSectionProviderHelpers.FormatDate(item.Timestamp),
                    item.Kind,
                    item.StageId,
                    item.JobId,
                    item.Status,
                    item.Detail))));
        }

        return ReportSectionProviderHelpers.CreateSection(
            Id,
            Title,
            Order,
            "按持久化时间戳排列阶段和作业事件。",
            blocks);
    }

    private static void AddEvent(
        List<TimelineEvent> events,
        DateTimeOffset? timestamp,
        string kind,
        int kindOrder,
        string? stageId,
        string? jobId,
        string? status,
        string? detail)
    {
        if (!timestamp.HasValue)
        {
            return;
        }

        events.Add(new TimelineEvent
        {
            Timestamp = timestamp.Value,
            Kind = kind,
            KindOrder = kindOrder,
            StageId = stageId ?? string.Empty,
            JobId = jobId ?? string.Empty,
            Status = status ?? string.Empty,
            Detail = detail ?? string.Empty
        });
    }

    private sealed class TimelineEvent
    {
        public DateTimeOffset Timestamp { get; set; }

        public string Kind { get; set; } = string.Empty;

        public int KindOrder { get; set; }

        public string StageId { get; set; } = string.Empty;

        public string JobId { get; set; } = string.Empty;

        public string Status { get; set; } = string.Empty;

        public string Detail { get; set; } = string.Empty;
    }
}