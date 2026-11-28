using System.Globalization;
using System.Reflection;
using ChemSculptor.Compute;
using ChemSculptor.Reporting;
using ChemSculptor.ScientificData.Models;

namespace ChemSculptor.Core.Tests;

/// <summary>通用报告章节提供者及其领域无关性测试。</summary>
public class GenericReportSectionProviderTests
{
    private const string RootWorkflowId = "workflow-x";
    private const string StageId = CalculationWorkflowStageIds.Optimization;
    private const string JobA = "job-a";
    private const string JobB = "job-b";
    private const string ResultId = "result-x";
    private const string PointId = "point-a";

    private static readonly DateTimeOffset At =
        new DateTimeOffset(2026, 11, 28, 1, 0, 0, TimeSpan.Zero);

    /// <summary>默认提供者必须按固定顺序生成全部通用章节。</summary>
    [Fact]
    public void ComposesAllGenericSectionsInStableOrder()
    {
        ReportEvidenceSnapshot snapshot = CreateSnapshot();
        ReportSectionComposer composer = CreateComposer();

        ReportDocument first = composer.Compose(snapshot);
        ReportDocument second = composer.Compose(snapshot);

        Assert.Equal(
            ReportSectionIds.All,
            first.Sections.Select(section => section.Id));
        Assert.Equal(snapshot.SnapshotId, first.SnapshotId);
        Assert.Equal(snapshot.SnapshotSha256, first.SnapshotSha256);
        Assert.Equal(snapshot.RequestId, first.RequestId);
        Assert.Equal(snapshot.ResultId, first.ResultId);
        Assert.Equal(snapshot.CreatedAt, first.CreatedAt);
        Assert.StartsWith("report-", first.DocumentId);
        Assert.Equal("true", first.Metadata["report.renderer.independent"]);
        Assert.Equal("true", first.Metadata["report.workflow.independent"]);
        Assert.Equal(first.DocumentId, second.DocumentId);
        Assert.Equal(
            ReportContractSerializer.Serialize(first),
            ReportContractSerializer.Serialize(second));
    }

    /// <summary>科学成果缺失时仍要生成计算历史章节并记录局限。</summary>
    [Fact]
    public void ComposesCalculationHistoryWithoutScientificResult()
    {
        ReportEvidenceSnapshot snapshot = CreateSnapshot(
            includeScientificResult: false);
        ReportDocument document = CreateComposer().Compose(snapshot);

        ReportSection overview = Section(
            document,
            ReportSectionIds.CaseOverview);
        Assert.Contains(
            overview.Blocks,
            block => block.Kind == ReportContentBlockKind.MissingData);
        Assert.Contains("科学成果不完整", document.Summary);

        string limitations = Flatten(Section(
            document,
            ReportSectionIds.KnownLimitations));
        Assert.Contains("scientific-conclusion.incomplete", limitations);
        Assert.Contains("report.point-in-time", limitations);
    }

    /// <summary>输入、设置和时间线只使用通用证据模型。</summary>
    [Fact]
    public void UsesGenericEvidenceForInputsSettingsAndTimeline()
    {
        ReportDocument document = CreateComposer().Compose(CreateSnapshot());

        string inputs = Flatten(Section(
            document,
            ReportSectionIds.InputIdentification));
        Assert.Contains(PointId, inputs);
        Assert.Contains("artifact-input", inputs);
        Assert.Contains("input/geometry.xyz", inputs);

        string settings = Flatten(Section(
            document,
            ReportSectionIds.CalculationSettings));
        Assert.Contains("MethodX", settings);
        Assert.Contains("BasisX", settings);
        Assert.Contains("parameter-x", settings);
        Assert.Contains("keyword-x", settings);

        ReportSection timeline = Section(
            document,
            ReportSectionIds.ExecutionTimeline);
        ReportContentBlock table = Assert.Single(
            timeline.Blocks,
            block => block.Id == "execution-timeline.events");
        List<string> timestamps = table.Rows
            .Select(row => row.Cells[0])
            .ToList();
        Assert.Equal(
            timestamps.OrderBy(value => value, StringComparer.Ordinal),
            timestamps);
        Assert.Contains("StageStarted", Flatten(timeline));
        Assert.Contains("JobCompleted", Flatten(timeline));
    }

    /// <summary>阶段、作业和恢复章节要反映失败与恢复关系。</summary>
    [Fact]
    public void ReportsStageJobAndRecoveryEvidence()
    {
        ReportDocument document = CreateComposer().Compose(CreateSnapshot());

        string stages = Flatten(Section(
            document,
            ReportSectionIds.StageDetails));
        Assert.Contains("Skipped", stages);
        Assert.Contains("frequency", stages);
        Assert.Contains("not requested", stages);

        string jobs = Flatten(Section(
            document,
            ReportSectionIds.JobStatus));
        Assert.Contains(JobA, jobs);
        Assert.Contains(JobB, jobs);
        Assert.Contains("Failed", jobs);
        Assert.Contains("ScfNotConverged", jobs);

        string recovery = Flatten(Section(
            document,
            ReportSectionIds.Recovery));
        Assert.Contains(JobB, recovery);
        Assert.Contains(JobA, recovery);
        Assert.Contains("plan-b", recovery);
        Assert.Contains("CorrectionPlanId", recovery);
    }

