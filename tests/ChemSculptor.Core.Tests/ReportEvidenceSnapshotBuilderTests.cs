using ChemSculptor.Compute;
using ChemSculptor.Reporting;
using ChemSculptor.ScientificData.Models;
using ChemSculptor.ScientificData.Storage;

namespace ChemSculptor.Core.Tests;

/// <summary>报告证据快照构建器的确定性和证据隔离测试。</summary>
public class ReportEvidenceSnapshotBuilderTests
{
    private const string RootWorkflowId = "workflow-a";
    private const string StageId = CalculationWorkflowStageIds.Optimization;
    private const string JobId = "job-a";
    private const string ResultId = "result-a";

    private static readonly DateTimeOffset At =
        new DateTimeOffset(2026, 11, 27, 0, 0, 0, TimeSpan.Zero);

    /// <summary>相同持久化证据必须生成相同的标识、摘要和规范 JSON。</summary>
    [Fact]
    public async Task BuildsDeterministicSnapshotForSameEvidence()
    {
        EvidenceFixture fixture = EvidenceFixture.CreateComplete();
        ReportEvidenceSnapshotBuilder builder = fixture.CreateBuilder();
        ReportPackageRequest request =
            CreateArchiveRequest(ResultId, RootWorkflowId);

        ReportEvidenceSnapshot first = await builder.BuildAsync(request);
        ReportEvidenceSnapshot second = await builder.BuildAsync(request);

        Assert.Equal(first.SnapshotId, second.SnapshotId);
        Assert.Equal(first.SnapshotSha256, second.SnapshotSha256);
        Assert.Equal(
            ReportEvidenceSnapshotHasher.SerializeCanonical(first),
            ReportEvidenceSnapshotHasher.SerializeCanonical(second));
        Assert.Equal(
            ReportEvidenceSnapshotHasher.ComputeSha256(first),
            first.SnapshotSha256);
        Assert.StartsWith("evidence-", first.SnapshotId);
        Assert.Equal(ReportEvidenceCompleteness.Complete, first.Completeness);
        Assert.Equal(
            ReportEvidenceSectionStatus.Complete,
            first.ScientificConclusionStatus);
        Assert.Equal(
            ReportEvidenceSectionStatus.Complete,
            first.CalculationHistoryStatus);
        Assert.Equal(At, first.CreatedAt);
    }

    /// <summary>科学成果缺失时仍要冻结计算历史，并标记科学结论不完整。</summary>
    [Fact]
    public async Task BuildsCalculationHistoryWhenScientificResultIsMissing()
    {
        EvidenceFixture fixture = EvidenceFixture.CreateComplete();
        ReportPackageRequest request =
            CreateArchiveRequest("result-missing", RootWorkflowId);

        ReportEvidenceSnapshot snapshot =
            await fixture.CreateBuilder().BuildAsync(request);

        Assert.Null(snapshot.ScientificResult);
        Assert.True(snapshot.HasCalculationHistory);
        Assert.Equal(
            ReportEvidenceSectionStatus.Incomplete,
            snapshot.ScientificConclusionStatus);
        Assert.Equal(ReportEvidenceCompleteness.Partial, snapshot.Completeness);

        ReportEvidenceIssue issue = Assert.Single(
            snapshot.Issues,
            item => item.Code
                == ReportEvidenceIssueCodes.ScientificResultMissing);
        Assert.False(issue.IsBlocking);
    }

    /// <summary>快照只能读取持久化记录，不得重建因果图、复核清单或枚举成果。</summary>
    [Fact]
    public async Task ReadsOnlyPersistedEvidenceAndNeverRebuildsOrScans()
    {
        EvidenceFixture fixture = EvidenceFixture.CreateComplete();
        ReportEvidenceSnapshot snapshot = await fixture.CreateBuilder()
            .BuildAsync(CreateArchiveRequest(ResultId, RootWorkflowId));

        Assert.NotNull(snapshot.WorkflowLedger);
        Assert.Equal(0, fixture.Causality.BuildCallCount);
        Assert.Equal(0, fixture.Manifests.BuildCallCount);
        Assert.Equal(0, fixture.Manifests.VerifyCallCount);
        Assert.Equal(0, fixture.ScientificData.ListCallCount);
    }

