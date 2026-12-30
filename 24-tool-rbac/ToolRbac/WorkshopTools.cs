using Microsoft.Extensions.AI;

namespace ToolRbac;

/// <summary>虚构的车间工具与角色策略。示例数据全是编的，读者拿到仓库能直接跑。</summary>
public static class WorkshopTools
{
    public static int SubmitCount;
    public static int StatusUpdateCount;
    public static int StopOrderCount;

    public static void ResetCounters()
    {
        SubmitCount = 0;
        StatusUpdateCount = 0;
        StopOrderCount = 0;
    }

    public static void RegisterAll(ToolRbacGate gate)
    {
        gate.Register(new ToolSpec(
            "query_ticket",
            "按工单号查询工单摘要（只读）。",
            ToolRisk.Read,
            "\"ticketId\": { \"type\": \"string\", \"description\": \"工单号，如 WO-2601\" }",
            new HashSet<string> { "ticketId" },
            (args, _) => Task.FromResult(
                "工单 " + Arg(args, "ticketId") + "：泵机异响，优先级 P2，状态待确认，归属一组。")));

        gate.Register(new ToolSpec(
            "query_spare_stock",
            "按备件编码查询库存（只读）。",
            ToolRisk.Read,
            "\"partCode\": { \"type\": \"string\", \"description\": \"备件编码，如 BRG-6205\" }",
            new HashSet<string> { "partCode" },
            (args, _) => Task.FromResult(
                "备件 " + Arg(args, "partCode") + "：库存 12 件，仓位 A-03。")));

        gate.Register(new ToolSpec(
            "update_ticket_status",
            "修改工单状态，会写入业务库。",
            ToolRisk.Write,
            "\"ticketId\": { \"type\": \"string\", \"description\": \"工单号\" }, " +
            "\"status\": { \"type\": \"string\", \"description\": \"目标状态，如 处理中 / 已关闭\" }",
            new HashSet<string> { "ticketId", "status" },
            (args, _) =>
            {
                StatusUpdateCount++;
                return Task.FromResult(
                    "工单 " + Arg(args, "ticketId") + " 状态已改为 " + Arg(args, "status") + "。");
            }));

        gate.Register(new ToolSpec(
            "submit_workorder",
            "把工单提交到 ERP，不可逆写入生产库。",
            ToolRisk.Sensitive,
            "\"ticketId\": { \"type\": \"string\", \"description\": \"工单号\" }",
            new HashSet<string> { "ticketId" },
            (args, _) =>
            {
                SubmitCount++;
                return Task.FromResult("工单 " + Arg(args, "ticketId") + " 已提交 ERP。");
            }));

        gate.Register(new ToolSpec(
            "issue_stop_order",
            "对产线下发停机检修单，会影响生产排程。",
            ToolRisk.Sensitive,
            "\"line\": { \"type\": \"string\", \"description\": \"产线编号，如 LINE-2\" }, " +
            "\"reason\": { \"type\": \"string\", \"description\": \"停机原因\" }",
            new HashSet<string> { "line", "reason" },
            (args, _) =>
            {
                StopOrderCount++;
                return Task.FromResult(
                    "产线 " + Arg(args, "line") + " 停机检修单已下发，原因：" + Arg(args, "reason") + "。");
            }));
    }

    public static void DefineRoles(ToolRbacGate gate)
    {
        // 巡检工：只读 + 提交工单（提交须车间主管审批，自己无审批权）
        gate.DefineRole(new RoleSpec(
            "operator",
            new HashSet<string> { "query_ticket", "query_spare_stock", "submit_workorder" },
            ApprovalAbove: ToolRisk.Sensitive,
            CanApproveUpTo: ToolRisk.Read));

        // 班组长：多一个改状态（写操作须班组长及以上审批），可审批到 Write 级
        gate.DefineRole(new RoleSpec(
            "supervisor",
            new HashSet<string> { "query_ticket", "query_spare_stock", "update_ticket_status", "submit_workorder" },
            ApprovalAbove: ToolRisk.Write,
            CanApproveUpTo: ToolRisk.Write));

        // 车间主管：全工具可见，可审批到 Sensitive 级，但高危工具禁止自批
        gate.DefineRole(new RoleSpec(
            "manager",
            new HashSet<string>
            {
                "query_ticket", "query_spare_stock", "update_ticket_status",
                "submit_workorder", "issue_stop_order",
            },
            ApprovalAbove: ToolRisk.Write,
            CanApproveUpTo: ToolRisk.Sensitive));
    }

    public static IReadOnlyList<Actor> People =>
    [
        new("u-op-01", "operator", "巡检工·老王"),
        new("u-sup-01", "supervisor", "班组长·李班"),
        new("u-mgr-01", "manager", "车间主管·张主管"),
        new("u-mgr-02", "manager", "车间主管·陈主管"),
    ];

    public static Actor Person(string userId) => People.First(p => p.UserId == userId);

    private static string Arg(AIFunctionArguments args, string key) =>
        args.TryGetValue(key, out var v) && v is not null ? v.ToString() ?? "" : "(空)";
}
