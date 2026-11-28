using System.Globalization;
using ChemSculptor.Compute;
using ChemSculptor.ScientificData.Models;

namespace ChemSculptor.Reporting;

internal sealed class StageDetailsReportSectionProvider
    : IReportSectionProvider
{
    public string Id => ReportSectionIds.StageDetails;

    public string Title => "阶段详情";

    public int Order => 500;

    public ReportSection Build(ReportEvidenceSnapshot snapshot)
    {
        List<ReportContentBlock> blocks = new List<ReportContentBlock>();
        List<CalculationWorkflowStageEvidence> stages = snapshot.Stages
            .OrderBy(stage => stage.Order)
            .ThenBy(stage => stage.StageId, StringComparer.Ordinal)
            .ToList();

        if (stages.Count > 0)
        {
            blocks.Add(ReportSectionProviderHelpers.Table(
                "stage-details.stages",
                "阶段清单",
                new[]
                {
                    "顺序",
                    "StageId",
                    "类型",
                    "状态",
                    "开始",
                    "结束",
                    "作业数",
                    "跳过原因"
                },
                stages.Select(stage => ReportSectionProviderHelpers.Row(
                    stage.Order.ToString(CultureInfo.InvariantCulture),
                    stage.StageId,
                    stage.StageType,
                    stage.Status.ToString(),
                    ReportSectionProviderHelpers.FormatDate(stage.StartedAt),
                    ReportSectionProviderHelpers.FormatDate(stage.CompletedAt),
                    (stage.JobAttemptIds?.Distinct(StringComparer.Ordinal).Count()
                        ?? 0).ToString(CultureInfo.InvariantCulture),
                    stage.SkippedReason))));
        }

        List<ReportDataRow> diagnosticRows = stages
            .SelectMany(stage => (stage.Diagnostics
                    ?? new List<CalculationDiagnostic>())
                .Select(diagnostic => new
                {
                    Stage = stage,
                    Diagnostic = diagnostic
                }))
            .OrderBy(item => item.Stage.Order)
            .ThenBy(item => item.Stage.StageId, StringComparer.Ordinal)
            .ThenBy(
                item => item.Diagnostic.Severity.ToString(),
                StringComparer.Ordinal)
            .ThenBy(item => item.Diagnostic.Code, StringComparer.Ordinal)
            .Select(item => ReportSectionProviderHelpers.Row(
                item.Stage.StageId,
                item.Diagnostic.Severity.ToString(),
                item.Diagnostic.Code,
                item.Diagnostic.Message))
            .ToList();

        if (diagnosticRows.Count > 0)
        {
            blocks.Add(ReportSectionProviderHelpers.Table(
                "stage-details.diagnostics",
                "阶段诊断",
                new[] { "阶段", "级别", "代码", "说明" },
                diagnosticRows));
        }

        if (blocks.Count == 0)
        {
            blocks.Add(ReportSectionProviderHelpers.MissingData(
                "stage-details.missing",
                "阶段证据",
                "没有找到根工作流阶段账本。"));
        }

        return ReportSectionProviderHelpers.CreateSection(
            Id,
            Title,
            Order,
            "列出全部阶段、状态、时间、跳过原因和诊断。",
            blocks);
    }
}