    /// <summary>验证与异常章节要聚合所有通用证据问题。</summary>
    [Fact]
    public void AggregatesValidationAndAnomalyEvidence()
    {
        ReportDocument document = CreateComposer().Compose(CreateSnapshot());

        string validation = Flatten(Section(
            document,
            ReportSectionIds.Validation));
        Assert.Contains("Passed", validation);
        Assert.Contains("Failed", validation);
        Assert.Contains("geometry.ok", validation);
        Assert.Contains("check-required", validation);

        string anomalies = Flatten(Section(
            document,
            ReportSectionIds.Anomalies));
        Assert.Contains(ReportEvidenceIssueCodes.RequiredArtifactNotVerified, anomalies);
        Assert.Contains("validation.failed", anomalies);
        Assert.Contains("scf.not-converged", anomalies);
        Assert.Contains("manifest.file.hash-mismatch", anomalies);
    }

    /// <summary>文件索引保留全部状态，局限章节从证据推导。</summary>
    [Fact]
    public void FileIndexAndLimitationsKeepNonVerifiedEvidence()
    {
        ReportDocument document = CreateComposer().Compose(CreateSnapshot());

        string files = Flatten(Section(
            document,
            ReportSectionIds.FileIndex));
        Assert.Contains("VerifiedForAssembly", files);
        Assert.Contains("Missing", files);
        Assert.Contains("HashMismatch", files);
        Assert.Contains("ExcludedByPolicy", files);
        Assert.Contains("artifact-missing", files);
        Assert.Contains("artifact-hash", files);

        string limitations = Flatten(Section(
            document,
            ReportSectionIds.KnownLimitations));
        Assert.Contains("artifact-manifest.incomplete", limitations);
        Assert.Contains("artifact.required.not-verified", limitations);
        Assert.Contains("stage.skipped", limitations);
        Assert.Contains("job.failed-or-canceled", limitations);
        Assert.Contains("parameter-audit.missing", limitations);
        Assert.Contains("validation.not-passed", limitations);
    }

    /// <summary>复现章节要包含快照、输入和来源指纹摘要。</summary>
    [Fact]
    public void ReproductionInfoIncludesHashesAndFingerprints()
    {
        ReportDocument document = CreateComposer().Compose(CreateSnapshot());

        string reproduction = Flatten(Section(
            document,
            ReportSectionIds.ReproductionInfo));
        Assert.Contains(new string('a', 64), reproduction);
        Assert.Contains(new string('c', 64), reproduction);
        Assert.Contains("source-scientific", reproduction);
        Assert.Contains("source-job", reproduction);
        Assert.Contains("ProgramX", reproduction);
        Assert.Contains("1.0", reproduction);
    }

    /// <summary>请求章节过滤要稳定，未知章节只记录而不失败。</summary>
    [Fact]
    public void FiltersRequestedSectionsAndRecordsUnknownIds()
    {
        ReportEvidenceSnapshot snapshot = CreateSnapshot();
        snapshot.Request.RequestedSectionIds = new List<string>
        {
            ReportSectionIds.KnownLimitations,
            ReportSectionIds.CaseOverview,
            "unknown-section"
        };

        ReportDocument document = CreateComposer().Compose(snapshot);

        Assert.Equal(
            new[]
            {
                ReportSectionIds.CaseOverview,
                ReportSectionIds.KnownLimitations
            },
            document.Sections.Select(section => section.Id));
        Assert.Equal(
            "unknown-section",
            document.Metadata["report.unknown.section.ids"]);
        Assert.Equal("2", document.Metadata["report.section.count"]);
    }

    /// <summary>同一组提供者必须能处理不同 Workflow 形状。</summary>
    [Fact]
    public void SameProvidersComposeDifferentWorkflowShapes()
    {
        ReportEvidenceSnapshot first = CreateSnapshot();
        ReportEvidenceSnapshot second = CreateSnapshot(
            stageType: "custom-workflow-stage",
            taskType: CalculationTaskType.Frequency,
            program: "ProgramY",
            goal: "custom goal");

        ReportSectionComposer composer = CreateComposer();
        ReportDocument firstDocument = composer.Compose(first);
        ReportDocument secondDocument = composer.Compose(second);

        Assert.Equal(
            firstDocument.Sections.Select(section => section.Id),
            secondDocument.Sections.Select(section => section.Id));
        Assert.Contains(
            "custom-workflow-stage",
            Flatten(Section(
                secondDocument,
                ReportSectionIds.StageDetails)));
        Assert.Contains(
            "ProgramY",
            Flatten(Section(
                secondDocument,
                ReportSectionIds.CalculationSettings)));
    }

    /// <summary>所有科学数值行和科学陈述都必须带证据引用。</summary>
    [Fact]
    public void AllScientificContentCarriesEvidenceReferences()
    {
        ReportDocument document = CreateComposer().Compose(CreateSnapshot());

        foreach (ReportSection section in document.Sections)
        {
            foreach (ReportContentBlock block in section.Blocks)
            {
                if (block.IsScientificClaim)
                {
                    Assert.NotEmpty(block.EvidenceReferences);
                }

                foreach (ReportDataRow row in block.Rows
                    .Where(row => row.IsScientificValue))
                {
                    Assert.NotEmpty(row.EvidenceReferences);
                }
            }
        }

        ReportSection stageResults = Section(
            document,
            ReportSectionIds.StageResults);
        ReportContentBlock jobResults = Assert.Single(
            stageResults.Blocks,
            block => block.Id == "stage-results.jobs");
        Assert.Contains(jobResults.Rows, row => row.IsScientificValue);
        Assert.Contains(
            jobResults.Rows.SelectMany(row => row.EvidenceReferences),
            reference => reference.EvidenceId == "result:job-a");
    }

