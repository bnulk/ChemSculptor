# 全过程计算档案包规范

## 1. 方案标识

```text
方案名称：Calculation Run Archive Package
中文名称：全过程计算档案包
规范版本：1.0
状态：已冻结
适用范围：一个根工作流完成的全部计算过程
档案边界：RootWorkflowId
```

本规范只冻结全过程计算档案包的语义、边界、收录规则、目录结构、
缺失状态和验收标准，不规定具体实现代码。

## 2. 目的

全过程计算档案包用于回答以下问题：

```text
这次客户端请求最终做了什么
经过了哪些阶段
每个阶段提交了哪些作业
每个作业尝试使用了什么输入
每个作业尝试产生了什么输出
哪些作业失败、被拒绝或被取代
异常如何诊断和修正
最终科学结论由哪个作业产生
下载后能否复现和审计整个过程
```

全过程计算档案包不是只保存最后一个成功作业的文件。

## 3. 与科学点成果包的关系

ChemSculptor 同时保留两种包，二者职责不同：

```text
Scientific Point Artifact Package
  科学点成果包
  保存最终科学结果和科学点集合
  是计算部分与“数据转文章”部分的连接点

Calculation Run Archive Package
  全过程计算档案包
  保存根工作流下全部阶段和全部作业尝试
  用于复现、审计、排错、质量检查和长期归档
```

全过程计算档案包必须把科学点集合作为正式组成部分完整保留：

```text
全过程计算档案包
├─ science/
│    科学点集合、关系、物理量和科学叙述
└─ process/
     全部阶段、全部作业尝试和全部过程文件
```

不能用全过程计算档案包取代科学点集合，也不能用科学点集合
代替全部计算过程。

正式关系：

```text
RootWorkflowId
  决定全过程档案包含哪些执行证据

ScientificResult.PointSet
  决定最终科学结果包含哪些科学点

CalculationPoint.CalculationJobId
  把一个科学点追溯到接受它的计算作业

process/ 中保留的失败和被取代作业
  不自动进入科学结论
  但必须在全过程档案中保留
```

“数据转文章”部分正式消费 `science/`，不直接消费 `process/`。

## 4. 核心术语

### 4.1 根工作流

一次客户端科研请求对应的完整工作流运行。

```text
RootWorkflowId 是全过程档案的唯一范围标识
不得使用“最新作业”“最后一个作业”或“最终成果作业”替代
```

### 4.2 阶段

根工作流中的一个可识别计算阶段，例如：

```text
输入准备
结构优化
波函数稳定性检查
稳定性修正
恢复优化
振动分析
TDDFT 单点计算
NTO 计算
后处理
科学数据归档
```

阶段名称可以是领域语义，但阶段记录必须使用稳定阶段标识和顺序。

### 4.3 作业尝试

某个阶段提交的一次具体计算作业。

同一阶段可以有多个作业尝试：

```text
原始尝试
重试尝试
SCF 修正尝试
稳定性修正尝试
多重度修正尝试
优化恢复尝试
NTO 单状态作业
```

每个作业尝试必须独立保存，不能只保留最终成功尝试。

### 4.3.1 阶段与作业因果关系

全过程档案必须能够区分以下四类关系：

```text
StageContainsJob
  阶段明确包含一个作业尝试

StagePrecedesStage
  阶段按声明顺序位于另一个阶段之前，不自动等同于科学因果

JobDerivedFromJob
  一个作业由另一个作业派生，例如频率作业来自最终优化作业

JobRecoveryOfJob
  一个作业用于修正另一个作业的失败或异常
```

关系必须来自持久化证据，不能仅根据时间戳推断。首批证据字段为：

```text
Stages[].JobAttemptIds
Stages[].Order
JobAttempts[].ParentJobId
JobAttempts[].AttemptNumber
JobAttempts[].CorrectionPlanId
```

父作业缺失、跨根工作流、自引用、循环、阶段归属冲突和重复边必须
显式记录。阶段声明顺序不是必要条件；作业派生和恢复关系是必要条件。

### 4.3.2 全过程产物发现快照

最终档案 Manifest 之前必须先建立产物发现快照。发现快照固定写入：

```text
workflow-runs/<RootWorkflowId>/artifacts-discovery.json
```

发现快照回答“候选文件属于哪个阶段和作业尝试、角色是什么、是否必要、
当前是否存在、为何被排除或无法访问”。它不是最终档案 Manifest：

```text
发现快照状态 Present
  文件存在，可在后续清单阶段读取

最终 Manifest 状态 Included
  文件已经被成果包组装器接受并复制到包内
```

发现阶段不得提前把 `Present` 改写为 `Included`。

通用文件角色至少包括：

```text
JobManifest
SourceInput
GeometryInput
ProgramInput
PrimaryOutput
ConsoleOutput
RestartState
NormalizedResult
ValidationEvidence
ParameterAudit
ProcessingPlan
PostProcessOutput
ScientificData
Narrative
Report
Manifest
Checksum
Other
```

发现状态至少包括：

```text
Present
ExcludedByPolicy
NotExpected
Missing
Unreadable
SecurityRejected
```

发现范围以完整作业清单为准，覆盖正常、失败、取消和恢复作业尝试，
不受界面展示筛选影响。通用扫描范围为作业根、`input/`、`run/` 和
`results/`；程序专用候选规则由程序适配器提供。

发现策略必须显式汇总 scratch、缓存、临时文件、锁文件、操作系统元数据
和零字节控制流。未知持久化文件进入 `Other`，不得静默忽略。必要条件
缺失、不可读、越界或被排除时，发现快照必须标记为不完整。

所有候选路径必须位于所属作业目录内。拒绝目录穿越和绝对路径越界，
拒绝跟随符号链接或 Windows 重解析点。快照只保存规范化逻辑路径，
不得泄露服务器绝对路径。

### 4.4 持久化证据

根工作流结束后仍应保留、可复制、可校验并可用于复现或审计的文件和记录。

