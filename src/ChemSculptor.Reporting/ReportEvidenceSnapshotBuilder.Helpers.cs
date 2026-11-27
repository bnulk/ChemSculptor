using ChemSculptor.Compute;
using ChemSculptor.ScientificData.Models;

namespace ChemSculptor.Reporting;

public sealed partial class ReportEvidenceSnapshotBuilder
{
    private static T? CloneContract<T>(T? value)
        where T : class
    {
        if (value == null)
        {
            return null;
        }

        string json = ReportContractSerializer.Serialize(value);
        return ReportContractSerializer.Deserialize<T>(json);
    }

    private static ReportPackageScope? CloneScope(ReportPackageScope? scope)
    {
        if (scope == null)
        {
            return null;
        }

        return new ReportPackageScope
        {
            SchemaVersion = scope.SchemaVersion,
            Kind = scope.Kind,
            ResultId = scope.ResultId,
            RootWorkflowId = scope.RootWorkflowId,
            CapturedAt = scope.CapturedAt,
            CalculationConclusion = scope.CalculationConclusion,
            IncludeSciencePointSet = scope.IncludeSciencePointSet,
            IncludeExecutionEvidence = scope.IncludeExecutionEvidence,
            IncludeExcludedArtifacts = scope.IncludeExcludedArtifacts,
            ScienceDirectory = scope.ScienceDirectory,
            ProcessDirectory = scope.ProcessDirectory
        };
    }

    private static ReportPackageRequest CloneRequest(
        ReportPackageRequest request,
        ReportPackageScope? scope)
    {
        Dictionary<string, string> metadata =
            new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        if (request.ClientMetadata != null)
        {
            foreach (KeyValuePair<string, string> pair in request.ClientMetadata)
            {
                metadata[pair.Key] = pair.Value ?? string.Empty;
            }
        }

        return new ReportPackageRequest
        {
            SchemaVersion = request.SchemaVersion,
            RequestId = request.RequestId,
            ResultId = request.ResultId,
            Scope = scope,
            Profile = request.Profile,
            Language = request.Language,
            TitleOverride = request.TitleOverride,
            RequestedSectionIds = request.RequestedSectionIds == null
                ? new List<string>()
                : new List<string>(request.RequestedSectionIds),
            IncludeArtifacts = request.IncludeArtifacts,
            IncludeGeneratedData = request.IncludeGeneratedData,
            IncludeEvidenceSnapshot = request.IncludeEvidenceSnapshot,
            RequestedAt = request.RequestedAt,
            ClientMetadata = metadata
        };
    }

    private static string ResolveResultId(
        ReportPackageScope? scope,
        ReportPackageRequest request,
        List<ReportEvidenceIssue> issues)
    {
        string scopeResultId = Normalize(scope?.ResultId);
        string requestResultId = Normalize(request.ResultId);

        if (!string.IsNullOrEmpty(scopeResultId))
        {
            if (!string.IsNullOrEmpty(requestResultId)
                && !string.Equals(
                    scopeResultId,
                    requestResultId,
                    StringComparison.Ordinal))
            {
                AddIssue(
                    issues,
                    ReportEvidenceIssueCodes.ResultIdConflict,
                    ReportEvidenceIssueSeverity.Error,
                    scopeResultId,
                    "请求与范围提供了不同的科学成果标识："
                        + requestResultId
                        + " / "
                        + scopeResultId
                        + "。",
                    false);
            }

            return scopeResultId;
        }

        return requestResultId;
    }

    private static ReportEvidenceIssue AddIssue(
        List<ReportEvidenceIssue> issues,
        string code,
        ReportEvidenceIssueSeverity severity,
        string? referenceId,
        string message,
        bool isBlocking)
    {
        ReportEvidenceIssue issue = new ReportEvidenceIssue
        {
            Code = code ?? string.Empty,
            Severity = severity,
            ReferenceId = referenceId ?? string.Empty,
            Message = message ?? string.Empty,
            IsBlocking = isBlocking
        };
        issues.Add(issue);
        return issue;
    }

    private static string Normalize(string? value)
    {
        return string.IsNullOrWhiteSpace(value)
            ? string.Empty
            : value.Trim();
    }

    private static string? FirstNonEmpty(params string?[] values)
    {
        foreach (string? value in values)
        {
            string normalized = Normalize(value);
            if (!string.IsNullOrEmpty(normalized))
            {
                return normalized;
            }
        }

        return null;
    }

    private static void AddScientificResultJobReferences(
        ScientificResult? result,
        JobReferences references)
    {
        if (result?.PointSet?.Points == null)
        {
            return;
        }

        foreach (CalculationPoint point in result.PointSet.Points)
        {
            references.Add(point.CalculationJobId, "source");
            references.Add(point.Provenance?.InitialJobId, "original");
            references.Add(point.Provenance?.AcceptedJobId, "accepted");

            if (point.Artifacts != null)
            {
                foreach (PointArtifactReference artifact in point.Artifacts)
                {
                    references.Add(
                        artifact.CalculationJobId,
                        "artifact");
                }
            }

            if (point.Validations != null)
            {
                foreach (PointValidationRecord validation in point.Validations)
                {
                    references.Add(validation.JobId, "validation");
                }
            }
        }
    }

    private static void AddRootCandidate(
        SortedSet<string> candidates,
        string? rootWorkflowId)
    {
        string normalized = Normalize(rootWorkflowId);
        if (!string.IsNullOrEmpty(normalized))
        {
            candidates.Add(normalized);
        }
    }

    private static void AddScientificResultRootCandidates(
        ScientificResult? result,
        SortedSet<string> candidates)
    {
        if (result?.PointSet?.Points == null)
        {
            return;
        }

        foreach (CalculationPoint point in result.PointSet.Points)
        {
            AddRootCandidate(
                candidates,
                point.Provenance?.RootWorkflowId);
        }
    }

    private static void AddJobRootCandidates(
        IEnumerable<JobRecord> records,
        SortedSet<string> candidates)
    {
        foreach (JobRecord record in records)
        {
            AddRootCandidate(
                candidates,
                record.Job?.RootWorkflowId);
        }
    }

    private static string SelectRoot(SortedSet<string> candidates)
    {
        return candidates.Count == 0
            ? string.Empty
            : candidates.Min ?? string.Empty;
    }

    private static JobReferences CloneReferences(
        JobReferences source)
    {
        JobReferences clone = new JobReferences();

        foreach (string jobId in source.GetJobIds())
        {
            foreach (string role in source.GetRoles(jobId))
            {
                clone.Add(jobId, role);
            }
        }

        return clone;
    }

