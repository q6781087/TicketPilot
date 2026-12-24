namespace ThinBase;

/// <summary>
/// 三个业务智能体。每个只声明「我叫什么、有哪些工具、工具怎么干活」，
/// 不碰注册表、审批、追踪、草稿——那些是底座的事。
/// </summary>
public static class BusinessAgents
{
    public static AgentDefinition AfterSales() => new()
    {
        Name = "售后工单",
        Tools = [
            new ToolSpec("query_workorder", false, c => $"查到工单 WO-{c.Amount:0}，状态：维修中"),
            new ToolSpec("submit_workorder", true,  c => $"提交工单草稿，预计费用 ¥{c.Amount:0}"),
        ]
    };

    public static AgentDefinition Inspection() => new()
    {
        Name = "设备巡检",
        Tools = [
            new ToolSpec("query_checkpoint", false, c => $"巡检点 {c.Amount:0} 上次正常"),
            new ToolSpec("submit_inspection", true,  c => $"提交巡检记录草稿，涉及金额 ¥{c.Amount:0}"),
        ]
    };

    public static AgentDefinition SparePart() => new()
    {
        Name = "备件申领",
        Tools = [
            new ToolSpec("query_stock", false, c => $"库存可用 {c.Amount:0} 件"),
            new ToolSpec("submit_request", true,  c => $"提交备件申领草稿，金额 ¥{c.Amount:0}"),
        ]
    };

    // 接入第 4 个智能体时，业务代码只加这一段，底座一行不改
    public static AgentDefinition ToolBorrow() => new()
    {
        Name = "工具借还",
        Tools = [
            new ToolSpec("query_tool", false, c => $"工具 {c.Amount:0} 在库"),
            new ToolSpec("submit_borrow", true,  c => $"提交借还草稿，押金 ¥{c.Amount:0}"),
        ]
    };
}