### 4.5 临时运行数据

计算程序或运行环境产生的暂存、交换、缓存、锁文件和自动临时文件。

### 4.6 科学点集合

`ScientificResult.PointSet`，包含科学点、状态、来源、验证、关系和物理量。

## 5. “完整”的正式定义

全过程档案包中的“完整”只表示证据采集和封装完整，不表示计算一定成功。

档案包完整必须同时满足：

```text
根工作流范围明确
全部阶段记录存在
全部作业尝试记录存在
每个阶段和作业的关联存在
全部应保留输入文件存在
全部应保留输出文件存在
全部检查点状态已记录
全部规范化结果状态已记录
全部验证结果状态已记录
全部参数审计状态已记录
全部后处理产物状态已记录
每个预期文件都有包含、缺失或排除状态
每个已包含文件都有长度和 SHA-256
科学点集合已按冻结时状态保存
manifest.json 与 checksums.sha256 有效
```

以下情况不自动使档案包不完整：

```text
某个计算作业失败
某个计算作业被取消
SCF 没有收敛
优化没有收敛
稳定性检查发现不稳定
某个阶段被明确跳过
某个科学点被拒绝或被取代
某个程序没有产生可选后处理产物
```

只要这些情况本身有完整记录，它们就是全过程证据。

## 6. 包级状态

档案包状态与计算结论状态必须分开。

### 6.1 档案完整性

```text
Complete
  全部预期证据可用且通过校验

Partial
  包已生成，但存在缺失、不可读、摘要不一致或安全拒绝的证据

Failed
  包没有成功生成，或 manifest/checksum 不能作为有效入口
```

规定：

```text
计算失败 + 证据完整 = Complete
计算成功 + 关键证据缺失 = Partial
无法完成封装或完整性入口无效 = Failed
```

### 6.2 计算结论状态

```text
Succeeded
PartiallySucceeded
Failed
Canceled
InProgress
Unknown
```

计算结论状态来自工作流和科学结果，不改变档案完整性定义。

### 6.3 时间截面

每个档案包必须有冻结时间 `CapturedAt`。

```text
完整档案只针对已结束的根工作流
已结束包括 Succeeded、PartiallySucceeded、Failed 和 Canceled
运行中的工作流只能生成临时快照，不能标记为 Complete
运行中快照必须标记 InProgress 或 Partial，并写明 CapturedAt
```

## 7. 收录范围

### 7.1 请求和工作流证据

必须收录：

```text
原始客户端请求文本
规范化请求
工作流选择结果
参数解析结果
工作流定义快照
工作流运行状态
阶段顺序
节点状态
阶段和作业关联
时间线
环境记录
会话文本
用户确认和澄清记录
```

### 7.2 阶段证据

每个阶段必须有一个阶段记录，包含：

```text
StageId
阶段类型
阶段顺序
所属根工作流
状态
开始时间和结束时间
输入引用
输出引用
关联作业 ID
跳过原因
失败原因
诊断
关联科学点 ID
```

阶段状态至少支持：

```text
Planned
Running
Completed
Failed
Skipped
Canceled
Unknown
```

明确跳过的阶段也必须记录，不能从时间线中消失。

### 7.3 作业证据

每个作业尝试必须收录：

```text
CalculationJob 记录
所属阶段
JobId
ParentJobId
RootWorkflowId
AttemptNumber
CalculationSpec
参数审计
作业状态
工作区逻辑标识
输入来源
程序输入文件
程序主要输出
stdout 和 stderr
检查点文件
规范化结果
验证报告
处理方案
诊断和错误
后处理产物
全部其它持久化文件
```

作业记录不得只保存最终 `AcceptedJobId`。

### 7.4 输入证据

按适用情况收录：

```text
用户原始坐标
规范化几何
几何验证报告
每个作业的 source input
每个作业实际提交的程序输入
输入模板变量和模板标识
规范参数和程序参数翻译结果
重启或续算使用的输入状态
```

若某作业在输入生成前失败：

```text
输入文件标记 NotExpected
失败原因必须保留
不得伪造空输入文件
```

### 7.5 输出证据

按适用情况收录：

```text
程序主要输出
非空 stdout
非空 stderr
检查点文件
格式化检查点
规范化 result.json
validation.json
processing-plan.json
program-processing-plan.json
诊断文件
```

### 7.6 后处理与派生证据

凡由本根工作流产生并服务于结果解释、图形、报告或继续计算的持久化文件，
都必须进入清单，例如：

```text
光谱状态表
NTO 权重表
NTO 检查点
轨道或密度 cube
图像
CSV 和 JSON 数据表
可复现脚本
程序后处理原始日志
```

通用规范不硬编码具体程序和扩展名。具体程序通过适配器声明候选产物规则。

### 7.7 科学结果证据

必须收录冻结时的：

```text
ScientificResult
CalculationPointSet
CalculationPoint
CalculationPointRelation
ScientificObservable
科学叙述包
点摘要
来源说明
最终摘要
```

科学点集合不得因为全过程归档而被改写。

特别规定：

```text
原始点和恢复点都保留
Candidate、Accepted、Rejected、Superseded 状态必须保留
不得把被拒绝或被取代的点改成 Accepted
不得删除失败点
没有可下载文件的点仍保留结构和状态
```

## 8. 排除范围

### 8.1 默认排除

以下内容默认不进入档案包：

```text
scratch 目录
临时交换文件
程序缓存
操作系统临时目录
锁文件
正在写入或未稳定的文件
进程崩溃转储，除非被显式声明为诊断证据
零字节 stdout 或 stderr
构建和运行缓存
与根工作流无关的其它工作区文件
```

### 8.2 排除不等于静默丢弃

排除项必须写入 `exclusions.json`，记录：

```text
排除类别
作业或目录引用
数量
总字节数
排除原因
能否重新生成
是否影响复现
```

默认只记录排除统计，不复制排除文件内容。

### 8.3 显式证据优先

