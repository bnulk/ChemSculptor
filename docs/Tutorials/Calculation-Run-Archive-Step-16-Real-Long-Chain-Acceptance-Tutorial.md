# 第 16 步教程：真实长流程验收与成果包核对

## 1. 本步目标

使用真实 Gaussian 16 执行至少一条完整长链路：

```text
opt freq → TDDFT → NTO
```

并核对：

```text
根工作流账本
阶段和作业历史
因果关系
产物发现快照
完整文件清单
SHA-256
report.md
目录包和 ZIP
科学数字证据引用
失败和修正证据
```

本步不是只验证“命令能跑通”，而是验证成果包能否证明：

```text
这个包属于哪个根工作流
每个阶段执行了哪些作业
每个科学数字来自哪个作业或文件
哪些文件被校验并复制
失败和修正是否保留
```

## 2. 测试入口

```text
tests/ChemSculptor.Core.Tests/RealLongChainArchiveTests.cs
tests/ChemSculptor.Core.Tests/OptimizationStabilityRealGaussianTests.cs
```

运行真实 H2O 长链路：

```powershell
$env:CHEMSCULPTOR_RUN_REAL_GAUSSIAN='1'
$env:CHEMSCULPTOR_KEEP_REAL_GAUSSIAN='1'
dotnet test tests\ChemSculptor.Core.Tests\ChemSculptor.Core.Tests.csproj `
  -c Release --no-restore `
  --filter "FullyQualifiedName~RealLongChainArchiveTests"
```

运行真实 O2 稳定性修正：

```powershell
$env:CHEMSCULPTOR_RUN_REAL_GAUSSIAN='1'
$env:CHEMSCULPTOR_KEEP_REAL_GAUSSIAN='1'
dotnet test tests\ChemSculptor.Core.Tests\ChemSculptor.Core.Tests.csproj `
  -c Release --no-restore `
  --filter "FullyQualifiedName~OptimizationStabilityRealGaussianTests"
```

同时运行：

```powershell
dotnet test tests\ChemSculptor.Core.Tests\ChemSculptor.Core.Tests.csproj `
  -c Release --no-restore `
  --filter "FullyQualifiedName~RealLongChainArchiveTests|FullyQualifiedName~OptimizationStabilityRealGaussianTests"
```

真实 Gaussian 路径：

```text
C:\G16W\g16.exe
```

## 3. H2O 长链路输入

测试使用水分子：

```text
O  0.000000  0.000000  0.117300
H  0.000000  0.757200 -0.469200
H  0.000000 -0.757200 -0.469200
```

执行顺序：

```text
1. opt freq 联合优化频率
2. 使用优化后几何执行 TDDFT，请求 3 个激发态
3. 从 TDDFT 结果中选择状态
4. 逐个提交派生 NTO 作业
```

测试请求中的 NTO 选择模式为 `Default`，真实运行选中状态 1 和状态 3，
因此 NTO 阶段有两个独立作业。

## 4. 自动证据链

本步不使用测试手写账本，也不使用测试手写文件清单。

真实调用链：

```text
FileCalculationRepository.SaveJobAsync
  → FileCalculationWorkflowEvidenceLedgerRepository.AttachJobAsync
  → workflow-runs/<RootWorkflowId>/ledger.json
```

```text
FileCalculationWorkflowInventoryRepository
  → 枚举账本中的全部作业尝试
```

```text
FileCalculationWorkflowCausalityRepository.BuildAsync
  → workflow-runs/<RootWorkflowId>/causality.json
```

```text
FileCalculationWorkflowArtifactDiscoveryRepository.DiscoverAsync
  → workflow-runs/<RootWorkflowId>/artifacts-discovery.json
```

```text
FileCalculationWorkflowArtifactManifestRepository.BuildAsync
  → workflow-runs/<RootWorkflowId>/artifacts-manifest.json
```

```text
ReportEvidenceSnapshotBuilder
  → ReportSectionComposer
  → ReportDomainSectionComposer
  → ReportMarkdownRenderer
  → ReportPackageAssembler
```

