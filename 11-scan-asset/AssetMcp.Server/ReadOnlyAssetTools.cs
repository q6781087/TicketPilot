using System.ComponentModel;
using System.Text.Json;
using System.Text.Encodings.Web;
using ModelContextProtocol.Server;

namespace AssetMcp.Server;

// 所有设备和工单均为虚构数据。这里刻意不提供任何写工具。
[McpServerToolType]
public sealed class ReadOnlyAssetTools
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    private static readonly Dictionary<string, AssetProfile> Assets = new()
    {
        ["TP-1001"] = new("螺杆空压机", "3号线", "老张", "运行中", "2026-11-05"),
        ["TP-1002"] = new("冷冻式干燥机", "3号线", "王工", "运行中", "2026-10-20"),
        ["TP-2001"] = new("卧式注塑机", "5号线", "李工", "停机检修", "2026-11-18")
    };

    private static readonly Dictionary<string, List<WorkOrder>> WorkOrders = new()
    {
        ["TP-1001"] =
        [
            new("WO-2601", "2026-11-25", "压力上不去，已换滤芯", "处理中"),
            new("WO-2588", "2026-10-12", "电机温度偏高", "已关闭")
        ],
        ["TP-2001"] =
        [
            new("WO-2599", "2026-11-18", "合模机构异响", "处理中")
        ]
    };

    [McpServerTool]
    [Description("按设备编号查询设备档案。只接受 TP- 加四位数字的资产编号。")]
    public string GetAssetProfile(
        [Description("资产编号，例如 TP-1001。")] string assetId)
    {
        if (!Assets.TryGetValue(assetId, out var asset))
            return JsonSerializer.Serialize(new { found = false, assetId }, JsonOptions);

        return JsonSerializer.Serialize(new
        {
            found = true,
            assetId,
            asset.name,
            asset.line,
            asset.owner,
            asset.status,
            asset.lastMaintenance
        }, JsonOptions);
    }

    [McpServerTool]
    [Description("按资产编号查询最近五条历史工单，按日期倒序。只读，不创建也不修改工单。")]
    public string GetRecentWorkOrders(
        [Description("资产编号，例如 TP-1001。")] string assetId)
    {
        if (!Assets.ContainsKey(assetId))
            return JsonSerializer.Serialize(new { found = false, assetId }, JsonOptions);

        var orders = WorkOrders.TryGetValue(assetId, out var all) ? all : [];
        return JsonSerializer.Serialize(new
        {
            found = true,
            assetId,
            orders = orders.Take(5)
        }, JsonOptions);
    }

    private sealed record AssetProfile(
        string name, string line, string owner, string status, string lastMaintenance);

    private sealed record WorkOrder(
        string no, string date, string fault, string status);
}