如果一个 scratch 或缓存文件被工作流明确记录为完成科学解释所必需，
应在归档前把它提升为正式后处理产物，并赋予明确逻辑路径和文件角色。

未提升的临时文件不进入档案包。

### 8.4 未分类持久化文件

对于根工作流管理的作业目录内、且不属于默认排除项的未分类普通文件：

```text
默认放入 other/
在清单中标记为 Other
不得因为适配器尚未识别而静默遗漏
```

如果文件不能安全读取或有路径风险：

```text
标记为 SecurityRejected 或 Unreadable
档案完整性至少降为 Partial
保留问题记录
```

### 8.5 路径边界

档案采集边界必须是最小必要根目录集合：

```text
根工作流输入和几何目录
该根工作流下全部作业目录
该根工作流明确声明的后处理目录
科学数据仓储中属于该根工作流的记录
```

禁止把整个服务器 home、工作区根目录或任意外部目录递归打包。

## 9. 条件必需证据

“全部输入输出”按作业实际到达的状态判定，不要求不存在阶段产生空文件。

| 作业到达状态 | 条件必需证据 |
|---|---|
| Created | job.json、阶段关联、请求和工作流记录 |
| InputGenerated | 上述证据、参数审计、source input、程序输入 |
| Queued | 上述证据、队列或提交记录 |
| Running | 上述证据、已产生的输出和标准流 |
| Completed | 上述证据、主要输出、非空 stdout/stderr、已知检查点 |
| Parsed | 上述证据、result.json、产物描述、解析诊断 |
| Validated | 上述证据、validation.json |
| Failed | 失败诊断、已产生的全部输入输出和程序返回信息 |
| Canceled | 取消诊断、已产生的全部输入输出和取消时间 |

规则：

```text
没有到达某个状态时，该状态新增的证据为 NotExpected
到达某个状态后，该状态要求的证据缺失为 Missing
Missing 必须使档案完整性降为 Partial
```

## 10. 文件证据状态

每个预期文件必须获得以下状态之一：

```text
Included
  已收录，文件可读并完成 SHA-256 校验

ExcludedByPolicy
  按临时文件、缓存或范围规则排除

NotExpected
  当前作业状态不应产生该文件

Missing
  当前作业状态要求该文件，但文件中不存在

Unreadable
  文件存在但无法读取或无法稳定打开

HashMismatch
  实际 SHA-256 与来源记录不一致

SecurityRejected
  路径越界、绝对路径、链接穿越或其它安全规则拒绝
```

禁止把 `Missing` 文件从清单中删除。缺失本身必须可见。

## 11. 文件身份和角色

### 11.1 稳定身份

文件身份至少由以下内容确定：

```text
RootWorkflowId
StageId
CalculationJobId
逻辑相对路径
文件角色
```

不得使用数组位置、当前时间或下载名作为唯一身份。

### 11.2 文件角色

文件角色至少支持：

```text
RequestInput
GeometryInput
ProgramInput
PrimaryOutput
ConsoleOutput
RestartState
NormalizedResult
ValidationEvidence
ParameterAudit
PostProcessOutput
ScientificData
Narrative
Report
Manifest
Checksum
Other
```

### 11.3 重复文件

同一物理文件可以因多个逻辑角色被引用，但必须满足：

```text
逻辑身份不同
引用关系清楚
包内只有一个权威副本
清单记录全部逻辑角色
```

## 12. 目录结构

```text
calculation-run-<rootWorkflowId>/
  manifest.json
  checksums.sha256
  README.md
  report.md
  report.json
  exclusions.json

  science/
    scientific-result.json
    point-set.json
    relations.json
    observables.json
    narratives/
      final-summary.txt
      organization.txt

  process/
    request.json
    conversation.txt
    workflow-definition.json
    workflow-run.json
    timeline.json
    environment.json

    stages/
      01-<stageId>/
        stage.json
        jobs/
          attempt-00_<jobId>/
            job.json
            parameters.json
            artifacts.json

            input/
              source/
              generated/

            output/
              primary/
              console/

            checkpoints/

            parsed/
              result.json
              validation.json
              processing-plan.json
              program-processing-plan.json

            postprocess/
            other/

  scripts/
    reproducible/
```

说明：

```text
stages/ 按阶段顺序编号
jobs/ 按尝试顺序编号
attempt-00 是原始尝试
attempt-01 及以后是重试、修正或恢复尝试
同一作业的输入输出不跨作业目录混合
科学点目录与过程作业目录通过标识关联，不复制成两套互相矛盾的结论
```

## 13. manifest.json

`manifest.json` 是档案包唯一正式入口。

包级至少包含：

```text
ArchiveSpecVersion
PackageId
RootWorkflowId
ResultId
CapturedAt
ArchiveCompleteness
ComputationOutcome
Stages[]
SciencePointSet
Files[]
ExclusionsSummary
TotalBytes
Warnings
```

每个阶段至少包含：

```text
StageId
StageType
Order
Status
StartedAt
CompletedAt
JobAttemptIds[]
SkippedReason
Diagnostics[]
SciencePointIds[]
```

每个作业尝试至少包含：

```text
CalculationJobId
StageId
ParentJobId
AttemptNumber
State
Program
TaskType
InputEvidence[]
OutputEvidence[]
CheckpointEvidence[]
NormalizedResult
Validation
ParameterAudit
PostProcessEvidence[]
Diagnostics[]
```

每个文件至少包含：

```text
ArtifactId
LogicalPath
PackagePath
Role
SourceType
SourceReferenceId
CalculationJobId
StageId
MediaType
Status
Length
Sha256
RequiredForCompleteness
Reproducible
```

禁止写入：

```text
服务器绝对文件路径
服务器凭据
环境变量中的秘密值
临时下载地址
客户端本机路径
```

## 14. checksums.sha256

必须包含包内除 `checksums.sha256` 自身之外的每个实际文件。

每行至少表达：

```text
SHA-256
相对包根目录的路径
```

