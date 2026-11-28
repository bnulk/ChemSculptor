# 第 9 步教程：通用报告章节提供者

## 1. 本步目标

第 8 步已经生成不可变的 `ReportEvidenceSnapshot`。本步把这个证据视图转换为
`ReportDocument` 的通用章节，为第 10 步 Markdown 渲染提供稳定输入。

```text
ReportEvidenceSnapshot
  ↓
12 个 IReportSectionProvider
  ↓
ReportSectionComposer
  ↓
ReportDocument
  ↓
后续 Markdown 渲染器
```

关键约束：

```text
章节提供者只读取证据快照
不访问计算仓储、服务器文件或实时作业状态
不重新发现文件、不重算摘要、不重建因果关系
章节内容不包含 Markdown
组合器不包含 Workflow、程序或化学领域分支
新增 Workflow 不需要修改组合器或渲染器
```

## 2. 两个核心接口

### 2.1 章节提供者

```csharp
public interface IReportSectionProvider
{
    string Id { get; }
    string Title { get; }
    int Order { get; }
    ReportSection Build(ReportEvidenceSnapshot snapshot);
}
```

- `Id` 是稳定章节标识，不随显示标题变化。
- `Order` 决定默认报告顺序。
- `Build` 必须只从快照读取证据。
- 返回的章节不得依赖 Markdown、HTML 或其他渲染格式。

### 2.2 章节组合器

```csharp
public interface IReportSectionComposer
{
    ReportDocument Compose(ReportEvidenceSnapshot snapshot);
}
```

组合器会：

```text
按 Order 和 Id 排序提供者
检测重复提供者标识
调用每个提供者构建章节
校验章节 Id 和 Order 与提供者声明一致
按请求过滤章节
组装 ReportDocument
生成确定性 DocumentId
```

## 3. 默认章节

| 顺序 | 标识 | 标题 | 主要内容 |
|---:|---|---|---|
| 100 | `case-overview` | 案例概况 | 报告身份、范围、完整性、科学点和作业计数 |
| 200 | `input-identification` | 输入识别 | 科学点几何、电子态、输入文件证据 |
| 300 | `calculation-settings` | 计算设置 | 程序、方法、基组、环境、参数审计 |
| 400 | `execution-timeline` | 执行时间线 | 阶段和作业的创建、开始、完成事件 |
| 500 | `stage-details` | 阶段详情 | 阶段顺序、状态、时间、作业数和诊断 |
| 600 | `job-status` | 作业状态 | 作业状态、结果、验证、清单和诊断 |
| 700 | `validation` | 验证 | 作业验证、逐项检查、科学点验证 |
| 800 | `anomalies` | 异常 | 证据、账本、因果、清单、诊断和验证问题 |
| 900 | `recovery` | 恢复 | 父作业、修正计划、恢复尝试和恢复边 |
| 1000 | `file-index` | 文件索引 | 完整文件清单、状态、排除项和下载许可 |
| 1100 | `reproduction-info` | 复现信息 | 快照摘要、程序设置、来源指纹和文件摘要 |
| 1200 | `known-limitations` | 已知局限 | 从证据状态推导的报告限制 |

默认顺序定义在：

```csharp
ReportSectionIds.All
```

默认提供者由以下工厂创建：

```csharp
DefaultReportSectionProviders.Create()
```

## 4. 基本用法

```csharp
ReportEvidenceSnapshot snapshot =
    await snapshotBuilder.BuildAsync(request, cancellationToken);

ReportSectionComposer composer = new ReportSectionComposer(
    DefaultReportSectionProviders.Create());

ReportDocument document = composer.Compose(snapshot);
```

`document.Sections` 按默认顺序包含全部 12 个章节。

文档关键字段：

```text
DocumentId
RequestId
ResultId
Scope
SnapshotId
SnapshotSha256
Title
Profile
Summary
Completeness
Sections
CreatedAt
Metadata
```

## 5. 文档标识和确定性

`DocumentId` 由以下内容派生：