    /// <summary>固定快照必须渲染为字节一致的 UTF-8 Markdown。</summary>
    [Fact]
    public async Task RendersByteIdenticalMarkdownForFixedSnapshot()
    {
        ReportDocument document = CreateComposer().Compose(CreateSnapshot());
        ReportMarkdownRenderer renderer = new ReportMarkdownRenderer();

        string first = renderer.Render(document);
        string second = renderer.Render(document);

        Assert.Equal(first, second);
        Assert.DoesNotContain("\r", first);
        Assert.EndsWith("\n", first);
        Assert.Contains("## 1. 输入识别", first);
        Assert.Contains("## 2. 计算设定", first);
        Assert.Contains("## 3. 各阶段结果", first);
        Assert.Contains("## 4. 异常与修正", first);
        Assert.Contains("## 5. 文件位置", first);
        Assert.Contains("## 6. 复现方法", first);
        Assert.Contains("## 7. 局限", first);
        Assert.Contains("job:job-a", first);
        Assert.Contains("artifact:artifact-output", first);
        Assert.Contains("validation:job-a", first);
        Assert.Contains("附录 E：证据引用审计", first);

        string filePath = Path.Combine(
            Path.GetTempPath(),
            "chemsculptor-report-" + Guid.NewGuid().ToString("N") + ".md");
        try
        {
            await renderer.RenderToFileAsync(document, filePath);
            byte[] firstBytes = await File.ReadAllBytesAsync(filePath);

            await renderer.RenderToFileAsync(document, filePath);
            byte[] secondBytes = await File.ReadAllBytesAsync(filePath);

            Assert.Equal(firstBytes, secondBytes);
            Assert.False(
                firstBytes.Length >= 3
                && firstBytes[0] == 0xEF
                && firstBytes[1] == 0xBB
                && firstBytes[2] == 0xBF);
        }
        finally
        {
            if (File.Exists(filePath))
            {
                File.Delete(filePath);
            }
        }
    }

    /// <summary>没有证据引用的科学陈述不得输出为科学结论。</summary>
    [Fact]
    public void SuppressesScientificClaimsWithoutEvidenceReferences()
    {
        ReportDocument document = CreateComposer().Compose(CreateSnapshot());
        ReportSection overview = Section(
            document,
            ReportSectionIds.CaseOverview);
        ReportContentBlock claim = new ReportContentBlock
        {
            Id = "unsupported.claim",
            Kind = ReportContentBlockKind.Paragraph,
            Title = "不可证明的解释",
            Text = "SENTINEL_UNSUPPORTED_SCIENTIFIC_CLAIM",
            IsScientificClaim = true
        };
        overview.Blocks.Add(claim);

        ReportMarkdownRenderer renderer = new ReportMarkdownRenderer();
        string suppressed = renderer.Render(document);

        Assert.DoesNotContain(
            "SENTINEL_UNSUPPORTED_SCIENTIFIC_CLAIM",
            suppressed);
        Assert.Contains("未作为科学结论输出的内容", suppressed);
        Assert.Contains("unsupported.claim", suppressed);

        claim.EvidenceReferences.Add(new ReportEvidenceReference
        {
            EvidenceId = "test:evidence",
            EvidenceType = "TestEvidence",
            SourceId = "test-evidence"
        });
        string supported = renderer.Render(document);

        Assert.Contains(
            "SENTINEL_UNSUPPORTED_SCIENTIFIC_CLAIM",
            supported);
        Assert.Contains("test:evidence", supported);
    }

    /// <summary>没有证据引用的科学数值行不得输出为科学结果。</summary>
    [Fact]
    public void SuppressesScientificTableRowsWithoutEvidenceReferences()
    {
        ReportDocument document = CreateComposer().Compose(CreateSnapshot());
        ReportSection overview = Section(
            document,
            ReportSectionIds.CaseOverview);
        ReportContentBlock table = new ReportContentBlock
        {
            Id = "unsupported.numeric-table",
            Kind = ReportContentBlockKind.Table,
            Title = "未引用数值",
            Columns = new List<string> { "数值" }
        };
        ReportDataRow row = new ReportDataRow
        {
            IsScientificValue = true
        };
        row.Cells.Add("SENTINEL_UNREFERENCED_NUMBER");
        table.Rows.Add(row);
        overview.Blocks.Add(table);

        ReportMarkdownRenderer renderer = new ReportMarkdownRenderer();
        string suppressed = renderer.Render(document);

        Assert.DoesNotContain("SENTINEL_UNREFERENCED_NUMBER", suppressed);
        Assert.Contains("科学数值行缺少证据引用", suppressed);

        row.EvidenceReferences.Add(new ReportEvidenceReference
        {
            EvidenceId = "result:test",
            EvidenceType = "CalculationResult",
            SourceId = "test"
        });
        string supported = renderer.Render(document);

        Assert.Contains("SENTINEL_UNREFERENCED_NUMBER", supported);
        Assert.Contains("result:test", supported);
    }