internal sealed class JobStatusReportSectionProvider
    : IReportSectionProvider
{
    public string Id => ReportSectionIds.JobStatus;

    public string Title => "作业状态";

    public int Order => 600;

    public ReportSection Build(ReportEvidenceSnapshot snapshot)
    {
        List<ReportContentBlock> blocks = new List<ReportContentBlock>();
        IReadOnlyDictionary<string, int> stageOrders =
            ReportSectionProviderHelpers.StageOrders(snapshot);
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
            blocks.Add(ReportSectionProviderHelpers.Table(
                "job-status.jobs",
                "作业状态清单",
                new[]
                {
                    "JobId",
                    "阶段",
                    "尝试",
                    "状态",
                    "任务类型",
                    "程序",
                    "父作业",
                    "修正计划",
                    "结果",
                    "验证",
                    "清单",
                    "正常结束",
                    "SCF",
                    "诊断数"
                },
                jobs.Select(job =>
                {
                    List<ReportEvidenceReference> references =
                        new List<ReportEvidenceReference>
                        {
                            ReportSectionProviderHelpers.JobReference(
                                job.JobId)
                        };
                    if (job.Result != null)
                    {
                        references.Add(
                            ReportSectionProviderHelpers.ResultReference(
                                job.JobId));
                    }

                    if (job.Validation != null)
                    {
                        references.Add(
                            ReportSectionProviderHelpers
                                .ValidationReference(job.JobId));
                    }

                    return ReportSectionProviderHelpers.ScientificRow(
                        references,
                        job.JobId,
                        job.StageId,
                        job.AttemptNumber.ToString(
                            CultureInfo.InvariantCulture),
                        job.Job?.State.ToString() ?? "Missing",
                        job.Job?.Spec?.TaskType.ToString() ?? string.Empty,
                        job.Job?.Spec?.Program ?? string.Empty,
                        job.ParentJobId,
                        job.Job?.CorrectionPlanId ?? string.Empty,
                        ReportSectionProviderHelpers.JobResultStatus(job),
                        job.Validation?.Status.ToString() ?? "Missing",
                        job.ManifestStatus?.ToString() ?? "Unknown",
                        ReportSectionProviderHelpers.FormatBool(
                            job.Result?.NormalTermination),
                        ReportSectionProviderHelpers.FormatBool(
                            job.Result?.ScfConverged),
                        ReportSectionProviderHelpers.DiagnosticCount(job)
                            .ToString(CultureInfo.InvariantCulture));
                })));
        }

        List<ReportDataRow> diagnostics = jobs
            .SelectMany(job => JobDiagnostics(job, stageOrders))
            .OrderBy(item => item.StageOrder)
            .ThenBy(item => item.JobId, StringComparer.Ordinal)
            .ThenBy(item => item.Severity, StringComparer.Ordinal)
            .ThenBy(item => item.Code, StringComparer.Ordinal)
            .Select(item => ReportSectionProviderHelpers.Row(
                item.JobId,
                item.StageId,
                item.Severity,
                item.Code,
                item.Message))
            .ToList();

        if (diagnostics.Count > 0)
        {
            blocks.Add(ReportSectionProviderHelpers.Table(
                "job-status.diagnostics",
                "作业诊断",
                new[] { "JobId", "阶段", "级别", "代码", "说明" },
                diagnostics));
        }

        if (blocks.Count == 0)
        {
            blocks.Add(ReportSectionProviderHelpers.MissingData(
                "job-status.missing",
                "作业证据",
                "没有找到与报告范围关联的计算作业。"));
        }

        return ReportSectionProviderHelpers.CreateSection(
            Id,
            Title,
            Order,
            "汇总作业状态、结果、验证和诊断。",
            blocks);
    }

    private static IEnumerable<JobDiagnostic> JobDiagnostics(
        ReportJobEvidence job,
        IReadOnlyDictionary<string, int> stageOrders)
    {
        int stageOrder = ReportSectionProviderHelpers.StageOrder(
            job.StageId,
            stageOrders);
        foreach (CalculationDiagnostic diagnostic in job.Job?.Diagnostics
            ?? new List<CalculationDiagnostic>())
        {
            yield return new JobDiagnostic
            {
                StageOrder = stageOrder,
                JobId = job.JobId,
                StageId = job.StageId,
                Severity = diagnostic.Severity.ToString(),
                Code = diagnostic.Code,
                Message = diagnostic.Message
            };
        }

        foreach (CalculationDiagnostic diagnostic in job.Result?.Diagnostics
            ?? new List<CalculationDiagnostic>())
        {
            yield return new JobDiagnostic
            {
                StageOrder = stageOrder,
                JobId = job.JobId,
                StageId = job.StageId,
                Severity = diagnostic.Severity.ToString(),
                Code = diagnostic.Code,
                Message = diagnostic.Message
            };
        }
    }

    private sealed class JobDiagnostic
    {
        public int StageOrder { get; set; }

        public string JobId { get; set; } = string.Empty;

        public string StageId { get; set; } = string.Empty;

        public string Severity { get; set; } = string.Empty;

        public string Code { get; set; } = string.Empty;

        public string Message { get; set; } = string.Empty;
    }
}

