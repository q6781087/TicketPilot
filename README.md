# TicketPilot · 智能体进车间

> 一个 .NET 老兵的车间笔记——公众号「老张的Agent车间」系列配套源码。
> 用 Microsoft.Agents.AI + .NET 10，把智能体放到设备售后工单旁边。
> 只给能跑的代码和踩过的坑。智能体只出草稿，提交按钮永远在人手上。

本仓库对应公众号系列文章「智能体进车间」，每篇文章对应一个 tag。

## 目录与文章对应

| 目录 | 文章 | tag | 说明 |
|---|---|---|---|
| `01-workorder-agent/` | 01 一句话生成售后工单 | `v0.1` | 最小工单 Agent |
| `02-agent-hello/` | 02 10 分钟跑通 .NET 智能体 | `v0.2` | 单轮 / 多轮 / 流式 |
| `03-session-keys/` | 03 Key 只走环境变量，会话别交给服务端 | 无 | 本地历史提供器 |
| `04-mcp-server/` | 04 把工单查询做成 MCP 只读 Server | `v0.4` | Server / SmokeTest / AgentDemo 三项目 |
| `05-field-mapping/` | 05 Oracle 字段名和 Excel 规范对不上怎么办 | 无 | 字段映射，参数化查询 |
| `06-blazor-pwa/` | 06 手机端第一屏：工单卡片流加 PWA | `v0.6` | Blazor Web App + PWA |
| `07-approval-page/` | 07 待确认页：草稿、人工确认、快照可撤回 | `v0.7` | SQLite 持久化草稿状态机 |
| — | 08 把八周的东西打包成一个能跑的仓库 | `v0.8` | 本仓库的 License / README / CI |
| `09-photo-nameplate/` | 09 拍照识铭牌：照片进去，草稿出来 | `v0.9` | 多模态识别 + 草稿预填，需视觉模型 |
| `10-voice-note/` | 10 语音口述故障：说完一段话，草稿就有了 | `v0.10` | ASR 转写 + 字段抽取，需语音服务 |
| `11-scan-asset/` | 11 扫码查设备档案和历史工单 | `v0.11` | 二维码白名单 + 只读 MCP 工具 + 历史摘要草稿 |
| `12-tool-arguments/` | 12 工具参数只让模型选，不让它编 | `v0.12` | 枚举 schema + 服务端二次校验 + 11 组边界用例 |
| `13-excel-export/` | 13 工厂没有 API：Excel 导出文件做数据入口 | `v0.13` | CSV UTF-8、字段映射、坏行报告、只读 MCP 查询 |
| `14-call-trace/` | 14 系统答错了，怎么查到是哪一次调用 | `v0.14` | IChatClient 包装、JSONL 调用日志、错误消息脱敏 |
| `15-harness-approval/` | 15 提交工单这种工具，得有人点头才准执行 | `v0.15` | Harness 工具审批、同意/拒绝/不包三层对照 |
| `16-version-drift/` | 16 包又升级了，老文章的代码还能跑吗 | `v0.16` | 包版本体检：扫 csproj、比基线、查 NuGet 最新版 |
| `17-nuget-cache/` | 17 NuGet 缓存把 C 盘吃掉了 | `v0.17` | 缓存体检：四区大小、大包清单、挪盘配置验证 |
| `18-harness-todos/` | 18 多步维修，让模型自己拆成待办盯着做完 | `v0.18` | Harness 待办 + 模式切换 + 循环判定，本地 mock 跑通 |
| `19-context-compaction/` | 19 排障对话越拖越长，把老消息压掉 | `v0.19` | 上下文压缩：滑动窗口/截断/摘要三策略，本地 mock |
| `20-thin-base/` | 20 一个智能体不需要底座，三个就需要 | `v0.20` | 第二季开篇：薄底座边界，三智能体只写业务、改规则一处生效 |
| `21-model-gateway/` | 21 一个 IChatClient，对上多个模型 | `v0.21` | 模型网关：主备兜底故障转移 + 按车间限流计量，接真实 AI 端点实测（留 `--mock` 对照） |
| `22-mcp-hub/` | 22 MCP 注册中心：把只读 Server 变成 MCP Hub | `v0.22` | 多 Server 注册/按角色发现/策略二次校验/审计，接真实 AI 端到端 |
| `23-agent-runtime/` | 23 运行时：一个宿主托管多个智能体 | `v0.23` | 会话/待办/压缩/审批/追踪统一走 Harness 中间件，业务只写 AgentSpec |
| `24-tool-rbac/` | 24 工具级权限与审批 | `v0.24` | 按人分权限 / 工具风险分级 / 分级审批 / 禁止自批 / 审计账本，接真实 AI 端到端 |
| `25-cost-ledger/` | 25 成本账单：把调用审计升级成按租户出账 | `v0.25` | token 计量 / 按模型计价 / 按租户汇总 / 预算告警 / JSONL 账本持久化，接真实 AI 实测 |

