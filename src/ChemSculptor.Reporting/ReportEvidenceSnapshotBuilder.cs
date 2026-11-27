using ChemSculptor.Compute;
using ChemSculptor.ScientificData.Models;
using ChemSculptor.ScientificData.Storage;

namespace ChemSculptor.Reporting;

/// <summary>报告证据快照使用的稳定问题码。</summary>
public static class ReportEvidenceIssueCodes
{
    public const string ResultIdConflict = "evidence.result-id.conflict";
    public const string ResultIdMissing = "evidence.result-id.missing";
    public const string ScientificResultMissing = "evidence.scientific-result.missing";
    public const string RootWorkflowConflict = "evidence.root-workflow.conflict";
    public const string RootWorkflowMissing = "evidence.root-workflow.missing";
    public const string JobMissing = "evidence.job.missing";
    public const string JobIdConflict = "evidence.job.id-conflict";
    public const string JobRootWorkflowConflict = "evidence.job.root-workflow-conflict";
    public const string JobStageConflict = "evidence.job.stage-conflict";
    public const string ResultMissing = "evidence.result.missing";
    public const string ValidationMissing = "evidence.validation.missing";
    public const string ParameterAuditMissing = "evidence.parameter-audit.missing";
    public const string WorkflowLedgerMissing = "evidence.workflow-ledger.missing";
    public const string WorkflowLedgerRootMismatch = "evidence.workflow-ledger.root-mismatch";
    public const string WorkflowLedgerIssue = "evidence.workflow-ledger.issue";
    public const string CausalityMissing = "evidence.causality.missing";
    public const string CausalityRootMismatch = "evidence.causality.root-mismatch";
    public const string CausalityIssue = "evidence.causality.issue";
    public const string ArtifactManifestMissing = "evidence.artifact-manifest.missing";
    public const string ArtifactManifestRootMismatch = "evidence.artifact-manifest.root-mismatch";
    public const string ArtifactManifestIssue = "evidence.artifact-manifest.issue";
    public const string RequiredArtifactNotVerified = "evidence.artifact.required.not-verified";
    public const string OptionalArtifactNotVerified = "evidence.artifact.optional.not-verified";
}

/// <summary>
/// 从持久化科学成果和根工作流证据构建确定性报告证据快照。
/// 只读取仓储中已经保存的记录，不发现文件、不重算文件摘要、不组装成果包。
/// </summary>
public sealed partial class ReportEvidenceSnapshotBuilder : IReportEvidenceSnapshotBuilder
{
    private readonly ICalculationRepository _calculationRepository;
    private readonly ICalculationWorkflowEvidenceLedgerRepository _ledgerRepository;
    private readonly ICalculationWorkflowCausalityRepository _causalityRepository;
    private readonly ICalculationWorkflowArtifactManifestRepository _manifestRepository;
    private readonly IScientificDataRepository _scientificDataRepository;

    /// <summary>创建证据快照构建器。</summary>
    public ReportEvidenceSnapshotBuilder(
        ICalculationRepository calculationRepository,
        ICalculationWorkflowEvidenceLedgerRepository ledgerRepository,
        ICalculationWorkflowCausalityRepository causalityRepository,
        ICalculationWorkflowArtifactManifestRepository manifestRepository,
        IScientificDataRepository scientificDataRepository)
    {
        _calculationRepository = calculationRepository
            ?? throw new ArgumentNullException(nameof(calculationRepository));
        _ledgerRepository = ledgerRepository
            ?? throw new ArgumentNullException(nameof(ledgerRepository));
        _causalityRepository = causalityRepository
            ?? throw new ArgumentNullException(nameof(causalityRepository));
        _manifestRepository = manifestRepository
            ?? throw new ArgumentNullException(nameof(manifestRepository));
        _scientificDataRepository = scientificDataRepository
            ?? throw new ArgumentNullException(nameof(scientificDataRepository));
    }

