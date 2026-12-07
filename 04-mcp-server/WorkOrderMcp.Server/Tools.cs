using System.ComponentModel;
using ModelContextProtocol.Server;

namespace WorkOrderMcp.Server;

// 只读工具：第一个版本只做查询。写操作要等人工确认机制就位后再加。
// 数据是虚构示例。真实项目里把字典换成对业务库的只读查询即可。
[McpServerToolType]
public sealed class ReadOnlyTools
{
    private static readonly Dictionary<string, string> Equipments = new()
    {
        ["EQ-1001"] = "螺杆空压机 | 3号线 | 运行中 | 上次保养 2026-11-05",
        ["EQ-1002"] = "冷冻式干燥机 | 3号线 | 运行中 | 上次保养 2026-10-20",
        ["EQ-2001"] = "卧式注塑机 | 5号线 | 停机检修 | 上次保养 2026-11-18",
    };

    private static readonly Dictionary<string, List<string>> WorkOrders = new()
    {
        ["EQ-1001"] =
        [
            "WO-2601 | 2026-11-25 | 压力上不去，已换滤芯 | 处理中",
            "WO-2588 | 2026-10-12 | 电机温度偏高 | 已关闭",
        ],
        ["EQ-2001"] =
        [
            "WO-2599 | 2026-11-18 | 合模机构异响 | 处理中",
        ],
    };

    [McpServerTool]
    [Description("按关键字搜索设备档案，返回设备编号、名称、所在产线和保养状态。")]
    public static string SearchEquipment(
        [Description("设备名称或产线关键字，例如：空压机、3号线")] string keyword)
    {
        var hits = Equipments
            .Where(kv => kv.Value.Contains(keyword, StringComparison.OrdinalIgnoreCase))
            .Select(kv => $"{kv.Key}：{kv.Value}")
            .ToList();

        return hits.Count == 0
            ? $"没有找到匹配「{keyword}」的设备。"
            : string.Join('\n', hits);
    }

    [McpServerTool]
    [Description("按设备编号查询该设备的售后工单列表，包含工单号、日期、故障现象和状态。")]
    public static string GetWorkOrders(
        [Description("设备编号，例如：EQ-1001。先调用 SearchEquipment 拿到编号再查。")] string equipmentId)
    {
        if (!Equipments.ContainsKey(equipmentId))
            return $"设备编号 {equipmentId} 不存在。请先调用 SearchEquipment 确认编号。";

        if (!WorkOrders.TryGetValue(equipmentId, out var orders))
            return $"设备 {equipmentId} 暂无工单记录。";

        return string.Join('\n', orders);
    }
}