### 第二季统一看板（Blazor Web App）

`WorkshopDashboard/` 把第二季各篇的场景结果收拢到一个网页展示，不改动第一季示例：

| 项目 | 说明 |
|---|---|
| `WorkshopDashboard/ScenarioContracts/` | 共享结果契约（`ScenarioReport` / `ReportSink` / `ConsoleRenderer`），控制台与网页共用同一份产出 |
| `WorkshopDashboard/Web/` | Blazor Server 交互看板：左侧选篇、真实 AI/mock 切换、异步运行 + loading、结构化渲染（卡片/表格/徽章/提示条） |

六篇 Runner（20/21/22/23/24/25）同时供各自控制台入口与看板调用，控制台 `dotnet run` 的输出与文章一致。看板用 Server 交互模式，真实 AI 端点走服务端环境变量，Key 不进浏览器。新增一篇只改 `ScenarioCatalog.cs` 加一行。

## 技术基线

| 项 | 版本 | 说明 |
|---|---|---|
| SDK | .NET 10（实测 10.0.401） | 全部项目 `net10.0` |
| Agent 框架 | Microsoft.Agents.AI.OpenAI 1.28.0 | 国内 OpenAI 兼容端点走这个包 |
| Harness | Microsoft.Agents.AI.Harness 1.29.0 | 第 15、18 篇；依赖 Microsoft.Agents.AI 1.29.0，会把基础包拉上去 |
| 上下文压缩 | Microsoft.Agents.AI 1.29.0（Compaction 命名空间） | 第 19 篇；含在核心包内，实验 API，需 `#pragma` 抑制 MAAI001 |
| OpenAI 包（第 15 篇） | Microsoft.Agents.AI.OpenAI 1.29.0 | 与 Harness 版本对齐，供 `--real` 分支接真实端点 |
| MCP SDK | ModelContextProtocol 2.4.0 | 稳定版；第 22 篇用进程内 Stream 传输 + `McpClient.ListToolsAsync` + `ToolAnnotations` + `DelegatingAIFunction` |
| SQLite | Microsoft.Data.Sqlite 11.0.0 | 第 07 篇草稿持久化 |
| 模型抽象（第二季） | Microsoft.Extensions.AI 11.1.0 + Microsoft.Extensions.AI.OpenAI 11.1.0 | 2026-12-23 查 nuspec，有 net10.0 依赖组；第 21 篇用 OrderedFailoverChatClient + DelegatingChatClient，路由/故障转移是实验 API（MEAI001）；IChatClient 继承 IDisposable；OpenAI 包供真实端点接法 |

> GA 之后框架仍有破坏性变更。每篇文章钉死版本，老文章的适配说明会补在对应 tag 的 README 里。

## 快速开始

### 1. 构建全部项目

```bash
dotnet build TicketPilot.slnx
```

### 2. 设置环境变量（需要跑 Agent 的项目）

Key 只走环境变量，不要写进代码或截图。

Windows PowerShell：

```powershell
$env:LLM_BASE_URL = "https://你的服务端点/版本段/"
$env:LLM_API_KEY  = "你的密钥"
$env:LLM_MODEL    = "你的模型名"
```

Linux / macOS：

```bash
export LLM_BASE_URL="https://你的服务端点/版本段/"
export LLM_API_KEY="你的密钥"
export LLM_MODEL="你的模型名"
```

注意：`LLM_BASE_URL` 只写到版本段（智谱是 `.../api/paas/v4/`，其余多为 `/v1`），
**不要带 `chat/completions`**——SDK 会自己拼，写两遍会 404。改完环境变量记得重启 IDE。