    private static void AddLedgerJobReferences(
        CalculationWorkflowEvidenceLedger? ledger,
        JobReferences references)
    {
        if (ledger == null)
        {
            return;
        }

        if (ledger.JobAttempts != null)
        {
            foreach (CalculationWorkflowJobAttemptEvidence attempt
                in ledger.JobAttempts)
            {
                references.Add(attempt.CalculationJobId, "ledger");
                references.Add(attempt.ParentJobId, "parent");
            }
        }

        if (ledger.Stages != null)
        {
            foreach (CalculationWorkflowStageEvidence stage in ledger.Stages)
            {
                if (stage.JobAttemptIds == null)
                {
                    continue;
                }

                foreach (string jobId in stage.JobAttemptIds)
                {
                    references.Add(jobId, "ledger-stage");
                }
            }
        }

        if (ledger.Issues != null)
        {
            foreach (CalculationWorkflowEvidenceIssue issue in ledger.Issues)
            {
                references.Add(issue.JobId, "ledger-issue");
            }
        }
    }

    private static void AddCausalityJobReferences(
        CalculationWorkflowCausalityGraph? causality,
        JobReferences references)
    {
        if (causality?.Nodes == null)
        {
            return;
        }

        foreach (CalculationWorkflowCausalityNode node in causality.Nodes)
        {
            if (node.NodeKind == CalculationWorkflowCausalityNodeKind.JobAttempt)
            {
                references.Add(node.JobId, "causality");
                references.Add(node.ParentJobId, "parent");
            }
        }

        if (causality.Issues != null)
        {
            foreach (CalculationWorkflowCausalityIssue issue in causality.Issues)
            {
                references.Add(issue.JobId, "causality-issue");
            }
        }
    }

    private static void AddManifestJobReferences(
        CalculationWorkflowArtifactManifest? manifest,
        JobReferences references)
    {
        if (manifest == null)
        {
            return;
        }

        if (manifest.Files != null)
        {
            foreach (CalculationWorkflowArtifactManifestEntry entry
                in manifest.Files)
            {
                references.Add(entry.CalculationJobId, "manifest");
            }
        }

        if (manifest.Exclusions != null)
        {
            foreach (CalculationWorkflowArtifactManifestExclusion exclusion
                in manifest.Exclusions)
            {
                references.Add(
                    exclusion.CalculationJobId,
                    "manifest-exclusion");
            }
        }

        if (manifest.Issues != null)
        {
            foreach (CalculationWorkflowArtifactManifestIssue issue
                in manifest.Issues)
            {
                references.Add(
                    issue.CalculationJobId,
                    "manifest-issue");
            }
        }
    }

    private static EvidenceLookups BuildLookups(
        CalculationWorkflowEvidenceLedger? ledger,
        CalculationWorkflowCausalityGraph? causality,
        CalculationWorkflowArtifactManifest? manifest,
        List<ReportEvidenceIssue> issues)
    {
        EvidenceLookups lookups = new EvidenceLookups();

        if (ledger?.Stages != null)
        {
            foreach (CalculationWorkflowStageEvidence stage in ledger.Stages)
            {
                string stageId = Normalize(stage.StageId);
                if (string.IsNullOrEmpty(stageId))
                {
                    continue;
                }

                lookups.StageOrders.TryAdd(
                    stageId,
                    stage.Order > 0
                        ? stage.Order
                        : CalculationWorkflowStageIds.ResolveDefaultOrder(stageId));

                if (stage.JobAttemptIds == null)
                {
                    continue;
                }

                foreach (string jobId in stage.JobAttemptIds)
                {
                    AddStageCandidate(
                        lookups,
                        jobId,
                        stage.StageId);
                    lookups.LedgerStageByJob.TryAdd(
                        Normalize(jobId),
                        stageId);
                }
            }
        }

        if (ledger?.JobAttempts != null)
        {
            foreach (CalculationWorkflowJobAttemptEvidence attempt
                in ledger.JobAttempts)
            {
                string jobId = Normalize(attempt.CalculationJobId);
                if (string.IsNullOrEmpty(jobId))
                {
                    continue;
                }

                lookups.LedgerAttempts.TryAdd(jobId, attempt);
                AddStageCandidate(lookups, jobId, attempt.StageId);

                if (!string.IsNullOrEmpty(Normalize(attempt.StageId)))
                {
                    lookups.LedgerStageByJob.TryAdd(
                        jobId,
                        Normalize(attempt.StageId));
                }
            }
        }

        if (causality?.Nodes != null)
        {
            foreach (CalculationWorkflowCausalityNode node in causality.Nodes)
            {
                if (node.NodeKind == CalculationWorkflowCausalityNodeKind.Stage)
                {
                    string stageId = Normalize(node.StageId);
                    if (!string.IsNullOrEmpty(stageId))
                    {
                        lookups.StageOrders.TryAdd(
                            stageId,
                            node.StageOrder > 0
                                ? node.StageOrder
                                : CalculationWorkflowStageIds.ResolveDefaultOrder(stageId));
                    }

                    continue;
                }

                if (node.NodeKind
                    != CalculationWorkflowCausalityNodeKind.JobAttempt)
                {
                    continue;
                }

                string jobId = Normalize(node.JobId);
                if (string.IsNullOrEmpty(jobId))
                {
                    continue;
                }

                lookups.CausalityNodes.TryAdd(jobId, node);
                AddStageCandidate(lookups, jobId, node.StageId);
            }
        }

        if (manifest?.Files != null)
        {
            foreach (CalculationWorkflowArtifactManifestEntry entry
                in manifest.Files)
            {
                string jobId = Normalize(entry.CalculationJobId);
                if (string.IsNullOrEmpty(jobId))
                {
                    continue;
                }

                lookups.ManifestEntries.TryAdd(jobId, entry);
                AddStageCandidate(lookups, jobId, entry.StageId);

                string stageId = Normalize(entry.StageId);
                if (!string.IsNullOrEmpty(stageId))
                {
                    lookups.StageOrders.TryAdd(
                        stageId,
                        entry.StageOrder > 0
                            ? entry.StageOrder
                            : CalculationWorkflowStageIds.ResolveDefaultOrder(stageId));
                }
            }
        }

        foreach (KeyValuePair<string, SortedSet<string>> pair
            in lookups.StageCandidatesByJob)
        {
            if (pair.Value.Count > 1)
            {
                AddIssue(
                    issues,
                    ReportEvidenceIssueCodes.JobStageConflict,
                    ReportEvidenceIssueSeverity.Error,
                    pair.Key,
                    BuildStageConflictMessage(pair.Value),
                    false);
            }
        }

        return lookups;
    }

    private static void AddStageCandidate(
        EvidenceLookups lookups,
        string? jobId,
        string? stageId)
    {
        string normalizedJobId = Normalize(jobId);
        string normalizedStageId = Normalize(stageId);
        if (string.IsNullOrEmpty(normalizedJobId)
            || string.IsNullOrEmpty(normalizedStageId))
        {
            return;
        }

        if (!lookups.StageCandidatesByJob.TryGetValue(
                normalizedJobId,
                out SortedSet<string>? candidates)
            || candidates == null)
        {
            candidates = new SortedSet<string>(StringComparer.Ordinal);
            lookups.StageCandidatesByJob.Add(normalizedJobId, candidates);
        }

        candidates.Add(normalizedStageId);
    }