    /// <summary>报告程序集不得引用吸收光谱、NTO 或 Gaussian 专用类型。</summary>
    [Fact]
    public void ReportingAssemblyHasNoDomainSpecificTypeReferences()
    {
        Assembly assembly = typeof(ReportSectionComposer).Assembly;
        HashSet<Type> visited = new HashSet<Type>();

        foreach (Type type in assembly.GetTypes())
        {
            AssertNoDomainType(type, visited);
        }
    }

    private static ReportSectionComposer CreateComposer()
    {
        return new ReportSectionComposer(
            DefaultReportSectionProviders.Create());
    }

    private static ReportSection Section(
        ReportDocument document,
        string id)
    {
        return Assert.Single(
            document.Sections,
            section => section.Id == id);
    }

    private static string Flatten(ReportSection section)
    {
        List<string> values = new List<string>();
        foreach (ReportContentBlock block in section.Blocks)
        {
            values.Add(block.Id);
            values.Add(block.Title);
            values.Add(block.Text);
            values.AddRange(block.Values.SelectMany(
                pair => new[] { pair.Key, pair.Value }));
            values.AddRange(block.Columns);
            values.AddRange(block.Rows.SelectMany(row => row.Cells));
        }

        return string.Join("\n", values);
    }

    private static void AssertNoDomainType(
        Type type,
        HashSet<Type> visited)
    {
        if (!visited.Add(type))
        {
            return;
        }

        string fullName = type.FullName ?? type.Name;
        Assert.DoesNotContain(
            "AbsorptionSpectrum",
            fullName,
            StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(
            "Gaussian",
            fullName,
            StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(
            "NtoModels",
            fullName,
            StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(
            "Absorption",
            type.Name,
            StringComparison.OrdinalIgnoreCase);
        Assert.False(
            type.Name.StartsWith("Nto", StringComparison.Ordinal),
            "报告程序集不得引用 NTO 专用类型：" + fullName);

        if (type.HasElementType && type.GetElementType() is Type element)
        {
            AssertNoDomainType(element, visited);
        }

        if (type.IsGenericType)
        {
            foreach (Type argument in type.GetGenericArguments())
            {
                AssertNoDomainType(argument, visited);
            }
        }

        if (type.BaseType != null)
        {
            AssertNoDomainType(type.BaseType, visited);
        }

        foreach (Type contract in type.GetInterfaces())
        {
            AssertNoDomainType(contract, visited);
        }

        const BindingFlags flags = BindingFlags.Public
            | BindingFlags.NonPublic
            | BindingFlags.Instance
            | BindingFlags.Static
            | BindingFlags.DeclaredOnly;

        foreach (FieldInfo field in type.GetFields(flags))
        {
            AssertNoDomainType(field.FieldType, visited);
        }

        foreach (PropertyInfo property in type.GetProperties(flags))
        {
            AssertNoDomainType(property.PropertyType, visited);
        }

        foreach (MethodInfo method in type.GetMethods(flags))
        {
            AssertNoDomainType(method.ReturnType, visited);
            foreach (ParameterInfo parameter in method.GetParameters())
            {
                AssertNoDomainType(parameter.ParameterType, visited);
            }
        }
    }

    private static ReportEvidenceSnapshot CreateSnapshot(
        bool includeScientificResult = true,
        string stageType = CalculationWorkflowStageIds.Optimization,
        CalculationTaskType taskType = CalculationTaskType.Optimization,
        string program = "ProgramX",
        string goal = "generic workflow goal")
    {
        ReportPackageScope scope =
            ReportPackageScope.CreateCalculationRunArchive(
                RootWorkflowId,
                ResultId);
        ReportPackageRequest request = new ReportPackageRequest
        {
            RequestId = "request-x",
            ResultId = ResultId,
            Scope = scope,
            Profile = ReportPackageProfile.Archive,
            RequestedAt = At
        };

        CalculationWorkflowEvidenceLedger ledger = CreateLedger(
            stageType,
            taskType,
            program,
            goal);
        CalculationWorkflowCausalityGraph causality = CreateCausality();
        CalculationWorkflowArtifactManifest manifest = CreateManifest();
        List<ReportJobEvidence> jobs = CreateJobs(taskType, program);
        List<ReportArtifactEvidence> artifacts = manifest.Files
            .Where(file => file.Status
                == CalculationWorkflowArtifactManifestStatus
                    .VerifiedForAssembly)
            .Select(CreateArtifactEvidence)
            .ToList();

        ReportEvidenceSnapshot snapshot = new ReportEvidenceSnapshot
        {
            SnapshotId = "evidence-0123456789abcdef0123456789abcdef",
            SnapshotSha256 = new string('a', 64),
            RequestId = request.RequestId,
            ResultId = ResultId,
            RootWorkflowId = RootWorkflowId,
            Scope = scope,
            Request = request,
            ScientificResult = includeScientificResult
                ? CreateScientificResult()
                : null,
            ScientificConclusionStatus = includeScientificResult
                ? ReportEvidenceSectionStatus.Complete
                : ReportEvidenceSectionStatus.Incomplete,
            HasCalculationHistory = true,
            CalculationHistoryStatus = ReportEvidenceSectionStatus.Incomplete,
            WorkflowLedger = ledger,
            Stages = ledger.Stages,
            Causality = causality,
            ArtifactManifest = manifest,
            Artifacts = artifacts,
            Jobs = jobs,
            SourceFingerprints = new List<ReportSourceFingerprint>
            {
                new ReportSourceFingerprint
                {
                    SourceType = "job",
                    SourceId = "source-job",
                    Sha256 = new string('d', 64),
                    CapturedAt = At
                },
                new ReportSourceFingerprint
                {
                    SourceType = "scientific-result",
                    SourceId = "source-scientific",
                    Sha256 = new string('c', 64),
                    CapturedAt = At
                }
            },
            Issues = new List<ReportEvidenceIssue>
            {
                new ReportEvidenceIssue
                {
                    Code = ReportEvidenceIssueCodes.RequiredArtifactNotVerified,
                    Severity = ReportEvidenceIssueSeverity.Error,
                    ReferenceId = "artifact-missing",
                    Message = "required artifact missing",
                    IsBlocking = true
                },
                new ReportEvidenceIssue
                {
                    Code = ReportEvidenceIssueCodes.RootWorkflowConflict,
                    Severity = ReportEvidenceIssueSeverity.Error,
                    ReferenceId = "workflow-y",
                    Message = "root conflict",
                    IsBlocking = false
                }
            },
            Completeness = ReportEvidenceCompleteness.Partial,
            CreatedAt = At
        };

        return snapshot;
    }

    private static CalculationWorkflowEvidenceLedger CreateLedger(
        string stageType,
        CalculationTaskType taskType,
        string program,
        string goal)
    {
        CalculationWorkflowEvidenceLedger ledger =
            new CalculationWorkflowEvidenceLedger
            {
                RootWorkflowId = RootWorkflowId,
                SessionId = "session-x",
                Goal = goal,
                Status = CalculationWorkflowEvidenceStatus.Failed,
                CreatedAt = At,
                UpdatedAt = At.AddMinutes(5)
            };

        CalculationWorkflowStageEvidence optimization =
            new CalculationWorkflowStageEvidence
            {
                StageId = StageId,
                StageType = stageType,
                Order = 1,
                Status = CalculationWorkflowStageStatus.Failed,
                StartedAt = At.AddMinutes(1),
                CompletedAt = At.AddMinutes(3),
                JobAttemptIds = new List<string> { JobA, JobB }
            };
        optimization.Diagnostics.Add(new CalculationDiagnostic
        {
            Severity = CalculationDiagnosticSeverity.Warning,
            Code = "stage.recovered",
            Message = "stage contains recovery attempt"
        });

        CalculationWorkflowStageEvidence frequency =
            new CalculationWorkflowStageEvidence
            {
                StageId = "frequency",
                StageType = "frequency",
                Order = 2,
                Status = CalculationWorkflowStageStatus.Skipped,
                SkippedReason = "not requested"
            };

        ledger.Stages.Add(optimization);
        ledger.Stages.Add(frequency);
        ledger.JobAttempts.Add(CreateAttempt(
            JobA,
            StageId,
            0,
            string.Empty,
            CalculationJobState.Parsed,
            taskType,
            program,
            At.AddMinutes(1),
            At.AddMinutes(2)));
        ledger.JobAttempts.Add(CreateAttempt(
            JobB,
            StageId,
            1,
            JobA,
            CalculationJobState.Failed,
            taskType,
            program,
            At.AddMinutes(2),
            At.AddMinutes(3)));
        return ledger;
    }

    private static CalculationWorkflowJobAttemptEvidence CreateAttempt(
        string jobId,
        string stageId,
        int attempt,
        string parentJobId,
        CalculationJobState state,
        CalculationTaskType taskType,
        string program,
        DateTimeOffset startedAt,
        DateTimeOffset completedAt)
    {
        return new CalculationWorkflowJobAttemptEvidence
        {
            CalculationJobId = jobId,
            StageId = stageId,
            AttemptNumber = attempt,
            ParentJobId = parentJobId,
            State = state,
            TaskType = taskType,
            Program = program,
            CorrectionPlanId = jobId == JobB ? "plan-b" : string.Empty,
            CreatedAt = startedAt,
            StartedAt = startedAt,
            CompletedAt = completedAt,
            UpdatedAt = completedAt
        };
    }

    private static CalculationWorkflowCausalityGraph CreateCausality()
    {
        CalculationWorkflowCausalityGraph graph =
            new CalculationWorkflowCausalityGraph
            {
                RootWorkflowId = RootWorkflowId,
                CapturedAt = At
            };
        graph.Nodes.Add(new CalculationWorkflowCausalityNode
        {
            NodeId = "node-stage",
            NodeKind = CalculationWorkflowCausalityNodeKind.Stage,
            StageId = StageId,
            Status = "Failed",
            StageOrder = 1
        });
        graph.Nodes.Add(new CalculationWorkflowCausalityNode
        {
            NodeId = "node-a",
            NodeKind = CalculationWorkflowCausalityNodeKind.JobAttempt,
            JobId = JobA,
            Status = "Parsed",
            StageOrder = 1
        });
        graph.Nodes.Add(new CalculationWorkflowCausalityNode
        {
            NodeId = "node-b",
            NodeKind = CalculationWorkflowCausalityNodeKind.JobAttempt,
            JobId = JobB,
            Status = "Failed",
            StageOrder = 1,
            ParentJobId = JobA,
            CorrectionPlanId = "plan-b"
        });
        graph.Edges.Add(new CalculationWorkflowCausalityEdge
        {
            EdgeId = "edge-contains-a",
            EdgeKind = CalculationWorkflowCausalityEdgeKind.StageContainsJob,
            FromNodeId = "node-stage",
            ToNodeId = "node-a",
            EvidenceKind = CalculationWorkflowCausalityEvidenceKind
                .StageJobReference,
            SourceField = "Stages[].JobAttemptIds",
            IsRequired = true
        });
        graph.Edges.Add(new CalculationWorkflowCausalityEdge
        {
            EdgeId = "edge-recovery",
            EdgeKind = CalculationWorkflowCausalityEdgeKind.JobRecoveryOfJob,
            FromNodeId = "node-a",
            ToNodeId = "node-b",
            EvidenceKind = CalculationWorkflowCausalityEvidenceKind
                .CorrectionPlanId,
            SourceField = "CorrectionPlanId",
            IsRequired = true
        });
        return graph;
    }

    private static CalculationWorkflowArtifactManifest CreateManifest()
    {
        CalculationWorkflowArtifactManifest manifest =
            new CalculationWorkflowArtifactManifest
            {
                RootWorkflowId = RootWorkflowId,
                SourceDiscoveryCapturedAt = At,
                CapturedAt = At
            };
        manifest.Files.Add(CreateManifestEntry(
            "artifact-input",
            JobA,
            CalculationWorkflowArtifactRole.SourceInput,
            CalculationWorkflowArtifactManifestStatus.VerifiedForAssembly,
            true,
            "input/geometry.xyz",
            '3'));
        manifest.Files.Add(CreateManifestEntry(
            "artifact-output",
            JobA,
            CalculationWorkflowArtifactRole.PrimaryOutput,
            CalculationWorkflowArtifactManifestStatus.VerifiedForAssembly,
            true,
            "run/output.log",
            '4'));
        manifest.Files.Add(CreateManifestEntry(
            "artifact-missing",
            JobB,
            CalculationWorkflowArtifactRole.PrimaryOutput,
            CalculationWorkflowArtifactManifestStatus.Missing,
            true,
            "run/missing.log",
            '0'));
        manifest.Files.Add(CreateManifestEntry(
            "artifact-hash",
            JobB,
            CalculationWorkflowArtifactRole.ConsoleOutput,
            CalculationWorkflowArtifactManifestStatus.HashMismatch,
            false,
            "run/console.txt",
            '5'));
        manifest.Files.Add(CreateManifestEntry(
            "artifact-excluded",
            JobB,
            CalculationWorkflowArtifactRole.ConsoleOutput,
            CalculationWorkflowArtifactManifestStatus.ExcludedByPolicy,
            false,
            "run/scratch.tmp",
            '0'));
        manifest.Exclusions.Add(new CalculationWorkflowArtifactManifestExclusion
        {
            StageId = StageId,
            CalculationJobId = JobB,
            LogicalPath = "run/scratch.tmp",
            Category = "scratch",
            FileCount = 1,
            TotalBytes = 0,
            Reason = "temporary",
            CanRegenerate = true,
            RequiredForCompleteness = false
        });
        manifest.Issues.Add(new CalculationWorkflowArtifactManifestIssue
        {
            Code = "manifest.file.hash-mismatch",
            Message = "hash mismatch",
            Severity = CalculationWorkflowArtifactManifestIssueSeverity.Error,
            ArtifactId = "artifact-hash",
            StageId = StageId,
            CalculationJobId = JobB,
            LogicalPath = "run/console.txt",
            PackagePath = "process/run/console.txt"
        });
        manifest.Summary.FileCount = manifest.Files.Count;
        manifest.Summary.VerifiedCount = 2;
        manifest.Summary.RequiredFileCount = 3;
        manifest.Summary.RequiredVerifiedCount = 2;
        manifest.Summary.ExcludedCount = 1;
        manifest.Summary.MissingCount = 1;
        manifest.Summary.HashMismatchCount = 1;
        manifest.Summary.TotalBytes = 320;
        manifest.Summary.ErrorCount = 1;
        manifest.Summary.WarningCount = 1;
        manifest.Summary.IsComplete = false;
        return manifest;
    }

    private static CalculationWorkflowArtifactManifestEntry
        CreateManifestEntry(
            string artifactId,
            string jobId,
            CalculationWorkflowArtifactRole role,
            CalculationWorkflowArtifactManifestStatus status,
            bool required,
            string logicalPath,
            char hashCharacter)
    {
        bool verified = status
            == CalculationWorkflowArtifactManifestStatus.VerifiedForAssembly;
        return new CalculationWorkflowArtifactManifestEntry
        {
            ArtifactId = artifactId,
            StageId = StageId,
            StageOrder = 1,
            CalculationJobId = jobId,
            AttemptNumber = jobId == JobB ? 1 : 0,
            LogicalPath = logicalPath,
            PackagePath = "process/stages/01-optimization/jobs/"
                + jobId
                + "/"
                + logicalPath,
            Role = role,
            SourceType = CalculationWorkflowArtifactSourceKind.ExistingFile,
            SourceReferenceId = artifactId,
            MediaType = "text/plain; charset=utf-8",
            Status = status,
            Length = verified ? 128 : null,
            Sha256 = verified ? new string(hashCharacter, 64) : string.Empty,
            RequiredForCompleteness = required,
            Reproducible = verified && role
                == CalculationWorkflowArtifactRole.PrimaryOutput,
            IsDownloadAllowed = verified,
            Message = status.ToString()
        };
    }

    private static ReportArtifactEvidence CreateArtifactEvidence(
        CalculationWorkflowArtifactManifestEntry file)
    {
        return new ReportArtifactEvidence
        {
            ArtifactId = file.ArtifactId,
            StageId = file.StageId,
            StageOrder = file.StageOrder,
            CalculationJobId = file.CalculationJobId,
            AttemptNumber = file.AttemptNumber,
            Role = file.Role,
            RelativePath = file.LogicalPath,
            PackagePath = file.PackagePath,
            Length = file.Length,
            MediaType = file.MediaType,
            Sha256 = file.Sha256,
            SourceType = file.SourceType,
            SourceReferenceId = file.SourceReferenceId,
            RequiredForCompleteness = file.RequiredForCompleteness,
            Reproducible = file.Reproducible,
            IsDownloadAllowed = file.IsDownloadAllowed,
            Status = file.Status
        };
    }

    private static List<ReportJobEvidence> CreateJobs(
        CalculationTaskType taskType,
        string program)
    {
        CalculationJob jobA = CreateJob(
            JobA,
            string.Empty,
            0,
            string.Empty,
            CalculationJobState.Parsed,
            taskType,
            program);
        CalculationJob jobB = CreateJob(
            JobB,
            JobA,
            1,
            "plan-b",
            CalculationJobState.Failed,
            taskType,
            program);

        return new List<ReportJobEvidence>
        {
            new ReportJobEvidence
            {
                JobId = JobA,
                Relationship = "original",
                Relationships = new List<string> { "original" },
                StageId = StageId,
                IsIndexed = true,
                AttemptNumber = 0,
                ManifestStatus = CalculationWorkflowJobManifestStatus.Present,
                Job = jobA,
                Result = CreateResult(jobA, true),
                Validation = CreateValidation(true),
                ParameterAudit = CreateParameterAudit(JobA, taskType)
            },
            new ReportJobEvidence
            {
                JobId = JobB,
                Relationship = "recovery",
                Relationships = new List<string> { "recovery" },
                StageId = StageId,
                IsIndexed = true,
                ParentJobId = JobA,
                AttemptNumber = 1,
                ManifestStatus = CalculationWorkflowJobManifestStatus.Present,
                Job = jobB,
                Result = CreateResult(jobB, false),
                Validation = CreateValidation(false),
                ParameterAudit = null
            }
        };
    }

    private static CalculationJob CreateJob(
        string jobId,
        string parentJobId,
        int attempt,
        string correctionPlanId,
        CalculationJobState state,
        CalculationTaskType taskType,
        string program)
    {
        return new CalculationJob
        {
            JobId = jobId,
            TaskId = "task-x",
            SessionId = "session-x",
            WorkflowId = "workflow-local",
            RootWorkflowId = RootWorkflowId,
            EvidenceStageId = StageId,
            ParentJobId = parentJobId,
            AttemptNumber = attempt,
            CorrectionPlanId = correctionPlanId,
            GeometryId = "geometry-x",
            Goal = "generic goal",
            State = state,
            Spec = new CalculationSpec
            {
                TaskType = taskType,
                Program = program,
                Method = "MethodX",
                Basis = "BasisX",
                Charge = 0,
                Multiplicity = 1,
                Solvent = "water",
                TargetStateLabel = "S0"
            },
            WorkspaceDirectory = "/server/jobs/" + jobId,
            RunDirectory = "/server/jobs/" + jobId + "/run",
            SourceInputFilePath = "/server/jobs/" + jobId + "/input.xyz",
            InputFilePath = "/server/jobs/" + jobId + "/run/input.inp",
            OutputFilePath = "/server/jobs/" + jobId + "/run/output.log",
            CreatedAt = At.AddMinutes(1),
            StartedAt = At.AddMinutes(1),
            CompletedAt = At.AddMinutes(2),
            Diagnostics = new List<CalculationDiagnostic>
            {
                new CalculationDiagnostic
                {
                    Severity = CalculationDiagnosticSeverity.Info,
                    Code = "job.note",
                    Message = "generic job note"
                }
            }
        };
    }

    private static CalculationResult CreateResult(
        CalculationJob job,
        bool passed)
    {
        return new CalculationResult
        {
            JobId = job.JobId,
            Energy = passed ? -10.5 : null,
            EnergyUnit = "Hartree",
            NormalTermination = passed,
            ScfConverged = passed,
            ScfIterations = passed ? 8 : 25,
            FailureKind = passed
                ? CalculationFailureKind.None
                : CalculationFailureKind.ScfNotConverged,
            Program = job.Spec.Program,
            Method = job.Spec.Method,
            Basis = job.Spec.Basis,
            Charge = job.Spec.Charge,
            Multiplicity = job.Spec.Multiplicity,
            OutputFilePath = job.OutputFilePath,
            Diagnostics = new List<CalculationDiagnostic>
            {
                new CalculationDiagnostic
                {
                    Severity = passed
                        ? CalculationDiagnosticSeverity.Info
                        : CalculationDiagnosticSeverity.Error,
                    Code = passed ? "result.ok" : "scf.not-converged",
                    Message = passed ? "ok" : "SCF failed"
                }
            }
        };
    }

    private static CalculationValidationReport CreateValidation(bool passed)
    {
        return new CalculationValidationReport
        {
            Passed = passed,
            Status = passed
                ? CalculationValidationStatus.Passed
                : CalculationValidationStatus.Failed,
            Summary = passed ? "ok" : "failed",
            ValidatorName = "generic-validator",
            ValidatedAt = At.AddMinutes(4),
            Checks = new List<CalculationValidationCheck>
            {
                new CalculationValidationCheck
                {
                    Code = "check-required",
                    Description = "required check",
                    Passed = passed,
                    Severity = passed
                        ? CalculationDiagnosticSeverity.Info
                        : CalculationDiagnosticSeverity.Error,
                    Requirement = CalculationValidationRequirement.Required,
                    Scope = CalculationValidationScope.Numerical,
                    Message = passed ? "passed" : "failed"
                }
            },
            Issues = passed
                ? new List<CalculationValidationIssue>()
                : new List<CalculationValidationIssue>
                {
                    new CalculationValidationIssue
                    {
                        Severity = CalculationDiagnosticSeverity.Error,
                        Code = "validation.failed",
                        Message = "validation failed"
                    }
                }
        };
    }

    private static CalculationParameterAudit CreateParameterAudit(
        string jobId,
        CalculationTaskType taskType)
    {
        return new CalculationParameterAudit
        {
            JobId = jobId,
            Engine = "ProgramX",
            TaskType = taskType,
            InputHash = new string('b', 64),
            TranslatorName = "translator-x",
            TranslatorVersion = "1.0",
            CreatedAt = At,
            UpdatedAt = At,
            ResolvedParameters = new List<ResolvedCalculationParameter>
            {
                new ResolvedCalculationParameter
                {
                    Key = "parameter-x",
                    Value = "value-x",
                    RawText = "raw",
                    Source = ParameterSource.User,
                    Confidence = 1.0,
                    RiskLevel = CalculationRiskLevel.Info,
                    RequiresApproval = false,
                    TranslatedKeyword = "keyword-x"
                }
            },
            ProgramKeywords = new List<ProgramParameterTranslation>
            {
                new ProgramParameterTranslation
                {
                    Key = "keyword-x",
                    Value = "#p x",
                    RawKeyword = "x",
                    TranslatorName = "translator-x",
                    TranslatorVersion = "1.0"
                }
            }
        };
    }

    private static ScientificResult CreateScientificResult()
    {
        ScientificResult result = new ScientificResult
        {
            Id = ResultId,
            Title = "Generic scientific result",
            Summary = "generic summary",
            Status = ScientificResultStatus.Complete,
            CreatedAt = At,
            CompletedAt = At.AddMinutes(5)
        };
        result.PointSet.Id = "point-set-x";
        result.PointSet.Name = "generic point set";
        result.PointSet.Points.Add(CreatePoint());
        result.Observables.Add(new ScientificObservable
        {
            Id = "observable-x",
            Name = "Energy",
            Kind = ScientificObservableKind.SinglePointEnergy,
            NumericValue = -10.5,
            Unit = "Hartree",
            PointIds = new List<string> { PointId },
            CreatedAt = At
        });
        return result;
    }

    private static CalculationPoint CreatePoint()
    {
        CalculationPoint point = new CalculationPoint
        {
            Id = PointId,
            Name = "point name",
            Kind = CalculationPointKind.Minimum,
            Status = CalculationPointStatus.Accepted,
            CalculationJobId = JobA,
            CreatedAt = At,
            UpdatedAt = At.AddMinutes(5)
        };
        point.Geometry.GeometryId = "geometry-x";
        point.Geometry.CanonicalHash = new string('e', 64);
        point.Geometry.Atoms.Add(new PointAtom
        {
            Index = 1,
            Element = "C",
            AtomicNumber = 6,
            X = 0,
            Y = 0,
            Z = 0
        });
        point.Geometry.Atoms.Add(new PointAtom
        {
            Index = 2,
            Element = "H",
            AtomicNumber = 1,
            X = 1,
            Y = 0,
            Z = 0
        });
        point.ElectronicState.Kind = PointElectronicStateKind.GroundState;
        point.ElectronicState.Charge = 0;
        point.ElectronicState.Multiplicity = 1;
        point.ElectronicState.StateLabel = "S0";
        point.CalculationModel.Program = "ProgramX";
        point.CalculationModel.ProgramVersion = "1.0";
        point.CalculationModel.Method = "MethodX";
        point.CalculationModel.Basis = "BasisX";
        point.CalculationModel.Environment = "gas";
        point.Provenance.InitialJobId = JobA;
        point.Provenance.AcceptedJobId = JobA;
        point.Provenance.RootWorkflowId = RootWorkflowId;
        point.Validations.Add(new PointValidationRecord
        {
            Id = "point-validation-x",
            Code = "geometry.ok",
            Status = PointValidationStatus.Passed,
            Summary = "geometry accepted",
            IsRequired = true,
            JobId = JobA,
            ValidatedAt = At.AddMinutes(4)
        });
        point.Metadata["note"] = "generic";
        return point;
    }
}