    /// <summary>Artifacts 只投影可组装文件，完整清单仍保留全部记录。</summary>
    [Fact]
    public async Task ProjectsOnlyVerifiedForAssemblyArtifacts()
    {
        EvidenceFixture fixture = EvidenceFixture.CreateComplete();
        fixture.Manifests.Manifests[RootWorkflowId] = CreateManifest(
            RootWorkflowId,
            CreateArtifact(
                "artifact-verified",
                JobId,
                StageId,
                CalculationWorkflowArtifactManifestStatus.VerifiedForAssembly,
                true,
                "run/output-a.log"),
            CreateArtifact(
                "artifact-verified-b",
                JobId,
                StageId,
                CalculationWorkflowArtifactManifestStatus.VerifiedForAssembly,
                false,
                "run/output-b.log"),
            CreateArtifact(
                "artifact-missing",
                JobId,
                StageId,
                CalculationWorkflowArtifactManifestStatus.Missing,
                false,
                "run/output-c.log"));

        ReportEvidenceSnapshot snapshot = await fixture.CreateBuilder()
            .BuildAsync(CreateArchiveRequest(ResultId, RootWorkflowId));

        Assert.Equal(3, snapshot.ArtifactManifest!.Files.Count);
        Assert.Equal(2, snapshot.Artifacts.Count);
        Assert.All(
            snapshot.Artifacts,
            artifact => Assert.Equal(
                CalculationWorkflowArtifactManifestStatus.VerifiedForAssembly,
                artifact.Status));
        Assert.Equal(
            new[] { "artifact-verified", "artifact-verified-b" },
            snapshot.Artifacts.Select(artifact => artifact.ArtifactId));
    }

    /// <summary>完整清单保留失败状态，必要文件硬失败阻塞，可选文件只警告。</summary>
    [Fact]
    public async Task PreservesFullManifestStatusesAndBlocksOnRequiredFailures()
    {
        EvidenceFixture fixture = EvidenceFixture.CreateComplete();
        fixture.Manifests.Manifests[RootWorkflowId] = CreateManifest(
            RootWorkflowId,
            CreateArtifact(
                "verified-required",
                JobId,
                StageId,
                CalculationWorkflowArtifactManifestStatus.VerifiedForAssembly,
                true,
                "run/verified.log"),
            CreateArtifact(
                "missing-required",
                JobId,
                StageId,
                CalculationWorkflowArtifactManifestStatus.Missing,
                true,
                "run/missing.log"),
            CreateArtifact(
                "hash-mismatch-optional",
                JobId,
                StageId,
                CalculationWorkflowArtifactManifestStatus.HashMismatch,
                false,
                "run/mismatch.log"),
            CreateArtifact(
                "security-rejected-required",
                JobId,
                StageId,
                CalculationWorkflowArtifactManifestStatus.SecurityRejected,
                true,
                "run/rejected.log"));

        ReportEvidenceSnapshot snapshot = await fixture.CreateBuilder()
            .BuildAsync(CreateArchiveRequest(ResultId, RootWorkflowId));

        Assert.Equal(4, snapshot.ArtifactManifest!.Files.Count);
        ReportArtifactEvidence artifact = Assert.Single(snapshot.Artifacts);
        Assert.Equal("verified-required", artifact.ArtifactId);

        Assert.Equal(
            CalculationWorkflowArtifactManifestStatus.Missing,
            snapshot.ArtifactManifest.Files.Single(
                file => file.ArtifactId == "missing-required").Status);
        Assert.Equal(
            CalculationWorkflowArtifactManifestStatus.HashMismatch,
            snapshot.ArtifactManifest.Files.Single(
                file => file.ArtifactId == "hash-mismatch-optional").Status);
        Assert.Equal(
            CalculationWorkflowArtifactManifestStatus.SecurityRejected,
            snapshot.ArtifactManifest.Files.Single(
                file => file.ArtifactId == "security-rejected-required").Status);

        List<ReportEvidenceIssue> blocking = snapshot.Issues
            .Where(item => item.IsBlocking)
            .ToList();
        Assert.Equal(2, blocking.Count);
        Assert.All(
            blocking,
            item => Assert.Equal(
                ReportEvidenceIssueCodes.RequiredArtifactNotVerified,
                item.Code));

        ReportEvidenceIssue optional = snapshot.Issues.Single(
            item => item.ReferenceId == "hash-mismatch-optional");
        Assert.Equal(ReportEvidenceIssueSeverity.Warning, optional.Severity);
        Assert.False(optional.IsBlocking);

        Assert.Equal(
            ReportEvidenceSectionStatus.Incomplete,
            snapshot.CalculationHistoryStatus);
        Assert.Equal(ReportEvidenceCompleteness.Partial, snapshot.Completeness);
    }