### 3. 跑不需要模型的项目

```bash
# 第 04 篇：stdio 拉起 MCP Server，列工具、手工调用，全链路真跑
cd 04-mcp-server/WorkOrderMcp.SmokeTest && dotnet run

# 第 05 篇：字段映射，看虚构字段怎么转成 Oracle 物理列
cd 05-field-mapping && dotnet run

# 第 06 / 07 篇：手机端页面
cd 06-blazor-pwa && dotnet run
cd 07-approval-page && dotnet run   # 打开 /review
```

### 3b. 第 09 篇：拍照识铭牌（需要支持视觉的模型）

```bash
cd 09-photo-nameplate
dotnet run -- sample-nameplate.png   # 用示例铭牌图，也可换成自己的照片
```

识别结果会写成一条 `Draft` 草稿，落到独立的 `App_Data/photo-drafts.db`，不污染第 07 篇数据。
说明：模型必须支持图片输入；纯文本模型会忽略图片块，字段读不出来。

### 3c. 第 10 篇：语音口述（需要 ASR 服务）

```bash
cd 10-voice-note
dotnet run -- sample-voice.wav   # 占位音频，换成自己的 wav/mp3 录音
```

需要两组环境变量：`ASR_BASE_URL` / `ASR_API_KEY` / `ASR_MODEL`（语音转写）和
`LLM_BASE_URL` / `LLM_API_KEY` / `LLM_MODEL`（字段抽取）。两组可以填同一个服务。
结果落到独立的 `App_Data/voice-drafts.db`。注意示例 wav 是 1 秒正弦波占位，不是人说话。

### 3d. 第 11 篇：扫码查档案（本地演示不需要模型 Key）

```bash
cd 11-scan-asset/ScanAsset
dotnet run -c Release -- "TP-1001" --demo
# 也可以传白名单内的扫码链接：
dotnet run -c Release -- "https://ticketpilot.example.com/scan?asset=TP-1001" --demo
# 二维码白名单自检：
dotnet run -c Release -- --self-test
```

程序会启动 `AssetMcp.Server`，调用档案与历史工单两个只读工具，再写入独立的
`App_Data/scan-drafts.db`。本次故障现象保留为待人工填写，不会拿历史故障冒充新故障。
去掉 `--demo` 并配置 `LLM_*` 环境变量后，会增加模型整理步骤。`ticketpilot.example.com`
是示例占位域名，实际使用前改成自己的配置。

### 3e. 第 12 篇：工具参数边界

```bash
cd 12-tool-arguments/WorkOrderArgs.Demo
dotnet run -c Release
# 配置 LLM_* 后，可加 --agent 实测真实模型工具调用：
dotnet run -c Release -- --agent
```

示例打印 `search_work_orders` 的 JSON schema，并运行 11 组参数用例：合法枚举、
大小写归一、数字归一、未定义枚举、中文产线、未知设备类型、注入样式文本、
`limit` 越界、正常关键字等。注意 schema 负责引导模型，服务端仍需二次校验。

### 3f. 第 13 篇：Excel 导出 CSV 做只读工具

```bash
cd 13-excel-export/CsvQuery.Demo
dotnet run -c Release
# 配置 LLM_* 后可加 --agent 实测模型工具调用
```

示例用 .NET 自带 `TextFieldParser` 读取 `CsvMcp.Server/data/equipment-export.csv`，
验证中文表头、引号内逗号、空行和坏行记录，再通过 stdio MCP 暴露
`search_equipment` 与 `get_import_report` 两个只读工具。示例只接 CSV UTF-8，
不直接解析 `.xlsx`。CSV 在服务端启动时读取一次，替换文件后需要重启服务。

### 3g. 第 14 篇：模型调用追踪

```bash
cd 14-call-trace
dotnet run -c Release
# 配置 LLM_* 后可加 --real 走真实端点
```

示例用 `ObservingChatClient` 包住 `IChatClient`，把调用编号、工单号、提示词版本、
模型、耗时、成功状态、输入输出哈希和工具名写进 `App_Data/model-calls.jsonl`。
默认用本地模拟模型跑一通成功和一通失败调用，错误消息里的 Bearer Key 会被脱敏。
示例只覆盖非流式调用；流式调用需要在 `GetStreamingResponseAsync` 里同样打点。