校验要求：

```text
文件存在
长度与 manifest 一致
SHA-256 与 manifest 和 checksums.sha256 一致
manifest 中 Included 文件都能在包中找到
包内不存在未进入 manifest 的普通文件
```

## 15. 科学点集合的冻结语义

`science/point-set.json` 必须是冻结时刻科学点集合的规范副本。

必须保持：

```text
PointId
CalculationJobId
Status
Provenance
Validations
Artifacts
Relations
Observables
```

全过程档案可以增加指向阶段和作业的索引，但不得修改科学点原有含义。

如果某个科学点引用最后被拒绝的作业：

```text
科学点状态保持原样
该作业在 process/ 中完整保存
不得为了归档方便改成 Accepted
```

## 16. 缺失和失败规则

### 16.1 计算失败

计算失败时必须保留：

```text
失败作业
失败输入
已产生输出
标准输出和标准错误
程序返回信息
诊断
验证报告
修正计划和派生作业
```

### 16.2 输入缺失

```text
作业已开始但输入不存在：Missing，包 Partial
作业未开始且输入本来不应存在：NotExpected，不降低完整性
```

### 16.3 输出缺失

```text
作业到达 Running 或 Completed 但主要输出缺失：Missing，包 Partial
进程启动失败且程序没有创建输出：允许 Missing，但必须保留 stderr 和进程诊断
```

### 16.4 检查点缺失

```text
程序已明确生成检查点路径但文件缺失：Missing
任务类型本来不需要检查点：NotExpected
检查点不能下载但文件存在：Unreadable 或 SecurityRejected
```

### 16.5 验证缺失

```text
工作流声明该阶段应执行验证但 validation.json 缺失：Missing，包 Partial
阶段被明确跳过：NotExpected，并记录跳过原因
```

### 16.6 参数审计缺失

```text
作业已进入 InputGenerated 但 parameters.json 缺失：Missing，包 Partial
作业在参数解析前失败：NotExpected
```

### 16.7 后处理缺失

```text
工作流记录后处理应产生某文件但缺失：Missing，包 Partial
后处理未执行或被明确跳过：NotExpected，并记录原因
后处理失败：保留失败日志和诊断，不伪造结果文件
```

## 17. 排序和确定性

为了可审计和可测试，清单必须使用稳定排序：

```text
阶段按 Order 和 StageId 排序
作业按 AttemptNumber 和 CalculationJobId 排序
文件按 LogicalPath 排序
科学点按 PointId 排序
关系按 RelationId 排序
物理量按 ObservableId 排序
诊断按稳定代码和时间排序
```

相同冻结证据重新生成清单时：

```text
标识不变
包含状态不变
SHA-256 不变
排序不变
```

允许变化的时间字段必须集中记录在包级元数据中，不得混入科学点身份。

## 18. 安全和可移植性

```text
只允许访问根工作流允许的目录
拒绝绝对路径
拒绝目录穿越
拒绝未经允许的符号链接或重解析点
服务器绝对路径不进入包
文件名使用规范化相对路径
科学数据中的服务器路径转换为逻辑引用
```

## 19. 本阶段不包含

```text
不实现根工作流持久化索引
不实现全部作业枚举
不实现文件复制和打包
不实现 checksums.sha256 生成器
不实现 API 和 WinForms 下载
不实现 Markdown 报告渲染
不修改科学点集合结构
```

## 20. 第一步验收标准

第一步完成必须同时满足：

```text
1. 已明确全过程档案以 RootWorkflowId 为边界
2. 已明确全部阶段、全部作业尝试和全部持久化证据必须保留
3. 已明确输入、输出、检查点、规范化结果、验证、参数审计和后处理产物的收录规则
4. 已明确失败、取消、跳过、被拒绝和被取代作业同样保留
5. 已明确 scratch、缓存、临时文件和锁文件的排除规则
6. 已明确排除项必须生成可见清单，不允许静默丢弃
7. 已明确未分类持久化文件进入 other/ 而不是被忽略
8. 已明确缺失、不可读、摘要不一致和安全拒绝的状态
9. 已明确计算失败和档案包不完整的区别
10. 已明确科学点集合是最终科学结果和“数据转文章”的连接点
11. 已明确全过程档案不得取代或改写科学点集合
12. 已明确 manifest.json 和 checksums.sha256 是档案完整性的正式入口
13. 已明确包内不得包含服务器绝对路径和秘密信息
14. 已明确本阶段不写实现代码
```

## 21. 后续实现验收场景

本规范的实现阶段至少需要验证以下场景：

```text
单点计算只有一次作业尝试
优化包含原始优化、稳定性检查、修正和恢复优化
优化后振动分析包含独立频率作业
吸收光谱包含优化、TDDFT 和科学归档
NTO 包含多个派生状态作业
某作业在输入生成前失败
某作业运行失败但 stderr 完整
某预期输出缺失
某检查点摘要不一致
某临时 scratch 被排除且 exclusion 可见
服务重启后仍能按 RootWorkflowId 找回全部作业
科学点集合在归档前后保持同一语义
```

## 22. 冻结结论

```text
全过程计算档案包以一个根工作流为单位
计算失败不等于档案失败
科学点集合保留为计算与写文章的正式连接点
全部作业尝试和持久化证据与科学点集合并存
缺失和排除必须显式，不得静默丢失
manifest.json 和 checksums.sha256 定义档案完整性
```

## 23. 第 6 步实现状态

第 6 步“全过程产物发现策略”已经实现：

```text
新增 ICalculationWorkflowArtifactDiscoveryRepository
新增 FileCalculationWorkflowArtifactDiscoveryRepository
新增产物发现模型、文件角色、必要性、发现状态和稳定问题码
新增通用发现策略、路径安全策略和排除汇总
程序适配器产物规则支持目录范围和必要性声明
Gaussian 程序输入和主要输出按作业状态决定是否必要
快照使用完整作业清单，覆盖失败、取消和恢复尝试
未知文件进入 Other，排除项不静默丢失
JSON 使用临时文件原子替换，服务重启后可读取
```

