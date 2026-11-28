# ChemSculptor 项目状态

## 当前版本

```text
0.88.0
```

## 文档维护原则

每次修改代码后，必须同步更新：

```text
docs/PROJECT_STATE.md
docs/CHANGES.md
docs/HANDOFF.md
```

三项文档缺一不可，否则本次代码修改不视为完成。

职责：

```text
PROJECT_STATE.md
  更新当前架构、版本、边界和下一阶段

CHANGES.md
  记录改动目的、改动内容、验证结果和教程式说明

HANDOFF.md
  更新当前任务、修改文件、测试结果、遗留问题和下一步精确任务
```

最近一次代码验证：

```text
Release 构建：0 警告，0 错误
测试：396/396 通过
真实 Gaussian 16：3/3 通过
真实 Gaussian opt freq：1/1 通过
真实 Gaussian O2 稳定性修正：1/1 通过
真实 Gaussian O2 振动解析：1/1 通过
真实 Gaussian 长链路 opt freq → TDDFT → NTO：1/1 通过
```

## 总体架构

```text
ChemSculptor.WinForms
  ↓ HTTP
ChemSculptor.Api
  ↓
ChemSculptor.Agent
  ↓
ChemSculptor.Conversation
  ↓
ChemSculptor.Core
  ↓
ChemSculptor.Skills.Common
  ↓
ChemSculptor.Compute
  ↓
ChemSculptor.Compute.Local
ChemSculptor.Compute.Gaussian
```

异常处理和科学数据：

```text
Compute + Anomaly
  ↓
ChemSculptor.ScientificData.Extraction
  ↓
ChemSculptor.ScientificData
  ↓
ChemSculptor.ScientificSummary
  ↓
ChemSculptor.Api
  ↓
ChemSculptor.WinForms
```

报告契约与成果包边界：

```text
ScientificData + Compute 的持久化证据
  ↓
ChemSculptor.Reporting
  → ReportPackageRequest
  → ReportEvidenceSnapshot
  → ReportDocument
  → ReportPackageManifest
```

报告证据快照、通用章节、领域章节和确定性 Markdown 已经实现：从持久化
科学成果、根工作流账本、因果关系图和完整文件清单构建快照，由 13 个通用
提供者生成基础章节，再由独立领域项目补充单点、优化、稳定性、振动分析、
TDDFT、吸收光谱和 NTO 专业章节。成果包组装器已经能够生成目录包、清单、
校验文件与 ZIP，Api 已提供创建包、状态、清单、单文件和 ZIP 下载入口；
WinForms“保存完整包”已按 RootWorkflowId 请求完整包，并支持 ZIP 和解压目录。

计算成果包分为两个明确层次：

```text
科学点成果包
  保存最终科学结论
  科学点集合是计算部分与“数据转文章”部分的连接点

全过程计算档案包
  以一个 RootWorkflowId 为边界
  保存全部阶段、全部作业尝试和全部持久化执行证据
  同时完整保留科学点集合
```

全过程档案规范已经冻结，根工作流持久化证据账本、作业完整清单、
阶段/作业因果关系图、全过程产物发现快照和经 SHA-256 校验的完整文件
清单已经实现。
账本按 RootWorkflowId 保存阶段、作业尝试和状态，服务重启后可以
恢复全部已登记索引；仓储可以读取 manifest、发现缺失和孤立作业，并把
科学成果、科学点和来源作业关联起来。因果关系图只依据账本和作业清单，
记录阶段包含、阶段声明顺序、作业派生和作业恢复关系，并持久化为
`workflow-runs/<RootWorkflowId>/causality.json`。产物发现按完整作业
清单建立 `workflow-runs/<RootWorkflowId>/artifacts-discovery.json`，
登记文件角色、必要性、存在状态和安全问题，并汇总显式排除项。文件清单
以发现快照为输入重新读取服务器文件，记录稳定包内路径、媒体类型、长度、
双通道 SHA-256、来源、必要性和下载许可，写入
`workflow-runs/<RootWorkflowId>/artifacts-manifest.json`；复核入口可以
同时检查服务器作业目录和已有包根目录，发现文件缺失、内容修改、路径越界
和未登记的额外文件。全过程证据快照随后冻结已保存的科学成果、全部阶段、
全部关联作业、结果、验证、参数审计、证据问题、来源指纹和文件清单，
规范摘要相同则快照标识相同。
文件复制、成果包组装、API 创建/查询/下载和 WinForms 完整包保存已经实现。
当前客户端“保存”以 RootWorkflowId 为入口，保存 ZIP 或解压目录。
第 16 步真实长链路已经验证三阶段、四作业、43 个文件和完整 SHA-256 清单。

依赖原则：

```text
客户端不引用服务端项目
ScientificSummary 只引用 ScientificData
Api 引用 ScientificSummary
通用工作流不包含具体计算程序规则
报告和客户端科学摘要只从 ScientificData 读取
ChemSculptor.Reporting 只引用 Compute 和 ScientificData
Reporting 不依赖 Agent、Api、WinForms、具体 Workflow 或 Gaussian
```

