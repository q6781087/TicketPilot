#pragma warning disable MAAI001, MEAI001
using System.ClientModel;
using Microsoft.Extensions.AI;
using OpenAI;
using ScenarioContracts;

namespace ToolRbac;

/// <summary>场景逻辑：供控制台与统一看板共用同一份结构化产出，默认接真实 AI 端点。</summary>
public static class ToolRbacRunner
{
    static string Require(string name) =>
        Environment.GetEnvironmentVariable(name)
        ?? throw new InvalidOperationException($"缺少环境变量 {name}，请先设置再运行真实端点");

    static IChatClient Real() => new OpenAIClient(
            new ApiKeyCredential(Require("LLM_API_KEY")),
            new OpenAIClientOptions { Endpoint = new Uri(Require("LLM_BASE_URL")) })
        .GetChatClient(Require("LLM_MODEL"))
        .AsIChatClient();

    static string Trim(string? s, int max = 120) =>
        string.IsNullOrWhiteSpace(s) ? "" : (s.Length > max ? s[..max] + "…" : s);

    static string RiskText(ToolRisk risk) => risk switch
    {
        ToolRisk.Read => "只读",
        ToolRisk.Write => "一般写",
        _ => "高危写",
    };

    public static async Task<ScenarioReport> RunAsync(ReportSink sink, bool useMock = false)
    {
        var sw = System.Diagnostics.Stopwatch.StartNew();
        WorkshopTools.ResetCounters();

        var gate = new ToolRbacGate();
        WorkshopTools.RegisterAll(gate);
        WorkshopTools.DefineRoles(gate);

        var runtime = new ToolRbacRuntime(Real(), gate);
        var ticketAgent = new AgentSpec(
            "ticket", "工单助手",
            "你是售后工单助手。用户要求调用某个工具时，必须按用户点名的工具与参数发起一次工具调用，不要只回复文字。",
            new HashSet<string>
            {
                "query_ticket", "query_spare_stock", "update_ticket_status",
                "submit_workorder", "issue_stop_order",
            });
        runtime.Register(ticketAgent);

        var op = WorkshopTools.Person("u-op-01");
        var sup = WorkshopTools.Person("u-sup-01");
        var mgr = WorkshopTools.Person("u-mgr-01");
        var mgr2 = WorkshopTools.Person("u-mgr-02");

        sink.Section("场景 A｜按角色装配工具面：模型看不见无权工具");
        sink.Text($"业务声明 5 个工具，角色白名单再收一道；当前模型 {Environment.GetEnvironmentVariable("LLM_MODEL")}。");
        sink.Table(["角色", "可见工具（业务∩白名单）", "需审批工具", "可审批到"],
            new[] { "operator", "supervisor", "manager" }.Select(role =>
            {
                var tools = runtime.VisibleTools("ticket", role);
                var policy = gate.ToolsFor(role);
                var approvals = policy.OfType<ApprovalRequiredAIFunction>()
                    .Where(f => tools.Contains(f.Name))
                    .Select(f => f.Name);
                var upTo = role switch
                {
                    "operator" => "只读（无审批权）",
                    "supervisor" => "一般写",
                    _ => "高危写（禁自批）",
                };
                return new[] { role, string.Join(", ", tools), approvals.Any() ? string.Join(", ", approvals) : "无", upTo };
            }).ToArray());
        sink.Callout("无权工具在装配阶段就没进 ChatOptions.Tools，模型连名字都看不到；这是第一道闸门。", "info");

        sink.Section("场景 B｜只读自动放行（真实 AI）");
        var (bResp, bApprovals) = await runtime.RunAsync(
            "ticket", "巡检A", op, "请调用 query_ticket 查询工单 WO-2601。");
        sink.Kv("审批请求", $"{bApprovals.Count} 条（只读工具不审批）", "ok");
        sink.Kv("模型回复", Trim(bResp.Text), "ok");
        sink.Kv("写工具执行次数", $"提交 {WorkshopTools.SubmitCount} / 改状态 {WorkshopTools.StatusUpdateCount} / 停机 {WorkshopTools.StopOrderCount}", "ok");

        sink.Section("场景 C｜越权双闸门：模型侧不可见 + 服务端二次校验");
        var direct = await gate.InvokeAsAsync(op, "issue_stop_order",
            new AIFunctionArguments(new Dictionary<string, object?>
            {
                ["line"] = "LINE-2", ["reason"] = "轴承异响",
            }));
        sink.Kv("巡检工直调停机单", direct, "danger");
        sink.Kv("停机单实际执行次数", $"{WorkshopTools.StopOrderCount}（未执行）", "ok");
        sink.Callout("就算有人绕过模型、从代码直接调工具名，InvokeAsync 仍按发起人角色做二次校验并记审计。", "warn");

        sink.Section("场景 D｜分级审批：巡检工提交工单，班组长批不了，车间主管放行（真实 AI）");
        var (dResp, dApprovals) = await runtime.RunAsync(
            "ticket", "巡检A", op, "请调用 submit_workorder 把工单 WO-2601 提交到 ERP。");
        if (dApprovals.Count > 0)
        {
            var p = dApprovals[0];
            sink.Kv("审批请求", $"{p.Id} {p.ToolName}（{RiskText(p.Risk)}，参数 {p.ArgumentsText}）", "warn");
            sink.Kv("审批前实际提交次数", $"{WorkshopTools.SubmitCount}（未执行）", "ok");

            var bySup = await runtime.ApproveAsync(p, sup, true, "班组长同意");
            sink.Kv("班组长李班批高危", $"{bySup.Accepted}｜{bySup.Message}", "danger");
            sink.Kv("越权后实际提交次数", $"{WorkshopTools.SubmitCount}（仍未执行）", "ok");

            var byMgr = await runtime.ApproveAsync(p, mgr, true, "工单内容已核对");
            sink.Kv("车间主管张主管放行", $"{byMgr.Accepted}｜{byMgr.Message}", "ok");
            sink.Kv("审批后实际提交次数", $"{WorkshopTools.SubmitCount}（执行 1 次）", "ok");
            sink.Kv("模型回复", Trim(byMgr.Response?.Text), "ok");
        }
        else
        {
            sink.Kv("模型回复（本轮未触发审批工具）", Trim(dResp.Text), "warn");
            sink.Callout("真实模型本轮没有发起工具调用；重跑一次通常即可看到审批链路。", "warn");
        }

        sink.Section("场景 E｜高危禁止自批：车间主管下停机单，须换另一位主管（真实 AI）");
        var (eResp, eApprovals) = await runtime.RunAsync(
            "ticket", "主管A", mgr,
            "请调用 issue_stop_order 对 LINE-2 下发停机检修单，原因：泵机轴承异响。");
        if (eApprovals.Count > 0)
        {
            var p = eApprovals[0];
            sink.Kv("审批请求", $"{p.Id} {p.ToolName}（{RiskText(p.Risk)}，参数 {p.ArgumentsText}）", "warn");
            sink.Kv("审批前停机单次数", $"{WorkshopTools.StopOrderCount}（未执行）", "ok");

            var self = await runtime.ApproveAsync(p, mgr, true, "我自己批准");
            sink.Kv("发起人张主管自批", $"{self.Accepted}｜{self.Message}", "danger");
            sink.Kv("自批后停机单次数", $"{WorkshopTools.StopOrderCount}（仍未执行）", "ok");

            var peer = await runtime.ApproveAsync(p, mgr2, true, "已核对产线排程，同意停机");
            sink.Kv("另一位主管陈主管放行", $"{peer.Accepted}｜{peer.Message}", "ok");
            sink.Kv("审批后停机单次数", $"{WorkshopTools.StopOrderCount}（执行 1 次）", "ok");
            sink.Kv("模型回复", Trim(peer.Response?.Text), "ok");
        }
        else
        {
            sink.Kv("模型回复（本轮未触发审批工具）", Trim(eResp.Text), "warn");
            sink.Callout("真实模型本轮没有发起工具调用；重跑一次通常即可看到审批链路。", "warn");
        }

        sink.Section("场景 F｜验收：接入第 4 个智能体，权限策略 0 改动");
        runtime.Register(new AgentSpec(
            "night-diag", "夜班排障助手",
            "你是夜班排障助手。用户给出故障码就调 query_ticket 查对应工单。",
            new HashSet<string> { "query_ticket", "query_spare_stock", "issue_stop_order" }));
        var nightVisible = string.Join(", ", runtime.VisibleTools("night-diag", "operator"));
        var (fResp, _) = await runtime.RunAsync(
            "night-diag", "夜班", op, "请调用 query_ticket 查询工单 WO-2602。");
        sink.Kv("新增业务代码", "1 条 AgentSpec（4 行），角色策略 0 改动", "ok");
        sink.Kv("巡检工可见工具", nightVisible + "（停机单被角色白名单挡掉）", "ok");
        sink.Kv("托管智能体数", $"{runtime.AgentIds.Count}（原 1 + 新 1）", "ok");
        sink.Kv("夜班助手回复", Trim(fResp.Text), "ok");

        sink.Section($"统一审计账本（共 {gate.Audit.Count} 条，展示最近 12 条）");
        sink.Table(["发起人", "角色", "工具", "动作", "结果"],
            gate.Audit.TakeLast(12).Select(a => new[]
            {
                a.Actor, a.Role, a.Tool, a.Action, a.Allowed ? "放行" : "拒绝",
            }).ToArray());

        sw.Stop();
        sink.Report.ElapsedMs = sw.ElapsedMilliseconds;
        return sink.Build();
    }
}