    /// <inheritdoc />
    public async Task<ReportEvidenceSnapshot> BuildAsync(
        ReportPackageRequest request,
        CancellationToken cancellationToken = default)
    {
        if (request == null)
        {
            throw new ArgumentNullException(nameof(request));
        }

        cancellationToken.ThrowIfCancellationRequested();

        List<ReportEvidenceIssue> issues = new List<ReportEvidenceIssue>();
        ReportPackageScope? scope = CloneScope(request.Scope);
        ReportPackageRequest frozenRequest = CloneRequest(request, scope);
        string resultId = ResolveResultId(scope, frozenRequest, issues);
        ReportEvidenceIssue? resultIdMissingIssue = null;

        if (string.IsNullOrEmpty(resultId))
        {
            resultIdMissingIssue = AddIssue(
                issues,
                ReportEvidenceIssueCodes.ResultIdMissing,
                ReportEvidenceIssueSeverity.Error,
                frozenRequest.RequestId,
                "报告请求和范围都没有提供科学成果标识。",
                false);
        }

        ScientificResult? scientificResult = null;
        ReportEvidenceIssue? scientificResultMissingIssue = null;

        if (!string.IsNullOrEmpty(resultId))
        {
            scientificResult = CloneContract(
                await _scientificDataRepository.GetAsync(
                    resultId,
                    cancellationToken));
        }

        if (!string.IsNullOrEmpty(resultId) && scientificResult == null)
        {
            scientificResultMissingIssue = AddIssue(
                issues,
                ReportEvidenceIssueCodes.ScientificResultMissing,
                ReportEvidenceIssueSeverity.Error,
                resultId,
                "没有找到请求的科学成果；仍可生成计算历史报告，但科学结论不完整。",
                false);
        }

        ReportEvidenceSnapshot snapshot = new ReportEvidenceSnapshot();
        snapshot.RequestId = frozenRequest.RequestId;
        snapshot.ResultId = resultId;
        snapshot.Scope = scope;
        snapshot.Request = frozenRequest;
        snapshot.ScientificResult = scientificResult;

        JobReferences baselineReferences = new JobReferences();
        AddScientificResultJobReferences(scientificResult, baselineReferences);

        Dictionary<string, JobRecord> initialJobs =
            new Dictionary<string, JobRecord>(StringComparer.Ordinal);
        List<ReportEvidenceIssue> discoveryIssues =
            new List<ReportEvidenceIssue>();
        await LoadPendingJobsAsync(
            baselineReferences,
            initialJobs,
            discoveryIssues,
            cancellationToken);

        SortedSet<string> rootCandidates =
            new SortedSet<string>(StringComparer.Ordinal);
        AddRootCandidate(rootCandidates, scope?.RootWorkflowId);
        AddScientificResultRootCandidates(scientificResult, rootCandidates);
        AddJobRootCandidates(initialJobs.Values, rootCandidates);

        string rootWorkflowId = SelectRoot(rootCandidates);
        CalculationWorkflowEvidenceLedger? ledger = null;
        CalculationWorkflowCausalityGraph? causality = null;
        CalculationWorkflowArtifactManifest? artifactManifest = null;
        JobReferences jobReferences = CloneReferences(baselineReferences);

        bool rootResolved = string.IsNullOrEmpty(rootWorkflowId);
        for (int pass = 0; pass < 64; pass++)
        {
            cancellationToken.ThrowIfCancellationRequested();

            if (string.IsNullOrEmpty(rootWorkflowId))
            {
                rootResolved = true;
                break;
            }

            ledger = await _ledgerRepository.GetAsync(
                rootWorkflowId,
                cancellationToken);
            causality = await _causalityRepository.GetAsync(
                rootWorkflowId,
                cancellationToken);
            artifactManifest = await _manifestRepository.GetAsync(
                rootWorkflowId,
                cancellationToken);

            JobReferences candidateReferences =
                CloneReferences(baselineReferences);
            AddLedgerJobReferences(ledger, candidateReferences);
            AddCausalityJobReferences(causality, candidateReferences);
            AddManifestJobReferences(
                artifactManifest,
                candidateReferences);

            Dictionary<string, JobRecord> candidateJobs =
                new Dictionary<string, JobRecord>(StringComparer.Ordinal);
            await LoadPendingJobsAsync(
                candidateReferences,
                candidateJobs,
                discoveryIssues,
                cancellationToken);

            SortedSet<string> candidateRoots =
                new SortedSet<string>(StringComparer.Ordinal);
            AddRootCandidate(candidateRoots, scope?.RootWorkflowId);
            AddScientificResultRootCandidates(
                scientificResult,
                candidateRoots);
            AddJobRootCandidates(candidateJobs.Values, candidateRoots);
            string nextRoot = SelectRoot(candidateRoots);

            if (!string.Equals(
                    nextRoot,
                    rootWorkflowId,
                    StringComparison.Ordinal))
            {
                rootWorkflowId = nextRoot;
                continue;
            }

            jobReferences = candidateReferences;
            rootResolved = true;
            break;
        }

        if (!rootResolved && !string.IsNullOrEmpty(rootWorkflowId))
        {
            throw new InvalidOperationException(
                "根工作流证据在固定次数内未能稳定。");
        }

        if (string.IsNullOrEmpty(rootWorkflowId))
        {
            ledger = null;
            causality = null;
            artifactManifest = null;
            jobReferences = CloneReferences(baselineReferences);
        }

        Dictionary<string, JobRecord> jobs =
            new Dictionary<string, JobRecord>(StringComparer.Ordinal);
        await LoadPendingJobsAsync(
            jobReferences,
            jobs,
            issues,
            cancellationToken);

        rootCandidates = new SortedSet<string>(StringComparer.Ordinal);
        AddRootCandidate(rootCandidates, scope?.RootWorkflowId);
        AddScientificResultRootCandidates(scientificResult, rootCandidates);
        AddJobRootCandidates(jobs.Values, rootCandidates);
        bool requiresArchiveEvidence = scope != null
            && (scope.Kind == ReportPackageScopeKind.CalculationRunArchive
                || scope.IncludeExecutionEvidence);

        AddRootAndWorkflowIssues(
            rootWorkflowId,
            rootCandidates,
            ledger,
            causality,
            artifactManifest,
            requiresArchiveEvidence,
            frozenRequest.RequestId,
            issues);

        EvidenceLookups lookups = BuildLookups(
            ledger,
            causality,
            artifactManifest,
            issues);

        ReportEvidenceSnapshot frozen = BuildSnapshot(
            snapshot,
            rootWorkflowId,
            ledger,
            causality,
            artifactManifest,
            jobs,
            jobReferences,
            lookups,
            requiresArchiveEvidence,
            issues);

        ReportEvidenceIssue? missingResultIssue = scientificResultMissingIssue;
        ReportEvidenceIssue? missingResultIdIssue = resultIdMissingIssue;
        bool hasHistory = frozen.HasCalculationHistory;

        if (missingResultIssue != null)
        {
            missingResultIssue.IsBlocking = !hasHistory;
        }

        if (missingResultIdIssue != null)
        {
            missingResultIdIssue.IsBlocking = !hasHistory;
        }

        frozen.Issues = SortAndMergeIssues(issues);
        string snapshotHash = ReportEvidenceSnapshotHasher.ComputeSha256(frozen);
        frozen.SnapshotSha256 = snapshotHash;
        frozen.SnapshotId = "evidence-" + snapshotHash.Substring(0, 32);
        return frozen;
    }

