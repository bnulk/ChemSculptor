namespace ChemSculptor.Reporting.Packaging;

/// <summary>成果包组装器。</summary>
public interface IReportPackageAssembler
{
    /// <summary>
    /// 在临时目录组装并校验成果包，成功后原子切换为正式包并按需生成 ZIP。
    /// </summary>
    Task<ReportPackageAssemblyResult> AssembleAsync(
        ReportPackageAssemblyRequest request,
        CancellationToken cancellationToken = default);
}