本步边界：

```text
只发现文件，不复制文件
只登记长度和存在状态，不计算 SHA-256
不生成最终文件清单
不生成 checksums.sha256
不组装档案目录或压缩包
不接入 API、WinForms 或 Markdown 报告
```

## 24. 第 7 步实现状态

第 7 步“完整文件清单和 SHA-256 校验”已经实现：

```text
新增 CalculationWorkflowArtifactManifest 及文件条目、排除、问题和汇总模型
新增 CalculationWorkflowArtifactManifestPolicy 状态映射与安全路径策略
新增 ICalculationWorkflowArtifactManifestRepository
新增 FileCalculationWorkflowArtifactManifestRepository
清单固定写入 workflow-runs/<RootWorkflowId>/artifacts-manifest.json
以最新产物发现快照为输入，重新读取服务器文件
文件按阶段、作业、逻辑路径和 ArtifactId 确定性排序
JSON 使用 camelCase、字符串枚举和临时文件原子替换
```

每个文件记录：

```text
ArtifactId
StageId / StageOrder
CalculationJobId / AttemptNumber
LogicalPath / PackagePath
Role
SourceType / SourceReferenceId
MediaType
Status
Length
Sha256
RequiredForCompleteness
Reproducible
IsDownloadAllowed
Message
```

包内路径不包含服务器绝对路径：

```text
process/stages/{StageOrder:00}-{StageId}/jobs/
attempt-{AttemptNumber:00}_{JobId}/{LogicalPath}
```

清单状态：

```text
VerifiedForAssembly
ExcludedByPolicy
NotExpected
Missing
Unreadable
HashMismatch
SecurityRejected
```

必要文件未通过校验产生 `Error` 并使 `IsComplete = false`；可选文件缺失
或失败只产生 `Warning`；必填项状态为 `NotExpected` 时不降低完整性；
发现阶段标记为 `Present` 但复核时实际缺失，仍然使清单不完整。

`VerifyAsync` 复核三层内容：

```text
已保存清单与请求根工作流是否一致
服务器作业目录中的文件是否仍存在且长度、SHA-256 一致
可选包根目录中的文件是否与清单一致，并扫描未进入清单的额外普通文件
```

安全性：

```text
拒绝绝对路径、卷标识、目录穿越和空路径段
拒绝跨平台非法字符、以点或空格结尾的路径段
拒绝 Windows 保留设备名
逐级拒绝符号链接和 Windows 重解析点
包根目录本身是重解析点时拒绝复核
服务器绝对路径不进入清单
```

稳定性：

```text
读取前后检查长度和最后写入时间
连续计算两次 SHA-256 并比较
读取期间文件消失或变化时产生 changed_during_read 或对应问题码
下载许可在本次复核中重新推导，不信任持久化 JSON
```

本步边界：

```text
不复制文件
不生成包内 manifest.json
不生成 checksums.sha256
不组装档案目录或压缩包
不接入 API、WinForms 或 Markdown 报告
不修改科学点集合语义
```

第 8 步以本清单中的 `VerifiedForAssembly` 项为输入，构建全过程证据快照。
文件复制、包内 `manifest.json`、`checksums.sha256` 和成果包组装仍属于
后续步骤。

## 25. 第 8 步实现状态

第 8 步“全过程报告证据快照”已经实现：

```text
新增 IReportEvidenceSnapshotBuilder
新增 ReportEvidenceSnapshotBuilder
新增 ReportEvidenceSnapshotHasher
新增 ReportEvidenceSnapshot 的报告区段状态、阶段、关系图、清单和文件投影
新增 ReportJobEvidence 的作业身份、角色、阶段、父作业和清单状态
从持久化科学成果、根工作流账本、因果关系图和完整文件清单构建快照
只读取仓储中已保存的证据，不重新发现文件或复核文件摘要
```

### 25.1 冻结内容

```text
ReportPackageRequest 和 ReportPackageScope
ScientificResult 及其科学点集合
RootWorkflowId 和 CalculationWorkflowEvidenceLedger
按声明顺序排列的全部阶段
CalculationWorkflowCausalityGraph
CalculationWorkflowArtifactManifest
全部关联作业及其结果、验证和参数审计
ReportArtifactEvidence 文件投影
ReportSourceFingerprint 来源指纹
ReportEvidenceIssue 证据问题
科学结论状态、计算历史状态和整体完整性
规范快照 SHA-256 和 SnapshotId
```

`ArtifactManifest` 保存完整清单，不丢弃被排除、缺失、摘要不一致或
安全拒绝的文件；`Artifacts` 只投影 `VerifiedForAssembly` 项，供后续
组装使用。该投影不表示文件已经复制进成果包。

### 25.2 科学成果缺失

科学成果缺失但存在根工作流证据时，快照仍可生成计算历史报告：

```text
HasCalculationHistory = true
ScientificConclusionStatus = Incomplete
Completeness = Partial
```

此时科学成果缺失问题不阻塞报告生成。只有科学成果和计算历史都不存在时，
整体完整性才为 `Insufficient`。

### 25.3 根工作流选择

根候选来源包括请求范围、科学点来源和作业记录。多个候选按 Ordinal
字典序选择最小标识，并生成非阻塞 `evidence.root-workflow.conflict`。
如果读取账本、关系图或清单后发现新的更小候选，构建器切换根并重新冻结，
最多迭代 64 轮。最终快照只包含稳定根的账本、阶段、关系图、清单和作业证据。

### 25.4 确定性

```text
阶段按 Order 和 StageId 排序
作业按阶段顺序、尝试序号和 JobId 排序
文件按阶段、作业、逻辑路径和 ArtifactId 排序
问题按问题码和引用标识排序并去重
来源指纹按来源类型和来源标识排序
规范 JSON 递归排序对象键
摘要计算前清空 SnapshotId 和 SnapshotSha256
SnapshotId 由规范摘要前 32 位派生
CreatedAt 使用证据中已保存的时间截面
```