internal sealed class ValidationReportSectionProvider
    : IReportSectionProvider
{
    public string Id => ReportSectionIds.Validation;

    public string Title => "验证";

    public int Order => 700;

    public ReportSection Build(ReportEvidenceSnapshot snapshot)
    {
        List<ReportContentBlock> blocks = new List<ReportContentBlock>();
        List<ReportJobEvidence> jobs = snapshot.Jobs
            .OrderBy(job => job.StageId, StringComparer.Ordinal)
            .ThenBy(job => job.JobId, StringComparer.Ordinal)
            .ToList();

        List<ReportDataRow> jobRows = jobs
            .Where(job => job.Validation != null)
            .Select(job =>
            {
                CalculationValidationReport validation = job.Validation!;
                int required = validation.Checks?.Count(
                    check => check.Requirement
                        == CalculationValidationRequirement.Required) ?? 0;
                int passed = validation.Checks?.Count(check => check.Passed)
                    ?? 0;
                int failed = validation.Checks?.Count(check => !check.Passed)
                    ?? 0;
                return ReportSectionProviderHelpers.ScientificRow(
                    new[]
                    {
                        ReportSectionProviderHelpers.ValidationReference(
                            job.JobId)
                    },
                    job.JobId,
                    validation.Status.ToString(),
                    ReportSectionProviderHelpers.FormatBool(validation.Passed),
                    validation.ValidatorName,
                    ReportSectionProviderHelpers.FormatDate(
                        validation.ValidatedAt),
                    required.ToString(CultureInfo.InvariantCulture),
                    passed.ToString(CultureInfo.InvariantCulture),
                    failed.ToString(CultureInfo.InvariantCulture),
                    validation.Summary);
            })
            .ToList();

        if (jobRows.Count > 0)
        {
            blocks.Add(ReportSectionProviderHelpers.Table(
                "validation.jobs",
                "作业验证",
                new[]
                {
                    "JobId",
                    "状态",
                    "通过",
                    "验证器",
                    "时间",
                    "必要检查",
                    "通过检查",
                    "失败检查",
                    "摘要"
                },
                jobRows));
        }

        List<ReportDataRow> checkRows = jobs
            .SelectMany(job => (job.Validation?.Checks
                    ?? new List<CalculationValidationCheck>())
                .Select(check => new
                {
                    Job = job,
                    Check = check
                }))
            .OrderBy(item => item.Job.JobId, StringComparer.Ordinal)
            .ThenBy(
                item => item.Check.Requirement.ToString(),
                StringComparer.Ordinal)
            .ThenBy(item => item.Check.Code, StringComparer.Ordinal)
            .Select(item => ReportSectionProviderHelpers.ScientificRow(
                new[]
                {
                    ReportSectionProviderHelpers.ValidationReference(
                        item.Job.JobId)
                },
                item.Job.JobId,
                item.Check.Code,
                item.Check.Requirement.ToString(),
                item.Check.Scope.ToString(),
                ReportSectionProviderHelpers.FormatBool(item.Check.Passed),
                item.Check.Severity.ToString(),
                item.Check.ExpectedValue,
                item.Check.ActualValue,
                item.Check.Message))
            .ToList();

        if (checkRows.Count > 0)
        {
            blocks.Add(ReportSectionProviderHelpers.Table(
                "validation.checks",
                "验证检查",
                new[]
                {
                    "JobId",
                    "代码",
                    "要求",
                    "范围",
                    "通过",
                    "级别",
                    "期望",
                    "实际",
                    "说明"
                },
                checkRows));
        }

        List<ReportDataRow> pointRows = (snapshot.ScientificResult?
                .PointSet?.Points ?? new List<CalculationPoint>())
            .SelectMany(point => (point.Validations
                    ?? new List<PointValidationRecord>())
                .Select(validation => new
                {
                    Point = point,
                    Validation = validation
                }))
            .OrderBy(item => item.Point.Id, StringComparer.Ordinal)
            .ThenBy(item => item.Validation.Code, StringComparer.Ordinal)
            .Select(item => ReportSectionProviderHelpers.ScientificRow(
                new[]
                {
                    ReportSectionProviderHelpers.Evidence(
                        "point-validation:" + item.Validation.Id,
                        "PointValidation",
                        item.Validation.Id),
                    ReportSectionProviderHelpers.PointReference(
                        item.Point.Id)
                },
                item.Point.Id,
                item.Validation.Code,
                item.Validation.Status.ToString(),
                ReportSectionProviderHelpers.FormatBool(
                    item.Validation.IsRequired),
                item.Validation.JobId,
                ReportSectionProviderHelpers.FormatDate(
                    item.Validation.ValidatedAt),
                item.Validation.Summary))
            .ToList();

        if (pointRows.Count > 0)
        {
            blocks.Add(ReportSectionProviderHelpers.Table(
                "validation.points",
                "科学点验证",
                new[]
                {
                    "PointId",
                    "代码",
                    "状态",
                    "必要",
                    "JobId",
                    "时间",
                    "摘要"
                },
                pointRows));
        }

        List<ReportDataRow> issueRows = jobs
            .SelectMany(job => (job.Validation?.Issues
                    ?? new List<CalculationValidationIssue>())
                .Select(issue => new
                {
                    Job = job,
                    Issue = issue
                }))
            .OrderBy(item => item.Job.JobId, StringComparer.Ordinal)
            .ThenBy(
                item => item.Issue.Severity.ToString(),
                StringComparer.Ordinal)
            .ThenBy(item => item.Issue.Code, StringComparer.Ordinal)
            .Select(item => ReportSectionProviderHelpers.ScientificRow(
                new[]
                {
                    ReportSectionProviderHelpers.ValidationReference(
                        item.Job.JobId)
                },
                item.Job.JobId,
                item.Issue.Severity.ToString(),
                item.Issue.Code,
                item.Issue.Message))
            .ToList();

        if (issueRows.Count > 0)
        {
            blocks.Add(ReportSectionProviderHelpers.Table(
                "validation.issues",
                "验证问题",
                new[] { "JobId", "级别", "代码", "说明" },
                issueRows));
        }

        if (blocks.Count == 0)
        {
            blocks.Add(ReportSectionProviderHelpers.MissingData(
                "validation.missing",
                "验证证据",
                "没有找到作业或科学点的验证记录。"));
        }

        return ReportSectionProviderHelpers.CreateSection(
            Id,
            Title,
            Order,
            "汇总作业验证、科学点验证和验证问题。",
            blocks);
    }
}