    private ReportEvidenceSnapshot BuildSnapshot(
        ReportEvidenceSnapshot target,
        string rootWorkflowId,
        CalculationWorkflowEvidenceLedger? ledger,
        CalculationWorkflowCausalityGraph? causality,
        CalculationWorkflowArtifactManifest? artifactManifest,
        Dictionary<string, JobRecord> jobs,
        JobReferences jobReferences,
        EvidenceLookups lookups,
        bool requiresArchiveEvidence,
        List<ReportEvidenceIssue> issues)
    {
        target.RootWorkflowId = rootWorkflowId;
        target.WorkflowLedger = CloneLedger(ledger);
        target.Stages = target.WorkflowLedger == null
            ? new List<CalculationWorkflowStageEvidence>()
            : target.WorkflowLedger.Stages
                .Select(CloneStage)
                .OrderBy(stage => stage.Order)
                .ThenBy(stage => stage.StageId, StringComparer.Ordinal)
                .ToList();
        target.Causality = CloneCausality(causality);
        target.ArtifactManifest = CloneManifest(artifactManifest);

        List<ReportJobEvidence> jobEvidence = new List<ReportJobEvidence>();
        foreach (KeyValuePair<string, JobRecord> pair in jobs)
        {
            JobRecord record = pair.Value;
            CalculationWorkflowJobAttemptEvidence? ledgerAttempt =
                lookups.LedgerAttempts.TryGetValue(pair.Key, out CalculationWorkflowJobAttemptEvidence? attempt)
                    ? attempt
                    : null;
            lookups.CausalityNodes.TryGetValue(
                pair.Key,
                out CalculationWorkflowCausalityNode? causalityNode);
            lookups.ManifestEntries.TryGetValue(
                pair.Key,
                out CalculationWorkflowArtifactManifestEntry? manifestEntry);

            string stageId = ResolveStageId(
                pair.Key,
                record.Job,
                ledgerAttempt,
                lookups,
                causalityNode,
                manifestEntry,
                issues);
            List<string> relationships = jobReferences.GetRoles(pair.Key);
            int attemptNumber = ResolveAttemptNumber(
                record.Job,
                ledgerAttempt,
                manifestEntry);
            string parentJobId = ResolveParentJobId(
                record.Job,
                ledgerAttempt,
                causalityNode);

            ReportJobEvidence evidence = new ReportJobEvidence();
            evidence.JobId = pair.Key;
            evidence.Relationships = relationships;
            evidence.Relationship = ResolvePrimaryRelationship(
                relationships,
                attemptNumber,
                parentJobId);
            evidence.StageId = stageId;
            evidence.IsIndexed = ledgerAttempt != null
                || lookups.LedgerStageByJob.ContainsKey(pair.Key);
            evidence.ParentJobId = parentJobId;
            evidence.AttemptNumber = attemptNumber;
            evidence.ManifestStatus = record.Job == null
                ? CalculationWorkflowJobManifestStatus.Missing
                : CalculationWorkflowJobManifestStatus.Present;
            evidence.JobDirectory = record.Job?.WorkspaceDirectory ?? string.Empty;
            evidence.RunDirectory = record.Job?.RunDirectory ?? string.Empty;
            evidence.Job = record.Job;
            evidence.Result = record.Result;
            evidence.Validation = record.Validation;
            evidence.ParameterAudit = record.ParameterAudit;
            jobEvidence.Add(evidence);
        }

        target.Jobs = jobEvidence
            .OrderBy(
                job => ResolveStageOrder(
                    job.StageId,
                    job.JobId,
                    lookups,
                    artifactManifest),
                Comparer<int>.Default)
            .ThenBy(job => job.AttemptNumber)
            .ThenBy(job => job.JobId, StringComparer.Ordinal)
            .ToList();

        target.Artifacts = BuildArtifactEvidence(artifactManifest);
        AddLedgerIssues(ledger, issues);
        AddCausalityIssues(causality, issues);
        AddManifestAuditIssues(artifactManifest, issues);
        AddArtifactIssues(artifactManifest, issues);

        bool hasCalculationHistory = ledger != null
            || causality != null
            || artifactManifest != null
            || target.Jobs.Count > 0;
        bool scientificComplete = target.ScientificResult != null
            && target.ScientificResult.Status == ScientificResultStatus.Complete;
        bool historyComplete = IsCalculationHistoryComplete(
            hasCalculationHistory,
            rootWorkflowId,
            ledger,
            causality,
            artifactManifest,
            target.Jobs,
            requiresArchiveEvidence);

        target.HasCalculationHistory = hasCalculationHistory;
        target.ScientificConclusionStatus = scientificComplete
            ? ReportEvidenceSectionStatus.Complete
            : ReportEvidenceSectionStatus.Incomplete;
        target.CalculationHistoryStatus = historyComplete
            ? ReportEvidenceSectionStatus.Complete
            : ReportEvidenceSectionStatus.Incomplete;

        if (scientificComplete && historyComplete)
        {
            target.Completeness = ReportEvidenceCompleteness.Complete;
        }
        else if (target.ScientificResult != null || hasCalculationHistory)
        {
            target.Completeness = ReportEvidenceCompleteness.Partial;
        }
        else
        {
            target.Completeness = ReportEvidenceCompleteness.Insufficient;
        }

        DateTimeOffset frozenAt = DetermineFrozenAt(
            target.ScientificResult,
            ledger,
            causality,
            artifactManifest,
            target.Jobs,
            target.Request,
            target.Scope);
        target.CreatedAt = frozenAt;

        target.SourceFingerprints = BuildSourceFingerprints(
            target.ScientificResult,
            target.WorkflowLedger,
            target.Causality,
            target.ArtifactManifest,
            target.Jobs,
            frozenAt);
        return target;
    }

