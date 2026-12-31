using ScenarioContracts;

namespace WorkshopDashboard.Web;

public sealed record ScenarioInfo(
    string Episode,
    string Title,
    string Subtitle,
    string Tag,
    bool SupportsMock,
    Func<ReportSink, bool, Task<ScenarioReport>> Run);

/// <summary>第二季统一看板的场景目录：新增一篇只加一行。</summary>
public static class ScenarioCatalog
{
    public static IReadOnlyList<ScenarioInfo> All { get; } =
    [
        new("20", "一个智能体不需要底座，三个就需要", "薄底座边界：三智能体只写业务、改规则一处生效",
            "本地逻辑", false, (sink, _) => ThinBase.ThinBaseRunner.RunAsync(sink)),
        new("21", "一个 IChatClient，对上多个模型", "主备兜底故障转移 + 按车间限流与计量",
            "真实 AI", true, (sink, mock) => ModelGateway.ModelGatewayRunner.RunAsync(sink, mock)),
        new("22", "MCP 注册中心：把只读 Server 变成 MCP Hub", "注册/按角色发现/策略二次校验/审计",
            "真实 AI", true, (sink, mock) => McpHub.McpHubRunner.RunAsync(sink, mock)),
        new("23", "运行时：一个宿主托管多个智能体", "会话/待办/压缩/审批统一走 Harness 中间件",
            "真实 AI", true, (sink, mock) => AgentRuntime.AgentRuntimeRunner.RunAsync(sink, mock)),
        new("24", "工具级权限与审批", "按人分权限 / 风险分级 / 分级审批 / 禁止自批 / 审计账本",
            "真实 AI", false, (sink, _) => ToolRbac.ToolRbacRunner.RunAsync(sink)),
        new("25", "成本账单：把调用审计升级成按租户出账", "token 计量 / 按模型计价 / 按租户汇总 / 预算告警 / 账本持久化",
            "真实 AI", false, (sink, _) => CostLedger.CostLedgerRunner.RunAsync(sink)),
    ];

    /// <summary>只暴露模型名，不接触 Key 值。</summary>
    public static bool RealAiReady =>
        !string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("LLM_API_KEY")) &&
        !string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("LLM_BASE_URL")) &&
        !string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("LLM_MODEL"));

    public static string? ModelName => Environment.GetEnvironmentVariable("LLM_MODEL");
}