    private static string ResolveStageId(
        string jobId,
        CalculationJob? job,
        CalculationWorkflowJobAttemptEvidence? ledgerAttempt,
        EvidenceLookups lookups,
        CalculationWorkflowCausalityNode? causalityNode,
        CalculationWorkflowArtifactManifestEntry? manifestEntry,
        List<ReportEvidenceIssue> issues)
    {
        SortedSet<string> candidates = new SortedSet<string>(
            StringComparer.Ordinal);

        if (lookups.StageCandidatesByJob.TryGetValue(
                jobId,
                out SortedSet<string>? knownCandidates)
            && knownCandidates != null)
        {
            foreach (string candidate in knownCandidates)
            {
                candidates.Add(candidate);
            }
        }

        AddCandidate(candidates, ledgerAttempt?.StageId);
        AddCandidate(candidates, job?.EvidenceStageId);
        AddCandidate(candidates, causalityNode?.StageId);
        AddCandidate(candidates, manifestEntry?.StageId);

        if (candidates.Count > 1)
        {
            AddIssue(
                issues,
                ReportEvidenceIssueCodes.JobStageConflict,
                ReportEvidenceIssueSeverity.Error,
                jobId,
                BuildStageConflictMessage(candidates),
                false);
        }

        string? resolved = FirstNonEmpty(
            ledgerAttempt?.StageId,
            job?.EvidenceStageId,
            causalityNode?.StageId,
            manifestEntry?.StageId);

        if (!string.IsNullOrEmpty(resolved))
        {
            return resolved;
        }

        if (candidates.Count > 0)
        {
            return candidates.Min ?? string.Empty;
        }

        if (job != null)
        {
            return CalculationWorkflowStageIds.ResolveDefaultStageId(
                job.Spec.TaskType);
        }

        return CalculationWorkflowStageIds.SinglePoint;
    }

    private static void AddCandidate(
        SortedSet<string> candidates,
        string? value)
    {
        string normalized = Normalize(value);
        if (!string.IsNullOrEmpty(normalized))
        {
            candidates.Add(normalized);
        }
    }

    private static string BuildStageConflictMessage(
        IEnumerable<string> stageIds)
    {
        return "该作业在不同证据来源中具有冲突的阶段标识："
            + string.Join(
                "、",
                stageIds.OrderBy(value => value, StringComparer.Ordinal))
            + "。";
    }

    private static int ResolveAttemptNumber(
        CalculationJob? job,
        CalculationWorkflowJobAttemptEvidence? ledgerAttempt,
        CalculationWorkflowArtifactManifestEntry? manifestEntry)
    {
        if (ledgerAttempt != null && ledgerAttempt.AttemptNumber > 0)
        {
            return ledgerAttempt.AttemptNumber;
        }

        if (job != null && job.AttemptNumber > 0)
        {
            return job.AttemptNumber;
        }

        if (manifestEntry != null && manifestEntry.AttemptNumber > 0)
        {
            return manifestEntry.AttemptNumber;
        }

        return 0;
    }

    private static string ResolveParentJobId(
        CalculationJob? job,
        CalculationWorkflowJobAttemptEvidence? ledgerAttempt,
        CalculationWorkflowCausalityNode? causalityNode)
    {
        return FirstNonEmpty(
                ledgerAttempt?.ParentJobId,
                job?.ParentJobId,
                causalityNode?.ParentJobId)
            ?? string.Empty;
    }

    private static string ResolvePrimaryRelationship(
        List<string> relationships,
        int attemptNumber,
        string parentJobId)
    {
        if (relationships.Contains("accepted", StringComparer.Ordinal))
        {
            return "accepted";
        }

        if (attemptNumber > 0 || !string.IsNullOrEmpty(parentJobId))
        {
            return "recovery";
        }

        if (relationships.Contains("original", StringComparer.Ordinal))
        {
            return "original";
        }

        if (relationships.Contains("source", StringComparer.Ordinal))
        {
            return "source";
        }

        return relationships.Count == 0
            ? "source"
            : relationships[0];
    }

    private static int ResolveStageOrder(
        string stageId,
        string jobId,
        EvidenceLookups lookups,
        CalculationWorkflowArtifactManifest? manifest)
    {
        if (!string.IsNullOrEmpty(stageId)
            && lookups.StageOrders.TryGetValue(
                stageId,
                out int stageOrder))
        {
            return stageOrder;
        }

        if (manifest?.Files != null)
        {
            CalculationWorkflowArtifactManifestEntry? entry =
                manifest.Files
                    .Where(file => string.Equals(
                        file.CalculationJobId,
                        jobId,
                        StringComparison.Ordinal))
                    .OrderBy(
                        file => file.StageOrder)
                    .ThenBy(
                        file => file.PackagePath,
                        StringComparer.Ordinal)
                    .FirstOrDefault();

            if (entry != null)
            {
                return entry.StageOrder > 0
                    ? entry.StageOrder
                    : CalculationWorkflowStageIds.ResolveDefaultOrder(
                        entry.StageId);
            }
        }

        return CalculationWorkflowStageIds.ResolveDefaultOrder(stageId);
    }

    private static List<ReportArtifactEvidence> BuildArtifactEvidence(
        CalculationWorkflowArtifactManifest? manifest)
    {
        List<ReportArtifactEvidence> artifacts =
            new List<ReportArtifactEvidence>();

        if (manifest?.Files == null)
        {
            return artifacts;
        }

        foreach (CalculationWorkflowArtifactManifestEntry entry
            in manifest.Files)
        {
            if (entry.Status
                != CalculationWorkflowArtifactManifestStatus.VerifiedForAssembly)
            {
                continue;
            }

            artifacts.Add(new ReportArtifactEvidence
            {
                ArtifactId = entry.ArtifactId,
                StageId = entry.StageId,
                StageOrder = entry.StageOrder,
                CalculationJobId = entry.CalculationJobId,
                AttemptNumber = entry.AttemptNumber,
                Role = entry.Role,
                RelativePath = entry.LogicalPath,
                PackagePath = entry.PackagePath,
                Length = entry.Length,
                MediaType = entry.MediaType,
                Sha256 = entry.Sha256,
                SourceType = entry.SourceType,
                SourceReferenceId = entry.SourceReferenceId,
                RequiredForCompleteness = entry.RequiredForCompleteness,
                Reproducible = entry.Reproducible,
                IsDownloadAllowed = entry.IsDownloadAllowed,
                Status = CalculationWorkflowArtifactManifestStatus.VerifiedForAssembly
            });
        }

        return artifacts
            .OrderBy(artifact => artifact.StageOrder)
            .ThenBy(
                artifact => artifact.CalculationJobId,
                StringComparer.Ordinal)
            .ThenBy(artifact => artifact.AttemptNumber)
            .ThenBy(
                artifact => artifact.PackagePath,
                StringComparer.Ordinal)
            .ThenBy(
                artifact => artifact.ArtifactId,
                StringComparer.Ordinal)
            .ToList();
    }