相同持久化证据重复构建必须得到相同 `SnapshotId`、`SnapshotSha256` 和
规范 JSON。请求、范围、客户端元数据、仓储返回对象及其集合必须与调用方
隔离，构建后修改调用方对象不得影响快照。

### 25.5 本步边界

```text
不扫描服务器目录
不重新发现文件
不重算文件 SHA-256
不重建因果关系图或文件清单
不复制文件
不渲染 Markdown
不组装档案目录或压缩包
不生成包内 manifest.json 或 checksums.sha256
不持久化证据快照
不接入 API、WinForms 或客户端下载
```

第 9 步以本快照为输入实现通用报告章节提供者。Markdown 渲染、成果包组装、
包内清单、校验文件和客户端下载仍属于后续步骤。
## 26. 第 9 步实现状态

第 9 步“通用报告章节提供者”已经实现：

```text
新增 IReportSectionProvider
新增 IReportSectionComposer
新增 ReportSectionComposer
新增 ReportSectionIds 和 DefaultReportSectionProviders
新增 12 个通用章节提供者
章节只消费 ReportEvidenceSnapshot
章节提供者的组合不包含 Workflow、程序或化学领域分支
```

### 26.1 章节

```text
case-overview              案例概况
input-identification       输入识别
calculation-settings       计算设置
execution-timeline         执行时间线
stage-details              阶段详情
job-status                 作业状态
validation                 验证
anomalies                  异常
recovery                   恢复
file-index                 文件索引
reproduction-info          复现信息
known-limitations          已知局限
```

每个章节输出 `ReportSection`，内容只使用 `ReportContentBlock`、
`ReportDataRow` 和 `ReportContentFileReference`，不包含 Markdown 或其他
渲染格式文本。

### 26.2 组装

```text
RequestedSectionIds 为空时生成全部章节
指定章节时只生成已知请求章节
输出顺序按提供者 Order 和 Id 固定排序
未知章节标识写入文档元数据，不使报告失败
章节提供者标识写入 ReportSection.ProviderId
章节提供者版本写入章节元数据
DocumentId 由快照和章节集合确定性派生
Document.CreatedAt 使用证据快照时间截面
```

### 26.3 领域独立性

报告程序集不得引用：

```text
AbsorptionSpectrum 专用类型
NTO 专用类型
Gaussian 专用类型
```

章节只使用科学成果、通用计算作业、账本、因果关系和文件清单模型。
新增 Workflow 时，只要它产生同样的通用证据，就不需要修改章节组合器或
后续渲染器。

### 26.4 本步边界

```text
不渲染 Markdown
不组装档案目录或压缩包
不复制文件
不生成包内 manifest.json 或 checksums.sha256
不接入 API、WinForms 或客户端下载
不持久化 ReportDocument
```

第 10 步以本步生成的 `ReportDocument` 为输入实现确定性 Markdown 渲染器。
## 27. 第 10 步实现状态

第 10 步“确定性 Markdown 渲染器和报告结构”已经实现：

```text
新增 IReportMarkdownRenderer
新增 ReportMarkdownRenderer
新增 ReportEvidenceReference
ReportContentBlock 支持科学陈述和证据引用
ReportDataRow 支持科学数值和证据引用
新增 stage-results 章节
默认通用章节由 12 个增加到 13 个
```

### 27.1 主报告结构

```text
案例概况
1. 输入识别
2. 计算设定
3. 各阶段结果
4. 异常与修正
5. 文件位置
6. 复现方法
7. 局限
```

附录：

```text
附录 A：执行时间线
附录 B：阶段详情
附录 C：作业状态
附录 D：验证
附录 E：证据引用审计
```

没有进入固定布局的后续章节输出到“其他章节”，渲染器不需要随新增 Workflow
修改。

### 27.2 证据引用规则

```text
科学数值行必须设置 IsScientificValue = true
科学数值行必须包含至少一个 ReportEvidenceReference
科学陈述必须设置 IsScientificClaim = true
科学陈述必须包含至少一个 ReportEvidenceReference
```

没有证据引用的科学数值行不输出。没有证据引用的科学陈述不作为科学结论输出。
两者都会记录到证据引用审计附录。

### 27.3 Markdown 确定性

```text
固定章节布局
固定内容块顺序
固定键值表字段顺序
固定表格列顺序
固定证据引用顺序
固定 LF 换行
固定 UTF-8 无 BOM
固定末尾单换行
不使用当前时间
```

给定固定 `ReportDocument`，多次渲染必须得到字节一致的 `report.md`。

### 27.4 本步边界

```text
不组装档案目录或压缩包
不复制文件
不生成包内 manifest.json 或 checksums.sha256
不接入 API、WinForms 或客户端下载
不持久化 ReportDocument
不实现 LaTeX、PDF 或 DOCX 渲染
```

第 11 步在此通用报告结构和渲染器之上增加领域章节提供者。通用组合器和
Markdown 渲染器不需要因吸收光谱、NTO 或其他领域内容而修改。
## 28. 第 11 步实现状态

第 11 步“领域章节提供者”已经实现：

```text
新增独立项目 ChemSculptor.Reporting.Domains
新增 ReportDomainEvidenceSet
新增 IReportDomainSectionProvider
新增 ReportDomainSectionComposer
新增单点、优化、稳定性、振动分析、TDDFT、吸收光谱和 NTO 提供者
通用 ChemSculptor.Reporting 项目保持不变
```

### 28.1 通用层与领域层边界

```text
ChemSculptor.Reporting
  ReportSectionProvider
  ReportSectionComposer
  ReportMarkdownRenderer
  ReportDocument / ReportContentBlock

ChemSculptor.Reporting.Domains
  ReportDomainEvidenceSet
  IReportDomainSectionProvider
  ReportDomainSectionComposer
  七个领域提供者
```

通用层不得引用：

