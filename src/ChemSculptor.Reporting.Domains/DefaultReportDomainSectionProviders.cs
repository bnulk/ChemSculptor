namespace ChemSculptor.Reporting.Domains;

/// <summary>创建默认领域章节提供者。</summary>
public static class DefaultReportDomainSectionProviders
{
    public static IReadOnlyList<IReportDomainSectionProvider> Create()
    {
        return new IReportDomainSectionProvider[]
        {
            new SinglePointReportSectionProvider(),
            new OptimizationReportSectionProvider(),
            new StabilityReportSectionProvider(),
            new FrequencyReportSectionProvider(),
            new TddftReportSectionProvider(),
            new AbsorptionSpectrumReportSectionProvider(),
            new NtoReportSectionProvider()
        };
    }
}