    private static void AddArtifactIssues(
        CalculationWorkflowArtifactManifest? manifest,
        List<ReportEvidenceIssue> issues)
    {
        if (manifest?.Files == null)
        {
            return;
        }

        foreach (CalculationWorkflowArtifactManifestEntry entry
            in manifest.Files.OrderBy(
                file => file.ArtifactId,
                StringComparer.Ordinal))
        {
            if (entry.Status
                == CalculationWorkflowArtifactManifestStatus.VerifiedForAssembly)
            {
                continue;
            }

            bool hardFailure = entry.Status
                    == CalculationWorkflowArtifactManifestStatus.Missing
                || entry.Status
                    == CalculationWorkflowArtifactManifestStatus.Unreadable
                || entry.Status
                    == CalculationWorkflowArtifactManifestStatus.HashMismatch
                || entry.Status
                    == CalculationWorkflowArtifactManifestStatus.SecurityRejected;

            string path = FirstNonEmpty(
                    entry.PackagePath,
                    entry.LogicalPath,
                    entry.ArtifactId)
                ?? string.Empty;

            if (entry.RequiredForCompleteness && hardFailure)
            {
                AddIssue(
                    issues,
                    ReportEvidenceIssueCodes.RequiredArtifactNotVerified,
                    ReportEvidenceIssueSeverity.Error,
                    entry.ArtifactId,
                    "必要文件未通过清单校验："
                        + path
                        + "（"
                        + entry.Status
                        + "）。",
                    true);
                continue;
            }

            if (entry.RequiredForCompleteness)
            {
                AddIssue(
                    issues,
                    ReportEvidenceIssueCodes.RequiredArtifactNotVerified,
                    ReportEvidenceIssueSeverity.Warning,
                    entry.ArtifactId,
                    "必要文件未被标记为可组装："
                        + path
                        + "（"
                        + entry.Status
                        + "）。",
                    false);
                continue;
            }

            if (hardFailure)
            {
                AddIssue(
                    issues,
                    ReportEvidenceIssueCodes.OptionalArtifactNotVerified,
                    ReportEvidenceIssueSeverity.Warning,
                    entry.ArtifactId,
                    "可选文件未通过清单校验："
                        + path
                        + "（"
                        + entry.Status
                        + "）。",
                    false);
            }
        }
    }

    private static bool IsCalculationHistoryComplete(
        bool hasCalculationHistory,
        string rootWorkflowId,
        CalculationWorkflowEvidenceLedger? ledger,
        CalculationWorkflowCausalityGraph? causality,
        CalculationWorkflowArtifactManifest? manifest,
        List<ReportJobEvidence> jobs,
        bool requiresArchiveEvidence)
    {
        if (!hasCalculationHistory
            || string.IsNullOrEmpty(rootWorkflowId)
            || jobs.Count == 0)
        {
            return false;
        }

        if (requiresArchiveEvidence
            && (ledger == null || causality == null || manifest == null))
        {
            return false;
        }

        if (causality?.Issues != null
            && causality.Issues.Any(
                issue => issue.Severity
                    == CalculationWorkflowCausalityIssueSeverity.Error))
        {
            return false;
        }

        if (manifest?.Issues != null
            && manifest.Issues.Any(
                issue => issue.Severity
                    == CalculationWorkflowArtifactManifestIssueSeverity.Error))
        {
            return false;
        }

        if (manifest?.Files != null)
        {
            foreach (CalculationWorkflowArtifactManifestEntry entry
                in manifest.Files)
            {
                if (!entry.RequiredForCompleteness)
                {
                    continue;
                }

                if (entry.Status
                    == CalculationWorkflowArtifactManifestStatus.NotExpected)
                {
                    continue;
                }

                if (entry.Status
                    != CalculationWorkflowArtifactManifestStatus.VerifiedForAssembly)
                {
                    return false;
                }
            }
        }

        foreach (ReportJobEvidence job in jobs)
        {
            if (job.Job == null
                || job.Result == null
                || job.Validation == null
                || job.ParameterAudit == null)
            {
                return false;
            }
        }

        return true;
    }

    private static DateTimeOffset DetermineFrozenAt(
        ScientificResult? result,
        CalculationWorkflowEvidenceLedger? ledger,
        CalculationWorkflowCausalityGraph? causality,
        CalculationWorkflowArtifactManifest? manifest,
        List<ReportJobEvidence> jobs,
        ReportPackageRequest request,
        ReportPackageScope? scope)
    {
        DateTimeOffset frozenAt = DateTimeOffset.UnixEpoch;

        frozenAt = Max(frozenAt, request.RequestedAt);
        frozenAt = Max(frozenAt, scope?.CapturedAt);
        frozenAt = Max(frozenAt, result?.CreatedAt);
        frozenAt = Max(frozenAt, result?.CompletedAt);

        if (result?.PointSet?.Points != null)
        {
            foreach (CalculationPoint point in result.PointSet.Points)
            {
                frozenAt = Max(frozenAt, point.CreatedAt);
                frozenAt = Max(frozenAt, point.UpdatedAt);

                if (point.Validations == null)
                {
                    continue;
                }

                foreach (PointValidationRecord validation in point.Validations)
                {
                    frozenAt = Max(frozenAt, validation.ValidatedAt);
                }
            }
        }

        foreach (ReportJobEvidence job in jobs)
        {
            frozenAt = Max(frozenAt, job.Job?.CreatedAt);
            frozenAt = Max(frozenAt, job.Job?.StartedAt);
            frozenAt = Max(frozenAt, job.Job?.CompletedAt);
            frozenAt = Max(frozenAt, job.Validation?.ValidatedAt);
            frozenAt = Max(frozenAt, job.ParameterAudit?.CreatedAt);
            frozenAt = Max(frozenAt, job.ParameterAudit?.UpdatedAt);
        }

        if (ledger != null)
        {
            frozenAt = Max(frozenAt, ledger.CreatedAt);
            frozenAt = Max(frozenAt, ledger.UpdatedAt);

            if (ledger.Stages != null)
            {
                foreach (CalculationWorkflowStageEvidence stage
                    in ledger.Stages)
                {
                    frozenAt = Max(frozenAt, stage.StartedAt);
                    frozenAt = Max(frozenAt, stage.CompletedAt);
                }
            }

            if (ledger.JobAttempts != null)
            {
                foreach (CalculationWorkflowJobAttemptEvidence attempt
                    in ledger.JobAttempts)
                {
                    frozenAt = Max(frozenAt, attempt.CreatedAt);
                    frozenAt = Max(frozenAt, attempt.StartedAt);
                    frozenAt = Max(frozenAt, attempt.CompletedAt);
                    frozenAt = Max(frozenAt, attempt.UpdatedAt);
                }
            }

            if (ledger.Issues != null)
            {
                foreach (CalculationWorkflowEvidenceIssue issue
                    in ledger.Issues)
                {
                    frozenAt = Max(frozenAt, issue.RecordedAt);
                }
            }
        }

        frozenAt = Max(frozenAt, causality?.CapturedAt);
        frozenAt = Max(frozenAt, manifest?.SourceDiscoveryCapturedAt);
        frozenAt = Max(frozenAt, manifest?.CapturedAt);
        return frozenAt;
    }

