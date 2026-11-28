namespace ChemSculptor.Reporting.Domains;

/// <summary>构建和合并领域报告章节。</summary>
public interface IReportDomainSectionComposer
{
    IReadOnlyList<ReportSection> BuildSections(
        ReportEvidenceSnapshot snapshot,
        ReportDomainEvidenceSet evidence);

    ReportDocument Compose(
        ReportDocument genericDocument,
        ReportEvidenceSnapshot snapshot,
        ReportDomainEvidenceSet evidence);
}

/// <summary>
/// 在通用 ReportDocument 之后追加领域章节。
/// 通用章节组合器和 Markdown 渲染器保持不变。
/// </summary>
public sealed class ReportDomainSectionComposer
    : IReportDomainSectionComposer
{
    private readonly IReadOnlyList<IReportDomainSectionProvider> _providers;

    public ReportDomainSectionComposer(
        IEnumerable<IReportDomainSectionProvider> providers)
    {
        if (providers == null)
        {
            throw new ArgumentNullException(nameof(providers));
        }

        IReportDomainSectionProvider[] ordered = providers
            .Where(provider => provider != null)
            .OrderBy(provider => provider.Order)
            .ThenBy(provider => provider.Id, StringComparer.Ordinal)
            .ToArray();

        string? duplicateId = ordered
            .GroupBy(provider => provider.Id, StringComparer.Ordinal)
            .Where(group => group.Count() > 1)
            .Select(group => group.Key)
            .FirstOrDefault();
        if (!string.IsNullOrEmpty(duplicateId))
        {
            throw new ArgumentException(
                "存在重复的领域章节提供者标识：" + duplicateId + "。",
                nameof(providers));
        }

        _providers = ordered;
    }

    public IReadOnlyList<ReportSection> BuildSections(
        ReportEvidenceSnapshot snapshot,
        ReportDomainEvidenceSet evidence)
    {
        if (snapshot == null)
        {
            throw new ArgumentNullException(nameof(snapshot));
        }

        if (evidence == null)
        {
            throw new ArgumentNullException(nameof(evidence));
        }

        List<string> requestedIds = snapshot.Request.RequestedSectionIds == null
            ? new List<string>()
            : snapshot.Request.RequestedSectionIds
                .Where(id => !string.IsNullOrWhiteSpace(id))
                .Select(id => id.Trim())
                .Distinct(StringComparer.Ordinal)
                .ToList();

        IEnumerable<IReportDomainSectionProvider> selected =
            requestedIds.Count == 0
                ? _providers
                : _providers.Where(provider => requestedIds.Contains(
                    provider.Id,
                    StringComparer.Ordinal));

        List<ReportSection> sections = new List<ReportSection>();
        HashSet<string> ids = new HashSet<string>(StringComparer.Ordinal);
        foreach (IReportDomainSectionProvider provider in selected)
        {
            if (!provider.AppliesTo(snapshot, evidence))
            {
                continue;
            }

            ReportSection section = provider.Build(snapshot, evidence);
            if (!string.Equals(section.Id, provider.Id, StringComparison.Ordinal))
            {
                throw new InvalidOperationException(
                    "领域章节标识与提供者标识不一致：" + provider.Id + "。");
            }

            if (section.Order != provider.Order)
            {
                throw new InvalidOperationException(
                    "领域章节顺序与提供者声明不一致：" + provider.Id + "。");
            }

            if (!ids.Add(section.Id))
            {
                throw new InvalidOperationException(
                    "领域报告包含重复章节：" + section.Id + "。");
            }

            section.ProviderId = provider.Id;
            section.Metadata ??= new Dictionary<string, string>(
                StringComparer.OrdinalIgnoreCase);
            section.Metadata["provider.version"] =
                ReportDomainSectionProviderVersions.Current;
            sections.Add(section);
        }

        return sections;
    }

    public ReportDocument Compose(
        ReportDocument genericDocument,
        ReportEvidenceSnapshot snapshot,
        ReportDomainEvidenceSet evidence)
    {
        if (genericDocument == null)
        {
            throw new ArgumentNullException(nameof(genericDocument));
        }

        IReadOnlyList<ReportSection> domainSections =
            BuildSections(snapshot, evidence);
        if (domainSections.Count == 0)
        {
            return genericDocument;
        }

        List<ReportSection> allSections = new List<ReportSection>(
            genericDocument.Sections);
        allSections.AddRange(domainSections);

        ReportDocument document = new ReportDocument
        {
            SchemaVersion = genericDocument.SchemaVersion,
            RequestId = genericDocument.RequestId,
            ResultId = genericDocument.ResultId,
            Scope = genericDocument.Scope,
            SnapshotId = genericDocument.SnapshotId,
            SnapshotSha256 = genericDocument.SnapshotSha256,
            Title = genericDocument.Title,
            Profile = genericDocument.Profile,
            Summary = genericDocument.Summary,
            Completeness = genericDocument.Completeness,
            Sections = allSections,
            CreatedAt = genericDocument.CreatedAt,
            Metadata = new Dictionary<string, string>(
                genericDocument.Metadata,
                StringComparer.OrdinalIgnoreCase)
        };

        document.Metadata["report.domain.provider.version"] =
            ReportDomainSectionProviderVersions.Current;
        document.Metadata["report.domain.section.count"] =
            domainSections.Count.ToString(
                System.Globalization.CultureInfo.InvariantCulture);
        document.Metadata["report.section.count"] =
            allSections.Count.ToString(
                System.Globalization.CultureInfo.InvariantCulture);

        string domainHash = ReportEvidenceSnapshotHasher
            .ComputeCanonicalSha256(domainSections);
        string identityHash = ReportEvidenceSnapshotHasher
            .ComputeCanonicalSha256(new
            {
                baseDocumentId = genericDocument.DocumentId,
                providerVersion = ReportDomainSectionProviderVersions.Current,
                domainSectionHash = domainHash,
                sectionIds = domainSections
                    .Select(section => section.Id)
                    .ToArray()
            });
        document.DocumentId = "report-" + identityHash.Substring(0, 32);
        return document;
    }
}