## 已完成模块

```text
工作流内核
计算模型与接口
本机计算后端
Gaussian 输入生成
Gaussian 输出解析
单点计算 API
单点计算复合 Skill
规范计算参数键
计算参数值模型
规范计算参数目录
对话计算参数提取器
计算参数 Resolver
参数问询闭环
Agent 参数问询接入
ResolvedSpec 服务接入
Gaussian route 关键词翻译
计算参数审计
参数问题客户端显示
项目级 Codex Skill
Gaussian route 行输入
Route 输出信息量
默认 GD3BJ 色散
优化任务契约
优化参数键与目录
优化参数默认值
优化参数提取与解析
优化 Gaussian route 关键词翻译
优化输出轨迹解析
优化结果翻译
优化复合 Skill
优化结果验证节点
优化步骤验证器
优化总体结果验证器
优化收敛验证器
优化异常错误码
优化收敛异常检查
优化异常诊断 Skill
优化修正规划 Skill
优化恢复作业创建 Skill
优化恢复作业执行 Skill
优化恢复验证 Skill
Gaussian 优化恢复输入重建
优化完整工作流工厂
工作流条件分支
优化异常检查 Skill
优化恢复分支选择
优化程序硬失败报告
优化处理方案 Skill
优化科学数据记录 Skill
优化波函数稳定性检查分支
波函数稳定性显式跳过规则
优化稳定性修正和复检
客户端波函数稳定性摘要
优化后振动分析 Skill
冻结非氢原子的优化约束
冻结原子输入标记和约束验证
约束优化自动加入 nosymm
Gaussian Freq 输入翻译
Gaussian 频率输出解析
客户端振动分析摘要
任务级 Skill 说明文档
TDDFT 单点计算 Skill
TDDFT 激发态解析
TDDFT 跃迁速度四极矩解析
TDDFT Codex Skill
TDDFT 单点计算 Workflow
联合优化频率 Skill
联合优化频率 Workflow
联合优化频率后稳定性检查
联合优化频率稳定性矫正和派生恢复
真实 Gaussian opt freq 验证
NTO 单状态 Skill
NTO Workflow 和状态选择
Gaussian NTO 输入和输出适配
NTO 自然语言、波长范围和全部模式
当前会话最近 TDDFT 源作业复用
NTO 客户端选择模式和作业摘要
优化轨迹按 Gaussian 实际输出顺序映射
稳定性修正同步更新多重度输入
恢复作业科学成果可由根作业 ID 查找
验证失败时作业不会标记为 Validated
振动解析区分线型 3N-5 和非线型 3N-6
频率解析只采用最后一个谐波频率块
振动模式数不一致会产生诊断
吸收光谱 Workflow
吸收光谱三种前置模式
吸收光谱 Agent 路由和客户端反馈
吸收光谱科学数据归档
吸收光谱恢复扩展框架
真实 Gaussian 吸收光谱验证
优化对话路由
OptimizationCalculationService
优化 API 显示字段
WinForms 优化摘要
几何优化 Codex Skill
优化测试矩阵
优化端到端测试
WinForms 客户端
波函数稳定性检查
自旋多重度矫正
派生作业执行
派生作业稳定性复检
科学计算点数据结构
科学点程序专门数据
科学点原始文件引用
科学点规范文件主体和扩展名
科学点文件解析服务
科学点成果包 API
WinForms 成果包保存
科学数据叙述生成
科学数据叙述 API
科学数据文件仓储
计算结果到科学数据的提取
客户端科学摘要
客户端摘要 API
WinForms 领取和显示摘要
报告核心契约
报告证据快照模型
报告证据快照构建
通用报告章节提供者
证据引用模型
确定性 Markdown 渲染器
领域章节提供者（独立项目）
报告文档中间表示
成果包文件清单模型
报告契约统一 JSON 序列化
全过程计算档案包规范
科学点集合与全过程执行证据分层
```

## 核心数据流

```text
客户端坐标和自然语言
  → 单点工作流
  → 计算与验证
  → 稳定性检查和矫正
  → ScientificResult
  → ScientificData 仓储
  → ClientScientificSummary
  → Api
  → WinForms
```

## 当前边界

