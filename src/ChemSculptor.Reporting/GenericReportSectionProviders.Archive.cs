using System.Globalization;
using ChemSculptor.Compute;
using ChemSculptor.ScientificData.Models;

namespace ChemSculptor.Reporting;

internal sealed class FileIndexReportSectionProvider
    : IReportSectionProvider
{
    public string Id => ReportSectionIds.FileIndex;

    public string Title => "文件索引";

    public int Order => 1000;

    public ReportSection Build(ReportEvidenceSnapshot snapshot)
    {
        List<ReportContentBlock> blocks = new List<ReportContentBlock>();
        CalculationWorkflowArtifactManifest? manifest =
            snapshot.ArtifactManifest;

        if (manifest == null)
        {
            blocks.Add(ReportSectionProviderHelpers.MissingData(
                "file-index.missing",
                "文件清单",
                "没有找到根工作流的完整文件清单。"));
        }
        else
        {
            CalculationWorkflowArtifactManifestSummary summary =
                manifest.Summary ?? new CalculationWorkflowArtifactManifestSummary();
            ReportContentBlock summaryBlock =
                ReportSectionProviderHelpers.KeyValueGrid(
                "file-index.summary",
                "文件清单汇总",
                new[]
                {
                    Pair("文件数", summary.FileCount),
                    Pair("已验证", summary.VerifiedCount),
                    Pair("必要文件", summary.RequiredFileCount),
                    Pair("必要且已验证", summary.RequiredVerifiedCount),
                    Pair("排除", summary.ExcludedCount),
                    Pair("不应产生", summary.NotExpectedCount),
                    Pair("缺失", summary.MissingCount),
                    Pair("不可读", summary.UnreadableCount),
                    Pair("摘要不一致", summary.HashMismatchCount),
                    Pair("安全拒绝", summary.SecurityRejectedCount),
                    Pair("总字节数", summary.TotalBytes),
                    Pair("错误", summary.ErrorCount),
                    Pair("警告", summary.WarningCount),
                    Pair("清单完整", summary.IsComplete),
                    Pair("报告可组装文件", snapshot.Artifacts.Count)
                });
            summaryBlock.EvidenceReferences.Add(
                ReportSectionProviderHelpers.ManifestReference(
                    snapshot.RootWorkflowId));
            blocks.Add(summaryBlock);

            List<CalculationWorkflowArtifactManifestEntry> files = manifest
                .Files
                .OrderBy(file => file.StageOrder)
                .ThenBy(file => file.CalculationJobId, StringComparer.Ordinal)
                .ThenBy(file => file.AttemptNumber)
                .ThenBy(file => file.LogicalPath, StringComparer.Ordinal)
                .ThenBy(file => file.ArtifactId, StringComparer.Ordinal)
                .ToList();

            if (files.Count > 0)
            {
                blocks.Add(ReportSectionProviderHelpers.Table(
                    "file-index.files",
                    "完整文件清单",
                    new[]
                    {
                        "ArtifactId",
                        "阶段",
                        "作业",
                        "尝试",
                        "角色",
                        "状态",
                        "必要",
                        "可下载",
                        "可复现",
                        "字节数",
                        "媒体类型",
                        "SHA-256",
                        "包内路径"
                    },
                    files.Select(file =>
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
                            file.Status.ToString(),
                            ReportSectionProviderHelpers.FormatBool(
                                file.RequiredForCompleteness),
                            ReportSectionProviderHelpers.FormatBool(
                                file.IsDownloadAllowed),
                            ReportSectionProviderHelpers.FormatBool(
                                file.Reproducible),
                            ReportSectionProviderHelpers.FormatLength(
                                file.Length),
                            file.MediaType,
                            file.Sha256,
                            file.PackagePath))));
            }

            List<CalculationWorkflowArtifactManifestExclusion> exclusions =
                manifest.Exclusions
                    .OrderBy(item => item.StageId, StringComparer.Ordinal)
                    .ThenBy(item => item.CalculationJobId, StringComparer.Ordinal)
                    .ThenBy(item => item.LogicalPath, StringComparer.Ordinal)
                    .ThenBy(item => item.Category, StringComparer.Ordinal)
                    .ToList();

            if (exclusions.Count > 0)
            {
                blocks.Add(ReportSectionProviderHelpers.Table(
                    "file-index.exclusions",
                    "排除项",
                    new[]
                    {
                        "阶段",
                        "作业",
                        "路径",
                        "类别",
                        "文件数",
                        "总字节数",
                        "可重新生成",
                        "必要",
                        "原因"
                    },
                    exclusions.Select(item =>
                        ReportSectionProviderHelpers.ScientificRow(
                            new[]
                            {
                                ReportSectionProviderHelpers.ManifestReference(
                                    snapshot.RootWorkflowId)
                            },
                            item.StageId,
                            item.CalculationJobId,
                            item.LogicalPath,
                            item.Category,
                            item.FileCount.ToString(
                                CultureInfo.InvariantCulture),
                            item.TotalBytes.ToString(
                                CultureInfo.InvariantCulture),
                            ReportSectionProviderHelpers.FormatBool(
                                item.CanRegenerate),
                            ReportSectionProviderHelpers.FormatBool(
                                item.RequiredForCompleteness),
                            item.Reason))));
            }
        }

        return ReportSectionProviderHelpers.CreateSection(
            Id,
            Title,
            Order,
            "索引完整清单、已验证文件、排除项和下载许可。",
            blocks);
    }

    private static KeyValuePair<string, string> Pair(
        string key,
        int value)
    {
        return new KeyValuePair<string, string>(
            key,
            value.ToString(CultureInfo.InvariantCulture));
    }

    private static KeyValuePair<string, string> Pair(
        string key,
        long value)
    {
        return new KeyValuePair<string, string>(
            key,
            value.ToString(CultureInfo.InvariantCulture));
    }

    private static KeyValuePair<string, string> Pair(
        string key,
        bool value)
    {
        return new KeyValuePair<string, string>(
            key,
            value ? "true" : "false");
    }
}