```text
SnapshotId
SnapshotSha256
提供者版本
请求章节集合
实际章节标识集合
```

因此：

```text
同一证据、同一提供者版本、同一章节集合
  → 相同 DocumentId

同一证据但请求不同章节
  → 不同 DocumentId
```

`CreatedAt` 取证据快照的时间截面，不使用 `DateTimeOffset.UtcNow`，避免相同证据
重复组装时产生不同文档。

## 6. 请求章节过滤

请求对象通过 `RequestedSectionIds` 选择章节：

```csharp
request.RequestedSectionIds = new List<string>
{
    ReportSectionIds.KnownLimitations,
    ReportSectionIds.CaseOverview,
    "unknown-section"
};
```

结果行为：

```text
只生成已知且被请求的章节
输出顺序仍按提供者 Order 和 Id
不按请求数组顺序输出
未知章节写入 report.unknown.section.ids
章节数量写入 report.section.count
```

未知章节不会使报告失败。这样可以兼容旧客户端请求和新版报告层。

## 7. 案例概况

`case-overview` 输出：

```text
报告请求
科学成果标识
根工作流标识
包范围类别
科学结论状态
计算历史状态
证据完整性
快照标识和时间
工作流目标和会话
科学点数量
作业数量
文件数量
证据问题数量
```

科学成果缺失时增加 `MissingData` 内容块，但计算历史仍可继续报告。

## 8. 输入识别

`input-identification` 从两类通用证据构建：

```text
ScientificResult.PointSet.Points
CalculationWorkflowArtifactManifest.Files
```

科学点表包含：

```text
PointId
名称
类型
状态
来源作业
原子数
电荷
多重度
电子态
几何摘要
```

输入文件只选择以下角色：

```text
JobManifest
SourceInput
GeometryInput
ProgramInput
```

没有科学点和输入文件清单时，提供者可以展示作业记录中的输入文件名线索，
但不会展示服务器绝对路径。

## 9. 计算设置

`calculation-settings` 使用：

```text
CalculationJob.Spec
CalculationParameterAudit.ResolvedParameters
CalculationParameterAudit.ProgramKeywords
```

输出作业级设置：

```text
任务类型
程序
方法
基组
电荷
多重度
环境
目标态
参数数量
```

参数审计表保留：

```text
参数键和值
来源
置信度
风险等级
是否需要审批
翻译后的程序关键词
翻译器名称和版本
```

该章节只认识通用计算模型，不认识 Gaussian、ORCA 或其他程序专用类型。

## 10. 执行时间线

`execution-timeline` 把以下事件放在同一时间线上：

```text
StageStarted
StageCompleted
JobCreated
JobStarted
JobCompleted
```

排序规则：

```text
时间戳升序
同一时间按事件类别
再按阶段和作业标识
```

时间戳只来自账本和作业记录，不使用报告生成时的当前时间。

## 11. 阶段详情

`stage-details` 输出：

```text
阶段顺序
StageId
阶段类型
状态
开始和结束时间
作业数
跳过原因
阶段诊断
```

阶段按 `Order` 和 `StageId` 排序。被明确跳过的阶段保留原因，不静默消失。

## 12. 作业状态

`job-status` 输出：

```text
JobId
阶段
尝试序号
状态
任务类型
程序
父作业
修正计划
结果状态
验证状态
清单状态
正常结束
SCF 收敛
诊断数量
```

作业诊断来自 `CalculationJob.Diagnostics` 和 `CalculationResult.Diagnostics`。

## 13. 验证

`validation` 输出三张表：

```text
作业验证摘要
逐项验证检查
科学点验证记录
验证问题
```

验证检查保留：

```text
代码
要求等级
检查范围
是否通过
严重级别
期望值
实际值
说明
```

未通过和未评估的验证会进入“已知局限”，但不会被报告层改写为通过。

## 14. 异常

`anomalies` 聚合：

```text
ReportEvidenceIssue
CalculationWorkflowEvidenceIssue
CalculationWorkflowCausalityIssue
CalculationWorkflowArtifactManifestIssue
阶段诊断
作业诊断
结果诊断
验证问题
```

