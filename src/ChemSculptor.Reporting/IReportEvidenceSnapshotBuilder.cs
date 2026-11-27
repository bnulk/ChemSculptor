namespace ChemSculptor.Reporting;

/// <summary>
/// 从持久化科学成果和根工作流证据构建报告证据快照。
/// 实现只能读取已保存证据，不得重新发现文件、重建因果图或复核文件摘要。
/// </summary>
public interface IReportEvidenceSnapshotBuilder
{
    /// <summary>构建一个确定性的报告证据快照。</summary>
    Task<ReportEvidenceSnapshot> BuildAsync(
        ReportPackageRequest request,
        CancellationToken cancellationToken = default);
}