```text
主执行链当前覆盖单点计算和正常几何优化
当前只实现 Gaussian 16 本机执行主链
单点计算正常路径由计算复合 Skill 封装
优化正常路径由优化复合 Skill 封装
顶层工作流负责异常恢复、SCF 处理和质量记录
远程 HPC 队列和调度尚未实现
优化任务已完成契约、参数、翻译、结果和正常执行链
优化验证已拆分为步骤、总体结果和逐项收敛指标
优化异常检查已建立，包含证据、摘要和稳定错误码
优化恢复链已建立，支持派生作业和重新优化
优化完整工作流定义已建立
优化工作流已接入 Agent、Api 和 WinForms
优化正常、异常、恢复和归档链已有自动化测试
优化最终几何已接入波函数稳定性检查
优化工作流在稳定性处理之后执行振动分析
SOC 和 MECP 等任务尚未实现
TDDFT 单点计算 Workflow 已实现
吸收光谱 Workflow 和科学数据归档已实现
吸收光谱专用恢复策略尚未实现，仅保留扩展框架
联合优化频率已包含波函数稳定性矫正，虚频修正策略仍未实现
NTO 当前只支持 Gaussian TDDFT 源结果，默认使用当前会话最近一次 TDDFT 作业
真实 Gaussian H2O 已跑通 opt freq → TDDFT → NTO 并生成完整目录包和 ZIP
NTO 真实链路已解析状态 1 和状态 3，并生成两个派生 NTO 作业
科学点文件清单已进入 CalculationPoint
WinForms 已按 RootWorkflowId 保存完整成果包
关系、物理量和科学叙述已可追溯
成果包 checksums 和 ZIP 已实现，断点续传尚未实现
客户端摘要当前使用 Api 内存邮箱
报告层已完成核心契约、范围、证据快照、通用/领域章节、确定性 Markdown 和成果包组装
报告层已接入 Api 和 WinForms
全过程档案第 1 至 16 步全部完成
当前保存入口以 RootWorkflowId 为唯一包入口
作业清单同时保留展示筛选结果和完整审计结果
因果关系图包含完整作业清单，不使用界面展示筛选条件
因果关系图不按时间戳猜测因果，不读取计算输出文件
产物发现快照只登记文件及其状态，不复制文件，也不计算 SHA-256
文件清单重新读取发现快照中的 Present 项并计算稳定双通道 SHA-256
清单复核同时比对服务器作业目录和可选包根目录
包复核会检测缺失、内容修改、路径越界和未进入清单的额外文件
必要文件失败为 Error，可选文件失败为 Warning
NotExpected 的必填项不降低完整性，Present 但实际缺失仍使清单不完整
下载许可在每次复核中重新推导，不信任持久化 JSON
scratch、缓存、临时文件和零字节控制流显式记录到排除汇总
未分类持久化文件进入 Other，不会被静默忽略
发现快照使用 Present，不提前冒充最终 manifest.json 的 Included
证据快照只读取已保存账本、关系图、清单和作业记录，不重新扫描文件
证据快照不重算文件 SHA-256，也不重建因果关系或文件清单
科学成果缺失但存在计算历史时，仍可生成计算历史报告
科学结论不完整与计算历史不完整分别标记
Artifacts 只包含 VerifiedForAssembly 文件，完整清单仍保留全部状态
相同持久化证据生成相同 SnapshotId、SnapshotSha256 和规范 JSON
通用章节只读取证据快照，不访问计算仓储或服务器文件
13 个通用章节覆盖案例、输入、设定、各阶段结果、时间线、阶段、作业、
验证、异常、恢复、文件、复现信息和已知局限
章节提供者、组合器和渲染器之间通过 ReportDocument 解耦
新增 Workflow 只需产生通用证据，不需要修改章节组合器或渲染器
请求可以通过 RequestedSectionIds 选择章节，未知章节只记录不报错
科学数值行和科学陈述必须携带证据或工件引用
没有证据引用的科学内容由渲染器省略，并列入证据引用审计
确定性 Markdown 按输入识别、计算设定、各阶段结果、异常与修正、
文件位置、复现方法和局限组织，详细证据放在附录
领域章节提供者位于 ChemSculptor.Reporting.Domains 独立项目
通用 Reporting 项目仍不引用吸收光谱、NTO 或 Gaussian 专用类型
领域章节通过 ReportDomainSectionComposer 追加到通用文档
Markdown 渲染器把领域章节放入“其他章节”，无需修改
```

## 下一阶段

全过程计算档案包：

```text
第 1 步：包语义和验收标准已冻结
第 2 步：根工作流持久化证据账本已完成
第 3 步：作业仓储完整枚举、筛选和科学关联审计已完成
第 4 步：报告包范围契约扩展已完成
第 5 步：阶段与作业因果关系已完成
第 6 步：全过程产物发现策略已完成
第 7 步：完整文件清单和 SHA-256 已完成
第 8 步：全过程证据快照已完成
第 9 步：通用报告章节提供者已完成
第 10 步：确定性 Markdown 渲染器和报告结构已完成
第 11 步：领域章节提供者已完成
第 12 步：成果包组装器已完成
第 13 步：成果包 API 已完成
第 14 步：客户端完整保存已完成
第 15 步：完整测试矩阵已完成
第 16 步：真实长流程验收已完成
```

第 1 步规范：

```text
docs/Calculation-Run-Archive-Package-Spec.md
```

第 1 步已完成：