    private static DateTimeOffset Max(
        DateTimeOffset current,
        DateTimeOffset? candidate)
    {
        return candidate.HasValue && candidate.Value > current
            ? candidate.Value
            : current;
    }

    private static List<ReportSourceFingerprint> BuildSourceFingerprints(
        ScientificResult? result,
        CalculationWorkflowEvidenceLedger? ledger,
        CalculationWorkflowCausalityGraph? causality,
        CalculationWorkflowArtifactManifest? manifest,
        List<ReportJobEvidence> jobs,
        DateTimeOffset capturedAt)
    {
        List<ReportSourceFingerprint> fingerprints =
            new List<ReportSourceFingerprint>();

        if (result != null)
        {
            AddFingerprint(
                fingerprints,
                "scientific-result",
                FirstNonEmpty(result.Id) ?? "scientific-result",
                result,
                capturedAt);
        }

        foreach (ReportJobEvidence evidence in jobs)
        {
            string jobId = FirstNonEmpty(
                    evidence.JobId,
                    evidence.Job?.JobId)
                ?? "job";

            if (evidence.Job != null)
            {
                AddFingerprint(
                    fingerprints,
                    "job",
                    jobId,
                    evidence.Job,
                    capturedAt);
            }

            if (evidence.Result != null)
            {
                AddFingerprint(
                    fingerprints,
                    "result",
                    jobId,
                    evidence.Result,
                    capturedAt);
            }

            if (evidence.Validation != null)
            {
                AddFingerprint(
                    fingerprints,
                    "validation",
                    jobId,
                    evidence.Validation,
                    capturedAt);
            }

            if (evidence.ParameterAudit != null)
            {
                AddFingerprint(
                    fingerprints,
                    "parameter-audit",
                    jobId,
                    evidence.ParameterAudit,
                    capturedAt);
            }
        }

        if (ledger != null)
        {
            AddFingerprint(
                fingerprints,
                "workflow-ledger",
                FirstNonEmpty(ledger.RootWorkflowId)
                    ?? "workflow-ledger",
                ledger,
                capturedAt);
        }

        if (causality != null)
        {
            AddFingerprint(
                fingerprints,
                "causality",
                FirstNonEmpty(causality.RootWorkflowId)
                    ?? "causality",
                causality,
                capturedAt);
        }

        if (manifest != null)
        {
            AddFingerprint(
                fingerprints,
                "artifact-manifest",
                FirstNonEmpty(manifest.RootWorkflowId)
                    ?? "artifact-manifest",
                manifest,
                capturedAt);
        }

        return fingerprints
            .OrderBy(
                fingerprint => fingerprint.SourceType,
                StringComparer.Ordinal)
            .ThenBy(
                fingerprint => fingerprint.SourceId,
                StringComparer.Ordinal)
            .ToList();
    }

    private static void AddFingerprint(
        List<ReportSourceFingerprint> fingerprints,
        string sourceType,
        string sourceId,
        object source,
        DateTimeOffset capturedAt)
    {
        fingerprints.Add(new ReportSourceFingerprint
        {
            SourceType = sourceType,
            SourceId = sourceId,
            Sha256 = ReportEvidenceSnapshotHasher.ComputeCanonicalSha256(source),
            CapturedAt = capturedAt
        });
    }

    private static void AddRootAndWorkflowIssues(
        string rootWorkflowId,
        SortedSet<string> rootCandidates,
        CalculationWorkflowEvidenceLedger? ledger,
        CalculationWorkflowCausalityGraph? causality,
        CalculationWorkflowArtifactManifest? manifest,
        bool requiresArchiveEvidence,
        string requestId,
        List<ReportEvidenceIssue> issues)
    {
        if (rootCandidates.Count > 1)
        {
            AddIssue(
                issues,
                ReportEvidenceIssueCodes.RootWorkflowConflict,
                ReportEvidenceIssueSeverity.Error,
                requestId,
                "科学成果和作业引用了多个根工作流："
                    + string.Join(
                        "、",
                        rootCandidates.OrderBy(
                            value => value,
                            StringComparer.Ordinal))
                    + "。",
                false);
        }

        if (string.IsNullOrEmpty(rootWorkflowId))
        {
            if (requiresArchiveEvidence)
            {
                AddIssue(
                    issues,
                    ReportEvidenceIssueCodes.RootWorkflowMissing,
                    ReportEvidenceIssueSeverity.Error,
                    requestId,
                    "全过程档案无法确定根工作流标识。",
                    true);
            }

            return;
        }

        if (ledger == null)
        {
            if (requiresArchiveEvidence)
            {
                AddIssue(
                    issues,
                    ReportEvidenceIssueCodes.WorkflowLedgerMissing,
                    ReportEvidenceIssueSeverity.Error,
                    rootWorkflowId,
                    "没有找到根工作流证据账本。",
                    true);
            }
        }
        else if (!string.IsNullOrEmpty(Normalize(ledger.RootWorkflowId))
            && !string.Equals(
                Normalize(ledger.RootWorkflowId),
                rootWorkflowId,
                StringComparison.Ordinal))
        {
            AddIssue(
                issues,
                ReportEvidenceIssueCodes.WorkflowLedgerRootMismatch,
                ReportEvidenceIssueSeverity.Error,
                rootWorkflowId,
                "证据账本的根工作流标识与请求不一致："
                    + ledger.RootWorkflowId
                    + "。",
                false);
        }

        if (causality == null)
        {
            if (requiresArchiveEvidence)
            {
                AddIssue(
                    issues,
                    ReportEvidenceIssueCodes.CausalityMissing,
                    ReportEvidenceIssueSeverity.Error,
                    rootWorkflowId,
                    "没有找到根工作流因果关系图。",
                    true);
            }
        }
        else if (!string.IsNullOrEmpty(Normalize(causality.RootWorkflowId))
            && !string.Equals(
                Normalize(causality.RootWorkflowId),
                rootWorkflowId,
                StringComparison.Ordinal))
        {
            AddIssue(
                issues,
                ReportEvidenceIssueCodes.CausalityRootMismatch,
                ReportEvidenceIssueSeverity.Error,
                rootWorkflowId,
                "因果关系图的根工作流标识与请求不一致："
                    + causality.RootWorkflowId
                    + "。",
                false);
        }

        if (manifest == null)
        {
            if (requiresArchiveEvidence)
            {
                AddIssue(
                    issues,
                    ReportEvidenceIssueCodes.ArtifactManifestMissing,
                    ReportEvidenceIssueSeverity.Error,
                    rootWorkflowId,
                    "没有找到根工作流文件清单。",
                    true);
            }
        }
        else if (!string.IsNullOrEmpty(Normalize(manifest.RootWorkflowId))
            && !string.Equals(
                Normalize(manifest.RootWorkflowId),
                rootWorkflowId,
                StringComparison.Ordinal))
        {
            AddIssue(
                issues,
                ReportEvidenceIssueCodes.ArtifactManifestRootMismatch,
                ReportEvidenceIssueSeverity.Error,
                rootWorkflowId,
                "文件清单的根工作流标识与请求不一致："
                    + manifest.RootWorkflowId
                    + "。",
                false);
        }
    }