    /// <summary>阶段、作业、文件按稳定键排序，重复问题合并为一条。</summary>
    [Fact]
    public async Task SortsStagesJobsArtifactsAndDeduplicatesIssues()
    {
        EvidenceFixture fixture = new EvidenceFixture();
        fixture.AddJob(JobId, RootWorkflowId, StageId);
        fixture.AddJob(
            "job-b",
            RootWorkflowId,
            CalculationWorkflowStageIds.Tddft);
        fixture.Ledgers.Add(CreateLedger(
            RootWorkflowId,
            (CalculationWorkflowStageIds.Tddft, "job-b"),
            (StageId, JobId)));
        fixture.Causality.Add(CreateCausality(
            RootWorkflowId,
            (CalculationWorkflowStageIds.Tddft, "job-b"),
            (StageId, JobId)));
        fixture.Manifests.Add(CreateManifest(
            RootWorkflowId,
            CreateArtifact(
                "artifact-b",
                "job-b",
                CalculationWorkflowStageIds.Tddft,
                CalculationWorkflowArtifactManifestStatus.VerifiedForAssembly,
                true,
                "run/b.log"),
            CreateArtifact(
                "artifact-a",
                JobId,
                StageId,
                CalculationWorkflowArtifactManifestStatus.VerifiedForAssembly,
                true,
                "run/a.log"),
            CreateArtifact(
                "missing-required",
                JobId,
                StageId,
                CalculationWorkflowArtifactManifestStatus.Missing,
                true,
                "run/missing.log"),
            CreateArtifact(
                "missing-required",
                JobId,
                StageId,
                CalculationWorkflowArtifactManifestStatus.Missing,
                true,
                "run/missing.log")));
        fixture.ScientificData.Add(
            CreateScientificResult(ResultId, RootWorkflowId, JobId));

        ReportEvidenceSnapshot snapshot = await fixture.CreateBuilder()
            .BuildAsync(CreateArchiveRequest(ResultId, RootWorkflowId));

        Assert.Equal(
            new[] { StageId, CalculationWorkflowStageIds.Tddft },
            snapshot.Stages.Select(stage => stage.StageId));
        Assert.Equal(
            new[] { JobId, "job-b" },
            snapshot.Jobs.Select(job => job.JobId));
        Assert.Equal(
            new[] { "artifact-a", "artifact-b" },
            snapshot.Artifacts.Select(artifact => artifact.ArtifactId));

        ReportEvidenceIssue missing = Assert.Single(
            snapshot.Issues,
            item => item.Code
                == ReportEvidenceIssueCodes.RequiredArtifactNotVerified
                && item.ReferenceId == "missing-required");
        Assert.True(missing.IsBlocking);

        Assert.Equal(
            snapshot.Issues
                .OrderBy(item => item.Code, StringComparer.Ordinal)
                .ThenBy(item => item.ReferenceId, StringComparer.Ordinal)
                .ThenBy(item => item.Message, StringComparer.Ordinal)
                .Select(DescribeIssue),
            snapshot.Issues.Select(DescribeIssue));
    }

    /// <summary>没有范围根标识时，可从科学点来源解析根工作流。</summary>
    [Fact]
    public async Task ResolvesRootWorkflowFromScientificPointProvenance()
    {
        const string provenanceRoot = "workflow-p";
        EvidenceFixture fixture = new EvidenceFixture();
        fixture.AddJob(JobId, string.Empty, StageId);
        fixture.Ledgers.Add(CreateLedger(provenanceRoot, (StageId, JobId)));
        fixture.Causality.Add(
            CreateCausality(provenanceRoot, (StageId, JobId)));
        fixture.Manifests.Add(CreateManifest(
            provenanceRoot,
            CreateArtifact(
                "artifact-a",
                JobId,
                StageId,
                CalculationWorkflowArtifactManifestStatus.VerifiedForAssembly,
                true,
                "run/a.log")));
        fixture.ScientificData.Add(
            CreateScientificResult(ResultId, provenanceRoot, JobId));

        ReportEvidenceSnapshot snapshot = await fixture.CreateBuilder()
            .BuildAsync(CreatePointRequest(ResultId));

        Assert.Equal(provenanceRoot, snapshot.RootWorkflowId);
        Assert.Equal(provenanceRoot, snapshot.WorkflowLedger!.RootWorkflowId);
    }

    /// <summary>没有范围根标识时，可从作业记录解析根工作流。</summary>
    [Fact]
    public async Task ResolvesRootWorkflowFromJobRecord()
    {
        const string jobRoot = "workflow-j";
        EvidenceFixture fixture = new EvidenceFixture();
        fixture.AddJob(JobId, jobRoot, StageId);
        fixture.Ledgers.Add(CreateLedger(jobRoot, (StageId, JobId)));
        fixture.Causality.Add(CreateCausality(jobRoot, (StageId, JobId)));
        fixture.Manifests.Add(CreateManifest(
            jobRoot,
            CreateArtifact(
                "artifact-a",
                JobId,
                StageId,
                CalculationWorkflowArtifactManifestStatus.VerifiedForAssembly,
                true,
                "run/a.log")));
        fixture.ScientificData.Add(
            CreateScientificResult(ResultId, string.Empty, JobId));

        ReportEvidenceSnapshot snapshot = await fixture.CreateBuilder()
            .BuildAsync(CreatePointRequest(ResultId));

        Assert.Equal(jobRoot, snapshot.RootWorkflowId);
        Assert.Equal(jobRoot, snapshot.WorkflowLedger!.RootWorkflowId);
    }