```text
OptimizationResult
FrequencyAnalysisResult
TddftCalculationResult
AbsorptionSpectrumSubmissionResult
NtoWorkflowResult
WavefunctionStabilityResult
```

领域层可以引用 Compute、Anomaly 和 ScientificData 的专用类型。

### 28.2 领域章节标识

```text
domain-single-point
domain-optimization
domain-stability
domain-frequency
domain-tddft
domain-absorption-spectrum
domain-nto
```

领域章节追加在通用章节之后。Markdown 渲染器将未进入固定布局的章节输出到
“其他章节”，因此通用渲染器不需要修改。

### 28.3 专业内容

```text
单点
  能量、单位、SCF 收敛、SCF 迭代和验证

优化
  最终能量、最终收敛指标、最终几何、步数和失败类别

稳定性
  稳定性状态、不稳定类型、本征值、S² 和跃迁分量

振动分析
  振动模式、虚频数、最低频率、是否极小点和热化学校正

TDDFT
  基态能量、激发态、波长、振子强度、S² 和轨道跃迁

吸收光谱
  工作流模式、最强吸收态、波长、振子强度和归档激发态

NTO
  状态、波长、振子强度、NTO 权重、文件位置、备注和诊断
```

### 28.4 吸收光谱回退

吸收光谱领域提供者可以从已归档的
`ScientificObservable.Kind = Spectrum` 读取 `TextValue` 中的激发态 JSON。
这保证服务重启后仍能从科学成果重建吸收态章节。

### 28.5 NTO 权重

NTO 章节固定输出“NTO 权重”列。权重来自 `NtoWeightEvidence`：

```text
权重证据存在 → 输出权重值和来源引用
权重证据不存在 → 输出“未解析”
```

权重缺失不得解释为零权重。当前 NTO 输出解析器尚未提取 Gaussian 权重，
后续填充领域证据即可，无需修改通用报告层。

### 28.6 本步边界

```text
不组装档案目录或压缩包
不复制文件
不生成包内 manifest.json 或 checksums.sha256
不接入 API、WinForms 或客户端下载
不持久化 ReportDomainEvidenceSet
不修改通用 Reporting 项目
```

第 12 步以通用文档和领域章节文档为输入，实现成果包组装器。
## 29. 第 12 步实现状态

第 12 步“成果包组装器”已经实现：

```text
新增独立项目 ChemSculptor.Reporting.Packaging
新增 IReportPackageAssembler
新增 ReportPackageAssembler
新增 ReportPackageAssemblyRequest / Result / Issue
新增 ReportPackagePathPolicy
新增 checksums.sha256 写入器
新增确定性 ZIP 构建器
```

### 29.1 组装顺序

```text
创建同父目录临时包
渲染 report.md
复制 VerifiedForAssembly 文件
校验复制文件长度和 SHA-256
生成 manifest.json
生成 checksums.sha256
校验清单、校验文件和额外文件
原子切换临时目录为正式目录
生成 ZIP 临时文件并校验
原子替换正式 ZIP
```

### 29.2 包文件和清单

`manifest.json` 记录：

```text
report.md
全部权威文件
文件角色
媒体类型
长度
SHA-256
来源引用
```

清单自身是索引，不登记自身。`checksums.sha256` 登记：

```text
manifest.json
report.md
全部权威文件
```

校验文件不登记自身。包内全部文件都可以通过清单或校验文件反查。

### 29.3 原子切换

```text
临时目录和正式目录必须位于同一父目录
已有包且不允许覆盖时，在复制前失败
覆盖时先移动旧目录到备份
新目录切换失败时恢复旧目录
ZIP 失败时删除新目录并恢复旧目录
成功后清理备份和临时目录
```

### 29.4 失败规则

```text
必要文件未验证
必要文件缺失
必要文件为空
重复包内路径
目录穿越、绝对路径或非法路径
源文件摘要不一致
清单或校验文件不一致
ZIP 生成或校验失败
```

以上情况均不得留下新的看起来完整的正式包。

### 29.5 状态

新增 `ReportPackageStatus.Partial`：

```text
证据完整且范围校验通过 → Complete
证据不完整但组装成功 → Partial
组装失败 → 不切换正式包
```

### 29.6 本步边界

```text
不接入 API、WinForms 或客户端下载
不重新发现文件
不重新计算源文件权威摘要
不持久化新的领域证据集
不修改通用报告层
```

第 13 步接入成果包 API，让客户端请求、查询和下载已经校验的正式包及 ZIP。
## 30. 第 13 步实现状态

第 13 步“成果包 API”已经实现：

```text
POST /packages
GET /packages/{id}/status
GET /packages/{id}/manifest
GET /packages/{id}/files/{path}
GET /packages/{id}/zip
```

### 30.1 入口标识

```text
PackageId
  精确匹配已组装成果包

RootWorkflowId
  查询该根工作流最新的成功成果包
```

优先级：

```text
先按 PackageId 查找
未命中再按 RootWorkflowId 查找最新包
```

创建请求只要求 `RootWorkflowId`，`ResultId` 可选。客户端不再需要使用最后一个
JobId，也不需要逐个作业拼接文件。

### 30.2 创建流程

```text
RootWorkflowId
  → ReportEvidenceSnapshot
  → ReportDocument
  → ReportPackageAssembler
  → 正式目录和 ZIP
  → PackageId / RootWorkflowId 索引
```

创建成功后返回：

```text
PackageId
RootWorkflowId
ResultId
Status
FileCount
TotalBytes
ManifestUrl
ZipUrl
```

### 30.3 查询状态

状态响应包含：

```text
PackageId
RootWorkflowId
ResultId
Status
FileCount
TotalBytes
CreatedAt
HasZip
ManifestUrl
ZipUrl
```

### 30.4 清单和文件下载

清单端点返回包内 `ReportPackageManifest`。

单文件端点只服务：

```text
manifest 中登记的文件
manifest.json
checksums.sha256
```