internal sealed class ReproductionInfoReportSectionProvider
    : IReportSectionProvider
{
    public string Id => ReportSectionIds.ReproductionInfo;

    public string Title => "复现信息";

    public int Order => 1100;

    public ReportSection Build(ReportEvidenceSnapshot snapshot)
    {
        List<ReportContentBlock> blocks = new List<ReportContentBlock>();
        ReportContentBlock identityBlock =
            ReportSectionProviderHelpers.KeyValueGrid(
            "reproduction-info.identity",
            "快照与范围",
            new[]
            {
                Pair("快照标识", snapshot.SnapshotId),
                Pair("快照 SHA-256", snapshot.SnapshotSha256),
                Pair("根工作流", snapshot.RootWorkflowId),
                Pair("科学成果", snapshot.ResultId),
                Pair(
                    "包范围",
                    snapshot.Scope?.Kind.ToString() ?? string.Empty),
                Pair(
                    "冻结时间",
                    ReportSectionProviderHelpers.FormatDate(
                        snapshot.CreatedAt)),
                Pair(
                    "章节提供者版本",
                    ReportSectionProviderVersions.Current)
            });
        identityBlock.EvidenceReferences.Add(
            ReportSectionProviderHelpers.SnapshotReference(snapshot));
        blocks.Add(identityBlock);

        List<ReportDataRow> programRows = new List<ReportDataRow>();

        foreach (CalculationPoint point in snapshot.ScientificResult?
            .PointSet?.Points ?? new List<CalculationPoint>())
        {
            PointCalculationModel? model = point.CalculationModel;
            PointProgramData? programData = point.ProgramData;
            programRows.Add(ReportSectionProviderHelpers.ScientificRow(
                new[]
                {
                    ReportSectionProviderHelpers.PointReference(point.Id)
                },
                "ScientificPoint",
                point.Id,
                model?.Program ?? programData?.ProgramCode ?? string.Empty,
                model?.ProgramVersion ?? programData?.ProgramVersion
                    ?? string.Empty,
                model?.Method ?? string.Empty,
                model?.Basis ?? string.Empty,
                model?.Environment ?? string.Empty,
                point.Geometry?.CanonicalHash ?? string.Empty));
        }

        foreach (ReportJobEvidence job in snapshot.Jobs)
        {
            CalculationSpec? spec = job.Job?.Spec;
            List<ReportEvidenceReference> references =
                new List<ReportEvidenceReference>
                {
                    ReportSectionProviderHelpers.JobReference(job.JobId)
                };
            if (job.ParameterAudit != null)
            {
                references.Add(
                    ReportSectionProviderHelpers.ParameterAuditReference(
                        job.JobId));
            }

            programRows.Add(ReportSectionProviderHelpers.ScientificRow(
                references,
                "Job",
                job.JobId,
                spec?.Program ?? job.ParameterAudit?.Engine ?? string.Empty,
                string.Empty,
                spec?.Method ?? string.Empty,
                spec?.Basis ?? string.Empty,
                spec?.Solvent ?? string.Empty,
                job.ParameterAudit?.InputHash ?? string.Empty));
        }

        if (programRows.Count > 0)
        {
            blocks.Add(ReportSectionProviderHelpers.Table(
                "reproduction-info.programs",
                "程序与输入摘要",
                new[]
                {
                    "来源",
                    "标识",
                    "程序",
                    "版本",
                    "方法",
                    "基组",
                    "环境",
                    "输入摘要"
                },
                programRows));
        }

        List<ReportDataRow> fingerprintRows = snapshot.SourceFingerprints
            .OrderBy(item => item.SourceType, StringComparer.Ordinal)
            .ThenBy(item => item.SourceId, StringComparer.Ordinal)
            .Select(item => ReportSectionProviderHelpers.ScientificRow(
                new[]
                {
                    ReportSectionProviderHelpers.SourceReference(
                        item.SourceType,
                        item.SourceId)
                },
                item.SourceType,
                item.SourceId,
                item.Sha256,
                ReportSectionProviderHelpers.FormatDate(item.CapturedAt)))
            .ToList();

        if (fingerprintRows.Count > 0)
        {
            blocks.Add(ReportSectionProviderHelpers.Table(
                "reproduction-info.fingerprints",
                "证据来源指纹",
                new[] { "来源类型", "来源标识", "SHA-256", "读取时间" },
                fingerprintRows));
        }

        List<CalculationWorkflowArtifactManifestEntry> files =
            ReportSectionProviderHelpers.ManifestFiles(snapshot)
                .OrderBy(file => file.StageOrder)
                .ThenBy(file => file.CalculationJobId, StringComparer.Ordinal)
                .ThenBy(file => file.AttemptNumber)
                .ThenBy(file => file.ArtifactId, StringComparer.Ordinal)
                .ToList();

        if (files.Count > 0)
        {
            blocks.Add(ReportSectionProviderHelpers.Table(
                "reproduction-info.files",
                "文件复现证据",
                new[]
                {
                    "ArtifactId",
                    "状态",
                    "可复现",
                    "可下载",
                    "字节数",
                    "SHA-256",
                    "包内路径"
                },
                files.Select(file =>
                    ReportSectionProviderHelpers.ScientificRow(
                        new[]
                        {
                            ReportSectionProviderHelpers.ArtifactReference(
                                file)
                        },
                        file.ArtifactId,
                        file.Status.ToString(),
                        ReportSectionProviderHelpers.FormatBool(
                            file.Reproducible),
                        ReportSectionProviderHelpers.FormatBool(
                            file.IsDownloadAllowed),
                        ReportSectionProviderHelpers.FormatLength(
                            file.Length),
                        file.Sha256,
                        file.PackagePath))));
        }

        return ReportSectionProviderHelpers.CreateSection(
            Id,
            Title,
            Order,
            "提供程序、方法、输入摘要、来源指纹和文件摘要。",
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

internal sealed class KnownLimitationsReportSectionProvider
    : IReportSectionProvider
{
    public string Id => ReportSectionIds.KnownLimitations;

    public string Title => "已知局限";

    public int Order => 1200;

    public ReportSection Build(ReportEvidenceSnapshot snapshot)
    {
        List<Limitation> limitations = new List<Limitation>();

        limitations.Add(new Limitation
        {
            Code = "report.point-in-time",
            Impact = "Evidence",
            Detail = "报告只反映快照时点的持久化证据，不证明服务器文件在快照后未变化。"
        });

        if (snapshot.Completeness != ReportEvidenceCompleteness.Complete)
        {
            limitations.Add(new Limitation
            {
                Code = "evidence.completeness",
                Impact = "Report",
                Detail = "证据完整性为 " + snapshot.Completeness + "。"
            });
        }

        if (snapshot.ScientificConclusionStatus
            != ReportEvidenceSectionStatus.Complete)
        {
            limitations.Add(new Limitation
            {
                Code = "scientific-conclusion.incomplete",
                Impact = "Conclusion",
                Detail = "科学结论不完整；报告不能把计算历史等同于最终科学结论。"
            });
        }

        if (!snapshot.HasCalculationHistory)
        {
            limitations.Add(new Limitation
            {
                Code = "calculation-history.missing",
                Impact = "History",
                Detail = "没有冻结到根工作流计算历史。"
            });
        }
        else if (snapshot.CalculationHistoryStatus
            != ReportEvidenceSectionStatus.Complete)
        {
            limitations.Add(new Limitation
            {
                Code = "calculation-history.incomplete",
                Impact = "History",
                Detail = "计算历史证据不完整。"
            });
        }

        int blockingIssues = snapshot.Issues.Count(issue => issue.IsBlocking);
        if (blockingIssues > 0)
        {
            limitations.Add(new Limitation
            {
                Code = "evidence.blocking-issues",
                Impact = "Report",
                Detail = "存在 " + blockingIssues + " 个阻塞证据问题。"
            });
        }

        CalculationWorkflowArtifactManifest? manifest =
            snapshot.ArtifactManifest;
        if (manifest == null)
        {
            limitations.Add(new Limitation
            {
                Code = "artifact-manifest.missing",
                Impact = "Files",
                Detail = "没有完整文件清单，无法确认文件摘要和下载许可。"
            });
        }
        else if (manifest.Summary == null || !manifest.Summary.IsComplete)
        {
            limitations.Add(new Limitation
            {
                Code = "artifact-manifest.incomplete",
                Impact = "Files",
                Detail = "完整文件清单未通过完整性检查。"
            });
        }

        int requiredNotVerified = ReportSectionProviderHelpers
            .ManifestFiles(snapshot)
            .Count(file => file.RequiredForCompleteness
                && file.Status
                    != CalculationWorkflowArtifactManifestStatus
                        .VerifiedForAssembly);
        if (requiredNotVerified > 0)
        {
            limitations.Add(new Limitation
            {
                Code = "artifact.required.not-verified",
                Impact = "Files",
                Detail = "有 " + requiredNotVerified + " 个必要文件未通过校验。"
            });
        }

        int skippedStages = snapshot.Stages.Count(
            stage => stage.Status == CalculationWorkflowStageStatus.Skipped);
        if (skippedStages > 0)
        {
            limitations.Add(new Limitation
            {
                Code = "stage.skipped",
                Impact = "Workflow",
                Detail = "有 " + skippedStages + " 个阶段被明确跳过。"
            });
        }

        int failedOrCanceledJobs = snapshot.Jobs.Count(
            job => job.Job?.State == CalculationJobState.Failed
                || job.Job?.State == CalculationJobState.Canceled);
        if (failedOrCanceledJobs > 0)
        {
            limitations.Add(new Limitation
            {
                Code = "job.failed-or-canceled",
                Impact = "Workflow",
                Detail = "有 " + failedOrCanceledJobs + " 个失败或取消的作业。"
            });
        }

        int missingResults = snapshot.Jobs.Count(job => job.Result == null);
        if (missingResults > 0)
        {
            limitations.Add(new Limitation
            {
                Code = "result.missing",
                Impact = "History",
                Detail = "有 " + missingResults + " 个作业缺少规范化结果。"
            });
        }

        int missingAudits = snapshot.Jobs.Count(
            job => job.ParameterAudit == null);
        if (missingAudits > 0)
        {
            limitations.Add(new Limitation
            {
                Code = "parameter-audit.missing",
                Impact = "Reproduction",
                Detail = "有 " + missingAudits + " 个作业缺少参数审计。"
            });
        }

        int failedValidations = snapshot.Jobs.Count(
            job => job.Validation != null
                && (job.Validation.Status
                        == CalculationValidationStatus.Failed
                    || job.Validation.Status
                        == CalculationValidationStatus.NotEvaluated));
        if (failedValidations > 0)
        {
            limitations.Add(new Limitation
            {
                Code = "validation.not-passed",
                Impact = "Validation",
                Detail = "有 " + failedValidations
                    + " 个作业验证失败或尚未评估。"
            });
        }

        List<ReportDataRow> rows = limitations
            .OrderBy(item => item.Code, StringComparer.Ordinal)
            .Select(item => ReportSectionProviderHelpers.ScientificRow(
                new[]
                {
                    ReportSectionProviderHelpers.SnapshotReference(snapshot)
                },
                item.Code,
                item.Impact,
                item.Detail))
            .ToList();

        return ReportSectionProviderHelpers.CreateSection(
            Id,
            Title,
            Order,
            "列出报告、证据、文件、验证和复现方面可确认的限制。",
            new[]
            {
                ReportSectionProviderHelpers.Table(
                    "known-limitations.rows",
                    "局限清单",
                    new[] { "代码", "影响范围", "说明" },
                    rows)
            });
    }

    private sealed class Limitation
    {
        public string Code { get; set; } = string.Empty;

        public string Impact { get; set; } = string.Empty;

        public string Detail { get; set; } = string.Empty;
    }
}