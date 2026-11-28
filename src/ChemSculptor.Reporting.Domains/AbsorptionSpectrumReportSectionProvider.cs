using System.Globalization;
using System.Text.Json;
using ChemSculptor.Compute;
using ChemSculptor.ScientificData.Models;

namespace ChemSculptor.Reporting.Domains;

internal sealed class AbsorptionSpectrumReportSectionProvider
    : IReportDomainSectionProvider
{
    public string Id => ReportDomainSectionIds.AbsorptionSpectrum;

    public string Title => "吸收光谱";

    public int Order => 2500;

    public bool AppliesTo(
        ReportEvidenceSnapshot snapshot,
        ReportDomainEvidenceSet evidence)
    {
        return evidence.AbsorptionSpectra.Count > 0
            || snapshot.ScientificResult?.Observables.Any(
                observable => observable.Kind
                    == ScientificObservableKind.Spectrum) == true;
    }

    public ReportSection Build(
        ReportEvidenceSnapshot snapshot,
        ReportDomainEvidenceSet evidence)
    {
        List<ReportContentBlock> blocks = new List<ReportContentBlock>();

        if (evidence.AbsorptionSpectra.Count > 0)
        {
            List<AbsorptionSpectrumSubmissionResult> results =
                evidence.AbsorptionSpectra
                    .OrderBy(item => item.RootWorkflowId, StringComparer.Ordinal)
                    .ThenBy(item => item.ScientificResultId, StringComparer.Ordinal)
                    .ToList();

            blocks.Add(DomainReportProviderHelpers.Table(
                "domain-absorption.summary",
                "吸收光谱工作流摘要",
                new[]
                {
                    "根工作流",
                    "模式",
                    "成功",
                    "科学成果",
                    "优化作业",
                    "TDDFT 作业",
                    "失败代码",
                    "说明"
                },
                results.Select(item =>
                    DomainReportProviderHelpers.ScientificRow(
                        References(item),
                        item.RootWorkflowId,
                        item.Mode.ToString(),
                        DomainReportProviderHelpers.FormatBool(item.Succeeded),
                        item.ScientificResultId,
                        item.Optimization?.FinalJobId ?? string.Empty,
                        item.Tddft?.Job?.JobId ?? string.Empty,
                        item.FailureCode,
                        DomainReportProviderHelpers.Join(
                            item.Error,
                            item.Message)))));

            List<ReportDataRow> stateRows = results
                .SelectMany(item => (item.Tddft?.Result?.ExcitedStates
                        ?? new List<TddftExcitedState>())
                    .OrderBy(state => state.StateIndex)
                    .Select(state =>
                        DomainReportProviderHelpers.ScientificRow(
                            References(item),
                            state.StateIndex.ToString(
                                CultureInfo.InvariantCulture),
                            state.StateLabel,
                            state.EnergyEv.ToString(
                                "G10",
                                CultureInfo.InvariantCulture),
                            state.WavelengthNm.ToString(
                                "G10",
                                CultureInfo.InvariantCulture),
                            state.OscillatorStrength.ToString(
                                "G10",
                                CultureInfo.InvariantCulture))))
                .ToList();

            if (stateRows.Count > 0)
            {
                blocks.Add(DomainReportProviderHelpers.Table(
                    "domain-absorption.states",
                    "吸收态",
                    new[]
                    {
                        "状态",
                        "标签",
                        "激发能/eV",
                        "波长/nm",
                        "振子强度"
                    },
                    stateRows));
            }
        }
        else
        {
            AddObservableFallback(blocks, snapshot);
        }

        if (blocks.Count == 0)
        {
            blocks.Add(DomainReportProviderHelpers.MissingData(
                "domain-absorption.missing",
                "吸收光谱结果",
                "没有找到吸收光谱工作流或光谱科学数据。"));
        }

        return DomainReportProviderHelpers.CreateSection(
            Id,
            Title,
            Order,
            "展示吸收光谱模式、最强吸收态、波长和振子强度。",
            blocks);
    }

    private static void AddObservableFallback(
        List<ReportContentBlock> blocks,
        ReportEvidenceSnapshot snapshot)
    {
        ScientificResult? result = snapshot.ScientificResult;
        ScientificObservable? spectrum = result?.Observables
            .Where(item => item.Kind == ScientificObservableKind.Spectrum)
            .OrderBy(item => item.Id, StringComparer.Ordinal)
            .FirstOrDefault();
        if (result == null || spectrum == null)
        {
            return;
        }

        List<KeyValuePair<string, string>> values =
            new List<KeyValuePair<string, string>>
            {
                Pair("科学成果", result.Id),
                Pair("光谱", spectrum.Id),
                Pair("名称", spectrum.Name),
                Pair("最强状态", GetMetadata(spectrum, "strongestStateIndex")),
                Pair("最强波长/nm", spectrum.NumericValue.HasValue
                    ? spectrum.NumericValue.Value.ToString(
                        "G10",
                        CultureInfo.InvariantCulture)
                    : string.Empty),
                Pair("最强振子强度", GetMetadata(
                    spectrum,
                    "strongestOscillatorStrength")),
                Pair("激发态数", GetMetadata(spectrum, "excitedStateCount")),
                Pair("摘要", spectrum.Summary)
            };

        ReportContentBlock summary = DomainReportProviderHelpers.KeyValueGrid(
            "domain-absorption.fallback-summary",
            "吸收光谱摘要",
            values);
        summary.EvidenceReferences.Add(
            DomainReportProviderHelpers.Evidence(
                "observable:" + spectrum.Id,
                "ScientificObservable",
                spectrum.Id));
        blocks.Add(summary);

        List<TddftExcitedState> states = ParseStates(spectrum.TextValue);
        if (states.Count == 0)
        {
            blocks.Add(DomainReportProviderHelpers.MissingData(
                "domain-absorption.fallback-states",
                "吸收态",
                "光谱观测值没有保存可解析的激发态列表。"));
            return;
        }

        blocks.Add(DomainReportProviderHelpers.Table(
            "domain-absorption.fallback-states",
            "吸收态",
            new[]
            {
                "状态",
                "标签",
                "激发能/eV",
                "波长/nm",
                "振子强度"
            },
            states.OrderBy(state => state.StateIndex).Select(state =>
                DomainReportProviderHelpers.ScientificRow(
                    new[]
                    {
                        DomainReportProviderHelpers.Evidence(
                            "observable:" + spectrum.Id,
                            "ScientificObservable",
                            spectrum.Id),
                        DomainReportProviderHelpers.Evidence(
                            "tddft-state:" + state.StateIndex.ToString(
                                CultureInfo.InvariantCulture),
                            "TddftExcitedState",
                            state.StateIndex.ToString(
                                CultureInfo.InvariantCulture))
                    },
                    state.StateIndex.ToString(CultureInfo.InvariantCulture),
                    state.StateLabel,
                    state.EnergyEv.ToString("G10", CultureInfo.InvariantCulture),
                    state.WavelengthNm.ToString(
                        "G10",
                        CultureInfo.InvariantCulture),
                    state.OscillatorStrength.ToString(
                        "G10",
                        CultureInfo.InvariantCulture)))));
    }

    private static List<TddftExcitedState> ParseStates(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return new List<TddftExcitedState>();
        }

        try
        {
            return JsonSerializer.Deserialize<List<TddftExcitedState>>(
                    json,
                    new JsonSerializerOptions(JsonSerializerDefaults.Web))
                ?? new List<TddftExcitedState>();
        }
        catch (JsonException)
        {
            return new List<TddftExcitedState>();
        }
    }

    private static IReadOnlyList<ReportEvidenceReference> References(
        AbsorptionSpectrumSubmissionResult result)
    {
        List<ReportEvidenceReference> references =
            new List<ReportEvidenceReference>
            {
                DomainReportProviderHelpers.AbsorptionReference(
                    result.ScientificResultId),
                DomainReportProviderHelpers.Evidence(
                    "workflow:" + result.RootWorkflowId,
                    "Workflow",
                    result.RootWorkflowId)
            };

        string tddftJobId = result.Tddft?.Job?.JobId ?? string.Empty;
        if (!string.IsNullOrWhiteSpace(tddftJobId))
        {
            references.Add(
                DomainReportProviderHelpers.TddftReference(tddftJobId));
            references.Add(DomainReportProviderHelpers.JobReference(tddftJobId));
        }

        return references;
    }

    private static KeyValuePair<string, string> Pair(
        string key,
        string? value)
    {
        return new KeyValuePair<string, string>(
            key,
            value ?? string.Empty);
    }

    private static string GetMetadata(
        ScientificObservable observable,
        string key)
    {
        return observable.Metadata.TryGetValue(key, out string? value)
            ? value ?? string.Empty
            : string.Empty;
    }
}