测试断言自动产物发现和自动清单都完整，且 `VerifyAsync` 复核通过。

## 5. 本次真实结果

```text
根工作流：workflow-real-chain-d34e5a31b3ae4fe79878a983ee17dec9
阶段：3
作业：4
文件：43
总字节：5,448,305
PackageId：package-dc11d6ae875565582435355e17d1d156
包状态：Partial
```

阶段：

```text
01-optimization-frequency
02-tddft
03-nto
```

作业：

```text
1 个 opt freq 作业
1 个 TDDFT 作业
2 个 NTO 派生作业
```

NTO 作业的父作业是 TDDFT 作业，两个 NTO 状态分别保留，不以“最后一个
NTO 作业”覆盖前一个。

## 6. 证据持久化修复

真实运行暴露了原先只在测试数据中存在的证据缺口。本步同步修复生产代码：

```text
CalculationInputPreparationSkill
  保存 input/molecule.xyz

CalculationResultExtractionWorkflowSkill
  优化、opt freq 和 TDDFT 保存 results/result.json

TddftCalculationService
  保存 validation.json

NtoTransitionCalculationSkill
  复制源几何到 input/molecule.xyz
  保存 parameters.json
  保存 result.json
  保存 validation.json
  成功作业标记为 Validated

GaussianWavefunctionStabilityCheckSkill
  保存稳定性检查坐标、参数审计、结果和验证

GaussianRecoveryJobProvider / OptimizationRecoveryJobExecutionSkill
  保存修正作业坐标、参数审计、结果和验证

OptimizationFrequencyAnalysisSkill
  保存恢复后频率作业坐标、参数审计、结果和验证
```

因此自动产物发现不再把 `input/molecule.xyz` 或 `results/result.json`
误报为缺失。

## 7. 科学数字追溯验收

测试不只检查报告里出现了 JobId，还直接检查报告中间表示：

```text
各阶段结果和领域章节中的 IsScientificValue 行必须有 EvidenceReferences
所有 IsScientificClaim 内容块必须有 EvidenceReferences
所有 EvidenceId 不能为空
```

报告必须包含：

```text
几何优化
振动分析
TDDFT 激发态
NTO 自然过渡轨道
```

真实报告中的典型引用包括：

```text
job:<jobId>
result:<jobId>
validation:<jobId>
audit:<jobId>
artifact:<jobId>:input/molecule.xyz
artifact:<jobId>:run/output.log
tddft:<jobId>
nto:<jobId>
nto-state:<stateId>
```

## 8. 文件清单和 SHA-256 验收

自动清单汇总结果：

```text
FileCount：43
VerifiedCount：43
RequiredVerifiedCount：43
ErrorCount：0
IsComplete：true
```

测试逐个检查服务器清单中的已验证文件：

```text
包内路径存在
文件长度一致
实际 SHA-256 与清单一致
```

成果包组装器另外生成并校验：

```text
manifest.json
checksums.sha256
report.md
```

正式目录校验通过后才原子切换，ZIP 也只在正式目录生成后创建。

## 9. 结果包目录

真实测试保留的临时根目录包含：

```text
workflow-runs/
  <RootWorkflowId>/
    ledger.json
    causality.json
    artifacts-discovery.json
    artifacts-manifest.json

jobs/
  <jobId>/
    manifest.json
    parameters.json
    input/
      <jobId>.gjf
      molecule.xyz
    run/
      <jobId>.gjf
      <jobId>.chk
      <jobId>.fchk
      output.log
      stdout.log
      stderr.log
    results/
      result.json
      validation.json

packages/
  real-long-chain/
    manifest.json
    checksums.sha256
    report.md
    process/
  real-long-chain.zip
```

## 10. Partial 状态说明

本次 H2O 长链路没有调用科学数据归档，因此：

```text
没有 ScientificResult
没有 ResultId
证据问题只有 evidence.result-id.missing
报告标题为“计算历史报告”
科学结论区标记为不完整
包状态为 Partial
```