路径必须通过安全校验，目录穿越或清单外文件返回 404。

### 30.5 ZIP

ZIP 端点直接下载正式 `package.zip`，不重新构建 ZIP，也不重新校验打包内容。

### 30.6 边界

```text
不接入 WinForms 客户端
不重新生成报告
不重新校验源文件
不修改科学结论
不持久化跨进程 PackageId 索引
```

第 14 步接入客户端完整保存和下载流程。
## 31. 第 14 步实现状态

第 14 步“客户端完整成果包保存”已经实现：

```text
Agent 响应新增 RootWorkflowId
WinForms 保存按钮改为保存完整包
支持 ZIP 压缩包或解压目录
保存请求以 RootWorkflowId 为入口
客户端显示阶段、作业、文件、校验和下载进度
```

### 31.1 保存入口

```text
RootWorkflowId
  → POST /packages
  → 服务器完整成果包
  → 客户端下载 ZIP
  → ZIP 保存或解压目录
```

客户端不猜最后一个 JobId，也不逐个作业拼接文件。

### 31.2 进度信息

```text
阶段数
作业数
文件数
已校验文件数
ZIP 下载进度
解压状态
最终保存路径
```

### 31.3 输出模式

```text
ZIP 模式
  calculation-run-<root>.zip

解压目录模式
  calculation-run-<root>/
    manifest.json
    checksums.sha256
    report.md
    process/
```

### 31.4 历史完整性

服务器按根工作流构建成果包，客户端保存的内容可以覆盖：

```text
优化
稳定性
振动分析
TDDFT
吸收光谱
NTO
恢复、失败和中间作业
```

客户端只消费正式包，不重新生成报告或重新校验文件。

### 31.5 当前验收边界

已完成编译和 API 服务测试。真实氧气优化、真实吸收光谱和真实 NTO 的
端到端保存验收属于第 16 步。
## 32. 第 15 步实现状态

第 15 步“全过程成果包测试矩阵”已经实现：

```text
新增 CalculationRunArchiveMatrixTests
使用真实快照构建器、通用章节组合器和成果包组装器
```

### 32.1 覆盖场景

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

### 32.2 验收结论

```text
单点根工作流只产生一个作业
单点包只包含该作业
吸收光谱根工作流产生优化和 TDDFT 多个历史作业
吸收光谱包包含全部相关历史作业
两个包都不混入另一个根工作流的作业或文件
缺失必要文件时不能生成正式包
服务重启后可以从同一持久化证据重建相同快照
重复保存替换同一正式包并保持根隔离
```

### 32.3 测试替身边界

测试使用内存仓储替身提供账本、因果图、文件清单、作业和科学数据。
快照构建器、章节组合器、Markdown 渲染器和成果包组装器使用真实实现。

### 32.4 后续

真实 Gaussian 氧气优化、吸收光谱和多状态 NTO 长流程验收属于第 16 步。

## 33. 第 16 步实现状态

第 16 步“真实长流程验收和文档同步”已经执行。

### 33.1 真实 H2O 长链路

```text
程序：Gaussian 16
链路：opt freq → TDDFT → NTO
阶段：optimization-frequency、tddft、nto
作业：4
文件：43
总字节：5,448,305
PackageId：package-dc11d6ae875565582435355e17d1d156
档案状态：Partial
```

真实验收同时证明：

```text
根工作流账本由计算仓储自动登记
TDDFT 和 NTO 作业进入同一根工作流
NTO 状态 1 和状态 3 各自生成独立派生作业
产物发现快照完成且无必要文件缺失
服务端完整清单完成且 SHA-256 全部通过
正式目录包和 ZIP 均成功生成
每个作业都有 result.json、validation.json 和 parameters.json
报告科学数值行和科学陈述都有证据引用
```

### 33.2 真实 O2 稳定性修正链路

```text
阶段：optimization、wavefunction-stability、stability-correction、frequency
作业尝试：5
修正作业父标识：原优化作业
修正尝试序号：1
修正计划标识：非空
因果关系：JobRecoveryOfJob
因果问题：0
修正后稳定性：Stable
最终多重度：3
成果包：real-o2-stability
PackageId：package-e61bdcf819879b0c4d1ee7b0cbc3c30b
文件：48
总字节：5,053,586
档案状态：Partial
```

该验收证明失败、稳定性检查、修正作业和复测阶段没有被折叠成“最后一个作业”。
O2 报告同时展示 `Unstable`、`Stable`、修正作业和父作业。

### 33.3 自动证据补全

真实运行暴露并修复了以下持久化缺口：

```text
优化、优化频率、TDDFT 和 NTO 作业保存 input/molecule.xyz
优化、opt freq、TDDFT 和 NTO 提取保存 results/result.json
稳定性检查、优化恢复和恢复后频率作业保存坐标与参数审计
TDDFT、NTO、稳定性检查和恢复作业保存 validation.json
NTO 保存 parameters.json
NTO 成功作业状态为 Validated
```

因此第 16 步测试不再人工创建账本、产物清单或 SHA-256。

### 33.4 档案状态解释

H2O 长链路没有调用科学数据归档，因此：

```text
ScientificResult 不存在
ResultId 为空
证据快照问题仅 evidence.result-id.missing
报告是“计算历史报告”
科学结论区明确标记为不完整
包完整性为 Partial
```

这不表示执行证据缺失。全部计算作业、结果、验证、参数审计和文件清单
仍然完整存在。若需要 `Complete`，必须产生并关联真实 `ScientificResult`。

O2 修正链也没有调用科学数据归档，因此 O2 包同样是 Partial。
其报告明确区分初始不稳定、修正作业、修正后稳定和最终频率阶段。

### 33.5 验收边界

```text
不修改 manifest、checksums 或目录结构
不把科学成果缺失写成最终科学结论
不宣称 H2O 包或 O2 包为 Complete
不宣称真实 GUI 点击保存已经自动化验收
不省略 O2 修正包的科学成果缺失状态
```
