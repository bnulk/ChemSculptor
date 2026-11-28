# 第 13 步教程：成果包 API

## 1. 本步目标

为已经组装并校验的成果包提供 API：

```text
创建包
查询状态
读取清单
下载单个文件
下载完整 ZIP
```

成果包以 `RootWorkflowId` 或 `PackageId` 为入口。客户端不再猜最后一个 JobId，
也不需要逐个作业拼装文件。

## 2. 路由

```text
POST /packages
GET  /packages/{id}/status
GET  /packages/{id}/manifest
GET  /packages/{id}/files/{path}
GET  /packages/{id}/zip
```

`{id}` 可以是：

```text
PackageId
RootWorkflowId
```

服务先按 PackageId 精确匹配，再按 RootWorkflowId 查找最新包。

## 3. 创建包

请求：

```http
POST /packages
Content-Type: application/json
```

```json
{
  "rootWorkflowId": "workflow-001",
  "resultId": "result-001",
  "packageName": "calculation-run-workflow-001",
  "overwriteExisting": false
}
```

字段说明：

```text
rootWorkflowId
  必填，决定成果包范围

resultId
  可选，用于科学成果上下文

packageName
  可选，为空时按范围自动生成

overwriteExisting
  是否允许覆盖已有正式包
```

成功响应：

```json
{
  "succeeded": true,
  "packageId": "package-...",
  "rootWorkflowId": "workflow-001",
  "resultId": "result-001",
  "status": "Complete",
  "fileCount": 12,
  "totalBytes": 123456,
  "manifestUrl": "/packages/package-.../manifest",
  "zipUrl": "/packages/package-.../zip",
  "error": "",
  "issues": []
}
```

## 4. 创建流程

```text
RootWorkflowId
  → ReportEvidenceSnapshot
  → ReportDocument
  → 成果包组装器
  → 正式包目录和 ZIP
  → PackageId 索引
```

一次请求覆盖该根工作流的全部阶段文件，客户端不需要逐个作业请求。

## 5. 查询状态

```http
GET /packages/{id}/status
```

响应：

```json
{
  "packageId": "package-...",
  "rootWorkflowId": "workflow-001",
  "resultId": "result-001",
  "status": "Complete",
  "fileCount": 12,
  "totalBytes": 123456,
  "createdAt": "2026-11-28T04:00:00+00:00",
  "hasZip": true,
  "manifestUrl": "/packages/package-.../manifest",
  "zipUrl": "/packages/package-.../zip"
}
```

`{id}` 也可以直接使用：

```http
GET /packages/workflow-001/status
```

## 6. 读取清单

```http
GET /packages/{id}/manifest
```

返回 `ReportPackageManifest`，包含：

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

文件条目包含：

```text
Path
Role
MediaType
Length
Sha256
SourceReferenceId
IsRequired
```

## 7. 下载单个文件

```http
GET /packages/{id}/files/process/stages/01-optimization/jobs/attempt-00_job-a/run/output.log
```

服务只允许：

```text
清单中登记的文件
manifest.json
checksums.sha256
```

目录穿越或清单外文件返回 404。

## 8. 下载 ZIP

```http
GET /packages/{id}/zip
```

ZIP 直接来自已经校验的正式包，不重新构建，也不重新执行报告生成或文件校验。

## 9. 新增组件

```text
PackageEndpoints
ReportPackageApiService
ReportPackageStore
ReportPackageAccessor
```

### PackageEndpoints

只负责 HTTP 路由和响应转换，不包含打包逻辑。

### ReportPackageApiService

负责：

```text
构建证据快照
组装通用 ReportDocument
调用成果包组装器
保存 PackageId 索引
生成查询和下载 URL
```

### ReportPackageStore

当前为进程内索引：

```text
PackageId → PackageRecord
RootWorkflowId → 最新 PackageRecord
```

进程重启后索引不自动恢复；正式包目录仍然保留。后续可增加持久化索引。

### ReportPackageAccessor

负责从正式包目录安全读取：

```text
manifest.json
清单中登记的文件
checksums.sha256
ZIP
```

## 10. 示例

创建：

```powershell
$response = Invoke-RestMethod `
  -Method Post `
  -Uri http://localhost:5000/packages `
  -ContentType 'application/json' `
  -Body '{"rootWorkflowId":"workflow-001","resultId":"result-001"}'
```

查询：

```powershell
Invoke-RestMethod `
  "http://localhost:5000/packages/$($response.packageId)/status"
```

按根工作流查询：

```powershell
Invoke-RestMethod `
  "http://localhost:5000/packages/workflow-001/status"
```

读取清单：

```powershell
Invoke-RestMethod `
  "http://localhost:5000/packages/$($response.packageId)/manifest"
```

下载 ZIP：

```powershell
Invoke-WebRequest `
  "http://localhost:5000/packages/$($response.packageId)/zip" `
  -OutFile calculation-run.zip
```

## 11. 错误处理

常见响应：

```text
400 / 409
  创建失败、输入无效或已有同名包

404
  包、清单、文件或 ZIP 不存在

200
  查询、清单和下载成功
```

创建失败时，`issues` 包含组装器问题码和说明。

## 12. 测试

聚焦测试：

```powershell
dotnet test tests\ChemSculptor.Core.Tests\ChemSculptor.Core.Tests.csproj `
  -c Release --no-restore `
  --filter FullyQualifiedName~ReportPackageApiServiceTests
```

覆盖：

```text
创建后可按 PackageId 查询
创建后可按 RootWorkflowId 查询
可读取 manifest
可下载 report.md
可打开 ZIP
目录穿越文件不可下载
```

## 13. 当前限制

```text
PackageId 索引当前只在进程内
WinForms 客户端尚未接入
不重新生成报告
不重新校验文件
不修改科学结论
```

第 14 步接入客户端完整保存和下载流程。