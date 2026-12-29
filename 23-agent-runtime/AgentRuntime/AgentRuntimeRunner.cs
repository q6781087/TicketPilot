#pragma warning disable MAAI001, MEAI001
using System.ClientModel;
using Microsoft.Agents.AI;
using Microsoft.Extensions.AI;
using OpenAI;
using ScenarioContracts;

namespace AgentRuntime;

/// <summary>场景逻辑：供控制台与统一看板共用同一份结构化产出。</summary>
public static class AgentRuntimeRunner
{
    static string Require(string name) =>
        Environment.GetEnvironmentVariable(name)
        ?? throw new InvalidOperationException($"缺少环境变量 {name}，请先设置再运行真实端点");

    static IChatClient Real() => new OpenAIClient(
            new ApiKeyCredential(Require("LLM_API_KEY")),
            new OpenAIClientOptions { Endpoint = new Uri(Require("LLM_BASE_URL")) })
        .GetChatClient(Require("LLM_MODEL"))
        .AsIChatClient();

    static string Trim(string? s, int max = 110) =>
        string.IsNullOrWhiteSpace(s) ? "" : (s.Length > max ? s[..max] + "…" : s);

    public static async Task<ScenarioReport> RunAsync(ReportSink sink, bool useMock = false)
    {
        var sw = System.Diagnostics.Stopwatch.StartNew();
        BusinessAgents.SubmitCount = 0;

        var runtime = new WorkshopRuntime(useMock ? new RuntimeMockChatClient() : Real());
        foreach (var spec in BusinessAgents.All)
            runtime.Register(spec);

        sink.Section($"场景 A｜一个宿主统一托管 {runtime.AgentIds.Count} 个业务智能体（{(useMock ? "mock 对照" : "真实 AI")}）");
        sink.Text("宿主只装配一次：会话隔离 / 待办 / 滑动窗口压缩 / 工具审批 / 调用追踪。");
        sink.Table(["智能体", "业务工具数", "需人工审批的工具", "待办组件"],
            BusinessAgents.All.Select(s => new[]
            {
                s.Name,
                s.Tools.Count.ToString(),
                s.ApprovalTools is { Count: > 0 } ? string.Join(",", s.ApprovalTools) + "（宿主统一包）" : "无",
                runtime.TodosOf(s.Id) is not null ? "已装配" : "无",
            }).ToArray());
        sink.Callout("业务 spec 里没有一行运行时代码；换模型、改压缩阈值、加审批都只动宿主。", "info");

        sink.Section("场景 B｜会话隔离：同一宿主，不同智能体 / 不同会话号互不串");
        var s1 = runtime.SessionFor("ticket", "班组A");
        var s2 = runtime.SessionFor("ticket", "班组B");
        var s3 = runtime.SessionFor("spare", "班组A");
        sink.Kv("ticket::班组A 与 ticket::班组B", ReferenceEquals(s1, s2) ? "同一个（错）" : "独立会话", "ok");
        sink.Kv("ticket::班组A 与 spare::班组A", ReferenceEquals(s1, s3) ? "同一个（错）" : "独立会话", "ok");
        sink.Kv("同 key 重复取", ReferenceEquals(s1, runtime.SessionFor("ticket", "班组A")) ? "复用同一会话" : "每次新建（错）", "ok");

        sink.Section($"场景 C｜向工单助手查 WO-2601，模型自己选工具（{(useMock ? "mock" : "真实 AI")}）");
        var r1 = await runtime.RunAsync("ticket", "班组A", "查一下工单 WO-2601 的情况。");
        sink.Kv("模型回复", Trim(r1.Text), "ok");

        sink.Section("场景 D｜统一审批：工单助手要求提交 WO-2601，宿主审批层拦下");
        var r2 = await runtime.RunAsync("ticket", "班组A", "把工单 WO-2601 提交到 ERP。");
        var approvals = WorkshopRuntime.ApprovalsOf(r2);
        if (approvals.Count > 0)
        {
            sink.Kv("审批请求", $"{approvals.Count} 条，RequiresConfirmation={approvals[0].RequiresConfirmation}", "warn");
            sink.Kv("审批前实际提交次数", $"{BusinessAgents.SubmitCount}（未执行）", "ok");
            var decision = approvals[0].CreateResponse(approved: true, reason: "工单内容已核对");
            var r3 = await runtime.ResumeAsync("ticket", "班组A", new ChatMessage(ChatRole.User, [decision]));
            sink.Kv("人工同意后回复", Trim(r3.Text), "ok");
            sink.Kv("审批后实际提交次数", $"{BusinessAgents.SubmitCount}（执行 1 次）", "ok");
        }
        else
        {
            sink.Kv("模型回复（未触发审批工具）", Trim(r2.Text), "warn");
            sink.Callout("本轮模型没有请求敏感工具；真实模型行为有浮动，重跑或用 --mock 可稳定看审批链路。", "warn");
        }

        sink.Section("场景 E｜验收：接入第 4 个智能体只写业务代码，宿主 0 改动");
        var before = runtime.Invocations.Count;
        runtime.Register(new("diag2", "夜班排障助手",
            "你是夜班排障助手。用户给出故障码就调 lookup_fault_code。",
            [BusinessAgents.All.First(a => a.Id == "diag").Tools[0]]));
        var r4 = await runtime.RunAsync("diag2", "夜班", "故障码 E-204 怎么处理？");
        sink.Kv("新增业务代码", "1 条 AgentSpec（约 3 行），宿主 0 改动", "ok");
        sink.Kv("第 4 个智能体回复", Trim(r4.Text), "ok");
        sink.Kv("托管智能体数", $"{runtime.AgentIds.Count}（原 {BusinessAgents.All.Count} + 新 1）", "ok");

        sink.Section("宿主统一调用追踪（以上所有调用）");
        sink.Table(["智能体", "会话", "轮次", "耗时 ms", "审批请求", "完成"],
            runtime.Invocations.Select(v => new[]
            {
                v.AgentId, v.ConversationId, v.Turn.ToString(), v.ElapsedMs.ToString(),
                v.NewApprovalRequests.ToString(), v.Completed ? "是" : "待审批",
            }).ToArray());

        sw.Stop();
        sink.Report.ElapsedMs = sw.ElapsedMilliseconds;
        return sink.Build();
    }
}
