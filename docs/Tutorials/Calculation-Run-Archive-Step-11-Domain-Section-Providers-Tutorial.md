# 第 11 步教程：领域报告章节提供者

## 1. 本步目标

在通用报告层保持不变的前提下，为不同计算工作流增加专业章节：

```text
单点
几何优化
波函数稳定性
振动分析
TDDFT
吸收光谱
NTO
```

完成目标是这些工作流都能插入自己的章节，而通用章节组合器和 Markdown
渲染器不需要增加任何领域分支。

## 2. 分层设计

```text
ChemSculptor.Reporting
  通用 ReportDocument
  通用 ReportSectionProvider
  通用 ReportSectionComposer
  确定性 Markdown 渲染器

ChemSculptor.Reporting.Domains
  领域 ReportDomainEvidenceSet
  领域 IReportDomainSectionProvider
  领域 ReportDomainSectionComposer
  单点、优化、稳定性、频率、TDDFT、吸收光谱和 NTO 提供者
```

依赖方向：

```text
Reporting.Domains
  → Reporting
  → Compute
  → ScientificData
  → Anomaly
  → InputProcessor
```

`Reporting` 不引用 `Reporting.Domains`，也不引用任何领域专用类型。

## 3. 领域章节标识

```text
domain-single-point
domain-optimization
domain-stability
domain-frequency
domain-tddft
domain-absorption-spectrum
domain-nto
```

这些标识不在 `ReportSectionIds.All` 中，因此不会改变通用报告默认结构。

## 4. 领域证据集

```csharp
public sealed class ReportDomainEvidenceSet
{
    public string RootWorkflowId { get; set; }
    public List<OptimizationResult> Optimizations { get; }
    public List<ReportStabilityEvidence> StabilityChecks { get; }
    public List<FrequencyAnalysisResult> Frequencies { get; }
    public List<TddftCalculationResult> TddftResults { get; }
    public List<AbsorptionSpectrumSubmissionResult> AbsorptionSpectra { get; }
    public List<NtoWorkflowResult> NtoResults { get; }
    public List<NtoWeightEvidence> NtoWeights { get; }
}
```

调用方在组合领域报告时显式传入已冻结的领域结果。通用报告层不知道这些类型。

## 5. 组合领域文档

```csharp
ReportDocument generic = genericComposer.Compose(snapshot);

ReportDomainEvidenceSet evidence = new ReportDomainEvidenceSet
{
    RootWorkflowId = snapshot.RootWorkflowId
};
evidence.Optimizations.Add(optimizationResult);
evidence.Frequencies.Add(frequencyResult);

ReportDomainSectionComposer domainComposer =
    new ReportDomainSectionComposer(
        DefaultReportDomainSectionProviders.Create());

ReportDocument document = domainComposer.Compose(
    generic,
    snapshot,
    evidence);
```

输出文档包含：

```text
通用章节
+
适用的领域章节
```

Markdown 渲染：

```csharp
string markdown = new ReportMarkdownRenderer().Render(document);
```

领域章节会自动出现在“其他章节”下。

## 6. 单点提供者

数据来源：

```text
ReportEvidenceSnapshot.Jobs
TaskType = SinglePoint
CalculationResult
CalculationValidationReport
```

输出：

```text
JobId
程序、方法、基组
电荷、多重度
能量、单位
正常结束
SCF 收敛
SCF 迭代
验证状态
```

单点章节直接从通用快照读取，不需要额外领域证据。

## 7. 优化提供者

数据来源：

```text
ReportDomainEvidenceSet.Optimizations
ScientificResult.Metadata 回退
ScientificResult.PointSet 最终几何回退
```

输出：

```text
优化摘要
  程序、方法、基组、步数、最终能量、收敛状态

最终收敛指标
  最大力、均方根力、最大位移、均方根位移
  每项数值、阈值和是否达标

最终几何
  原子、元素、X、Y、Z
```

每个数值行都引用作业或优化结果。

## 8. 稳定性提供者

数据来源：

```text
ReportDomainEvidenceSet.StabilityChecks
或账本中的 stability 阶段回退
```

输出：

```text
状态
不稳定类型
当前和目标多重度
电子态研究目标
本征向量
本征值
S²
轨道跃迁分量
```

没有详细稳定性结果时，只展示账本中的稳定性阶段状态和诊断。

## 9. 振动分析提供者

