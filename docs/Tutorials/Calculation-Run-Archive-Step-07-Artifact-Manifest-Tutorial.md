# 全过程档案第 7 步教程：服务端完整文件清单与 SHA-256

## 1. 这一步解决什么问题

第 6 步的产物发现快照回答：

```text
哪些文件可能存在
它们属于哪个阶段和作业尝试
它们扮演什么角色
按当前作业状态是否必要
哪些被排除，哪些缺失或无法访问
```

第 7 步继续回答更严格的问题：

```text
文件现在是否仍然存在
长度是否与发现结果一致
内容摘要是否稳定
能否生成安全的包内相对路径
它是否可以进入后续成果包组装
当前服务器目录和已有包根目录是否仍然一致
```

这一阶段的输出叫“服务端已验证文件清单”，它证明了服务器作业目录中的
文件可以安全读取并具有稳定摘要，但**不表示文件已经复制进成果包**。

## 2. 输入和输出

范围标识仍然是：

```text
RootWorkflowId
```

主要输入：

```text
workflow-runs/<RootWorkflowId>/artifacts-discovery.json
各作业目录中的实际文件
通用路径安全策略
```

持久化输出：

```text
workflow-runs/<RootWorkflowId>/artifacts-manifest.json
```

上一阶段说明：

```text
docs/Tutorials/Calculation-Run-Archive-Step-06-Artifact-Discovery-Tutorial.md
```

调用入口：

```csharp
ICalculationWorkflowArtifactManifestRepository repository;

CalculationWorkflowArtifactManifest manifest =
    await repository.BuildAsync(rootWorkflowId);
```

读取最近一次清单：

```csharp
CalculationWorkflowArtifactManifest? manifest =
    await repository.GetAsync(rootWorkflowId);
```

复核清单，可选地同时复核一个已经组装出来的包根目录：

```csharp
CalculationWorkflowArtifactManifestVerification verification =
    await repository.VerifyAsync(rootWorkflowId, packageRootDirectory);
```

## 3. 为什么发现快照不够

发现快照使用 `Present`，含义只是“当时文件存在，可以在第 7 步读取”。

从发现到清单之间，文件可能：

```text
被删除
被同长度内容覆盖
被其它进程改写
被移动到作业目录之外
被替换成符号链接或重解析点
```

如果直接把发现结果当作清单，就会出现：

```text
清单声称包含某文件，但文件已经不存在
清单记录了旧的长度，但内容已经改变
清单生成了不安全的包内路径
下载接口信任旧布尔值，放行了本不该下载的文件
```

所以第 7 步必须重新读取服务器文件，而不是复制发现阶段的元数据。

## 4. 清单结构

`CalculationWorkflowArtifactManifest` 包含：

```text
SchemaVersion
PolicyVersion
RootWorkflowId
SourceDiscoveryCapturedAt
CapturedAt
Files
Exclusions
Issues
Summary
```

### 4.1 文件条目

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

字段含义：

```text
ArtifactId
  继承自发现快照的稳定文件标识

LogicalPath
  相对于所属作业目录的逻辑路径，统一使用正斜杠

PackagePath
  相对于成果包根目录的稳定路径

SourceType / SourceReferenceId
  来源类别；当前指向所属作业

RequiredForCompleteness
  文件缺失时是否阻止档案被视为完整

Reproducible
  文件是否可由工作流重新生成

IsDownloadAllowed
  清单建立时的下载许可快照；复核时会重新推导
```

### 4.2 问题和汇总

`Issues` 使用稳定问题码和 `Info/Warning/Error` 严重级别。`Summary` 汇总：

```text
FileCount
VerifiedCount
RequiredFileCount
RequiredVerifiedCount
ExcludedCount
NotExpectedCount
MissingCount
UnreadableCount
HashMismatchCount
SecurityRejectedCount
TotalBytes
ErrorCount
WarningCount
IsComplete
```

## 5. 包内路径

包内路径不来自服务器绝对路径，而是由稳定字段确定性生成：

```text
process/stages/{StageOrder:00}-{StageId}/jobs/
attempt-{AttemptNumber:00}_{JobId}/{LogicalPath}
```

例如：

```text
process/stages/01-optimization/jobs/
attempt-00_job-manifest/input/geometry.xyz
```