```text
以 RootWorkflowId 冻结全过程档案边界
冻结全部阶段和全部作业尝试的收录范围
冻结输入、输出、检查点、规范化结果、验证、参数审计和后处理产物规则
冻结失败、取消、跳过、被拒绝和被取代作业的保留规则
冻结 scratch、缓存、临时文件和锁文件的排除规则
冻结缺失、不可读、摘要不一致和安全拒绝状态
冻结 science/ 与 process/ 的分层
明确计算失败不等于档案包不完整
```

第 2 步已完成：

```text
新增 CalculationWorkflowEvidenceLedger
新增 FileCalculationWorkflowEvidenceLedgerRepository
账本路径固定为 workflow-runs/<RootWorkflowId>/ledger.json
同一作业重复保存只更新，不产生重复尝试
失败、取消、父作业和恢复作业均保留
作业可以显式指定 EvidenceStageId
缺失显式阶段时按任务类型回退到默认阶段
稳定性检查、稳定性修正、优化恢复和频率作业使用显式阶段
吸收光谱创建根工作流并传播给优化和 TDDFT
服务重启后可以用新的仓储实例按 RootWorkflowId 读取阶段和作业索引
临时文件写入后原子替换，JSON 使用 camelCase 和字符串枚举
```

第 3 步已完成：

```text
新增 ICalculationWorkflowInventoryRepository
按 RootWorkflowId 读取账本并枚举全部作业尝试
读取 manifest.json 并区分 Present、Missing、Invalid
发现账本未登记但可归属根工作流的孤立作业目录
审计阶段与作业尝试的双向悬空引用
支持阶段、状态、任务类型、程序、父作业和恢复尝试筛选
新增 ScientificWorkflowInventoryService
映射科学成果、科学点、直接作业、初始作业、接受作业、文件和验证作业
核对科学点根工作流标识
展示筛选不影响关联审计使用的完整作业清单
缺失科学成果、缺失作业和根标识冲突均生成稳定问题码
```

第 4 步已完成：

```text
新增 ReportPackageScope 统一范围契约
区分科学点成果包和全过程计算档案包
科学点包按 ResultId 锁定最终科学结论
全过程档案按 RootWorkflowId 锁定全部执行证据
全过程档案必须同时包含 science/、process/ 和排除项清单
请求、证据快照、报告文档和成果包清单均携带范围
固定目录只能使用安全规范相对路径
science/ 与 process/ 必须彼此不同
计算结论状态与档案完整性、证据完整性和组装状态分开
计算失败但证据完整时档案可以 Complete
运行中或结论未知的根工作流不能标记档案 Complete
范围标识与外层 ResultId、RootWorkflowId 不一致时显式报错
新增第 4 步教程
本阶段不读取仓储、不复制文件、不生成摘要、不组装包、不改 API 和 WinForms
```

第 5 步已完成：

```text
新增 CalculationWorkflowCausalityGraph 及节点、边、问题模型
新增稳定问题码，覆盖缺失父作业、跨根工作流、自引用、循环和阶段冲突
新增 ICalculationWorkflowCausalityRepository
新增 FileCalculationWorkflowCausalityRepository
因果关系图固定写入 workflow-runs/<RootWorkflowId>/causality.json
使用完整作业清单构建，不受界面展示筛选影响
阶段包含关系来自 Stages[].JobAttemptIds
阶段顺序关系来自 Stages[].Order，明确标记为非必要条件
作业派生关系来自 JobAttempts[].ParentJobId
作业恢复关系来自 CorrectionPlanId 或 AttemptNumber，并保留父作业证据
节点、边和问题使用稳定标识及确定性排序
JSON 使用 camelCase 和字符串枚举
新增 12 项因果关系测试，并新增第 5 步教程
本阶段不读取计算输出、不生成报告、不组装档案包、不改 API 和 WinForms
```

第 6 步已完成：

```text
新增 CalculationWorkflowArtifactDiscoverySnapshot 及其条目、作业摘要、
问题码和排除汇总模型
新增 CalculationWorkflowArtifactDiscoveryPolicy 通用发现策略
新增 CalculationWorkflowArtifactPathPolicy 路径与重解析点安全策略
新增 ICalculationWorkflowArtifactDiscoveryRepository
新增 FileCalculationWorkflowArtifactDiscoveryRepository
发现快照固定写入 workflow-runs/<RootWorkflowId>/artifacts-discovery.json
使用完整作业清单，覆盖正常、失败、取消及恢复作业尝试
扫描作业根、输入、运行和结果目录，识别程序输入、主要输出、检查点、
规范化结果、验证、参数审计、处理方案、科学数据、叙述和报告等角色
程序适配器声明候选规则；规则可以区分目录范围和必要条件
Gaussian 程序输入和主要输出按作业状态决定是否为必要条件
未知持久化文件进入 Other；scratch、缓存、临时文件和零字节控制流
进入 ExcludedByPolicy，并按类别汇总数量和字节数
缺失、不可读、安全拒绝和规则失败均有稳定状态或问题码
路径越界和重解析点拒绝跟随，逻辑路径不泄露服务器绝对路径
JSON 使用临时文件原子替换；服务重启后仍可读取最近快照
新增 6 项产物发现测试，并新增第 6 步教程
本阶段不复制文件、不计算 SHA-256、不生成最终 manifest/checksums、
不组装档案包、不改 API、WinForms 或报告层
```