这是真实状态，不应改写成 `Complete`。

`Partial` 在这里表示“科学成果未归档”，不是“执行文件缺失”或“摘要不一致”。
全部 4 个作业仍有：

```text
result.json
validation.json
parameters.json
```

若要把该包提升为 `Complete`，下一步必须：

```text
归档 ScientificResult
产生 ResultId
把 ResultId 写入 ReportPackageScope
重新构建快照、报告和成果包
```

## 11. O2 失败和修正验收

真实 O2 测试执行：

```text
单重态 O2 优化
→ 波函数稳定性检查发现不稳定
→ 稳定性修正
→ 稳定性复检
→ 频率分析
```

本次真实账本：

```text
根工作流：job-2a45797e663e4ea1acbc5857debad08d
阶段：4
作业尝试：5
修正作业：job-aba46de20036455caeeb7f6e14d757e4
修正计划：plan-2ddf98ef74c34bfeb7d1fb6cb3a5099f
父作业：job-2a45797e663e4ea1acbc5857debad08d
尝试序号：1
修正后稳定性：Stable
最终多重度：3
```

因果关系图包含：

```text
JobRecoveryOfJob
  from: 修正作业
  to:   原优化作业
  evidence: CorrectionPlanId
  required: true
```

因果图节点 9、边 10、问题 0。

真实 O2 包：

```text
目录：real-o2-stability/
ZIP：real-o2-stability.zip
PackageId：package-e61bdcf819879b0c4d1ee7b0cbc3c30b
文件：48
总字节：5,053,586
状态：Partial
evidence.result-id.missing：1
报告包含：Unstable、Stable、修正作业、父作业、频率阶段
```

这说明失败、稳定性复检、修正作业和后续频率作业都保留在同一个根工作流中，
并全部进入可下载成果包。

## 12. 验收命令汇总

构建：

```powershell
dotnet build ChemSculptor.slnx -c Release -m:1 --no-restore
```

非真实测试：

```powershell
dotnet test tests\ChemSculptor.Core.Tests\ChemSculptor.Core.Tests.csproj `
  -c Release --no-restore
```

真实 Gaussian 合并验收：

```powershell
$env:CHEMSCULPTOR_RUN_REAL_GAUSSIAN='1'
$env:CHEMSCULPTOR_KEEP_REAL_GAUSSIAN='1'
dotnet test tests\ChemSculptor.Core.Tests\ChemSculptor.Core.Tests.csproj `
  -c Release --no-restore `
  --filter "FullyQualifiedName~RealLongChainArchiveTests|FullyQualifiedName~OptimizationStabilityRealGaussianTests"
```

## 13. 本次结果

```text
Release 构建：0 警告，0 错误
Core 测试：396/396 通过
真实 H2O 长链路：1/1 通过
真实 O2 稳定性修正：1/1 通过
```

## 14. 验收结论

```text
H2O opt freq → TDDFT → NTO 真实链路完成
全部阶段和作业进入同一根工作流
NTO 两个状态分别保留
自动产物发现和自动文件清单完整
真实 report.md 中科学数值和科学陈述都有证据引用
目录包和 ZIP 生成并校验成功
O2 单重态不稳定被修正为三重态
O2 修正关系在账本和因果图中清晰可见
O2 修正链已生成独立成果包
H2O 包和 O2 包状态均为 Partial，原因是没有归档 ScientificResult/ResultId
```

## 15. 下一步建议

如果用户要求“完整科学成果包”，下一步应做：

```text
把 H2O 优化、频率、TDDFT 和 NTO 结果归档为 ScientificResult
记录科学点、关系、物理量和来源作业
使用 ResultId 重建报告和成果包
验证状态从 Partial 提升到 Complete
```

如果用户要求端到端客户端验证，下一步应做：

```text
通过真实 GUI 点击“保存完整包”
走真实 HTTP /packages 和 ZIP 下载
核对下载目录与本次真实包文件集合一致
```