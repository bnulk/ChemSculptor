# 第 15 步教程：全过程成果包测试矩阵

## 1. 本步目标

用一组矩阵测试证明成果包在多个真实工作流形态下都保持完整和根隔离：

```text
无派生作业
多作业
失败作业
稳定性修正
优化后频率
吸收光谱
多状态 NTO
缺失文件
服务重启
重复保存
```

核心验收：

```text
单点只产生一个作业
吸收光谱产生多个历史作业
两种包都完整
两种包都不混入其他根工作流
```

## 2. 测试入口

```text
tests/ChemSculptor.Core.Tests/CalculationRunArchiveMatrixTests.cs
```

运行：

```powershell
dotnet test tests\ChemSculptor.Core.Tests\ChemSculptor.Core.Tests.csproj `
  -c Release --no-restore `
  --filter FullyQualifiedName~CalculationRunArchiveMatrixTests
```

## 3. 使用真实实现

测试只替换仓储，不替换核心流程：

```text
真实 ReportEvidenceSnapshotBuilder
真实 ReportSectionComposer
真实 ReportMarkdownRenderer
真实 ReportPackageAssembler
```

仓储替身提供：

```text
作业和结果
验证和参数审计
根工作流账本
因果关系图
完整文件清单
科学成果
```

## 4. 单点矩阵

根工作流：

```text
root-sp
  single-point
    sp-a
```

另一个干扰根：

```text
root-other
  single-point
    sp-b
```

断言：

```text
Snapshot.Jobs.Count = 1
Snapshot.Jobs[0].JobId = sp-a
包文件包含 sp-a
包文件不包含 sp-b
快照不包含 sp-b
包状态 Complete
```

这证明“单点只产生一个作业”并且根隔离成立。

## 5. 吸收光谱矩阵

根工作流：

```text
root-abs
  optimization
    opt-abs
  tddft
    tddft-abs
```

断言：

```text
Snapshot.Jobs.Count >= 2
包含 opt-abs
包含 tddft-abs
包文件包含两个作业目录
包文件不包含其他根工作流作业
包状态 Complete
```

这证明吸收光谱产生多个历史作业，并且全部进入同一包。

## 6. 复杂历史矩阵

根工作流：

```text
optimization
  opt-failed
stability
  stab-recovery
frequency
  opt-freq
nto
  nto-state-1
  nto-state-2
```

断言：

```text
失败作业 opt-failed 保留
恢复作业 stab-recovery 保留
父作业关系 opt-failed 保留
opt freq 作业保留
两个 NTO 状态作业都保留
每个作业至少有一个包内文件
包状态 Complete
```

## 7. 缺失文件矩阵

文件清单包含必要 Missing 文件时：

```text
成果包组装失败
不生成正式目录
问题码为 package.artifact.required.not_verified
```

## 8. 服务重启矩阵

第一次：

```text
构建快照
组装包
记录 SnapshotSha256 和文件路径
```

重新创建仓储和构建器：

```text
同一根目录
同一证据内容
新建快照构建器
重新组装包
```

断言：

```text
SnapshotSha256 相同
包内文件路径集合相同
```

## 9. 重复保存矩阵

```text
第一次保存 root-save 单点包
第二次以 OverwriteExisting = true 保存同一根
```

断言：

```text
两次成功
正式包目录相同
第二次包不包含其他根工作流文件
```

## 10. 测试结果

```text
新增矩阵测试：6/6 通过
Core 测试总数：395/395 通过
Release 构建：0 警告，0 错误
```

## 11. 验收结论

```text
单点包只包含一个作业
吸收光谱包包含多个历史作业
两种包都完整
两种包都不混入其他根工作流
缺失文件不会留下正式包
服务重启可以重建等价快照
重复保存保持根隔离
```

## 12. 下一步

第 16 步执行真实长流程验收：

```text
真实氧气优化
真实吸收光谱
真实多状态 NTO
下载成果包
检查全部历史作业和根隔离
```