每行保留来源、代码、级别、阶段、作业、引用、阻塞标志和说明。相同问题按
稳定键去重，输出按来源和代码排序。

没有显式异常时输出普通段落，不使用 `MissingData`，因为“没有异常记录”
本身不是证据缺失。

## 15. 恢复

`recovery` 识别：

```text
ParentJobId 非空的作业
CorrectionPlanId 非空的作业
AttemptNumber 大于 0 的作业
JobRecoveryOfJob 因果关系边的目标作业
```

如果因果关系图包含恢复边，恢复章节会同时展示 `SourceField`，便于确认恢复
关系来自父作业、修正计划还是尝试序号。

## 16. 文件索引

`file-index` 保留完整清单，不只展示可下载文件：

```text
VerifiedForAssembly
ExcludedByPolicy
NotExpected
Missing
Unreadable
HashMismatch
SecurityRejected
```

文件表包含：

```text
ArtifactId
阶段
作业
尝试
角色
状态
是否必要
是否可下载
是否可复现
长度
媒体类型
SHA-256
包内路径
```

排除项单独成表，保留类别、文件数、字节数、可否重新生成和原因。
文件索引不复制文件，也不重新计算摘要。

## 17. 复现信息

`reproduction-info` 输出：

```text
快照标识和 SHA-256
根工作流和科学成果
冻结时间
提供者版本
科学点和作业的程序、版本、方法、基组、环境
参数审计输入摘要
来源指纹
文件 SHA-256 和复现标志
```

来源指纹按来源类型和来源标识排序。

## 18. 已知局限

`known-limitations` 从证据自动推导，不写死某个 Workflow 的限制。当前规则包括：

```text
报告是快照时点证据
证据完整性不是 Complete
科学结论不完整
计算历史缺失或不完整
存在阻塞证据问题
文件清单缺失或不完整
必要文件未通过校验
阶段被跳过
作业失败或取消
规范化结果缺失
参数审计缺失
验证失败或未评估
```

即使没有其他问题，也会保留“报告只反映快照时点证据”的基础限制。

## 19. 领域独立性

报告层不得引用以下专用类型：

```text
AbsorptionSpectrum
NtoModels
Gaussian
```

测试通过反射检查 `ChemSculptor.Reporting` 程序集的类型、字段、属性、方法返回值、
参数、基类、接口和泛型参数，防止后续无意引入领域专用类型。

新增 Workflow 时：

```text
只要它写入通用阶段、作业、结果、验证、参数审计和文件清单
  → 现有 12 个章节即可消费
  → 不需要修改 ReportSectionComposer
  → 不需要修改第 10 步渲染器
```

如果未来需要化学领域专属内容，应作为额外领域章节提供者加入，而不是把
Gaussian、NTO 或吸收光谱分支写进通用章节或渲染器。

## 20. 测试

聚焦测试：

```powershell
dotnet test tests\ChemSculptor.Core.Tests\ChemSculptor.Core.Tests.csproj `
  -c Release --no-restore `
  --filter FullyQualifiedName~GenericReportSectionProviderTests
```

覆盖内容：

```text
全部章节和顺序稳定
科学成果缺失时仍生成计算历史章节
输入、设置和时间线使用通用证据
阶段、作业和恢复关系正确呈现
验证和异常问题被聚合
完整文件清单保留失败状态
复现信息包含指纹和摘要
章节过滤和未知章节元数据
不同 Workflow 形状复用同一组提供者
报告程序集无领域专用类型引用
```

## 21. 下一步

第 10 步实现确定性 Markdown 渲染器。渲染器只消费 `ReportDocument`：

```text
ReportDocument
  ↓
确定性 Markdown
```

渲染器不得：

```text
重新读取 ReportEvidenceSnapshot
访问计算仓储
扫描服务器文件
重算 SHA-256
包含 Workflow 或程序专用分支
```

只要章节提供者输出统一的 `ReportContentBlock`，后续新增 Workflow 就不需要
修改渲染器。