    private async Task LoadPendingJobsAsync(
        JobReferences references,
        Dictionary<string, JobRecord> loaded,
        List<ReportEvidenceIssue> issues,
        CancellationToken cancellationToken)
    {
        while (true)
        {
            List<string> pending = references.GetJobIds()
                .Where(id => !loaded.ContainsKey(id))
                .ToList();

            if (pending.Count == 0)
            {
                return;
            }

            foreach (string jobId in pending)
            {
                cancellationToken.ThrowIfCancellationRequested();
                JobRecord record = new JobRecord();
                record.JobId = jobId;
                record.Job = CloneContract(
                    await _calculationRepository.GetJobAsync(
                        jobId,
                        cancellationToken));
                record.Result = CloneContract(
                    await _calculationRepository.GetResultAsync(
                        jobId,
                        cancellationToken));
                record.Validation = CloneContract(
                    await _calculationRepository.GetValidationAsync(
                        jobId,
                        cancellationToken));
                record.ParameterAudit = CloneContract(
                    await _calculationRepository.GetParameterAuditAsync(
                        jobId,
                        cancellationToken));
                loaded[jobId] = record;

                if (record.Job == null)
                {
                    AddIssue(
                        issues,
                        ReportEvidenceIssueCodes.JobMissing,
                        ReportEvidenceIssueSeverity.Error,
                        jobId,
                        "账本、科学成果或文件清单引用了该作业，但作业记录不存在。",
                        false);
                }
                else if (!string.IsNullOrEmpty(record.Job.JobId)
                    && !string.Equals(
                        record.Job.JobId,
                        jobId,
                        StringComparison.Ordinal))
                {
                    AddIssue(
                        issues,
                        ReportEvidenceIssueCodes.JobIdConflict,
                        ReportEvidenceIssueSeverity.Error,
                        jobId,
                        "读取到的作业标识与引用标识不一致："
                            + record.Job.JobId
                            + "。",
                        false);
                }

                if (record.Result == null)
                {
                    AddIssue(
                        issues,
                        ReportEvidenceIssueCodes.ResultMissing,
                        ReportEvidenceIssueSeverity.Warning,
                        jobId,
                        "没有找到该作业的规范化计算结果。",
                        false);
                }

                if (record.Validation == null)
                {
                    AddIssue(
                        issues,
                        ReportEvidenceIssueCodes.ValidationMissing,
                        ReportEvidenceIssueSeverity.Warning,
                        jobId,
                        "没有找到该作业的结果验证报告。",
                        false);
                }

                if (record.ParameterAudit == null)
                {
                    AddIssue(
                        issues,
                        ReportEvidenceIssueCodes.ParameterAuditMissing,
                        ReportEvidenceIssueSeverity.Warning,
                        jobId,
                        "没有找到该作业的参数审计记录。",
                        false);
                }

                if (record.Job != null
                    && !string.IsNullOrEmpty(record.Job.ParentJobId))
                {
                    references.Add(record.Job.ParentJobId, "parent");
                }
            }
        }
    }