    /// <summary>多个根候选时选字典序最小值，并记录非阻塞冲突。</summary>
    [Fact]
    public async Task ReportsNonBlockingConflictForMultipleRootCandidates()
    {
        const string pointRoot = "workflow-b";
        const string jobRoot = "workflow-a";
        EvidenceFixture fixture = new EvidenceFixture();
        fixture.AddJob(JobId, jobRoot, StageId);
        fixture.Ledgers.Add(CreateLedger(jobRoot, (StageId, JobId)));
        fixture.Causality.Add(CreateCausality(jobRoot, (StageId, JobId)));
        fixture.Manifests.Add(CreateManifest(
            jobRoot,
            CreateArtifact(
                "artifact-a",
                JobId,
                StageId,
                CalculationWorkflowArtifactManifestStatus.VerifiedForAssembly,
                true,
                "run/a.log")));
        fixture.ScientificData.Add(
            CreateScientificResult(ResultId, pointRoot, JobId));

        ReportEvidenceSnapshot snapshot = await fixture.CreateBuilder()
            .BuildAsync(CreatePointRequest(ResultId));

        Assert.Equal("workflow-a", snapshot.RootWorkflowId);
        ReportEvidenceIssue conflict = Assert.Single(
            snapshot.Issues,
            item => item.Code
                == ReportEvidenceIssueCodes.RootWorkflowConflict);
        Assert.Equal(ReportEvidenceIssueSeverity.Error, conflict.Severity);
        Assert.False(conflict.IsBlocking);
    }

    /// <summary>根切换后只冻结最终根的账本、因果图和清单。</summary>
    [Fact]
    public async Task RefreezesEvidenceWhenRootWorkflowChanges()
    {
        const string initialRoot = "workflow-z";
        const string finalRoot = "workflow-a";
        EvidenceFixture fixture = new EvidenceFixture();
        fixture.AddJob(JobId, finalRoot, StageId);
        fixture.Ledgers.Add(CreateLedger(initialRoot, (StageId, JobId)));
        fixture.Ledgers.Add(CreateLedger(finalRoot, (StageId, JobId)));
        fixture.Causality.Add(
            CreateCausality(initialRoot, (StageId, JobId)));
        fixture.Causality.Add(
            CreateCausality(finalRoot, (StageId, JobId)));
        fixture.Manifests.Add(CreateManifest(
            initialRoot,
            CreateArtifact(
                "artifact-old",
                JobId,
                StageId,
                CalculationWorkflowArtifactManifestStatus.VerifiedForAssembly,
                true,
                "run/old.log")));
        fixture.Manifests.Add(CreateManifest(
            finalRoot,
            CreateArtifact(
                "artifact-new",
                JobId,
                StageId,
                CalculationWorkflowArtifactManifestStatus.VerifiedForAssembly,
                true,
                "run/new.log")));
        fixture.ScientificData.Add(
            CreateScientificResult(ResultId, string.Empty, JobId));

        ReportEvidenceSnapshot snapshot = await fixture.CreateBuilder()
            .BuildAsync(CreateArchiveRequest(ResultId, initialRoot));

        Assert.Equal(finalRoot, snapshot.RootWorkflowId);
        Assert.Equal(finalRoot, snapshot.WorkflowLedger!.RootWorkflowId);
        Assert.Equal(finalRoot, snapshot.Causality!.RootWorkflowId);
        Assert.Equal(finalRoot, snapshot.ArtifactManifest!.RootWorkflowId);
        Assert.Equal(
            "artifact-new",
            Assert.Single(snapshot.Artifacts).ArtifactId);
    }

    /// <summary>快照不得与请求、范围、元数据或仓储对象共享引用。</summary>
    [Fact]
    public async Task DoesNotAliasRequestScopeMetadataOrRepositoryRecords()
    {
        EvidenceFixture fixture = EvidenceFixture.CreateComplete();
        ReportPackageRequest request =
            CreateArchiveRequest(ResultId, RootWorkflowId);
        ReportPackageScope inputScope = request.Scope!;
        List<string> inputSections = request.RequestedSectionIds;
        Dictionary<string, string> inputMetadata = request.ClientMetadata;

        ReportEvidenceSnapshot snapshot = await fixture.CreateBuilder()
            .BuildAsync(request);

        Assert.NotSame(request, snapshot.Request);
        Assert.NotSame(inputScope, snapshot.Scope);
        Assert.NotSame(inputScope, snapshot.Request.Scope);
        Assert.NotSame(inputSections, snapshot.Request.RequestedSectionIds);
        Assert.NotSame(inputMetadata, snapshot.Request.ClientMetadata);

        request.RequestId = "changed";
        inputScope.RootWorkflowId = "changed";
        inputSections.Add("extra");
        inputMetadata["client"] = "changed";
        fixture.ScientificData.Results[ResultId].Title = "changed";
        fixture.Ledgers.Ledgers[RootWorkflowId].Goal = "changed";

        Assert.Equal("request-a", snapshot.Request.RequestId);
        Assert.Equal(RootWorkflowId, snapshot.Scope!.RootWorkflowId);
        Assert.DoesNotContain("extra", snapshot.Request.RequestedSectionIds);
        Assert.Equal("tests", snapshot.Request.ClientMetadata["client"]);
        Assert.Equal("test result", snapshot.ScientificResult!.Title);
        Assert.Equal("goal", snapshot.WorkflowLedger!.Goal);
    }