第 7 步已完成：

```text
新增 CalculationWorkflowArtifactManifest 及文件条目、排除、问题、
汇总和复核模型
新增 CalculationWorkflowArtifactManifestPolicy 状态映射与安全路径策略
新增 ICalculationWorkflowArtifactManifestRepository
新增 FileCalculationWorkflowArtifactManifestRepository
清单固定写入 workflow-runs/<RootWorkflowId>/artifacts-manifest.json
以最新产物发现快照为输入，重新读取服务器文件而不是信任发现阶段元数据
每个文件记录 ArtifactId、阶段、作业尝试、LogicalPath、PackagePath、
Role、SourceType、SourceReferenceId、MediaType、Status、Length、
Sha256、RequiredForCompleteness、Reproducible、IsDownloadAllowed
包内路径固定为
process/stages/{Order}-{StageId}/jobs/attempt-{Attempt}_{JobId}/{LogicalPath}
使用读取前后长度、时间戳检查加两次 SHA-256 的双通道稳定摘要
必要文件失败为 Error，可选文件失败为 Warning
NotExpected 的必填项不降低完整性，Present 但实际缺失仍使清单不完整
检测重复 ArtifactId、空 ArtifactId、重复 PackagePath 和非法 SHA-256
拒绝绝对路径、目录穿越、空路径段、非法字符、Windows 保留名和重解析点
VerifyAsync 同时复核服务器作业目录和可选包根目录
包复核检测文件缺失、内容修改、路径越界和未进入清单的额外文件
下载许可在本次复核中重新推导，不信任持久化 JSON
JSON 使用临时文件原子替换，文件、问题和汇总确定性排序
新增 20 项测试和第 7 步教程
本阶段不复制文件、不生成包内 manifest.json 或 checksums.sha256、
不组装成果包、不改 API、WinForms 或报告层
```

第 8 步已完成：

```text
新增 IReportEvidenceSnapshotBuilder
新增 ReportEvidenceSnapshotBuilder
新增 ReportEvidenceSnapshotHasher
扩展 ReportEvidenceSnapshot 和 ReportJobEvidence
按 RequestId/ResultId 或 RootWorkflowId 读取已持久化证据
冻结请求、范围、科学成果、阶段、全部关联作业、结果、验证和参数审计
冻结根工作流账本、因果关系图和完整文件清单
Artifacts 只投影 VerifiedForAssembly 文件，不表示已经复制
完整清单保留 Missing、HashMismatch 和 SecurityRejected 状态
科学成果缺失但存在计算历史时仍生成计算历史报告
科学结论标记为 Incomplete，整体完整性为 Partial
根工作流可来自范围、科学点来源或作业记录
多根候选按 Ordinal 选择最小标识，并生成非阻塞冲突
根切换时最多迭代 64 轮，只冻结最终稳定根证据
请求、范围、元数据、仓储对象和集合均与调用方隔离
问题、阶段、作业、文件和来源指纹确定性排序并去重
规范 JSON 递归排序对象键，清除自身标识字段后计算 SHA-256
SnapshotId 由规范摘要前 32 位派生，相同证据得到相同标识
新增 12 项测试和第 8 步教程
本阶段不复制文件、不重新发现文件、不重算摘要、不渲染 Markdown、
不组装成果包、不持久化快照、不改 API 或 WinForms
```

计算成果包与报告生成层：

```text
第 0 步：核心契约已完成
第 1 步：证据快照构建已完成
第 2 步：文件清单和 SHA-256 已具备
第 3 步：通用章节提供者已完成
第 4 步：确定性 Markdown 渲染已完成
第 5 步：成果包组装已完成
第 6 步：Api 接入已完成
第 7 步：客户端保存接入已完成
第 8 步：吸收光谱和 NTO 内容提供者尚未开始
第 9 步：跨 Workflow 通用性测试尚未开始
```

第 0 步已完成：

```text
定义 ReportPackageRequest
定义 ReportEvidenceSnapshot
定义 ReportDocument
定义 ReportPackageManifest
固定 camelCase、字符串枚举和模式版本 1.0
证明核心契约可以 JSON 往返
证明通用文档契约不依赖吸收光谱或 NTO 类型
```

第 1 步已完成：

```text
新增 IReportEvidenceSnapshotBuilder
新增 ReportEvidenceSnapshotBuilder
新增 ReportEvidenceSnapshotHasher
从持久化科学成果、根工作流账本、因果关系图和文件清单构建快照
科学成果缺失时仍可生成计算历史报告
相同证据生成相同 SnapshotId、SnapshotSha256 和规范 JSON
```