    private static void AddLedgerIssues(
        CalculationWorkflowEvidenceLedger? ledger,
        List<ReportEvidenceIssue> issues)
    {
        if (ledger?.Issues == null)
        {
            return;
        }

        foreach (CalculationWorkflowEvidenceIssue issue in ledger.Issues)
        {
            string referenceId = FirstNonEmpty(
                    issue.JobId,
                    issue.StageId,
                    ledger.RootWorkflowId)
                ?? string.Empty;
            string message = string.IsNullOrWhiteSpace(issue.Message)
                ? issue.Code
                : issue.Code + "：" + issue.Message;

            AddIssue(
                issues,
                ReportEvidenceIssueCodes.WorkflowLedgerIssue,
                ReportEvidenceIssueSeverity.Warning,
                referenceId,
                message,
                false);
        }
    }

    private static void AddCausalityIssues(
        CalculationWorkflowCausalityGraph? causality,
        List<ReportEvidenceIssue> issues)
    {
        if (causality?.Issues == null)
        {
            return;
        }

        foreach (CalculationWorkflowCausalityIssue issue in causality.Issues)
        {
            ReportEvidenceIssueSeverity severity;
            switch (issue.Severity)
            {
                case CalculationWorkflowCausalityIssueSeverity.Info:
                    severity = ReportEvidenceIssueSeverity.Information;
                    break;
                case CalculationWorkflowCausalityIssueSeverity.Warning:
                    severity = ReportEvidenceIssueSeverity.Warning;
                    break;
                default:
                    severity = ReportEvidenceIssueSeverity.Error;
                    break;
            }

            string referenceId = FirstNonEmpty(
                    issue.JobId,
                    issue.StageId,
                    issue.NodeId,
                    causality.RootWorkflowId)
                ?? string.Empty;
            string message = string.IsNullOrWhiteSpace(issue.Message)
                ? issue.Code
                : issue.Code + "：" + issue.Message;

            AddIssue(
                issues,
                ReportEvidenceIssueCodes.CausalityIssue,
                severity,
                referenceId,
                message,
                false);
        }
    }

    private static void AddManifestAuditIssues(
        CalculationWorkflowArtifactManifest? manifest,
        List<ReportEvidenceIssue> issues)
    {
        if (manifest?.Issues == null)
        {
            return;
        }

        foreach (CalculationWorkflowArtifactManifestIssue issue
            in manifest.Issues)
        {
            ReportEvidenceIssueSeverity severity;
            switch (issue.Severity)
            {
                case CalculationWorkflowArtifactManifestIssueSeverity.Info:
                    severity = ReportEvidenceIssueSeverity.Information;
                    break;
                case CalculationWorkflowArtifactManifestIssueSeverity.Warning:
                    severity = ReportEvidenceIssueSeverity.Warning;
                    break;
                default:
                    severity = ReportEvidenceIssueSeverity.Error;
                    break;
            }

            string referenceId = FirstNonEmpty(
                    issue.ArtifactId,
                    issue.CalculationJobId,
                    issue.StageId,
                    issue.LogicalPath,
                    issue.PackagePath,
                    manifest.RootWorkflowId)
                ?? string.Empty;
            string message = string.IsNullOrWhiteSpace(issue.Message)
                ? issue.Code
                : issue.Code + "：" + issue.Message;

            AddIssue(
                issues,
                ReportEvidenceIssueCodes.ArtifactManifestIssue,
                severity,
                referenceId,
                message,
                false);
        }
    }

    private static List<ReportEvidenceIssue> SortAndMergeIssues(
        List<ReportEvidenceIssue> issues)
    {
        List<ReportEvidenceIssue> sorted = issues
            .OrderBy(issue => issue.Code, StringComparer.Ordinal)
            .ThenBy(issue => issue.ReferenceId, StringComparer.Ordinal)
            .ThenBy(issue => issue.Message, StringComparer.Ordinal)
            .ThenBy(issue => issue.Severity)
            .ThenBy(issue => issue.IsBlocking)
            .ToList();
        List<ReportEvidenceIssue> merged =
            new List<ReportEvidenceIssue>();

        foreach (ReportEvidenceIssue issue in sorted)
        {
            if (merged.Count == 0
                || !AreEquivalent(merged[merged.Count - 1], issue))
            {
                merged.Add(issue);
            }
        }

        return merged;
    }

    private static bool AreEquivalent(
        ReportEvidenceIssue left,
        ReportEvidenceIssue right)
    {
        return string.Equals(
                left.Code,
                right.Code,
                StringComparison.Ordinal)
            && string.Equals(
                left.ReferenceId,
                right.ReferenceId,
                StringComparison.Ordinal)
            && string.Equals(
                left.Message,
                right.Message,
                StringComparison.Ordinal)
            && left.Severity == right.Severity
            && left.IsBlocking == right.IsBlocking;
    }

