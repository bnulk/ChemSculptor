namespace ChemSculptor.Reporting;

/// <summary>把证据快照和通用章节提供者组装为报告文档。</summary>
public interface IReportSectionComposer
{
    /// <summary>组装一份与渲染格式无关的报告文档。</summary>
    ReportDocument Compose(ReportEvidenceSnapshot snapshot);
}

/// <summary>
/// 按稳定顺序运行通用章节提供者。
/// 组合器不包含任何 Workflow、程序或化学领域分支。
/// </summary>
public sealed class ReportSectionComposer : IReportSectionComposer
{
    private readonly IReadOnlyList<IReportSectionProvider> _providers;

    /// <summary>创建章节组合器。</summary>
    public ReportSectionComposer(
        IEnumerable<IReportSectionProvider> providers)
    {
        if (providers == null)
        {
            throw new ArgumentNullException(nameof(providers));
        }

        IReportSectionProvider[] ordered = providers
            .Where(provider => provider != null)
            .OrderBy(provider => provider.Order)
            .ThenBy(provider => provider.Id, StringComparer.Ordinal)
            .ToArray();

        if (ordered.Length == 0)
        {
            throw new ArgumentException(
                "至少需要一个通用报告章节提供者。",
                nameof(providers));
        }

        string? duplicateId = ordered
            .GroupBy(provider => provider.Id, StringComparer.Ordinal)
            .Where(group => group.Count() > 1)
            .Select(group => group.Key)
            .FirstOrDefault();

        if (!string.IsNullOrEmpty(duplicateId))
        {
            throw new ArgumentException(
                "存在重复的报告章节提供者标识：" + duplicateId + "。",
                nameof(providers));
        }

        _providers = ordered;
    }

    /// <inheritdoc />
    public ReportDocument Compose(ReportEvidenceSnapshot snapshot)
    {
        if (snapshot == null)
        {
            throw new ArgumentNullException(nameof(snapshot));
        }

        List<string> requestedIds = snapshot.Request.RequestedSectionIds == null
            ? new List<string>()
            : snapshot.Request.RequestedSectionIds
                .Where(id => !string.IsNullOrWhiteSpace(id))
                .Select(id => id.Trim())
                .Distinct(StringComparer.Ordinal)
                .ToList();

        HashSet<string> knownIds = _providers
            .Select(provider => provider.Id)
            .ToHashSet(StringComparer.Ordinal);

        List<string> unknownIds = requestedIds
            .Where(id => !knownIds.Contains(id))
            .OrderBy(id => id, StringComparer.Ordinal)
            .ToList();

        IEnumerable<IReportSectionProvider> selectedProviders =
            requestedIds.Count == 0
                ? _providers
                : _providers.Where(
                    provider => requestedIds.Contains(
                        provider.Id,
                        StringComparer.Ordinal));

        List<ReportSection> sections = new List<ReportSection>();
        HashSet<string> sectionIds = new HashSet<string>(StringComparer.Ordinal);

        foreach (IReportSectionProvider provider in selectedProviders)
        {
            ReportSection section = provider.Build(snapshot)
                ?? throw new InvalidOperationException(
                    "章节提供者返回了空章节：" + provider.Id + "。");

            if (!string.Equals(section.Id, provider.Id, StringComparison.Ordinal))
            {
                throw new InvalidOperationException(
                    "章节标识与提供者标识不一致：" + provider.Id + "。");
            }

            if (section.Order != provider.Order)
            {
                throw new InvalidOperationException(
                    "章节顺序与提供者声明不一致：" + provider.Id + "。");
            }

            if (!sectionIds.Add(section.Id))
            {
                throw new InvalidOperationException(
                    "报告文档包含重复章节：" + section.Id + "。");
            }

            section.ProviderId = provider.Id;
            section.Metadata ??= new Dictionary<string, string>(
                StringComparer.OrdinalIgnoreCase);
            section.Metadata["provider.version"] =
                ReportSectionProviderVersions.Current;
            sections.Add(section);
        }

        ReportDocument document = new ReportDocument
        {
            RequestId = snapshot.RequestId,
            ResultId = snapshot.ResultId,
            Scope = snapshot.Scope,
            SnapshotId = snapshot.SnapshotId,
            SnapshotSha256 = snapshot.SnapshotSha256,
            Title = ResolveTitle(snapshot),
            Profile = snapshot.Request.Profile,
            Summary = ResolveSummary(snapshot),
            Completeness = snapshot.Completeness,
            Sections = sections,
            CreatedAt = snapshot.CreatedAt
        };

        document.Metadata["report.provider.version"] =
            ReportSectionProviderVersions.Current;
        document.Metadata["report.renderer.independent"] = "true";
        document.Metadata["report.workflow.independent"] = "true";
        document.Metadata["report.section.count"] =
            sections.Count.ToString(
                System.Globalization.CultureInfo.InvariantCulture);
        document.Metadata["report.summary.evidence"] =
            ResolveSummaryEvidence(snapshot);

        if (requestedIds.Count > 0)
        {
            document.Metadata["report.requested.section.ids"] =
                string.Join(",", requestedIds);
        }

        if (unknownIds.Count > 0)
        {
            document.Metadata["report.unknown.section.ids"] =
                string.Join(",", unknownIds);
        }

        string identityHash = ReportEvidenceSnapshotHasher
            .ComputeCanonicalSha256(new
            {
                snapshotId = snapshot.SnapshotId,
                snapshotSha256 = snapshot.SnapshotSha256,
                providerVersion = ReportSectionProviderVersions.Current,
                requestedSectionIds = requestedIds,
                sectionIds = sections.Select(section => section.Id).ToArray()
            });
        document.DocumentId = "report-" + identityHash.Substring(0, 32);
        return document;
    }

    private static string ResolveSummaryEvidence(
        ReportEvidenceSnapshot snapshot)
    {
        if (!string.IsNullOrWhiteSpace(snapshot.ScientificResult?.Summary))
        {
            return "scientific-result:" + snapshot.ResultId;
        }

        if (snapshot.HasCalculationHistory)
        {
            return "workflow:" + snapshot.RootWorkflowId;
        }

        return "snapshot:" + snapshot.SnapshotId;
    }

    private static string ResolveTitle(ReportEvidenceSnapshot snapshot)
    {
        if (!string.IsNullOrWhiteSpace(snapshot.Request.TitleOverride))
        {
            return snapshot.Request.TitleOverride.Trim();
        }

        if (!string.IsNullOrWhiteSpace(snapshot.ScientificResult?.Title))
        {
            return snapshot.ScientificResult!.Title.Trim();
        }

        if (!string.IsNullOrWhiteSpace(snapshot.RootWorkflowId))
        {
            return "计算历史报告：" + snapshot.RootWorkflowId;
        }

        return "计算报告";
    }

    private static string ResolveSummary(ReportEvidenceSnapshot snapshot)
    {
        if (!string.IsNullOrWhiteSpace(snapshot.ScientificResult?.Summary))
        {
            return snapshot.ScientificResult!.Summary.Trim();
        }

        if (snapshot.HasCalculationHistory)
        {
            return "科学成果不完整；本报告依据根工作流 "
                + snapshot.RootWorkflowId
                + " 的持久化计算历史生成。";
        }

        return "缺少生成有意义报告所需的科学成果和计算历史证据。";
    }
}