    /// <summary>来源指纹按类型和标识稳定排序，并参与最终摘要。</summary>
    [Fact]
    public async Task ProducesStableSourceFingerprints()
    {
        EvidenceFixture fixture = EvidenceFixture.CreateComplete();
        ReportEvidenceSnapshot snapshot = await fixture.CreateBuilder()
            .BuildAsync(CreateArchiveRequest(ResultId, RootWorkflowId));

        List<ReportSourceFingerprint> fingerprints =
            snapshot.SourceFingerprints;
        Assert.Equal(
            fingerprints
                .OrderBy(item => item.SourceType, StringComparer.Ordinal)
                .ThenBy(item => item.SourceId, StringComparer.Ordinal)
                .Select(item => item.SourceType + ":" + item.SourceId),
            fingerprints.Select(
                item => item.SourceType + ":" + item.SourceId));
        Assert.Contains(
            fingerprints,
            item => item.SourceType == "scientific-result");
        Assert.Contains(
            fingerprints,
            item => item.SourceType == "workflow-ledger");
        Assert.Contains(
            fingerprints,
            item => item.SourceType == "artifact-manifest");
        Assert.All(fingerprints, item => Assert.Equal(64, item.Sha256.Length));
        Assert.All(fingerprints, item => Assert.Equal(At, item.CapturedAt));
    }

    private static string DescribeIssue(ReportEvidenceIssue issue)
    {
        return issue.Code
            + "|"
            + issue.ReferenceId
            + "|"
            + issue.Message
            + "|"
            + issue.Severity
            + "|"
            + issue.IsBlocking;
    }

    private static ReportPackageRequest CreateArchiveRequest(
        string resultId,
        string rootWorkflowId)
    {
        ReportPackageScope scope =
            ReportPackageScope.CreateCalculationRunArchive(
                rootWorkflowId,
                resultId);
        scope.CapturedAt = At;
        return new ReportPackageRequest
        {
            RequestId = "request-a",
            ResultId = resultId,
            Scope = scope,
            Profile = ReportPackageProfile.Archive,
            RequestedAt = At,
            RequestedSectionIds = new List<string> { "summary", "process" },
            ClientMetadata = new Dictionary<string, string>(
                StringComparer.OrdinalIgnoreCase)
            {
                ["client"] = "tests"
            }
        };
    }

    private static ReportPackageRequest CreatePointRequest(string resultId)
    {
        ReportPackageScope scope =
            ReportPackageScope.CreateScientificPointArtifact(resultId);
        scope.CapturedAt = At;
        return new ReportPackageRequest
        {
            RequestId = "request-a",
            ResultId = resultId,
            Scope = scope,
            RequestedAt = At
        };
    }

    private static CalculationJob CreateJob(
        string jobId,
        string rootWorkflowId,
        string stageId)
    {
        return new CalculationJob
        {
            JobId = jobId,
            TaskId = "task-a",
            SessionId = "session-a",
            WorkflowId = "workflow-local",
            RootWorkflowId = rootWorkflowId,
            EvidenceStageId = stageId,
            State = CalculationJobState.Parsed,
            WorkspaceDirectory = "/workspace/" + jobId,
            RunDirectory = "/workspace/" + jobId + "/run",
            CreatedAt = At,
            StartedAt = At,
            CompletedAt = At
        };
    }

    private static CalculationResult CreateResult(string jobId)
    {
        return new CalculationResult
        {
            JobId = jobId,
            Energy = -76.4,
            EnergyUnit = "Hartree",
            NormalTermination = true,
            ScfConverged = true,
            ScfIterations = 8,
            Program = "Gaussian",
            Method = "B3LYP",
            Basis = "6-31G(d)",
            Charge = 0,
            Multiplicity = 1,
            OutputFilePath = "/workspace/" + jobId + "/run/output.log"
        };
    }

    private static CalculationValidationReport CreateValidation()
    {
        return new CalculationValidationReport
        {
            Passed = true,
            Status = CalculationValidationStatus.Passed,
            Summary = "ok",
            ValidatorName = "tests",
            ValidatedAt = At
        };
    }

    private static CalculationParameterAudit CreateParameterAudit(
        string jobId)
    {
        return new CalculationParameterAudit
        {
            JobId = jobId,
            Engine = "Gaussian",
            TaskType = CalculationTaskType.Optimization,
            InputHash = new string('a', 64),
            TranslatorName = "tests",
            TranslatorVersion = "1.0",
            CreatedAt = At,
            UpdatedAt = At
        };
    }

    private static ScientificResult CreateScientificResult(
        string resultId,
        string rootWorkflowId,
        string jobId)
    {
        ScientificResult result = new ScientificResult
        {
            Id = resultId,
            Title = "test result",
            Summary = "summary",
            Status = ScientificResultStatus.Complete,
            CreatedAt = At,
            CompletedAt = At
        };
        CalculationPoint point = new CalculationPoint
        {
            Id = "point-a",
            Name = "point",
            CalculationJobId = jobId,
            CreatedAt = At,
            UpdatedAt = At
        };
        point.Provenance.RootWorkflowId = rootWorkflowId;
        result.PointSet.Points.Add(point);
        return result;
    }

