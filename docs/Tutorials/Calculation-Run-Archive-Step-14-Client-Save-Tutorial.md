# 第 14 步教程：客户端完整成果包保存

## 1. 本步目标

改造 WinForms“保存”按钮：

```text
不再从最新 JobId 下载科学点文件
改为以 RootWorkflowId 请求完整成果包
显示阶段、作业、文件和校验进度
支持保存 ZIP 或解压目录
```

## 2. 根工作流入口

Agent 响应新增：

```text
RootWorkflowId
```

服务端从结果作业、优化作业、TDDFT 作业和 NTO 作业中解析根工作流。

客户端保存时提交：

```http
POST /packages
```

```json
{
  "rootWorkflowId": "workflow-001",
  "resultId": "result-001",
  "overwriteExisting": true
}
```

## 3. 保存按钮

按钮文字改为：

```text
保存完整包
```

保存格式选择：

```text
ZIP 压缩包
解压目录
```

## 4. ZIP 模式

```text
选择 ZIP 文件路径
提交完整成果包请求
下载 ZIP
直接写入 calculation-run-<root>.zip
```

## 5. 解压目录模式

```text
选择父目录
提交完整成果包请求
下载临时 ZIP
解压到 calculation-run-<root>/
删除临时 ZIP
```

目录包含：

```text
manifest.json
checksums.sha256
report.md
process/
```

## 6. 进度显示

保存期间显示：

```text
正在提交根工作流成果包请求
阶段 X
作业 Y
文件 Z
已校验 Z/Z
正在下载 ZIP
正在解压
保存完成
```

## 7. 历史作业完整性

客户端不再只保存最终科学点文件：

```text
最终 JobId 不再是包入口
RootWorkflowId 决定全部历史作业
```

服务器成果包覆盖：

```text
优化
稳定性
振动分析
TDDFT
吸收光谱
NTO
恢复、失败和中间作业
```

因此氧气优化、吸收光谱和 NTO 场景不需要客户端逐个作业拼装。

## 8. 重复保存

同一根工作流重复保存时：

```text
OverwriteExisting = true
```

服务器会替换正式包，并清理临时和备份目录。

## 9. 错误处理

常见错误：

```text
服务器未返回 RootWorkflowId
成果包创建失败
ZIP 下载失败
目标目录覆盖失败
解压失败
```

客户端会显示错误文本和服务器返回的问题列表。

## 10. 验收

```text
保存按钮不再使用最新 JobId 作为包入口
保存请求携带 RootWorkflowId
显示阶段数、作业数、文件数和校验数
ZIP 模式生成 .zip
目录模式生成解压目录
服务器正式包包含全部历史作业
```

真实氧气优化、真实吸收光谱和真实 NTO 的端到端保存验收属于第 16 步。