生成前会校验阶段标识、作业标识和逻辑路径。任何一段不安全，文件就进入
`SecurityRejected`，不会生成可能越界的包内路径。

## 6. 清单状态

```text
VerifiedForAssembly
  通过路径、长度和 SHA-256 校验，可以进入后续组装

ExcludedByPolicy
  按临时文件、缓存或零字节标准流规则排除

NotExpected
  按当前作业状态不应产生该文件

Missing
  规则要求该文件，但服务器上不存在

Unreadable
  文件存在，但无法稳定读取或不是普通文件

HashMismatch
  长度或内容摘要与预期不一致

SecurityRejected
  路径越界、绝对路径、链接穿越或其它安全规则拒绝
```

`VerifiedForAssembly` 只表示“可进入后续组装”，不表示“已经复制”。

## 7. 稳定双通道 SHA-256

单个文件按以下顺序计算摘要：

```text
1. 读取前记录长度和最后写入时间
2. 第一遍计算 SHA-256
3. 再次检查文件存在性、长度和最后写入时间
4. 第二遍计算 SHA-256
5. 两次摘要、长度和时间戳都一致，才算稳定
```

只要中间任何一步发现变化，就产生 `FileChangedDuringRead` 类问题，而不是
把不稳定的摘要写入清单。

这样可以识别：

```text
读取期间文件被删除
读取期间文件被追加或截断
读取期间文件被同长度内容覆盖
```

## 8. 必要性与完整性

`RequiredForCompleteness` 来自发现阶段的必要性规则。

```text
必要文件 Missing / Unreadable / HashMismatch / SecurityRejected
  → Error，IsComplete = false

可选文件 Missing / Unreadable / HashMismatch
  → Warning，不阻止清单完整

必填项状态为 NotExpected
  → 不降低完整性

发现阶段为 Present，但复核时实际缺失
  → Missing，IsComplete = false
```

这一点很关键：`NotExpected` 表示“当前作业状态本来就不该产生它”，不是文件
丢失。但“发现时本来存在、复核时不存在”则是真正的问题。

## 9. 路径安全

`CalculationWorkflowArtifactManifestPolicy` 负责逻辑路径和包内路径安全：

```text
拒绝空路径
拒绝绝对路径和卷标识
拒绝目录穿越、当前目录段和上级目录段
拒绝空路径段
拒绝控制字符和跨平台非法字符
拒绝以点或空格结尾的路径段
拒绝 Windows 保留设备名（CON、NUL、COM1 等）
拒绝符号链接和重解析点
确认解析结果仍位于指定根目录内
```

服务器绝对路径不会进入清单；清单只保存逻辑路径和包内相对路径。

## 10. 清单复核

`VerifyAsync` 同时检查三层：

```text
1. 已保存清单是否属于指定根工作流
2. 服务器作业目录中的文件是否仍与清单一致
3. 可选包根目录中的文件是否与清单一致
```

逐文件复核结果 `CalculationWorkflowArtifactManifestVerificationEntry` 记录：

```text
ManifestStatus
SourceStatus
PackageStatus
ExpectedLength / ActualLength
ExpectedSha256 / ActualSha256 / PackageSha256
IsDownloadAllowed
Message
```

包内文件状态：

```text
NotChecked
Verified
Missing
Unreadable
HashMismatch
SecurityRejected
```

此外，仓储会扫描包根目录中**未进入清单的普通文件**，记录为
`UnexpectedPackageFiles`，并产生 `artifacts.package.file.unexpected` 问题。
只要有额外文件，复核结果 `IsValid = false`。

## 11. 下载许可

清单中持久化的 `IsDownloadAllowed` 只是建立时的快照。复核时仓储会重新推导：

```text
服务器文件复核通过
  且
没有请求包复核，或包内文件也复核通过
  → 本次允许下载

其它情况
  → 本次拒绝下载
```

因此，被篡改的清单无法通过伪造布尔值获得下载权限。

## 12. 安全拒绝的细节

清单会保留精确问题码，例如：