第 3 步已完成：

```text
新增 IReportSectionProvider 和 IReportSectionComposer
新增 ReportSectionComposer
新增 12 个与具体程序无关的章节提供者
章节按固定标识和顺序生成 ReportDocument
支持 RequestedSectionIds 过滤和未知章节元数据
DocumentId 和章节内容由证据快照确定性派生
Reporting 程序集不引用吸收光谱、NTO 或 Gaussian 专用类型
```

第 9 步已完成：

```text
新增 IReportSectionProvider
新增 IReportSectionComposer
新增 ReportSectionComposer
新增 ReportSectionIds 和 DefaultReportSectionProviders
新增 12 个通用章节提供者：
  案例概况、输入识别、计算设置、执行时间线、阶段详情、作业状态、
  验证、异常、恢复、文件索引、复现信息、已知局限
章节只消费 ReportEvidenceSnapshot，不访问仓储、文件或实时作业状态
章节顺序和标识固定，默认顺序与 ReportSectionIds.All 一致
RequestedSectionIds 为空时生成全部章节
指定章节时按提供者顺序输出，未知章节写入文档元数据
DocumentId 由快照摘要、提供者版本和章节集合确定性派生
Document.CreatedAt 使用证据快照时间截面，不使用当前时间
新增 10 项测试和第 9 步教程
测试证明 Reporting 程序集不引用吸收光谱、NTO 或 Gaussian 专用类型
测试证明同一组提供者可以处理不同 Workflow 形状
本阶段不渲染 Markdown、不组装成果包、不接入 API 或 WinForms
```

第 10 步已完成：

```text
新增 IReportMarkdownRenderer 和 ReportMarkdownRenderer
新增 ReportEvidenceReference 证据引用契约
ReportContentBlock 支持 IsScientificClaim 和证据引用
ReportDataRow 支持 IsScientificValue 和证据引用
新增 stage-results 章节，按阶段列出作业结果、能量、SCF 和验证
默认通用章节由 12 个增加到 13 个
Markdown 报告结构固定为案例概况、输入识别、计算设定、各阶段结果、
异常与修正、文件位置、复现方法、局限，以及执行时间线、阶段详情、
作业状态、验证和证据引用审计附录
科学数值行必须有证据或工件引用，否则由渲染器省略
科学陈述必须有证据引用，否则不得作为科学结论输出
证据引用审计记录科学数值行、已引用和未引用并省略的数量
输出固定使用 LF、UTF-8 无 BOM，并保证末尾只有一个换行
相同 ReportDocument 多次渲染得到字节一致的 Markdown
新增 4 项测试和第 10 步教程
本阶段不组装成果包、不接入 API、WinForms 或客户端下载
```

第 11 步已完成：

```text
新增独立项目 ChemSculptor.Reporting.Domains
新增 ReportDomainEvidenceSet 和领域章节契约
新增 ReportDomainSectionComposer
新增单点、优化、稳定性、振动分析、TDDFT、吸收光谱和 NTO 提供者
优化章节展示能量、收敛指标和最终几何
稳定性章节展示状态、不稳定类型、本征向量和跃迁分量
振动分析章节展示频率、虚频、热化学校正和验证
TDDFT 章节展示基态能量、激发态、波长、振子强度和轨道跃迁
吸收光谱章节解析已归档光谱观测值或显式工作流结果
NTO 章节展示状态、波长、振子强度、NTO 权重、文件位置和备注
领域章节可以按 RequestedSectionIds 选择
领域组合保留通用章节顺序并确定性重算 DocumentId
Markdown 渲染器自动把领域章节放入“其他章节”
新增 10 项测试和第 11 步教程
通用 Reporting 项目没有新增任何领域专用类型引用
本阶段不组装成果包、不接入 API、WinForms 或客户端下载
```

第 12 步已完成：

```text
新增独立项目 ChemSculptor.Reporting.Packaging
新增 IReportPackageAssembler 和 ReportPackageAssembler
新增报告 Markdown、manifest.json 和 checksums.sha256 生成
在目标父目录下使用临时目录完成复制、生成和校验
临时包校验通过后才原子切换为正式包
正式目录切换成功后再生成并原子替换 ZIP
覆盖失败时保留旧正式包
必要文件缺失、必要文件为空、重复包内路径和目录穿越均阻止切换
可选文件为空或未验证时跳过并记录警告
同名文件允许存在于不同目录，但完整包内路径必须唯一
校验文件和 ZIP 都按稳定路径排序
新增 9 项测试和第 12 步教程
本阶段不接入 API、WinForms 或客户端下载
```

第 13 步已完成：