    private static CalculationWorkflowEvidenceLedger CreateLedger(
        string rootWorkflowId,
        params (string StageId, string JobId)[] stages)
    {
        CalculationWorkflowEvidenceLedger ledger =
            new CalculationWorkflowEvidenceLedger
            {
                RootWorkflowId = rootWorkflowId,
                SessionId = "session-a",
                Goal = "goal",
                Status = CalculationWorkflowEvidenceStatus.Completed,
                CreatedAt = At,
                UpdatedAt = At
            };

        foreach ((string stageId, string jobId) in stages)
        {
            ledger.Stages.Add(new CalculationWorkflowStageEvidence
            {
                StageId = stageId,
                StageType = stageId,
                Order = CalculationWorkflowStageIds.ResolveDefaultOrder(
                    stageId),
                Status = CalculationWorkflowStageStatus.Completed,
                StartedAt = At,
                CompletedAt = At,
                JobAttemptIds = new List<string> { jobId }
            });
            ledger.JobAttempts.Add(
                new CalculationWorkflowJobAttemptEvidence
                {
                    CalculationJobId = jobId,
                    StageId = stageId,
                    AttemptNumber = 0,
                    State = CalculationJobState.Parsed,
                    TaskType = CalculationTaskType.Optimization,
                    Program = "Gaussian",
                    CreatedAt = At,
                    StartedAt = At,
                    CompletedAt = At,
                    UpdatedAt = At
                });
        }

        return ledger;
    }

    private static CalculationWorkflowCausalityGraph CreateCausality(
        string rootWorkflowId,
        params (string StageId, string JobId)[] stages)
    {
        CalculationWorkflowCausalityGraph graph =
            new CalculationWorkflowCausalityGraph
            {
                RootWorkflowId = rootWorkflowId,
                CapturedAt = At
            };

        foreach ((string stageId, string jobId) in stages)
        {
            graph.Nodes.Add(new CalculationWorkflowCausalityNode
            {
                NodeId = "stage:" + stageId,
                NodeKind = CalculationWorkflowCausalityNodeKind.Stage,
                StageId = stageId,
                StageOrder = CalculationWorkflowStageIds.ResolveDefaultOrder(
                    stageId),
                Status = "Completed",
                Evidence = new List<string> { "ledger" }
            });
            graph.Nodes.Add(new CalculationWorkflowCausalityNode
            {
                NodeId = "job:" + jobId,
                NodeKind = CalculationWorkflowCausalityNodeKind.JobAttempt,
                JobId = jobId,
                Status = "Parsed",
                TaskType = "Optimization",
                Program = "Gaussian",
                HasJobManifest = true,
                Evidence = new List<string> { "job-manifest" }
            });
            graph.Edges.Add(new CalculationWorkflowCausalityEdge
            {
                EdgeId = "edge:" + stageId + ":" + jobId,
                EdgeKind = CalculationWorkflowCausalityEdgeKind
                    .StageContainsJob,
                FromNodeId = "stage:" + stageId,
                ToNodeId = "job:" + jobId,
                EvidenceKind = CalculationWorkflowCausalityEvidenceKind
                    .StageJobReference,
                SourceField = "JobAttemptIds",
                IsRequired = true
            });
        }

        return graph;
    }

    private static CalculationWorkflowArtifactManifest CreateManifest(
        string rootWorkflowId,
        params CalculationWorkflowArtifactManifestEntry[] files)
    {
        CalculationWorkflowArtifactManifest manifest =
            new CalculationWorkflowArtifactManifest
            {
                RootWorkflowId = rootWorkflowId,
                SourceDiscoveryCapturedAt = At,
                CapturedAt = At
            };
        manifest.Files.AddRange(files);
        manifest.Summary.FileCount = files.Length;
        return manifest;
    }

    private static CalculationWorkflowArtifactManifestEntry CreateArtifact(
        string artifactId,
        string jobId,
        string stageId,
        CalculationWorkflowArtifactManifestStatus status,
        bool required,
        string logicalPath)
    {
        bool verified = status
            == CalculationWorkflowArtifactManifestStatus.VerifiedForAssembly;
        return new CalculationWorkflowArtifactManifestEntry
        {
            ArtifactId = artifactId,
            StageId = stageId,
            StageOrder = CalculationWorkflowStageIds.ResolveDefaultOrder(
                stageId),
            CalculationJobId = jobId,
            AttemptNumber = 0,
            LogicalPath = logicalPath,
            PackagePath = "process/"
                + stageId
                + "/attempt-0/"
                + logicalPath,
            Role = CalculationWorkflowArtifactRole.PrimaryOutput,
            SourceType = CalculationWorkflowArtifactSourceKind.ExistingFile,
            SourceReferenceId = artifactId,
            MediaType = "text/plain; charset=utf-8",
            Status = status,
            Length = verified ? 128 : null,
            Sha256 = verified ? new string('b', 64) : string.Empty,
            RequiredForCompleteness = required,
            Reproducible = false,
            IsDownloadAllowed = verified
        };
    }

