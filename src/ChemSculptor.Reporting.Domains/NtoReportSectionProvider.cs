using System.Globalization;
using ChemSculptor.Compute;

namespace ChemSculptor.Reporting.Domains;

internal sealed class NtoReportSectionProvider
    : IReportDomainSectionProvider
{
    public string Id => ReportDomainSectionIds.Nto;

    public string Title => "NTO 自然过渡轨道";

    public int Order => 2600;

    public bool AppliesTo(
        ReportEvidenceSnapshot snapshot,
        ReportDomainEvidenceSet evidence)
    {
        return evidence.NtoResults.Count > 0;
    }

    public ReportSection Build(
        ReportEvidenceSnapshot snapshot,
        ReportDomainEvidenceSet evidence)
    {
        List<ReportContentBlock> blocks = new List<ReportContentBlock>();
        List<NtoWorkflowResult> workflows = evidence.NtoResults
            .OrderBy(item => item.SourceTddftJobId, StringComparer.Ordinal)
            .ToList();

        blocks.Add(DomainReportProviderHelpers.Table(
            "domain-nto.summary",
            "NTO 工作流摘要",
            new[]
            {
                "源 TDDFT 作业",
                "选择模式",
                "状态",
                "成功",
                "选中状态数",
                "转换结果数",
                "说明"
            },
            workflows.Select(workflow =>
                DomainReportProviderHelpers.ScientificRow(
                    References(workflow.SourceTddftJobId),
                    workflow.SourceTddftJobId,
                    workflow.SelectionMode.ToString(),
                    workflow.Status.ToString(),
                    DomainReportProviderHelpers.FormatBool(workflow.Succeeded),
                    workflow.SelectedStates.Count.ToString(
                        CultureInfo.InvariantCulture),
                    workflow.TransitionResults.Count.ToString(
                        CultureInfo.InvariantCulture),
                    workflow.Message))));

        List<ReportDataRow> stateRows = new List<ReportDataRow>();
        List<ReportDataRow> transitionRows = new List<ReportDataRow>();
        List<ReportDataRow> diagnosticRows = new List<ReportDataRow>();

        foreach (NtoWorkflowResult workflow in workflows)
        {
            foreach (NtoSelectedState state in workflow.SelectedStates
                .OrderBy(item => item.StateIndex))
            {
                NtoTransitionResult? transition = workflow.TransitionResults
                    .FirstOrDefault(item => item.StateIndex == state.StateIndex);
                string stateId = string.IsNullOrWhiteSpace(state.StateId)
                    ? "tddft:" + workflow.SourceTddftJobId + ":state:"
                        + state.StateIndex.ToString(
                            CultureInfo.InvariantCulture)
                    : state.StateId;
                NtoWeightEvidence? weight = FindWeight(evidence, state, stateId);
                string location = ResolveLocation(snapshot, transition);
                List<ReportEvidenceReference> references =
                    new List<ReportEvidenceReference>(
                        References(workflow.SourceTddftJobId));
                references.Add(DomainReportProviderHelpers.Evidence(
                    "nto-state:" + stateId,
                    "NtoSelectedState",
                    stateId,
                    location: location));

                if (weight != null)
                {
                    references.Add(DomainReportProviderHelpers.Evidence(
                        "nto-weight:" + (string.IsNullOrWhiteSpace(
                                weight.SourceId)
                            ? stateId
                            : weight.SourceId),
                        "NtoWeight",
                        weight.SourceId,
                        location: weight.Note));
                }

                if (transition != null)
                {
                    if (!string.IsNullOrWhiteSpace(transition.JobId))
                    {
                        references.Add(
                            DomainReportProviderHelpers.JobReference(
                                transition.JobId));
                    }

                    CalculationWorkflowArtifactManifestEntry? artifact =
                        FindArtifact(snapshot, transition.JobId);
                    if (artifact != null)
                    {
                        references.Add(
                            DomainReportProviderHelpers.ArtifactReference(
                                artifact.ArtifactId,
                                artifact.CalculationJobId,
                                artifact.PackagePath));
                    }
                }

                stateRows.Add(DomainReportProviderHelpers.ScientificRow(
                    references,
                    stateId,
                    state.StateIndex.ToString(
                        CultureInfo.InvariantCulture),
                    state.StateLabel,
                    state.ExcitationEnergyEv.ToString(
                        "G10",
                        CultureInfo.InvariantCulture),
                    state.WavelengthNm.ToString(
                        "G10",
                        CultureInfo.InvariantCulture),
                    state.OscillatorStrength.ToString(
                        "G10",
                        CultureInfo.InvariantCulture),
                    weight == null
                        ? "未解析"
                        : weight.Weight.ToString(
                            "G10",
                            CultureInfo.InvariantCulture),
                    location,
                    BuildNotes(transition)));

                if (transition != null)
                {
                    transitionRows.Add(
                        DomainReportProviderHelpers.ScientificRow(
                            references,
                            transition.JobId,
                            state.StateIndex.ToString(
                                CultureInfo.InvariantCulture),
                            DomainReportProviderHelpers.FormatBool(
                                transition.Succeeded),
                            DomainReportProviderHelpers.FormatBool(
                                transition.NormalTermination),
                            DomainReportProviderHelpers.FormatBool(
                                transition.NtoFound),
                            transition.Artifacts.Count.ToString(
                                CultureInfo.InvariantCulture),
                            location,
                            BuildNotes(transition)));

                    foreach (CalculationDiagnostic diagnostic
                        in transition.Diagnostics
                            ?? new List<CalculationDiagnostic>())
                    {
                        diagnosticRows.Add(
                            DomainReportProviderHelpers.Row(
                                transition.JobId,
                                diagnostic.Severity.ToString(),
                                diagnostic.Code,
                                diagnostic.Message));
                    }
                }
            }
        }

        blocks.Add(DomainReportProviderHelpers.Table(
            "domain-nto.states",
            "NTO 状态",
            new[]
            {
                "状态 ID",
                "序号",
                "标签",
                "激发能/eV",
                "波长/nm",
                "振子强度",
                "NTO 权重",
                "文件位置",
                "备注"
            },
            stateRows));

        if (transitionRows.Count > 0)
        {
            blocks.Add(DomainReportProviderHelpers.Table(
                "domain-nto.transitions",
                "NTO 转换作业",
                new[]
                {
                    "JobId",
                    "状态",
                    "成功",
                    "正常结束",
                    "找到 NTO",
                    "文件数",
                    "文件位置",
                    "备注"
                },
                transitionRows));
        }

        if (diagnosticRows.Count > 0)
        {
            blocks.Add(DomainReportProviderHelpers.Table(
                "domain-nto.diagnostics",
                "NTO 诊断",
                new[] { "JobId", "级别", "代码", "说明" },
                diagnosticRows));
        }

        return DomainReportProviderHelpers.CreateSection(
            Id,
            Title,
            Order,
            "展示 NTO 状态、波长、振子强度、NTO 权重、文件位置和反演备注。",
            blocks);
    }

    private static NtoWeightEvidence? FindWeight(
        ReportDomainEvidenceSet evidence,
        NtoSelectedState state,
        string stateId)
    {
        return evidence.NtoWeights
            .Where(item => string.Equals(
                    item.StateId,
                    stateId,
                    StringComparison.Ordinal)
                || item.StateIndex == state.StateIndex)
            .OrderBy(item => item.StateId, StringComparer.Ordinal)
            .FirstOrDefault();
    }

    private static CalculationWorkflowArtifactManifestEntry? FindArtifact(
        ReportEvidenceSnapshot snapshot,
        string jobId)
    {
        if (string.IsNullOrWhiteSpace(jobId)
            || snapshot.ArtifactManifest == null)
        {
            return null;
        }

        return snapshot.ArtifactManifest.Files
            .Where(file => string.Equals(
                file.CalculationJobId,
                jobId,
                StringComparison.Ordinal))
            .OrderBy(file => file.StageOrder)
            .ThenBy(file => file.PackagePath, StringComparer.Ordinal)
            .FirstOrDefault(file =>
                file.Role == CalculationWorkflowArtifactRole.PostProcessOutput
                || file.Role == CalculationWorkflowArtifactRole.PrimaryOutput
                || file.Role == CalculationWorkflowArtifactRole.Other);
    }

    private static string ResolveLocation(
        ReportEvidenceSnapshot snapshot,
        NtoTransitionResult? transition)
    {
        if (transition == null)
        {
            return string.Empty;
        }

        CalculationWorkflowArtifactManifestEntry? artifact =
            FindArtifact(snapshot, transition.JobId);
        return artifact?.PackagePath
            ?? DomainReportProviderHelpers.DisplayFileName(
                transition.OutputFilePath);
    }

    private static string BuildNotes(NtoTransitionResult? transition)
    {
        if (transition == null)
        {
            return "没有找到对应的 NTO 转换结果。";
        }

        return DomainReportProviderHelpers.Join(
            transition.Message,
            transition.Error);
    }

    private static IReadOnlyList<ReportEvidenceReference> References(
        string sourceJobId)
    {
        return new[]
        {
            DomainReportProviderHelpers.NtoReference(sourceJobId),
            DomainReportProviderHelpers.TddftReference(sourceJobId)
        };
    }
}