```text
新增 PackageEndpoints
新增 ReportPackageApiService
新增 PackageCreateRequest / PackageCreateResponse / PackageStatusResponse
新增 ReportPackageStore
新增 ReportPackageAccessor
新增 POST /packages
新增 GET /packages/{id}/status
新增 GET /packages/{id}/manifest
新增 GET /packages/{id}/files/{path}
新增 GET /packages/{id}/zip
PackageId 和 RootWorkflowId 均可作为查询入口
创建入口只要求 RootWorkflowId，可选 ResultId
一次创建请求覆盖该根工作流的全部阶段文件
客户端不需要逐个作业拼装文件
单文件下载只允许清单中的文件或生成的清单/校验文件
成果包 API 不重新生成报告或重新校验文件
新增 1 项 API 服务和目录访问测试
```

第 14 步已完成：

```text
Api Agent 响应新增 RootWorkflowId
客户端任务项保存 RootWorkflowId 和 ScientificResultId
“保存”按钮改为“保存完整包”
保存时 POST /packages，以 RootWorkflowId 请求完整成果包
显示阶段数、作业数、文件数、已校验文件数和下载进度
支持保存 ZIP 或解压目录
目录模式先下载 ZIP，再解压到 calculation-run-<root>/
ZIP 模式直接保存 package.zip
同一根工作流重复保存允许覆盖正式包
保存完成后显示阶段、作业、文件和校验计数
新增 API 响应 RootWorkflowId 解析和客户端阶段/作业/校验计数
本次不改变服务器归档格式
```
第 15 步已完成：

```text
新增 CalculationRunArchiveMatrixTests
覆盖单点单作业根隔离
覆盖吸收光谱优化和 TDDFT 多历史作业
覆盖失败作业、稳定性修正、优化频率和多状态 NTO
覆盖必要文件缺失导致组装失败
覆盖服务重启后的快照和包文件集合重建
覆盖重复保存和根工作流隔离
测试使用真实证据快照构建器、通用章节组合器和成果包组装器
单点包只包含一个作业，不混入其他根工作流
吸收光谱包包含多个历史作业，不混入其他根工作流
本阶段不修改归档格式、API 或客户端行为
```
第 16 步已完成：

```text
真实 Gaussian 16 H2O 长链路已执行
opt freq → TDDFT → NTO 全部成功
真实包包含 01-optimization-frequency、02-tddft、03-nto 三个阶段
包内 43 个已验证文件、总字节 5,448,305
真实包 ZIP 校验通过，正式包目录和 ZIP 均可下载
report.md 包含几何优化、振动分析、TDDFT、NTO 专业章节
各阶段结果和领域科学数值行均携带 job/result/validation/artifact 引用
真实 O2 单重态稳定性修正保留 4 个阶段、5 个作业尝试
稳定性修正作业带 ParentJobId、AttemptNumber=1 和 CorrectionPlanId
因果关系图包含 JobRecoveryOfJob 边，O2 账本和因果图无错误问题
真实 O2 包包含 4 个阶段、5 个作业尝试和 48 个已验证文件
O2 report.md 同时展示 Unstable、Stable、修正作业和父作业
修正 Gaussian 最终收敛表和 StepCount 解析缺陷
全部非真实测试 396/396 通过
真实长链路测试和 O2 稳定性修正测试均通过
```

第 16 步真实包验收说明：

```text
PackageId：package-dc11d6ae875565582435355e17d1d156
状态：Partial
证据问题仅 1 条：evidence.result-id.missing
原因：该验收链路没有调用科学数据归档，因此没有 ResultId
报告标题明确为“计算历史报告”，不把缺失科学成果写成最终科学结论
全部 4 个作业都有 result.json、validation.json 和 parameters.json
自动账本、产物发现、文件清单和 SHA-256 复核均已真实执行
```

第 16 步 O2 修正包验收说明：

```text
PackageId：package-e61bdcf819879b0c4d1ee7b0cbc3c30b
状态：Partial
文件：48 个
总字节：5,053,586
根工作流：job-2a45797e663e4ea1acbc5857debad08d
修正作业：job-aba46de20036455caeeb7f6e14d757e4
修正计划：plan-2ddf98ef74c34bfeb7d1fb6cb3a5099f
初始稳定性：Unstable
修正后稳定性：Stable
最终多重度：3
```

第 16 步完成后，全过程档案 16 步计划全部完成。
优化任务建设进度：

```text
第 1 步：契约已完成
第 2 步：参数已完成
第 3 步：Gaussian 关键词翻译已完成
第 4 步：结果已完成
第 5 步：执行已完成
第 6 步：验证已完成
第 7 步：异常已完成
第 8 步：恢复已完成
第 9 步：工作流已完成
第 10 步：接入已完成
第 11 步：测试已完成

优化主链 11 步已完成，后续工作由用户指定。
```

阶段 0 已完成：科学点文件成果包规范已冻结。

阶段 1 已完成：科学点模型已经能够保存原始文件引用，
并支持规范文件主体、规范扩展名以及旧科学数据读取。

