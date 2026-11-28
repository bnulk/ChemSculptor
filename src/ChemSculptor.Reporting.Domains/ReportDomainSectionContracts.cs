namespace ChemSculptor.Reporting.Domains;

/// <summary>领域章节的稳定标识。</summary>
public static class ReportDomainSectionIds
{
    public const string SinglePoint = "domain-single-point";
    public const string Optimization = "domain-optimization";
    public const string Stability = "domain-stability";
    public const string Frequency = "domain-frequency";
    public const string Tddft = "domain-tddft";
    public const string AbsorptionSpectrum = "domain-absorption-spectrum";
    public const string Nto = "domain-nto";

    public static IReadOnlyList<string> All { get; } = new[]
    {
        SinglePoint,
        Optimization,
        Stability,
        Frequency,
        Tddft,
        AbsorptionSpectrum,
        Nto
    };
}

/// <summary>领域章节提供者版本。</summary>
public static class ReportDomainSectionProviderVersions
{
    public const string Current = "1.0";
}

/// <summary>
/// 领域章节提供者。
/// 只有领域项目了解优化、稳定性、频率、TDDFT、吸收光谱和 NTO 类型。
/// </summary>
public interface IReportDomainSectionProvider
{
    string Id { get; }

    string Title { get; }

    int Order { get; }

    bool AppliesTo(
        ReportEvidenceSnapshot snapshot,
        ReportDomainEvidenceSet evidence);

    ReportSection Build(
        ReportEvidenceSnapshot snapshot,
        ReportDomainEvidenceSet evidence);
}