    private sealed class EvidenceFixture
    {
        public FakeCalculationRepository Calculations { get; } = new();

        public FakeLedgerRepository Ledgers { get; } = new();

        public FakeCausalityRepository Causality { get; } = new();

        public FakeManifestRepository Manifests { get; } = new();

        public FakeScientificDataRepository ScientificData { get; } = new();

        public ReportEvidenceSnapshotBuilder CreateBuilder()
        {
            return new ReportEvidenceSnapshotBuilder(
                Calculations,
                Ledgers,
                Causality,
                Manifests,
                ScientificData);
        }

        public static EvidenceFixture CreateComplete()
        {
            EvidenceFixture fixture = new EvidenceFixture();
            fixture.AddJob(JobId, RootWorkflowId, StageId);
            fixture.Ledgers.Add(
                CreateLedger(RootWorkflowId, (StageId, JobId)));
            fixture.Causality.Add(
                CreateCausality(RootWorkflowId, (StageId, JobId)));
            fixture.Manifests.Add(CreateManifest(
                RootWorkflowId,
                CreateArtifact(
                    "artifact-a",
                    JobId,
                    StageId,
                    CalculationWorkflowArtifactManifestStatus
                        .VerifiedForAssembly,
                    true,
                    "run/output.log")));
            fixture.ScientificData.Add(
                CreateScientificResult(ResultId, RootWorkflowId, JobId));
            return fixture;
        }

        public void AddJob(
            string jobId,
            string rootWorkflowId,
            string stageId)
        {
            Calculations.Jobs[jobId] =
                CreateJob(jobId, rootWorkflowId, stageId);
            Calculations.Results[jobId] = CreateResult(jobId);
            Calculations.Validations[jobId] = CreateValidation();
            Calculations.ParameterAudits[jobId] =
                CreateParameterAudit(jobId);
        }
    }

    private sealed class FakeCalculationRepository : ICalculationRepository
    {
        public Dictionary<string, CalculationJob> Jobs { get; } =
            new Dictionary<string, CalculationJob>(StringComparer.Ordinal);

        public Dictionary<string, CalculationResult> Results { get; } =
            new Dictionary<string, CalculationResult>(
                StringComparer.Ordinal);

        public Dictionary<string, CalculationValidationReport> Validations
        {
            get;
        } = new Dictionary<string, CalculationValidationReport>(
            StringComparer.Ordinal);

        public Dictionary<string, CalculationParameterAudit> ParameterAudits
        {
            get;
        } = new Dictionary<string, CalculationParameterAudit>(
            StringComparer.Ordinal);

        public Task SaveJobAsync(
            CalculationJob job,
            CancellationToken cancellationToken = default)
        {
            throw new NotSupportedException();
        }

        public Task<CalculationJob?> GetJobAsync(
            string jobId,
            CancellationToken cancellationToken = default)
        {
            Jobs.TryGetValue(jobId, out CalculationJob? job);
            return Task.FromResult(job);
        }

        public Task SaveResultAsync(
            CalculationResult result,
            CancellationToken cancellationToken = default)
        {
            throw new NotSupportedException();
        }

        public Task<CalculationResult?> GetResultAsync(
            string jobId,
            CancellationToken cancellationToken = default)
        {
            Results.TryGetValue(jobId, out CalculationResult? result);
            return Task.FromResult(result);
        }

        public Task SaveProcessingPlanAsync(
            CalculationProcessingPlan plan,
            CancellationToken cancellationToken = default)
        {
            throw new NotSupportedException();
        }

        public Task SaveProgramProcessingPlanAsync(
            ProgramProcessingPlan plan,
            CancellationToken cancellationToken = default)
        {
            throw new NotSupportedException();
        }

        public Task SaveValidationAsync(
            CalculationValidationReport report,
            string jobId,
            CancellationToken cancellationToken = default)
        {
            throw new NotSupportedException();
        }

        public Task<CalculationValidationReport?> GetValidationAsync(
            string jobId,
            CancellationToken cancellationToken = default)
        {
            Validations.TryGetValue(
                jobId,
                out CalculationValidationReport? report);
            return Task.FromResult(report);
        }

        public Task SaveParameterAuditAsync(
            CalculationParameterAudit audit,
            CancellationToken cancellationToken = default)
        {
            throw new NotSupportedException();
        }

        public Task<CalculationParameterAudit?> GetParameterAuditAsync(
            string jobId,
            CancellationToken cancellationToken = default)
        {
            ParameterAudits.TryGetValue(
                jobId,
                out CalculationParameterAudit? audit);
            return Task.FromResult(audit);
        }
    }

