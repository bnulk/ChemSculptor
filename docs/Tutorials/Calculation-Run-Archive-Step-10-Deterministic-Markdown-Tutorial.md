# 第 10 步教程：确定性 Markdown 渲染器和报告结构

## 1. 本步目标

第 9 步已经生成 `ReportDocument`。本步把它渲染成 `report.md`，并满足：

```text
固定 ReportDocument
  → 多次渲染
  → Markdown 字节一致

科学数值
  → 必须引用证据 ID 或工件 ID

没有证据的陈述
  → 不得自动写成科学结论
```

渲染器只消费 `ReportDocument`：

```text
ReportDocument
  ↓
ReportMarkdownRenderer
  ↓
report.md
```

它不读取证据快照、计算仓储、服务器文件或实时作业状态。

## 2. 报告主结构

Markdown 主章节固定为：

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

附录固定为：

```text
附录 A：执行时间线
附录 B：阶段详情
附录 C：作业状态
附录 D：验证
附录 E：证据引用审计
```

如果以后增加新的章节标识，渲染器会把它们放在“其他章节”，不会丢弃，
也不需要为某个具体 Workflow 添加分支。

## 3. 新增阶段结果章节

`stage-results` 位于“计算设定”和“异常与修正”之间。

### 3.1 阶段结果汇总

```text
阶段顺序
阶段标识
阶段状态
开始时间
结束时间
作业数
失败/取消数
验证通过数
```

### 3.2 阶段作业结果

```text
阶段顺序
阶段标识
JobId
尝试序号
作业状态
程序
方法
基组
能量
能量单位
正常结束
SCF 收敛
SCF 迭代
验证状态
```

包含规范化结果的作业行是科学数值行，必须引用：

```text
job:<JobId>
result:<JobId>
validation:<JobId>
audit:<JobId>
```

## 4. 证据引用契约

### 4.1 证据引用

```csharp
public sealed class ReportEvidenceReference
{
    public string EvidenceId { get; set; }
    public string EvidenceType { get; set; }
    public string SourceId { get; set; }
    public string ArtifactId { get; set; }
    public string Location { get; set; }
    public string Description { get; set; }
}
```

稳定引用示例：

```text
job:job-a
result:job-a
validation:job-a
audit:job-a
point:point-a
artifact:artifact-output
manifest:workflow-a
source:scientific-result:source-scientific
snapshot:evidence-...
scientific-result:result-a
```

### 4.2 科学陈述

```csharp
ReportContentBlock block = new ReportContentBlock
{
    Id = "conclusion",
    Kind = ReportContentBlockKind.Paragraph,
    Title = "结论",
    Text = "最终能量为 -10.5 Hartree。",
    IsScientificClaim = true
};
block.EvidenceReferences.Add(new ReportEvidenceReference
{
    EvidenceId = "result:job-a",
    EvidenceType = "CalculationResult",
    SourceId = "job-a"
});
```

`IsScientificClaim = true` 但没有引用时，渲染器不会把该段落作为科学结论输出。

### 4.3 科学数值行

```csharp
ReportDataRow row = new ReportDataRow
{
    IsScientificValue = true
};
row.Cells.Add("-10.5");
row.EvidenceReferences.Add(new ReportEvidenceReference
{
    EvidenceId = "result:job-a",
    EvidenceType = "CalculationResult",
    SourceId = "job-a"
});
```

`IsScientificValue = true` 但没有引用时，该表格行不会输出，并会进入证据引用审计。

## 5. 渲染入口

```csharp
ReportDocument document = composer.Compose(snapshot);
ReportMarkdownRenderer renderer = new ReportMarkdownRenderer();

string markdown = renderer.Render(document);
```

写入文件：

```csharp
await renderer.RenderToFileAsync(
    document,
    @"C:\output\report.md",
    cancellationToken);
```

写入规则：

```text
UTF-8
无 BOM
LF 换行
末尾只有一个换行
```

## 6. Markdown 内容块

渲染器支持：

```text
Paragraph
KeyValueGrid
Table
ArtifactTable
Figure
Formula
Callout
MissingData
RawAppendix
Heading
```