### 3h. 第 16 篇：包版本体检

```bash
cd 16-version-drift/VersionCheck
dotnet run -c Release                       # 离线：扫 csproj，比基线
dotnet run -c Release -- ../.. --online     # 联网：再查 NuGet 最新稳定版
```

工具扫仓库里所有 csproj 的 `PackageReference`，跟 `baseline.json` 里的钉住版本比对，
挑出仓库内版本不一致、偏离基线、落后最新版的包，并列出具体文件。没有第三方依赖。
注意 `--online` 会访问 api.nuget.org，离线时那一列显示「未查」，其余检查照常。

### 3i. 第 17 篇：NuGet 缓存体检

```bash
cd 17-nuget-cache/NuGetCacheReport
dotnet run -c Release             # 报告四个缓存区位置和大小
dotnet run -c Release -- --top 20 # 大包清单拉长到前 20
```

只读不删，扫 global-packages / http-cache / plugins-cache / temp 四个目录，
按包列出最占空间的项。挪盘的配置示例在 `17-nuget-cache/DiskMoveDemo/nuget.config`，
只做配置读取验证，不是可构建项目。

### 3j. 第 18 篇：Harness 待办规划

```bash
cd 18-harness-todos/HarnessTodos
dotnet run -c Release              # 默认：最终回复只取最后一轮
dotnet run -c Release -- --all-text # 对照：把每轮文本和循环反馈全拼上
```

本地 mock，不连真实端点。演示 plan 拆三条待办、切 execute、循环逐条完成、
待办清空后停止，最后从 session 读回待办与模式验证。接真实端点的写法见第 15 篇。

### 3k. 第 19 篇：上下文压缩

```bash
cd 19-context-compaction/ContextCompaction
dotnet run -c Release
```

本地 mock，不连真实端点。对一段 19 条消息的排障对话，分别用滑动窗口、
截断、摘要三种策略压缩，打印压缩前后消息数与保留内容，验证 system 指令保留、
工具调用与结果成对、草稿（独立存储）不受影响。压缩类型是实验 API，文件顶部
已加 `#pragma` 抑制 MAAI001。

### 3l. 第 20 篇：薄底座边界

```bash
cd 20-thin-base/ThinBase
dotnet run -c Release
```

零第三方依赖，本地实跑，不连模型。三场景对照：A 三个智能体各复制一套基础设施、
改审批阈值漏改一处导致绕过审批；B 三个业务智能体挂到同一个 `AgentHost`，改阈值
一处三处同时生效；C 接入第 4 个智能体只加业务代码、底座零改动。验证验收标准
「接入第二个、第三个智能体，只写业务代码，不改基础设施」。

### 3m. 第 21 篇：模型网关

```bash
cd 21-model-gateway/ModelGateway
# 真实端点（默认）：需要 LLM_API_KEY / LLM_BASE_URL / LLM_MODEL 三个环境变量
dotnet run -c Release
# 无 Key 离线对照：
dotnet run -c Release -- --mock
```

默认接真实 OpenAI 兼容端点（Key 只走环境变量），主备用不存在的模型名触发真实 HTTP 400，
兜底用 `LLM_MODEL`，`OrderedFailoverChatClient` 做按序故障转移；外层 `WorkshopGateClient`
继承 `DelegatingChatClient` 做按车间（`ChatOptions.AdditionalProperties`）限流与计量，
`CountingChatClient` 记每个模型的调用次数。四场景：主故障自动切兜底、全挂抛最后异常、
按车间限流拦截、按车间计量账本。故障转移与路由类型带 MEAI001 实验标记，文件顶 `#pragma` 抑制。

### 3n. 第 22 篇：MCP 注册中心 Hub

```bash
cd 22-mcp-hub/McpHub
# 需要 LLM_API_KEY / LLM_BASE_URL / LLM_MODEL 三个环境变量
dotnet run -c Release
```

三个只读 MCP Server（工单/备件库存/设备档案，其中 `ReservePart` 是写工具）
用进程内 Pipe 拼双向流跑真实 MCP 协议，注册进 `McpRegistryHub` 时 `ListToolsAsync` 拉真实工具清单。
按角色（客服/维修主管）的权限清单 `Discover` 工具，套 `PolicyAIFunction`（继承 `DelegatingAIFunction`）
做调用前二次校验与审计，工具名统一 `{server}.{tool}`。默认接真实 AI 端点端到端验证模型只能调用被授权的工具。
业务数据是虚构示例，不接真实业务库。