    private sealed class JobRecord
    {
        public string JobId { get; set; } = string.Empty;

        public CalculationJob? Job { get; set; }

        public CalculationResult? Result { get; set; }

        public CalculationValidationReport? Validation { get; set; }

        public CalculationParameterAudit? ParameterAudit { get; set; }
    }

    private sealed class JobReferences
    {
        private readonly SortedDictionary<string, SortedSet<string>> _roles =
            new SortedDictionary<string, SortedSet<string>>(StringComparer.Ordinal);

        public bool Add(string? jobId, string role)
        {
            if (string.IsNullOrWhiteSpace(jobId))
            {
                return false;
            }

            if (!_roles.TryGetValue(jobId, out SortedSet<string>? roles))
            {
                roles = new SortedSet<string>(StringComparer.Ordinal);
                _roles.Add(jobId, roles);
            }

            if (!string.IsNullOrWhiteSpace(role))
            {
                roles.Add(role);
            }

            return true;
        }

        public IEnumerable<string> GetJobIds()
        {
            return _roles.Keys;
        }

        public List<string> GetRoles(string jobId)
        {
            if (_roles.TryGetValue(jobId, out SortedSet<string>? roles))
            {
                return roles.ToList();
            }

            return new List<string>();
        }
    }

    private sealed class EvidenceLookups
    {
        public Dictionary<string, CalculationWorkflowJobAttemptEvidence> LedgerAttempts
        {
            get;
        } = new Dictionary<string, CalculationWorkflowJobAttemptEvidence>(StringComparer.Ordinal);

        public Dictionary<string, string> LedgerStageByJob
        {
            get;
        } = new Dictionary<string, string>(StringComparer.Ordinal);

        public Dictionary<string, CalculationWorkflowCausalityNode> CausalityNodes
        {
            get;
        } = new Dictionary<string, CalculationWorkflowCausalityNode>(StringComparer.Ordinal);

        public Dictionary<string, CalculationWorkflowArtifactManifestEntry> ManifestEntries
        {
            get;
        } = new Dictionary<string, CalculationWorkflowArtifactManifestEntry>(StringComparer.Ordinal);

        public Dictionary<string, int> StageOrders
        {
            get;
        } = new Dictionary<string, int>(StringComparer.Ordinal);

        public Dictionary<string, SortedSet<string>> StageCandidatesByJob
        {
            get;
        } = new Dictionary<string, SortedSet<string>>(StringComparer.Ordinal);
    }
}