internal sealed class AnomaliesReportSectionProvider
    : IReportSectionProvider
{
    public string Id => ReportSectionIds.Anomalies;

    public string Title => "异常";

    public int Order => 800;

    public ReportSection Build(ReportEvidenceSnapshot snapshot)
    {
        List<AnomalyRow> anomalies = new List<AnomalyRow>();

        foreach (ReportEvidenceIssue issue in snapshot.Issues)
        {
            anomalies.Add(new AnomalyRow
            {
                Source = "Evidence",
                Code = issue.Code,
                Severity = issue.Severity.ToString(),
                ReferenceId = issue.ReferenceId,
                Blocking = issue.IsBlocking,
                Message = issue.Message
            });
        }

        foreach (CalculationWorkflowEvidenceIssue issue
            in snapshot.WorkflowLedger?.Issues
                ?? new List<CalculationWorkflowEvidenceIssue>())
        {
            anomalies.Add(new AnomalyRow
            {
                Source = "Ledger",
                Code = issue.Code,
                Severity = "Error",
                StageId = issue.StageId,
                JobId = issue.JobId,
                Message = issue.Message
            });
        }

        foreach (CalculationWorkflowCausalityIssue issue
            in snapshot.Causality?.Issues
                ?? new List<CalculationWorkflowCausalityIssue>())
        {
            anomalies.Add(new AnomalyRow
            {
                Source = "Causality",
                Code = issue.Code,
                Severity = issue.Severity.ToString(),
                StageId = issue.StageId,
                JobId = issue.JobId,
                Message = issue.Message
            });
        }

        foreach (CalculationWorkflowArtifactManifestIssue issue
            in snapshot.ArtifactManifest?.Issues
                ?? new List<CalculationWorkflowArtifactManifestIssue>())
        {
            anomalies.Add(new AnomalyRow
            {
                Source = "Manifest",
                Code = issue.Code,
                Severity = issue.Severity.ToString(),
                StageId = issue.StageId,
                JobId = issue.CalculationJobId,
                ReferenceId = issue.ArtifactId,
                Message = issue.Message
            });
        }

        foreach (CalculationWorkflowStageEvidence stage in snapshot.Stages)
        {
            foreach (CalculationDiagnostic diagnostic in stage.Diagnostics
                ?? new List<CalculationDiagnostic>())
            {
                anomalies.Add(new AnomalyRow
                {
                    Source = "StageDiagnostic",
                    Code = diagnostic.Code,
                    Severity = diagnostic.Severity.ToString(),
                    StageId = stage.StageId,
                    Message = diagnostic.Message
                });
            }
        }

        foreach (ReportJobEvidence job in snapshot.Jobs)
        {
            foreach (CalculationDiagnostic diagnostic in job.Job?.Diagnostics
                ?? new List<CalculationDiagnostic>())
            {
                anomalies.Add(JobAnomaly(job, diagnostic));
            }

            foreach (CalculationDiagnostic diagnostic in job.Result?.Diagnostics
                ?? new List<CalculationDiagnostic>())
            {
                anomalies.Add(JobAnomaly(job, diagnostic));
            }

            foreach (CalculationValidationIssue issue in job.Validation?.Issues
                ?? new List<CalculationValidationIssue>())
            {
                anomalies.Add(new AnomalyRow
                {
                    Source = "Validation",
                    Code = issue.Code,
                    Severity = issue.Severity.ToString(),
                    StageId = job.StageId,
                    JobId = job.JobId,
                    Message = issue.Message
                });
            }
        }

        List<AnomalyRow> ordered = anomalies
            .GroupBy(
                item => item.Key,
                StringComparer.Ordinal)
            .Select(group => group.First())
            .OrderBy(item => item.Source, StringComparer.Ordinal)
            .ThenBy(item => item.Code, StringComparer.Ordinal)
            .ThenBy(item => item.StageId, StringComparer.Ordinal)
            .ThenBy(item => item.JobId, StringComparer.Ordinal)
            .ThenBy(item => item.Message, StringComparer.Ordinal)
            .ToList();

        List<ReportContentBlock> blocks = new List<ReportContentBlock>();
        if (ordered.Count == 0)
        {
            blocks.Add(ReportSectionProviderHelpers.Paragraph(
                "anomalies.none",
                "异常汇总",
                "未发现显式证据异常、诊断或验证问题。"));
        }
        else
        {
            blocks.Add(ReportSectionProviderHelpers.Table(
                "anomalies.rows",
                "异常与诊断",
                new[]
                {
                    "来源",
                    "代码",
                    "级别",
                    "阶段",
                    "作业",
                    "引用",
                    "阻塞",
                    "说明"
                },
                ordered.Select(item => ReportSectionProviderHelpers.Row(
                    item.Source,
                    item.Code,
                    item.Severity,
                    item.StageId,
                    item.JobId,
                    item.ReferenceId,
                    ReportSectionProviderHelpers.FormatBool(item.Blocking),
                    item.Message))));
        }

        int errorCount = ordered.Count(
            item => string.Equals(
                item.Severity,
                "Error",
                StringComparison.OrdinalIgnoreCase));
        int warningCount = ordered.Count(
            item => string.Equals(
                item.Severity,
                "Warning",
                StringComparison.OrdinalIgnoreCase));
        string summary = ordered.Count == 0
            ? "未发现显式异常记录。"
            : "共 " + ordered.Count + " 项，错误 " + errorCount
                + "，警告 " + warningCount + "。";

        return ReportSectionProviderHelpers.CreateSection(
            Id,
            Title,
            Order,
            summary,
            blocks);
    }

    private static AnomalyRow JobAnomaly(
        ReportJobEvidence job,
        CalculationDiagnostic diagnostic)
    {
        return new AnomalyRow
        {
            Source = "JobDiagnostic",
            Code = diagnostic.Code,
            Severity = diagnostic.Severity.ToString(),
            StageId = job.StageId,
            JobId = job.JobId,
            Message = diagnostic.Message
        };
    }

    private sealed class AnomalyRow
    {
        public string Source { get; set; } = string.Empty;

        public string Code { get; set; } = string.Empty;

        public string Severity { get; set; } = string.Empty;

        public string StageId { get; set; } = string.Empty;

        public string JobId { get; set; } = string.Empty;

        public string ReferenceId { get; set; } = string.Empty;

        public bool Blocking { get; set; }

        public string Message { get; set; } = string.Empty;

        public string Key => string.Join(
            "\u001f",
            Source,
            Code,
            Severity,
            StageId,
            JobId,
            ReferenceId,
            Blocking.ToString(),
            Message);
    }
}