阶段 2 已完成：原始点和恢复点各自从对应计算作业的
`CalculationResult.Artifacts` 获得完整文件引用清单。

阶段 3 已完成：科学点文件解析服务能够把文件引用解析为
服务器真实文件，并执行路径安全、存在性和 SHA-256 校验。

阶段 4 已完成：客户端可以通过成果包清单读取原始点和恢复点
的全部文件信息，并按结果、科学点和文件标识下载单个文件。

阶段 5 已完成：WinForms 按成果包清单下载全部点文件，
并按科学点目录组织成果包。

阶段 6 已完成：科学文本只从 ScientificResult 生成，
点摘要、来源、组织方式和最终摘要均引用 PointId，
关系和物理量可追溯到点。

阶段 7 已完成：真实氧气任务通过单点计算、稳定性检查、三重态矫正、
科学数据仓储和成果包保存等价流程。

规范文档：

```text
docs/Scientific-Point-Artifact-Package-Spec.md
```

下一阶段由用户指定。建议完成实际 GUI 端到端验证和成果包完整性校验：

```text
WinForms 实际点击保存验证
完整成果包 checksums
断点续传和大成果包压缩
```

当前边界：

```text
relations.json 和 observables.json 已使用叙述包真实数据
conversation.txt 是客户端会话记录，不属于科学结论
成果包保存尚未通过实际 GUI 点击端到端验证
```

阶段 5 和阶段 6 验收结果：

```text
修正前后的文件都下载
输入、fchk、输出使用统一基本文件名
point-summary 和 provenance 明确引用 PointId
关系和物理量可以追溯到点
对话内容保存到 narrative/conversation.txt
新记录文件引用完整
```

阶段 7 验证结果：

```text
真实 O2 任务完成
原始点和恢复点均进入成果包
两个科学点各有独立文件
输入、fchk、主要输出基本文件名一致
conversation.txt 和 final-summary.txt 成功保存
当前没有自动化点击 WinForms 保存按钮
空 stdout/stderr 不再进入文件清单
文件清单由适配器上下文动态发现
```

阶段 1 验收结果：

```text
PointArtifactReference 已包含 CanonicalStem 和 CanonicalExtension
Artifact 模型 JSON 往返测试通过
未修改计算层、工作流、API 和 WinForms
```

阶段 2 验收结果：

```text
原始点引用原始作业的完整文件清单
恢复点引用恢复作业的完整文件清单
每个科学点和每项文件引用都记录自己的 CalculationJobId
只保存引用，不复制文件，不修改原始计算目录
```

阶段 3 验收结果：

```text
文件不存在时返回明确错误
不允许访问作业 run 目录之外的任意服务器路径
缺失的 fchk 不影响其它文件解析和下载
清单解析和单文件打开共用同一组安全和完整性规则
```

阶段 4 验收结果：

```text
按 resultId 返回成果包清单
按 jobId 返回所属成果包清单
原始点和恢复点都进入清单
文件名符合统一命名
单文件下载路径可生成
```

## 重要文档

```text
docs/PROJECT_STATE.md
docs/CHANGES.md
docs/HANDOFF.md

docs/Tutorials/ChemSculptor-Tutorial.md
docs/skill说明/README.md
docs/skill说明/single-point-calculation.md
docs/skill说明/geometry-optimization.md
docs/skill说明/frequency-analysis.md
docs/skill说明/wavefunction-stability-check.md
docs/skill说明/tddft-single-point.md
docs/Tutorials/Codex-Skill-Authoring-Tutorial.md
docs/Tutorials/ChemSculptor-Skill-Collection-Tutorial.md
docs/Parameter-Interaction-Design.md
docs/Tutorials/Skill-Collections-and-Workflow-Tutorial.md
docs/Tutorials/ScientificData-Tutorial.md
docs/Tutorials/Scientific-Repository-Upgrade-Tutorial.md
docs/Tutorials/Oxygen-End-to-End-Tutorial.md
docs/Tutorials/Report-Package-Step-00-Contracts-Tutorial.md
docs/Tutorials/Calculation-Run-Archive-Step-05-Causality-Tutorial.md
docs/Tutorials/Calculation-Run-Archive-Step-06-Artifact-Discovery-Tutorial.md
docs/Tutorials/Calculation-Run-Archive-Step-07-Artifact-Manifest-Tutorial.md
docs/Calculation-Run-Archive-Package-Spec.md
docs/Coding-Conventions.md
```

## 最近一次验证

```text
真实氧气任务
  → 单点计算
  → 稳定性检查 Finding
  → 三重态矫正
  → 稳定性复检 Passed
  → 科学数据仓储
  → 客户端摘要发送和领取
```

真实验证结果：

```text
原始多重度：1
修正后多重度：3
最终能量：-150.274273534 Hartree
科学点数量：2
矫正次数：1
客户端摘要：成功
```
