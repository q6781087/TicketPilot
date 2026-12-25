#pragma warning disable MAAI001, MEAI001
using System.IO.Pipelines;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;

namespace McpHub;

// 三个「现存只读 MCP Server」的模拟：真实跑 MCP 协议（进程内 Stream 传输），
// 工具是虚构车间数据。第 04 篇的工单 Server 就是其中之一。
// 备件 Server 故意放了一个写工具 ReservePart，用来验证 Hub 的策略能否挡住它。
public static class WorkshopServers
{
    public static McpServerTool[] WorkOrderTools() =>
    [
        McpServerTool.Create(
            (string keyword) =>
            {
                var hits = WorkOrderData.Equipments
                    .Where(kv => kv.Value.Contains(keyword, StringComparison.OrdinalIgnoreCase))
                    .Select(kv => $"{kv.Key}：{kv.Value}");
                return hits.Any() ? string.Join('\n', hits) : $"没有匹配「{keyword}」的设备。";
            },
            new McpServerToolCreateOptions
            {
                Name = "SearchEquipment",
                Description = "按关键字搜索设备档案，返回设备编号、产线和保养状态。",
                ReadOnly = true,
            }),
        McpServerTool.Create(
            (string equipmentId) =>
                WorkOrderData.WorkOrders.TryGetValue(equipmentId, out var orders)
                    ? string.Join('\n', orders)
                    : $"设备 {equipmentId} 暂无工单记录。",
            new McpServerToolCreateOptions
            {
                Name = "GetWorkOrders",
                Description = "按设备编号查询售后工单列表。",
                ReadOnly = true,
            }),
    ];

    public static McpServerTool[] InventoryTools() =>
    [
        McpServerTool.Create(
            (string partNo) =>
                WorkOrderData.Stock.TryGetValue(partNo, out var qty)
                    ? $"{partNo} 当前库存 {qty} 件。"
                    : $"备件 {partNo} 不存在。",
            new McpServerToolCreateOptions
            {
                Name = "GetStock",
                Description = "按备件编号查询库存数量。",
                ReadOnly = true,
            }),
        McpServerTool.Create(
            (string partNo, int count) =>
            {
                if (!WorkOrderData.Stock.ContainsKey(partNo))
                    return $"备件 {partNo} 不存在，未预留。";
                return $"已预留 {partNo} × {count}（仅演示，未真正扣减库存）。";
            },
            new McpServerToolCreateOptions
            {
                Name = "ReservePart",
                Description = "为工单预留备件。写操作，会改动库存。",
                Destructive = true,
                ReadOnly = false,
            }),
    ];

    public static McpServerTool[] EquipmentTools() =>
    [
        McpServerTool.Create(
            (string equipmentId) =>
                WorkOrderData.MaintenanceLog.TryGetValue(equipmentId, out var log)
                    ? log
                    : $"设备 {equipmentId} 暂无保养记录。",
            new McpServerToolCreateOptions
            {
                Name = "GetMaintenanceLog",
                Description = "按设备编号查询保养履历。",
                ReadOnly = true,
            }),
    ];

    // 用一对 Pipe 拼出双向字节流，让 Server 和 Client 在同一进程内跑完整 MCP 协议。
    public static async Task<(McpClient Client, McpServer Server)> StartAsync(
        string serverName, McpServerTool[] tools)
    {
        var c2s = new Pipe();
        var s2c = new Pipe();

        var serverTransport = new StreamServerTransport(
            c2s.Reader.AsStream(), s2c.Writer.AsStream(), serverName);
        var toolCollection = new McpServerPrimitiveCollection<McpServerTool>();
        foreach (var t in tools)
            toolCollection.Add(t);
        var options = new McpServerOptions
        {
            ServerInfo = new Implementation { Name = serverName, Version = "1.0.0" },
            ToolCollection = toolCollection,
        };
        var server = McpServer.Create(serverTransport, options);
        _ = server.RunAsync();

        var clientTransport = new StreamClientTransport(
            c2s.Writer.AsStream(), s2c.Reader.AsStream());
        var client = await McpClient.CreateAsync(clientTransport);
        return (client, server);
    }
}

public static class WorkOrderData
{
    public static readonly Dictionary<string, string> Equipments = new()
    {
        ["EQ-1001"] = "螺杆空压机 | 3号线 | 运行中 | 上次保养 2026-11-05",
        ["EQ-1002"] = "冷冻式干燥机 | 3号线 | 运行中 | 上次保养 2026-10-20",
        ["EQ-2001"] = "卧式注塑机 | 5号线 | 停机检修 | 上次保养 2026-11-18",
    };

    public static readonly Dictionary<string, List<string>> WorkOrders = new()
    {
        ["EQ-1001"] =
        [
            "WO-2601 | 2026-11-25 | 压力上不去，已换滤芯 | 处理中",
            "WO-2588 | 2026-10-12 | 电机温度偏高 | 已关闭",
        ],
        ["EQ-2001"] = ["WO-2599 | 2026-11-18 | 合模机构异响 | 处理中"],
    };

    public static readonly Dictionary<string, int> Stock = new()
    {
        ["PART-FILTER-01"] = 42,
        ["PART-BELT-02"] = 7,
    };

    public static readonly Dictionary<string, string> MaintenanceLog = new()
    {
        ["EQ-1001"] = "2026-11-05 换油滤芯、检查皮带张力；2026-08-12 更换进气阀。",
        ["EQ-2001"] = "2026-11-18 合模机构润滑、紧固地脚螺栓。",
    };
}