internal sealed class RecoveryReportSectionProvider
    : IReportSectionProvider
{
    public string Id => ReportSectionIds.Recovery;

    public string Title => "恢复";

    public int Order => 900;

    public ReportSection Build(ReportEvidenceSnapshot snapshot)
    {
        Dictionary<string, string> recoveryByJob =
            new Dictionary<string, string>(StringComparer.Ordinal);

        if (snapshot.Causality != null)
        {
            Dictionary<string, string> jobByNode = snapshot.Causality.Nodes
                .Where(node => !string.IsNullOrWhiteSpace(node.JobId))
                .GroupBy(node => node.NodeId, StringComparer.Ordinal)
                .ToDictionary(
                    group => group.Key,
                    group => group.First().JobId,
                    StringComparer.Ordinal);

            foreach (CalculationWorkflowCausalityEdge edge
                in snapshot.Causality.Edges
                    .Where(edge => edge.EdgeKind
                        == CalculationWorkflowCausalityEdgeKind
                            .JobRecoveryOfJob))
            {
                if (jobByNode.TryGetValue(edge.ToNodeId, out string? jobId)
                    && !string.IsNullOrEmpty(jobId))
                {
                    recoveryByJob[jobId] = edge.SourceField;
                }
            }
        }

        List<ReportJobEvidence> jobs = snapshot.Jobs
            .Where(job => !string.IsNullOrWhiteSpace(job.ParentJobId)
                || !string.IsNullOrWhiteSpace(job.Job?.CorrectionPlanId)
                || job.AttemptNumber > 0
                || recoveryByJob.ContainsKey(job.JobId))
            .OrderBy(job => job.StageId, StringComparer.Ordinal)
            .ThenBy(job => job.AttemptNumber)
            .ThenBy(job => job.JobId, StringComparer.Ordinal)
            .ToList();

        List<ReportContentBlock> blocks = new List<ReportContentBlock>();
        if (jobs.Count == 0)
        {
            blocks.Add(ReportSectionProviderHelpers.Paragraph(
                "recovery.none",
                "恢复记录",
                "没有发现父作业、修正计划、恢复尝试或恢复因果关系。"));
        }
        else
        {
            blocks.Add(ReportSectionProviderHelpers.Table(
                "recovery.jobs",
                "恢复与重试作业",
                new[]
                {
                    "JobId",
                    "阶段",
                    "尝试",
                    "父作业",
                    "修正计划",
                    "状态",
                    "因果证据"
                },
                jobs.Select(job => ReportSectionProviderHelpers.Row(
                    job.JobId,
                    job.StageId,
                    job.AttemptNumber.ToString(CultureInfo.InvariantCulture),
                    job.ParentJobId,
                    job.Job?.CorrectionPlanId ?? string.Empty,
                    job.Job?.State.ToString() ?? string.Empty,
                    recoveryByJob.TryGetValue(job.JobId, out string? source)
                        ? source
                        : string.Empty))));
        }

        return ReportSectionProviderHelpers.CreateSection(
            Id,
            Title,
            Order,
            "列出恢复、重试和修正作业及其因果关系。",
            blocks);
    }
}