    private sealed class FakeLedgerRepository
        : ICalculationWorkflowEvidenceLedgerRepository
    {
        public Dictionary<string, CalculationWorkflowEvidenceLedger>
            Ledgers { get; } =
            new Dictionary<string, CalculationWorkflowEvidenceLedger>(
                StringComparer.Ordinal);

        public void Add(CalculationWorkflowEvidenceLedger ledger)
        {
            Ledgers[ledger.RootWorkflowId] = ledger;
        }

        public Task<CalculationWorkflowEvidenceLedger?> GetAsync(
            string rootWorkflowId,
            CancellationToken cancellationToken = default)
        {
            Ledgers.TryGetValue(
                rootWorkflowId,
                out CalculationWorkflowEvidenceLedger? ledger);
            return Task.FromResult(ledger);
        }

        public Task SaveAsync(
            CalculationWorkflowEvidenceLedger ledger,
            CancellationToken cancellationToken = default)
        {
            throw new NotSupportedException();
        }

        public Task<CalculationWorkflowStageEvidence> EnsureStageAsync(
            string rootWorkflowId,
            CalculationWorkflowStageEvidence stage,
            CancellationToken cancellationToken = default)
        {
            throw new NotSupportedException();
        }

        public Task AttachJobAsync(
            string rootWorkflowId,
            string stageId,
            CalculationJob job,
            CancellationToken cancellationToken = default)
        {
            throw new NotSupportedException();
        }
    }

    private sealed class FakeCausalityRepository
        : ICalculationWorkflowCausalityRepository
    {
        public Dictionary<string, CalculationWorkflowCausalityGraph> Graphs
        {
            get;
        } = new Dictionary<string, CalculationWorkflowCausalityGraph>(
            StringComparer.Ordinal);

        public int BuildCallCount { get; private set; }

        public void Add(CalculationWorkflowCausalityGraph graph)
        {
            Graphs[graph.RootWorkflowId] = graph;
        }

        public Task<CalculationWorkflowCausalityGraph> BuildAsync(
            string rootWorkflowId,
            CancellationToken cancellationToken = default)
        {
            BuildCallCount++;
            throw new InvalidOperationException(
                "证据快照构建器不得重建因果图。");
        }

        public Task<CalculationWorkflowCausalityGraph?> GetAsync(
            string rootWorkflowId,
            CancellationToken cancellationToken = default)
        {
            Graphs.TryGetValue(
                rootWorkflowId,
                out CalculationWorkflowCausalityGraph? graph);
            return Task.FromResult(graph);
        }
    }

    private sealed class FakeManifestRepository
        : ICalculationWorkflowArtifactManifestRepository
    {
        public Dictionary<string, CalculationWorkflowArtifactManifest>
            Manifests { get; } =
            new Dictionary<string, CalculationWorkflowArtifactManifest>(
                StringComparer.Ordinal);

        public int BuildCallCount { get; private set; }

        public int VerifyCallCount { get; private set; }

        public void Add(CalculationWorkflowArtifactManifest manifest)
        {
            Manifests[manifest.RootWorkflowId] = manifest;
        }

        public Task<CalculationWorkflowArtifactManifest> BuildAsync(
            string rootWorkflowId,
            CancellationToken cancellationToken = default)
        {
            BuildCallCount++;
            throw new InvalidOperationException(
                "证据快照构建器不得重建文件清单。");
        }

        public Task<CalculationWorkflowArtifactManifest?> GetAsync(
            string rootWorkflowId,
            CancellationToken cancellationToken = default)
        {
            Manifests.TryGetValue(
                rootWorkflowId,
                out CalculationWorkflowArtifactManifest? manifest);
            return Task.FromResult(manifest);
        }

        public Task<CalculationWorkflowArtifactManifestVerification>
            VerifyAsync(
                string rootWorkflowId,
                string? packageRootDirectory = null,
                CancellationToken cancellationToken = default)
        {
            VerifyCallCount++;
            throw new InvalidOperationException(
                "证据快照构建器不得复核文件摘要。");
        }
    }

    private sealed class FakeScientificDataRepository
        : IScientificDataRepository
    {
        public Dictionary<string, ScientificResult> Results { get; } =
            new Dictionary<string, ScientificResult>(StringComparer.Ordinal);

        public int ListCallCount { get; private set; }

        public void Add(ScientificResult result)
        {
            Results[result.Id] = result;
        }

        public Task SaveAsync(
            ScientificResult result,
            CancellationToken cancellationToken = default)
        {
            throw new NotSupportedException();
        }

        public Task<ScientificResult?> GetAsync(
            string resultId,
            CancellationToken cancellationToken = default)
        {
            Results.TryGetValue(resultId, out ScientificResult? result);
            return Task.FromResult(result);
        }

        public IReadOnlyList<ScientificResult> List()
        {
            ListCallCount++;
            throw new InvalidOperationException(
                "证据快照构建器不得枚举全部科学成果。");
        }
    }
}
