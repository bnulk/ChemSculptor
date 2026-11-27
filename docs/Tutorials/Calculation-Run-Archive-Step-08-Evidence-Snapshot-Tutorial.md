# 第 8 步教程：全过程报告证据快照

## 1. 本步要解决的问题

第 7 步已经生成并复核了服务器文件清单，但报告层还不能直接消费一个
可下载的文件包。报告生成之前需要一个稳定的证据视图：

```text
这次报告依据哪个请求和范围
科学成果是什么
根工作流是什么
有哪些阶段
有哪些作业尝试
每个作业的结果、验证和参数审计是什么
因果关系是什么
完整文件清单是什么
哪些文件已经通过校验、可以进入后续组装
哪些问题仍然存在
整体证据完整性如何
```

`ReportEvidenceSnapshotBuilder` 负责把这些已经保存的记录冻结成一个
不可变快照。它在第 7 步和第 9 步之间工作：

```text
第 7 步 artifacts-manifest.json
  ↓
第 8 步 ReportEvidenceSnapshot
  ↓
第 9 步 通用报告章节提供者
  ↓
Markdown 渲染和成果包组装
```

## 2. 本步不做什么

```text
不扫描服务器作业目录
不重新发现文件
不重新计算文件 SHA-256
不调用清单 BuildAsync 或 VerifyAsync
不重建因果关系图
不枚举全部科学成果
不复制文件
不渲染 Markdown
不组装 zip 或目录成果包
不持久化快照 JSON
不接入 Api 或 WinForms
```

证据快照只能读取持久化仓储中已经保存的内容。若上游证据缺失，快照记录
问题并把相应区段标记为不完整，而不是临时重算或静默补全。

## 3. 入口

接口只有一个构建方法：

```csharp
public interface IReportEvidenceSnapshotBuilder
{
    Task<ReportEvidenceSnapshot> BuildAsync(
        ReportPackageRequest request,
        CancellationToken cancellationToken = default);
}
```

Agent 依赖注入已经注册：

```csharp
ServiceCollectionServiceExtensions.AddSingleton<
    IReportEvidenceSnapshotBuilder,
    ReportEvidenceSnapshotBuilder>(services);
```

本步只完成注册，不新增 HTTP 端点，也不修改 WinForms 保存入口。

## 4. 构建科学点成果包证据

```csharp
ReportPackageRequest request = new ReportPackageRequest
{
    RequestId = "report-request-001",
    ResultId = "result-001",
    Scope = ReportPackageScope.CreateScientificPointArtifact(
        "result-001"),
    Profile = ReportPackageProfile.Standard,
    Language = "zh-CN"
};

ReportEvidenceSnapshot snapshot =
    await builder.BuildAsync(request, cancellationToken);
```

构建器会：

```text
校验请求标识
读取 ScientificResult
从科学点来源和作业记录收集根工作流候选
读取根账本、因果关系图和完整文件清单
补齐全部相关作业记录
冻结请求、范围、科学成果、阶段、作业和文件证据
生成规范摘要和 SnapshotId
```

## 5. 构建全过程计算档案证据

```csharp
ReportPackageRequest request = new ReportPackageRequest
{
    RequestId = "archive-request-001",
    Scope = ReportPackageScope.CreateCalculationRunArchive(
        rootWorkflowId: "workflow-001",
        resultId: "result-001"),
    Profile = ReportPackageProfile.Archive,
    Language = "zh-CN"
};

ReportEvidenceSnapshot snapshot =
    await builder.BuildAsync(request, cancellationToken);
```

全过程档案范围要求同时包含科学点集合、执行证据和排除项。若科学成果存在，
快照会同时冻结科学结论和计算历史；若科学成果尚未生成，只要根工作流证据
存在，仍可生成计算历史报告。

## 6. 科学成果缺失时会发生什么

假设请求提供了 `result-001`，但科学数据仓储中没有该成果，而根工作流账本、
因果关系图和文件清单仍然存在。快照结果是：

```text
ScientificResult = null
HasCalculationHistory = true
ScientificConclusionStatus = Incomplete
CalculationHistoryStatus = Complete 或 Incomplete
Completeness = Partial
Issues 包含 evidence.scientific-result.missing
该问题 IsBlocking = false
```

这表示报告可以说明“做过哪些计算、结果如何、证据是否完整”，但不能给出
最终科学结论。若科学成果和计算历史都不存在，整体完整性为 `Insufficient`，
科学成果缺失问题才会成为阻塞问题。

## 7. 完整清单与可组装文件投影

快照同时保留两个层次：

```text
ArtifactManifest
  artifacts-manifest.json 的完整冻结副本
  保留 VerifiedForAssembly、ExcludedByPolicy、NotExpected、
  Missing、Unreadable、HashMismatch 和 SecurityRejected

Artifacts
  只包含 VerifiedForAssembly 的报告文件投影
```

`Artifacts` 只回答“哪些文件可以进入后续组装”，不回答“文件是否已经复制”。
复制、包内路径落盘、包内 `manifest.json` 和 `checksums.sha256` 都属于后续步骤。

完整清单中的问题不会被投影过滤掉。必要文件硬失败是阻塞 Error；可选文件
硬失败是非阻塞 Warning。因此快照既能看到可下载文件，也能看到为什么某些
文件不能下载。

## 8. 根工作流如何确定