### 6.1 段落

普通段落直接输出。科学结论段落必须带引用。

### 6.2 键值表

键值表按字段名 Ordinal 排序输出：

```text
| 字段 | 值 |
|---|---|
```

### 6.3 数据表

表格列顺序由 `ReportContentBlock.Columns` 固定。

如果任意一行带证据引用，表格自动增加“证据引用”列：

```text
| JobId | 能量 | 证据引用 |
|---|---|---|
| job-a | -10.5 | `result:job-a` |
```

### 6.4 缺失数据

缺失数据使用引用块输出，不会被静默忽略：

```text
> **缺失数据**
> 没有找到根工作流阶段账本。
```

### 6.5 原始附录

原始文本使用固定围栏，避免被 Markdown 解释：

```text
~~~text
原始内容
~~~
```

## 7. 确定性规则

渲染器固定以下内容：

```text
章节布局顺序
章节内内容块提供者输出顺序
键值表字段顺序
表格列顺序
证据引用 EvidenceId 顺序
表格单元格转义方式
行尾空格处理
LF 换行
UTF-8 无 BOM
末尾单换行
```

不依赖以下内容：

```text
当前时间
系统区域设置
字典枚举顺序
文件系统枚举顺序
进程状态
实时作业状态
```

`ReportDocument.CreatedAt` 已经来自证据时间截面，渲染器不会重新取当前时间。

## 8. 表格转义

表格单元格中的竖线会转义：

```text
a|b → a\|b
```

单元格内换行转换为：

```text
<br>
```

所有行尾空格在最终输出前移除。

## 9. 科学内容省略与审计

当科学数值行没有证据引用时：

```text
不输出该行
计入“未引用并省略”
写入“未作为科学结论输出的内容”
```

当科学陈述没有证据引用时：

```text
不输出该段落
写入“未作为科学结论输出的内容”
```

附录 E 始终输出：

```text
科学数值行数量
已引用数量
未引用并省略数量
未作为科学结论输出的内容清单
```

这保证报告不会把无法证明的解释自动写成科学结论。

## 10. 布局扩展

固定布局之外的新章节会进入“其他章节”：

```text
## 其他章节
### 新章节标题
...
```

因此：

```text
新增 Workflow
  → 不需要修改渲染器

新增通用章节提供者
  → 可以进入固定布局或保留在其他章节

新增领域章节提供者
  → 复用同一渲染器
```

## 11. 测试

聚焦测试：

```powershell
dotnet test tests\ChemSculptor.Core.Tests\ChemSculptor.Core.Tests.csproj `
  -c Release --no-restore `
  --filter FullyQualifiedName~GenericReportSectionProviderTests
```

覆盖：

```text
所有科学数值行和科学陈述都带证据引用
固定快照多次渲染得到相同 Markdown
写入文件字节一致
UTF-8 无 BOM
不包含 CR
固定末尾换行
主章节顺序正确
证据引用出现在输出中
没有引用的科学陈述被省略并审计
没有引用的科学数值行被省略并审计
```

## 12. 验收清单

```text
固定 ReportDocument 两次 Render 结果完全相同
两次 RenderToFileAsync 写入文件字节完全相同
文件不以 UTF-8 BOM 开头
文件只使用 LF
文件末尾只有一个换行
主章节顺序符合报告结构
每个科学数值行至少有一个证据引用
每个科学陈述至少有一个证据引用
无引用内容不会出现在科学结论正文
无引用内容会出现在证据引用审计
渲染器不包含 Workflow 或程序专用分支
```

## 13. 下一步

第 11 步实现领域章节提供者，例如吸收光谱或 NTO 专题内容。

领域提供者：

```text
只消费已冻结证据或明确领域结果
输出通用 ReportContentBlock
可进入固定布局之外的其他章节
不得修改通用组合器和 Markdown 渲染器
```

Markdown 仍是审计和归档格式。LaTeX/PDF 后续作为第二个渲染器实现，不替代
ReportDocument 和 Markdown 基线。