    private static CalculationWorkflowEvidenceLedger? CloneLedger(
        CalculationWorkflowEvidenceLedger? ledger)
    {
        if (ledger == null)
        {
            return null;
        }

        return new CalculationWorkflowEvidenceLedger
        {
            SchemaVersion = ledger.SchemaVersion,
            RootWorkflowId = ledger.RootWorkflowId,
            SessionId = ledger.SessionId,
            Goal = ledger.Goal,
            Status = ledger.Status,
            CreatedAt = ledger.CreatedAt,
            UpdatedAt = ledger.UpdatedAt,
            Stages = ledger.Stages == null
                ? new List<CalculationWorkflowStageEvidence>()
                : ledger.Stages
                    .Select(CloneStage)
                    .OrderBy(stage => stage.Order)
                    .ThenBy(stage => stage.StageId, StringComparer.Ordinal)
                    .ToList(),
            JobAttempts = ledger.JobAttempts == null
                ? new List<CalculationWorkflowJobAttemptEvidence>()
                : ledger.JobAttempts
                    .Select(CloneAttempt)
                    .OrderBy(
                        attempt => attempt.StageId,
                        StringComparer.Ordinal)
                    .ThenBy(attempt => attempt.AttemptNumber)
                    .ThenBy(
                        attempt => attempt.CalculationJobId,
                        StringComparer.Ordinal)
                    .ToList(),
            Issues = ledger.Issues == null
                ? new List<CalculationWorkflowEvidenceIssue>()
                : ledger.Issues
                    .Select(CloneLedgerIssue)
                    .OrderBy(issue => issue.Code, StringComparer.Ordinal)
                    .ThenBy(issue => issue.StageId, StringComparer.Ordinal)
                    .ThenBy(issue => issue.JobId, StringComparer.Ordinal)
                    .ThenBy(
                        issue => issue.Message,
                        StringComparer.Ordinal)
                    .ThenBy(issue => issue.RecordedAt)
                    .ToList()
        };
    }

    private static CalculationWorkflowStageEvidence CloneStage(
        CalculationWorkflowStageEvidence stage)
    {
        return new CalculationWorkflowStageEvidence
        {
            StageId = stage.StageId,
            StageType = stage.StageType,
            Order = stage.Order,
            Status = stage.Status,
            StartedAt = stage.StartedAt,
            CompletedAt = stage.CompletedAt,
            JobAttemptIds = stage.JobAttemptIds == null
                ? new List<string>()
                : stage.JobAttemptIds
                    .OrderBy(value => value, StringComparer.Ordinal)
                    .ToList(),
            SkippedReason = stage.SkippedReason,
            Diagnostics = stage.Diagnostics == null
                ? new List<CalculationDiagnostic>()
                : stage.Diagnostics
                    .Select(CloneDiagnostic)
                    .OrderBy(
                        diagnostic => diagnostic.Code,
                        StringComparer.Ordinal)
                    .ThenBy(
                        diagnostic => diagnostic.Message,
                        StringComparer.Ordinal)
                    .ThenBy(diagnostic => diagnostic.Severity)
                    .ToList()
        };
    }

    private static CalculationWorkflowJobAttemptEvidence CloneAttempt(
        CalculationWorkflowJobAttemptEvidence attempt)
    {
        return new CalculationWorkflowJobAttemptEvidence
        {
            CalculationJobId = attempt.CalculationJobId,
            StageId = attempt.StageId,
            ParentJobId = attempt.ParentJobId,
            AttemptNumber = attempt.AttemptNumber,
            State = attempt.State,
            TaskType = attempt.TaskType,
            Program = attempt.Program,
            CorrectionPlanId = attempt.CorrectionPlanId,
            CreatedAt = attempt.CreatedAt,
            StartedAt = attempt.StartedAt,
            CompletedAt = attempt.CompletedAt,
            UpdatedAt = attempt.UpdatedAt
        };
    }

    private static CalculationWorkflowEvidenceIssue CloneLedgerIssue(
        CalculationWorkflowEvidenceIssue issue)
    {
        return new CalculationWorkflowEvidenceIssue
        {
            Code = issue.Code,
            Message = issue.Message,
            StageId = issue.StageId,
            JobId = issue.JobId,
            RecordedAt = issue.RecordedAt
        };
    }

    private static CalculationDiagnostic CloneDiagnostic(
        CalculationDiagnostic diagnostic)
    {
        return new CalculationDiagnostic
        {
            Severity = diagnostic.Severity,
            Code = diagnostic.Code,
            Message = diagnostic.Message
        };
    }

    private static CalculationWorkflowCausalityGraph? CloneCausality(
        CalculationWorkflowCausalityGraph? causality)
    {
        if (causality == null)
        {
            return null;
        }

        return new CalculationWorkflowCausalityGraph
        {
            SchemaVersion = causality.SchemaVersion,
            RootWorkflowId = causality.RootWorkflowId,
            CapturedAt = causality.CapturedAt,
            Nodes = causality.Nodes == null
                ? new List<CalculationWorkflowCausalityNode>()
                : causality.Nodes
                    .Select(CloneCausalityNode)
                    .OrderBy(node => node.NodeKind)
                    .ThenBy(node => node.StageId, StringComparer.Ordinal)
                    .ThenBy(node => node.JobId, StringComparer.Ordinal)
                    .ThenBy(node => node.NodeId, StringComparer.Ordinal)
                    .ToList(),
            Edges = causality.Edges == null
                ? new List<CalculationWorkflowCausalityEdge>()
                : causality.Edges
                    .Select(CloneCausalityEdge)
                    .OrderBy(edge => edge.EdgeKind)
                    .ThenBy(edge => edge.FromNodeId, StringComparer.Ordinal)
                    .ThenBy(edge => edge.ToNodeId, StringComparer.Ordinal)
                    .ThenBy(edge => edge.EvidenceKind)
                    .ThenBy(edge => edge.EdgeId, StringComparer.Ordinal)
                    .ToList(),
            Issues = causality.Issues == null
                ? new List<CalculationWorkflowCausalityIssue>()
                : causality.Issues
                    .Select(CloneCausalityIssue)
                    .OrderBy(issue => issue.Code, StringComparer.Ordinal)
                    .ThenBy(issue => issue.StageId, StringComparer.Ordinal)
                    .ThenBy(issue => issue.JobId, StringComparer.Ordinal)
                    .ThenBy(issue => issue.NodeId, StringComparer.Ordinal)
                    .ThenBy(
                        issue => issue.Message,
                        StringComparer.Ordinal)
                    .ThenBy(issue => issue.Severity)
                    .ToList()
        };
    }

    private static CalculationWorkflowCausalityNode CloneCausalityNode(
        CalculationWorkflowCausalityNode node)
    {
        return new CalculationWorkflowCausalityNode
        {
            NodeId = node.NodeId,
            NodeKind = node.NodeKind,
            StageId = node.StageId,
            JobId = node.JobId,
            Status = node.Status,
            StageOrder = node.StageOrder,
            TaskType = node.TaskType,
            Program = node.Program,
            ParentJobId = node.ParentJobId,
            CorrectionPlanId = node.CorrectionPlanId,
            HasJobManifest = node.HasJobManifest,
            Evidence = node.Evidence == null
                ? new List<string>()
                : node.Evidence
                    .OrderBy(value => value, StringComparer.Ordinal)
                    .ToList()
        };
    }

