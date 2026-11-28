# 第 12 步教程：成果包组装器和原子切换

## 1. 本步目标

把已经冻结的 `ReportDocument`、证据快照和已验证文件组装成正式成果包：

```text
临时目录
  → 复制权威文件
  → 生成 report.md
  → 生成 manifest.json
  → 生成 checksums.sha256
  → 校验
  → 原子切换正式目录
  → 生成 ZIP
```

失败时不能留下看起来完整的正式包。

## 2. 新增项目

```text
ChemSculptor.Reporting.Packaging
```

主要入口：

```csharp
Task<ReportPackageAssemblyResult> AssembleAsync(
    ReportPackageAssemblyRequest request,
    CancellationToken cancellationToken = default);
```

## 3. 组装请求

```csharp
ReportPackageAssemblyRequest request = new ReportPackageAssemblyRequest
{
    Document = document,
    Snapshot = snapshot,
    DestinationDirectory = @"D:\ChemSculptorPackages",
    PackageName = "calculation-run-workflow-001",
    OverwriteExisting = false,
    CreateZip = true
};
```

可选源文件映射：

```csharp
request.SourceFilesByArtifactId["artifact-1"] = @"D:\workspace\...\output.log";
```

没有映射时，组装器按：

```text
快照中的作业目录
+ 文件清单 LogicalPath
```

解析权威源文件。

## 4. 组装结果

```csharp
ReportPackageAssemblyResult result = await assembler.AssembleAsync(request);
```

关键字段：

```text
Succeeded
Status
PackageId
PackageDirectory
ZipPath
ManifestPath
ChecksumPath
ReportPath
Manifest
Issues
```

`Status` 规则：

```text
Complete
  证据完整且范围校验通过

Partial
  组装成功，但证据范围或可选文件不完整

失败
  Succeeded = false，正式目录不切换
```

## 5. 临时目录

正式目录：

```text
<Destination>/<PackageName>/
```

临时目录：

```text
<Destination>/.<PackageName>.tmp-<random>/
```

临时目录和正式目录位于同一个父目录，从而可以使用目录重命名完成原子切换。

## 6. 复制规则

```text
只复制 Status = VerifiedForAssembly
并且 IsDownloadAllowed = true 的文件
```

必要文件：

```text
缺失 → 失败
空文件 → 失败
长度不一致 → 失败
SHA-256 不一致 → 失败
路径穿越 → 失败
```

可选文件：

```text
缺失、为空、未验证或不允许下载 → 跳过并记录警告
```

## 7. 路径安全

拒绝：

```text
绝对路径
盘符
反斜杠
空路径段
. 和 ..
Windows 保留设备名
非法文件名字符
以点或空格结尾的路径段
重解析点或符号链接
```

包内路径统一使用正斜杠：

```text
process/stages/01-optimization/jobs/attempt-00_job-a/run/output.log
```

## 8. 重复文件名

不同目录下可以存在同名文件：

```text
process/job-a/run/output.log
process/job-b/run/output.log
```

完整包内路径必须唯一。相同包内路径或大小写冲突会阻止组装。

同名文件会记录警告：

```text
package.file.name.duplicate
```

但不会改变各自的完整包内路径。

## 9. manifest.json

清单记录：

```text
PackageId
RequestId
ResultId
Scope
SnapshotId
ReportDocumentId
Status
Completeness
Files
ChecksumManifestPath
TotalBytes
CreatedAt
Warnings
```

文件条目记录：

```text
Path
Role
MediaType
Length
Sha256
SourceReferenceId
IsRequired
```

清单自身是索引，不登记自身。

## 10. checksums.sha256

格式：

```text
<sha256>  <relative/path>
```

包含：

```text
manifest.json
report.md
全部权威文件
```

不包含 `checksums.sha256` 自身。

规则：

```text
按路径 Ordinal 排序
UTF-8 无 BOM
LF 换行
```

## 11. 校验

切换正式目录前验证：

```text
清单文件全部存在
文件长度一致
文件 SHA-256 一致
checksums 路径集合与清单一致
checksums 摘要与实际文件一致
包内没有清单之外的文件
报告 Markdown 已登记
清单状态为 Complete 或 Partial
```

任何错误都会阻止正式目录切换。

## 12. 原子切换

流程：

```text
临时目录校验通过
  ↓
旧正式目录移动到备份（如覆盖）
  ↓
临时目录重命名为正式目录
  ↓
生成 ZIP 临时文件
  ↓
ZIP 校验
  ↓
替换正式 ZIP
  ↓
删除备份
```

失败时：

```text
删除新正式目录
恢复旧正式目录
删除新 ZIP
恢复旧 ZIP
清理临时目录
```

## 13. ZIP

ZIP 包含：

```text
report.md
manifest.json
checksums.sha256
全部权威文件
```

ZIP 条目按相对路径 Ordinal 排序。

ZIP 先写入临时文件，校验通过后再替换正式 ZIP。

## 14. 空文件处理

```text
必要空文件 → package.file.empty.required → 失败
可选空文件 → package.file.empty.optional → 跳过并警告
```

空文件不会被静默复制，也不会被当作完整证据。

## 15. 目录穿越处理

如果包内路径是：

```text
../escape.log
/absolute.log
process/../../escape.log
```

组装直接失败，目标目录外不产生文件。

## 16. 失败不留完整包

测试场景：

```text
源文件缺失
必要文件为空
重复包内路径
目录穿越
复制后摘要不一致
覆盖组装失败
```

这些场景都不会留下新的正式包目录或 ZIP。

如果覆盖前已有正式包，失败时保留旧包。

## 17. 使用示例

```csharp
ReportPackageAssembler assembler =
    new ReportPackageAssembler(new ReportMarkdownRenderer());

ReportPackageAssemblyResult result = await assembler.AssembleAsync(
    new ReportPackageAssemblyRequest
    {
        Document = document,
        Snapshot = snapshot,
        DestinationDirectory = outputRoot,
        PackageName = "calculation-run-workflow-001",
        OverwriteExisting = false,
        CreateZip = true
    },
    cancellationToken);
```

## 18. 测试

聚焦测试：

```powershell
dotnet test tests\ChemSculptor.Core.Tests\ChemSculptor.Core.Tests.csproj `
  -c Release --no-restore `
  --filter FullyQualifiedName~ReportPackageAssemblerTests
```

覆盖：

```text
成功生成目录、report.md、manifest、checksums 和 ZIP
manifest 可反查全部包内文件
必要源文件缺失不留包
必要空文件失败
可选空文件跳过
重复包内路径失败
目录穿越失败
覆盖失败保留旧包
覆盖成功替换并清理临时/备份
```

## 19. 下一步

第 13 步接入成果包 API，让客户端可以：

```text
请求组装成果包
查询组装状态
获取 manifest
下载正式 ZIP
```

API 不重新生成报告，也不重新校验文件，只消费已经组装成功的正式包。