### 3o. 第 23 篇：多智能体运行时宿主

```bash
cd 23-agent-runtime/AgentRuntime
# 真实 AI 需要 LLM_API_KEY / LLM_BASE_URL / LLM_MODEL；无 Key 可离线对照
dotnet run -c Release
dotnet run -c Release -- --mock
```

`WorkshopRuntime` 一个宿主统一装配 Harness 四类中间件（会话隔离 / 待办 / 滑动窗口压缩 / 工具审批）+ 调用追踪，业务智能体只声明 `AgentSpec`（名字、指令、工具、需审批的工具名）。五场景：统一托管 3 个智能体、会话隔离、模型自选工具、统一审批拦截与人工放行、接入第 4 个智能体宿主 0 改动。

### 3p. 第 24 篇：工具级权限与审批

```bash
cd 24-tool-rbac/ToolRbac
# 需要 LLM_API_KEY / LLM_BASE_URL / LLM_MODEL，默认接真实 AI 端点
dotnet run -c Release
```

`ToolRbacGate` 三道闸门：按角色装配工具面（无权工具不进 `ChatOptions.Tools`）、执行前服务端二次校验、审批人权限与高危禁止自批校验。工具按风险分只读/一般写/高危写三级，审批人按角色分批到哪一级。六场景：按角色装配工具面、只读自动放行、越权双闸门、分级审批（班组长批不了高危）、禁止自批、接入第 4 个智能体权限策略 0 改动。

### 3q. 第 25 篇：成本账单

```bash
cd 25-cost-ledger/CostLedger
# 需要 LLM_API_KEY / LLM_BASE_URL / LLM_MODEL，默认接真实 AI 端点
dotnet run -c Release
```

`MeteringChatClient` 从 `ChatResponse.Usage` 取真实输入/输出 token，按 `PriceTable` 的按模型单价算钱，记到 `CostLedger` 并按租户汇总出账。六场景：一次调用拆 token 与费用、多租户多轮逐条记账、按租户账单汇总、预算告警、JSONL 持久化重载对账、同一用量换模型费用对比。单次费用是 ¥0.00x 量级，示例单价换成合同价即可真实出账。

### 3r. 第二季统一看板（网页展示 20/21/22/23/24/25）

```bash
cd WorkshopDashboard/Web
# 真实 AI 模式需要 LLM_API_KEY / LLM_BASE_URL / LLM_MODEL；不配也能用 mock 对照（第 24、25 篇仅真实 AI）
dotnet run -c Release
# 浏览器打开 http://localhost:5000（或 --urls 指定的地址）
```

左侧选篇，右侧点「运行场景」看结构化结果。第 20 篇是本地逻辑直接跑；21、22、23 可切「真实 AI / mock 对照」；24、25 只用真实 AI。
真实 AI 一次约 10 秒，页面先出 loading 再渲染结果。Key 只由服务端读取，浏览器只收到渲染后的结果。

### 4. 第 07 篇的 SQLite 数据库

`App_Data/drafts.db` 是运行期产物，不入库。首次启动 `DraftStore` 会自动建表并灌入
6 条虚构数据（覆盖草稿 / 已提交 / 已撤回）。想清空演示数据，删掉 `App_Data` 目录再启动。

## 许可证与致谢

MIT License，见 `LICENSE`。代码从零写，思路借鉴以下开源项目（未拷贝其实现）：

- `dotnet/eShopSupport`（MIT）：工单业务建模与「AI 草稿人工编辑后发送」流程
- `microsoft/agent-framework`（MIT）：工具定义、线程、工作流写法
- `SkyChenSky/Sky.DingTalk.AI`（许可证未核实）：群聊口语落成结构化工作项，仅借思路
- `JesseLiberty/blogMigration`（许可证未核实）：多智能体工作流拆法，仅借思路
- `known/ERPLite`（Apache-2.0）：手机端 PWA 范围、单据状态机、AI 只出建议稿的设计

示例设备、工单、字段全部虚构，方便读者 clone 后直接跑。