    private static CalculationWorkflowCausalityEdge CloneCausalityEdge(
        CalculationWorkflowCausalityEdge edge)
    {
        return new CalculationWorkflowCausalityEdge
        {
            EdgeId = edge.EdgeId,
            EdgeKind = edge.EdgeKind,
            FromNodeId = edge.FromNodeId,
            ToNodeId = edge.ToNodeId,
            EvidenceKind = edge.EvidenceKind,
            SourceField = edge.SourceField,
            IsRequired = edge.IsRequired
        };
    }

    private static CalculationWorkflowCausalityIssue CloneCausalityIssue(
        CalculationWorkflowCausalityIssue issue)
    {
        return new CalculationWorkflowCausalityIssue
        {
            Code = issue.Code,
            Message = issue.Message,
            Severity = issue.Severity,
            StageId = issue.StageId,
            JobId = issue.JobId,
            NodeId = issue.NodeId
        };
    }

    private static CalculationWorkflowArtifactManifest? CloneManifest(
        CalculationWorkflowArtifactManifest? manifest)
    {
        if (manifest == null)
        {
            return null;
        }

        return new CalculationWorkflowArtifactManifest
        {
            SchemaVersion = manifest.SchemaVersion,
            PolicyVersion = manifest.PolicyVersion,
            RootWorkflowId = manifest.RootWorkflowId,
            SourceDiscoveryCapturedAt =
                manifest.SourceDiscoveryCapturedAt,
            CapturedAt = manifest.CapturedAt,
            Files = manifest.Files == null
                ? new List<CalculationWorkflowArtifactManifestEntry>()
                : manifest.Files
                    .Select(CloneManifestEntry)
                    .OrderBy(file => file.StageOrder)
                    .ThenBy(
                        file => file.CalculationJobId,
                        StringComparer.Ordinal)
                    .ThenBy(file => file.AttemptNumber)
                    .ThenBy(
                        file => file.PackagePath,
                        StringComparer.Ordinal)
                    .ThenBy(file => file.ArtifactId, StringComparer.Ordinal)
                    .ToList(),
            Exclusions = manifest.Exclusions == null
                ? new List<CalculationWorkflowArtifactManifestExclusion>()
                : manifest.Exclusions
                    .Select(CloneExclusion)
                    .OrderBy(
                        exclusion => exclusion.StageId,
                        StringComparer.Ordinal)
                    .ThenBy(
                        exclusion => exclusion.CalculationJobId,
                        StringComparer.Ordinal)
                    .ThenBy(
                        exclusion => exclusion.LogicalPath,
                        StringComparer.Ordinal)
                    .ThenBy(
                        exclusion => exclusion.Category,
                        StringComparer.Ordinal)
                    .ThenBy(
                        exclusion => exclusion.Reason,
                        StringComparer.Ordinal)
                    .ToList(),
            Issues = manifest.Issues == null
                ? new List<CalculationWorkflowArtifactManifestIssue>()
                : manifest.Issues
                    .Select(CloneManifestIssue)
                    .OrderBy(issue => issue.Code, StringComparer.Ordinal)
                    .ThenBy(issue => issue.ArtifactId, StringComparer.Ordinal)
                    .ThenBy(issue => issue.StageId, StringComparer.Ordinal)
                    .ThenBy(
                        issue => issue.CalculationJobId,
                        StringComparer.Ordinal)
                    .ThenBy(
                        issue => issue.LogicalPath,
                        StringComparer.Ordinal)
                    .ThenBy(
                        issue => issue.PackagePath,
                        StringComparer.Ordinal)
                    .ThenBy(
                        issue => issue.Message,
                        StringComparer.Ordinal)
                    .ThenBy(issue => issue.Severity)
                    .ToList(),
            Summary = CloneManifestSummary(manifest.Summary)
        };
    }

    private static CalculationWorkflowArtifactManifestEntry CloneManifestEntry(
        CalculationWorkflowArtifactManifestEntry entry)
    {
        return new CalculationWorkflowArtifactManifestEntry
        {
            ArtifactId = entry.ArtifactId,
            StageId = entry.StageId,
            StageOrder = entry.StageOrder,
            CalculationJobId = entry.CalculationJobId,
            AttemptNumber = entry.AttemptNumber,
            LogicalPath = entry.LogicalPath,
            PackagePath = entry.PackagePath,
            Role = entry.Role,
            SourceType = entry.SourceType,
            SourceReferenceId = entry.SourceReferenceId,
            MediaType = entry.MediaType,
            Status = entry.Status,
            Length = entry.Length,
            Sha256 = entry.Sha256,
            RequiredForCompleteness = entry.RequiredForCompleteness,
            Reproducible = entry.Reproducible,
            IsDownloadAllowed = entry.IsDownloadAllowed,
            Message = entry.Message
        };
    }

    private static CalculationWorkflowArtifactManifestExclusion CloneExclusion(
        CalculationWorkflowArtifactManifestExclusion exclusion)
    {
        return new CalculationWorkflowArtifactManifestExclusion
        {
            StageId = exclusion.StageId,
            CalculationJobId = exclusion.CalculationJobId,
            LogicalPath = exclusion.LogicalPath,
            Category = exclusion.Category,
            FileCount = exclusion.FileCount,
            TotalBytes = exclusion.TotalBytes,
            Reason = exclusion.Reason,
            CanRegenerate = exclusion.CanRegenerate,
            RequiredForCompleteness = exclusion.RequiredForCompleteness
        };
    }

    private static CalculationWorkflowArtifactManifestIssue CloneManifestIssue(
        CalculationWorkflowArtifactManifestIssue issue)
    {
        return new CalculationWorkflowArtifactManifestIssue
        {
            Code = issue.Code,
            Message = issue.Message,
            Severity = issue.Severity,
            ArtifactId = issue.ArtifactId,
            StageId = issue.StageId,
            CalculationJobId = issue.CalculationJobId,
            LogicalPath = issue.LogicalPath,
            PackagePath = issue.PackagePath
        };
    }

    private static CalculationWorkflowArtifactManifestSummary CloneManifestSummary(
        CalculationWorkflowArtifactManifestSummary? summary)
    {
        if (summary == null)
        {
            return new CalculationWorkflowArtifactManifestSummary();
        }

        return new CalculationWorkflowArtifactManifestSummary
        {
            FileCount = summary.FileCount,
            VerifiedCount = summary.VerifiedCount,
            RequiredFileCount = summary.RequiredFileCount,
            RequiredVerifiedCount = summary.RequiredVerifiedCount,
            ExcludedCount = summary.ExcludedCount,
            NotExpectedCount = summary.NotExpectedCount,
            MissingCount = summary.MissingCount,
            UnreadableCount = summary.UnreadableCount,
            HashMismatchCount = summary.HashMismatchCount,
            SecurityRejectedCount = summary.SecurityRejectedCount,
            TotalBytes = summary.TotalBytes,
            ErrorCount = summary.ErrorCount,
            WarningCount = summary.WarningCount,
            IsComplete = summary.IsComplete
        };
    }
}
