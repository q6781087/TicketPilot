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

## 技术基线

| 项 | 版本 | 说明 |
|---|---|---|
| SDK | .NET 10（实测 10.0.401） | 全部项目 `net10.0` |
| Agent 框架 | Microsoft.Agents.AI.OpenAI 1.28.0 | 国内 OpenAI 兼容端点走这个包 |
| MCP SDK | ModelContextProtocol 2.4.0 | 稳定版 |
| SQLite | Microsoft.Data.Sqlite 11.0.0 | 第 07 篇草稿持久化 |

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