根候选来自三个位置：

```text
ReportPackageScope.RootWorkflowId
ScientificResult.PointSet.Points[].Provenance.RootWorkflowId
CalculationJob.RootWorkflowId
```

处理规则：

```text
去除空白后收集非空候选
按 Ordinal 字典序排序
选择最小标识作为当前根
读取该根的账本、关系图和清单
从新证据继续补充作业和根候选
若出现更小候选，切换根并重新冻结
最多迭代 64 轮
```

多个不同候选会产生：

```text
evidence.root-workflow.conflict
Severity = Error
IsBlocking = false
```

该问题是错误级证据冲突，但不阻塞报告，因为构建器仍能确定一个稳定的根。
最终快照只保留稳定根的账本、阶段、因果关系图、文件清单和作业证据，不混合
多个根的内容。

## 9. 为什么相同证据会生成相同快照

快照摘要不直接对普通 JSON 序列化结果取哈希，而是先做规范化：

```text
递归按 Ordinal 排序对象键
数组保持业务定义的稳定顺序
阶段按 Order、StageId 排序
作业按阶段顺序、尝试序号、JobId 排序
文件按阶段、作业、逻辑路径、ArtifactId 排序
问题按问题码和引用标识排序并去重
来源指纹按来源类型和来源标识排序
清空 snapshotId 和 snapshotSha256
对紧凑规范 JSON 计算 SHA-256
```

最终：

```text
SnapshotSha256 = 规范 JSON 的 SHA-256
SnapshotId = "evidence-" + SnapshotSha256 的前 32 位
```

因此同一批持久化证据重复构建时，标识和摘要应完全一致。`CreatedAt` 取证据
中已保存的时间截面，不使用 `DateTimeOffset.UtcNow` 作为快照时间。

## 10. 对象隔离

构建器不会把调用方对象直接塞进快照：

```text
ReportPackageRequest 深拷贝
ReportPackageScope 深拷贝
ClientMetadata 复制到新字典
ScientificResult 通过契约 JSON 深拷贝
CalculationJob、Result、Validation、ParameterAudit 深拷贝
账本、阶段、关系图和文件清单深拷贝
返回的集合都是新集合
```

调用 `BuildAsync` 后修改原请求、范围、元数据或仓储对象，不应改变已经生成的
快照。这样报告生成和后续组装不会受到调用方后续修改的影响。

## 11. 证据问题和完整性

常见问题码：

```text
evidence.result-id.missing
evidence.result-id.conflict
evidence.scientific-result.missing
evidence.root-workflow.missing
evidence.root-workflow.conflict
evidence.job.missing
evidence.job.id-conflict
evidence.job.root-workflow-conflict
evidence.job.stage-conflict
evidence.result.missing
evidence.validation.missing
evidence.parameter-audit.missing
evidence.workflow-ledger.missing
evidence.workflow-ledger.root-mismatch
evidence.workflow-ledger.issue
evidence.causality.missing
evidence.causality.root-mismatch
evidence.causality.issue
evidence.artifact-manifest.missing
evidence.artifact-manifest.root-mismatch
evidence.artifact-manifest.issue
evidence.artifact.required.not-verified
evidence.artifact.optional.not-verified
```

完整性判断：

```text
科学成果 Complete 且计算历史 Complete
  → Complete

科学成果不完整或计算历史不完整，但至少有一部分证据
  → Partial

科学成果和计算历史都不存在
  → Insufficient
```

科学结论状态和计算历史状态分别记录，不把“没有科学结论”误写成
“没有计算历史”。

## 12. 本步测试

聚焦测试：

```powershell
dotnet test tests\ChemSculptor.Core.Tests\ChemSculptor.Core.Tests.csproj `
  -c Release --no-restore `
  --filter FullyQualifiedName~ReportEvidenceSnapshotBuilderTests
```

12 项测试覆盖：

```text
相同证据生成相同 SnapshotId、SnapshotSha256 和规范 JSON
科学成果缺失时仍生成计算历史并标记科学结论不完整
只读取持久化证据，不调用 BuildAsync、VerifyAsync 或发现枚举
Artifacts 只包含 VerifiedForAssembly
完整清单保留 Missing、HashMismatch 和 SecurityRejected
阶段、作业、文件和问题稳定排序并去重
从科学点 Provenance 解析根工作流
从作业记录解析根工作流
多根候选产生非阻塞冲突
根工作流切换后只冻结最终根证据
请求、范围、元数据和仓储对象无引用别名
来源指纹稳定排序并参与最终摘要
```

## 13. 验收清单

```text
给定相同持久化证据，两次构建得到相同 SnapshotId 和 SnapshotSha256
科学成果缺失但计算历史存在时，报告仍可生成且科学结论标记不完整
构建过程没有扫描文件、重算摘要或重建清单
Artifacts 只包含 VerifiedForAssembly
完整清单保留全部非成功状态
阶段、作业、文件和问题顺序稳定
请求和仓储对象修改不影响已生成快照
根工作流冲突可见但不会静默混合多个根
```

## 14. 下一步

第 9 步实现通用报告章节提供者。章节提供者只消费本快照，不重新读取实时
作业状态，也不重新验证文件。Markdown 渲染、成果包组装、包内
`manifest.json`、`checksums.sha256` 和客户端下载仍属于后续步骤。