```text
artifacts.manifest.identity.invalid
artifacts.manifest.logical_path.invalid
artifacts.manifest.package_path.invalid
artifacts.manifest.package_path.duplicate
artifacts.manifest.path.outside_job
artifacts.manifest.path.reparse_point
artifacts.manifest.file.missing
artifacts.manifest.file.unreadable
artifacts.manifest.file.hash_mismatch
artifacts.manifest.file.changed_during_read
artifacts.manifest.required.not_verified
artifacts.package.root.unavailable
artifacts.package.path.security_rejected
artifacts.package.file.missing
artifacts.package.file.unreadable
artifacts.package.file.hash_mismatch
artifacts.package.file.unexpected
```

`ReparsePointRejected` 一类的精确问题码会保留，不会退化成泛化的“文件
不可读”。

## 13. 顺序和持久化

```text
文件按阶段、作业、逻辑路径和 ArtifactId 排序
问题按问题码、阶段、作业和逻辑路径排序
包内额外文件按 PackagePath 排序
```

写入流程：

```text
artifacts-manifest.json.tmp
  → artifacts-manifest.json
```

服务重启后，新的仓储实例仍然可以通过 `GetAsync` 读取最近一次清单。
`CapturedAt` 是清单生成时间，不用于推断科学因果关系。

## 14. 本步不做什么

```text
不复制任何文件
不生成包内 manifest.json
不生成 checksums.sha256
不组装 archive 目录
不生成 zip
不修改科学点集合
不生成 Markdown 报告
不接入 API 和 WinForms
不开始第 8 步
```

## 15. 测试映射

`CalculationWorkflowArtifactManifestTests` 覆盖：

```text
BuildsCompleteManifestWithStableHashes
  多文件清单记录角色、媒体类型、必要性、包内路径和稳定摘要

DeletedRequiredFileMakesManifestIncomplete
  必要文件删除后清单不完整

RequiredEvidenceCompletenessRespectsDiscoveryState
  NotExpected 不降低完整性；Present 但实际缺失仍不完整

ChangedFileLengthIsRejected
  长度变化被拒绝

SameLengthSourceModificationFailsVerification
  同长度内容修改在复核时暴露

RejectsUnsafeLogicalPaths
  绝对路径、目录穿越和非法路径段被拒绝

ReparsePointRetainsExactIssueCode
  重解析点保留精确问题码且不跟随链接

MissingOptionalFileProducesWarningOnly
  可选文件缺失只产生警告

PackageRootVerificationMatchesServerFiles
  包根目录与服务器文件一致时复核通过

MissingPackageFileFailsVerification
  包内文件缺失使复核失败

SameLengthPackageModificationUsesHashMismatchCode
  包内同长度修改使用摘要不一致问题码

ExtraPackageFileIsReportedWithoutLeadingSlash
  未进入清单的额外文件被报告

VerifyDetectsDuplicateArtifactIdentity
  重复 ArtifactId 被拒绝

VerifyDetectsDuplicatePackagePath
  重复 PackagePath 被拒绝

BlankManifestShaFailsWithoutReadingSource
  非法 SHA 不读取源文件即可失败

BlankArtifactIdentityFailsVerification
  空 ArtifactId 被拒绝

TamperedSafePackagePathFailsConsistencyCheck
  被篡改但仍“安全”的包内路径无法通过一致性检查

ForgedDownloadPermissionIsNotTrusted
  伪造的持久化下载许可不被信任
```

运行定向测试：

```powershell
dotnet test tests\ChemSculptor.Core.Tests\ChemSculptor.Core.Tests.csproj `
  -c Release --no-restore `
  --filter "FullyQualifiedName~CalculationWorkflowArtifactManifestTests"
```

完整验证：

```powershell
dotnet build ChemSculptor.slnx -c Release -m:1 --no-restore
dotnet test tests\ChemSculptor.Core.Tests\ChemSculptor.Core.Tests.csproj `
  -c Release --no-restore
```

## 16. 下一步

第 8 步读取 `artifacts-manifest.json` 中的 `VerifiedForAssembly` 项：

```text
构建全过程证据快照
把科学点集合、阶段/作业因果关系、产物清单、排除项和问题收敛为
不可变证据视图
只读取已验证清单，不重新发现文件
不复制文件，不组装成果包
```

进入第 8 步时，不能把清单中的 `VerifiedForAssembly` 直接改写为
“已归档”；真正的 `Included` 只能在后续组装器复制成功并复核后产生。