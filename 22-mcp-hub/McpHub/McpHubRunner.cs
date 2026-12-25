#pragma warning disable MAAI001, MEAI001
using System.ClientModel;
using Microsoft.Extensions.AI;
using OpenAI;
using ScenarioContracts;

namespace McpHub;

/// <summary>场景逻辑：供控制台与统一看板共用同一份产出。</summary>
public static class McpHubRunner
{
    static string Require(string name) =>
        Environment.GetEnvironmentVariable(name)
        ?? throw new InvalidOperationException($"缺少环境变量 {name}，请先设置再运行真实端点");

    static IChatClient Real() => new OpenAIClient(
            new ApiKeyCredential(Require("LLM_API_KEY")),
            new OpenAIClientOptions { Endpoint = new Uri(Require("LLM_BASE_URL")) })
        .GetChatClient(Require("LLM_MODEL"))
        .AsIChatClient();

    public static async Task<ScenarioReport> RunAsync(ReportSink sink, bool useMock = false)
    {
        var sw = System.Diagnostics.Stopwatch.StartNew();
        var (workorderClient, workorderServer) = await WorkshopServers.StartAsync("workorder", WorkshopServers.WorkOrderTools());
        var (inventoryClient, inventoryServer) = await WorkshopServers.StartAsync("inventory", WorkshopServers.InventoryTools());
        var (equipmentClient, equipmentServer) = await WorkshopServers.StartAsync("equipment", WorkshopServers.EquipmentTools());

        try
        {
            var hub = new McpRegistryHub();
            await hub.RegisterAsync("workorder", workorderClient);
            await hub.RegisterAsync("inventory", inventoryClient);
            await hub.RegisterAsync("equipment", equipmentClient);
            hub.DefineRole(new RolePolicy("客服", ["workorder", "equipment"], ReadOnlyOnly: true));
            hub.DefineRole(new RolePolicy("维修主管", ["workorder", "inventory", "equipment"],
                ReadOnlyOnly: true, DeniedTools: ["GetMaintenanceLog"]));

            sink.Section("一、注册进 Hub 的 Server 与工具清单（ListToolsAsync 真实拉取）");
            foreach (var entry in hub.Servers)
            {
                sink.Badge($"[{entry.Name}]", "info");
                foreach (var t in entry.Tools)
                {
                    var ro = t.ProtocolTool.Annotations?.ReadOnlyHint == true ? "只读"
                        : t.ProtocolTool.Annotations?.DestructiveHint == true ? "写/破坏性" : "未标注";
                    sink.Text($"    - {t.Name}（{ro}）：{t.Description}",
                        ro == "写/破坏性" ? "warn" : null);
                }
            }

            sink.Section("二、按角色发现工具（Discover）");
            foreach (var role in new[] { "客服", "维修主管" })
            {
                var tools = hub.Discover(role);
                sink.Kv(role, $"可见 {tools.Count} 个：" + string.Join("、", tools.Select(t => t.Name)));
            }

            sink.Section("三、策略二次校验（绕过模型直调）");
            sink.Text("  " + await hub.InvokeAsync("客服", "workorder.GetWorkOrders",
                new AIFunctionArguments(new Dictionary<string, object?> { ["equipmentId"] = "EQ-1001" })), "ok");
            sink.Text("  " + await hub.InvokeAsync("客服", "inventory.ReservePart",
                new AIFunctionArguments(new Dictionary<string, object?> { ["partNo"] = "PART-FILTER-01", ["count"] = 3 })), "danger");
            sink.Text("  " + await hub.InvokeAsync("维修主管", "equipment.GetMaintenanceLog",
                new AIFunctionArguments(new Dictionary<string, object?> { ["equipmentId"] = "EQ-1001" })), "danger");

            if (!useMock)
            {
                sink.Section("四、真实 AI 端到端（工具由 Hub 按角色发现，调用走策略闸门）");
                var chat = new FunctionInvokingChatClient(Real());
                try
                {
                    async Task Ask(string role, string question)
                    {
                        sink.Badge($"【{role}】问：{question}", "info");
                        var options = new ChatOptions { Tools = hub.Discover(role) };
                        var answer = await chat.GetResponseAsync([new ChatMessage(ChatRole.User, question)], options);
                        sink.Text($"  答：{answer.Text}");
                    }
                    await Ask("客服", "3号线空压机设备编号是什么？它有哪些售后工单？");
                    await Ask("维修主管", "查一下 PART-FILTER-01 的库存，再帮我预留 3 件");
                }
                finally
                {
                    ((IDisposable)chat).Dispose();
                }
            }
            else
            {
                sink.Callout("mock 对照模式：跳过真实 AI 端到端，仅展示注册/发现/策略校验（省 Key、离线可跑）", "info");
            }

            sink.Section($"五、审计账本（共 {hub.Audit.Count} 条）");
            sink.Table(["结果", "角色", "工具", "原因"],
                hub.Audit.Select(a => new[] { a.Allowed ? "放行" : "拦截", a.Role, a.Tool, a.Reason }).ToArray());

            sw.Stop();
            sink.Report.ElapsedMs = sw.ElapsedMilliseconds;
            return sink.Build();
        }
        finally
        {
            await workorderClient.DisposeAsync();
            await inventoryClient.DisposeAsync();
            await equipmentClient.DisposeAsync();
            await workorderServer.DisposeAsync();
            await inventoryServer.DisposeAsync();
            await equipmentServer.DisposeAsync();
        }
    }
}