数据来源：

```text
ReportDomainEvidenceSet.Frequencies
或 Frequency / OptimizationFrequency 作业回退
```

输出：

```text
程序、方法、基组
正常结束
原子数、是否线型
期望模式数、实际模式数
虚频数量
最低频率
是否为极小点
ZPE
热焓校正
Gibbs 校正
全部振动模式
诊断
```

负频率在模式表中明确标记为“虚频”。

## 10. TDDFT 提供者

数据来源：

```text
ReportDomainEvidenceSet.TddftResults
```

输出：

```text
基态能量
激发态数量
激发态编号和标签
激发能
波长
振子强度
S²
轨道跃迁系数
```

## 11. 吸收光谱提供者

支持两种数据来源：

```text
显式 AbsorptionSpectrumSubmissionResult
已归档 ScientificObservable.Kind = Spectrum
```

归档观测值的 `TextValue` 保存 `TddftExcitedState` JSON。提供者会解析它，
因此服务重启后仍可从科学成果生成吸收态章节。

输出：

```text
吸收模式
优化作业
TDDFT 作业
科学成果标识
激发态编号和标签
激发能
波长
振子强度
```

## 12. NTO 提供者

数据来源：

```text
ReportDomainEvidenceSet.NtoResults
ReportDomainEvidenceSet.NtoWeights
ArtifactManifest 文件位置
```

输出列：

```text
状态 ID
序号
标签
激发能
波长
振子强度
NTO 权重
文件位置
备注
```

NTO 权重规则：

```text
NtoWeightEvidence 存在
  → 输出权重和来源引用

NtoWeightEvidence 不存在
  → 输出“未解析”
  → 不得把缺失权重解释为零
```

当前 NTO 输出解析器尚未提取 Gaussian NTO 权重。后续只需在 NTO 解析层填充
`NtoWeights`，领域报告提供者不需要修改。

文件位置优先使用完整文件清单中的包内路径；没有清单时回退到输出文件名。

## 13. 领域组合器

`ReportDomainSectionComposer`：

```text
按 Order 和 Id 排序领域提供者
检测重复领域章节标识
根据 RequestedSectionIds 过滤
只追加 AppliesTo 为 true 的章节
保留通用章节原顺序
设置领域提供者版本
更新领域章节数量
重算 DocumentId
```

`DocumentId` 的计算包含：

```text
通用 DocumentId
领域提供者版本
领域章节规范 JSON 摘要
领域章节标识集合
```

因此相同证据和领域章节重复组合得到相同 DocumentId 和 Markdown。

## 14. Markdown 输出

通用渲染器不认识领域章节，但已经支持“其他章节”：

```text
## 其他章节
### 几何优化
...
### 振动分析
...
### NTO 自然过渡轨道
...
```

因此新增领域提供者不需要修改渲染器。

## 15. 测试

聚焦测试：

```powershell
dotnet test tests\ChemSculptor.Core.Tests\ChemSculptor.Core.Tests.csproj `
  -c Release --no-restore `
  --filter FullyQualifiedName~ReportDomainSectionProviderTests
```

覆盖：

```text
单点插入领域章节
优化展示能量、收敛指标和最终几何
opt freq 同时插入优化和频率章节
吸收光谱同时插入 TDDFT 和吸收光谱章节
NTO 输出全部要求列和权重
稳定性输出本征向量和跃迁
吸收光谱从归档观测值回退
优化从科学成果元数据和几何回退
领域组合不修改通用章节且结果确定
RequestedSectionIds 可以过滤领域章节
```

## 16. 验收清单

```text
通用 Reporting 项目不引用领域专用类型
单点工作流可以插入单点章节
优化工作流可以插入优化章节
opt freq 可以同时插入优化和频率章节
吸收光谱可以插入 TDDFT 和吸收光谱章节
NTO 可以插入 NTO 章节
NTO 章节包含状态、波长、振子强度、权重、文件和备注
领域章节都有证据引用
通用章节顺序在领域组合后保持不变
Markdown 渲染器无需修改
相同领域证据重复组合得到相同 DocumentId 和 Markdown
```

## 17. 下一步

第 12 步实现成果包组装器：把最终 ReportDocument、report.md、证据快照和已验证
文件复制到确定性的档案目录结构。

组装器只能消费已冻结文档、证据快照和文件清单，不重新发现文件或重算摘要。