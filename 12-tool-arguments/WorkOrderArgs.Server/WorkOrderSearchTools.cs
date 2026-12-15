using System.ComponentModel;
using System.Text.Encodings.Web;
using System.Text.Json;
using ModelContextProtocol.Server;

namespace WorkOrderArgs.Server;

// 可选项使用枚举，不接收“三号线”“3 号线”等自由文本。
public enum LineCode { Line3, Line5 }
public enum EquipmentKind { AirCompressor, InjectionMoldingMachine }
public enum OrderStatus { Open, InProgress, Closed }

[McpServerToolType]
public sealed class WorkOrderSearchTools
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    private static readonly WorkOrder[] Orders =
    [
        new("WO-2601", LineCode.Line3, EquipmentKind.AirCompressor,
            "压力上不去，已换滤芯", OrderStatus.InProgress),
        new("WO-2588", LineCode.Line3, EquipmentKind.AirCompressor,
            "电机温度偏高", OrderStatus.Closed),
        new("WO-2599", LineCode.Line5, EquipmentKind.InjectionMoldingMachine,
            "合模机构异响", OrderStatus.Open)
    ];

    [McpServerTool]
    [Description("查询售后工单。产线、设备类型、状态只能传工具 schema 中的枚举名；省略表示不限。")]
    public string SearchWorkOrders(
        [Description("产线枚举：Line3 或 Line5。")] LineCode? line = null,
        [Description("设备类型枚举：AirCompressor 或 InjectionMoldingMachine。")] EquipmentKind? equipment = null,
        [Description("工单状态枚举：Open、InProgress 或 Closed。")] OrderStatus? status = null,
        [Description("故障文本关键字，只用于过滤，不作为命令执行。")] string? keyword = null,
        [Description("返回条数，1 到 50，默认 20。")] int limit = 20)
    {
        // 枚举反序列化通常已做检查；这里再防一次，防止以后重构绕过 MCP 层。
        if (line is { } l && !Enum.IsDefined(l)) Invalid("line", l.ToString(), Enum.GetNames<LineCode>());
        if (equipment is { } e && !Enum.IsDefined(e)) Invalid("equipment", e.ToString(), Enum.GetNames<EquipmentKind>());
        if (status is { } s && !Enum.IsDefined(s)) Invalid("status", s.ToString(), Enum.GetNames<OrderStatus>());
        if (limit is < 1 or > 50)
            throw new InvalidOperationException("limit_out_of_range: allowed 1..50");

        var query = Orders.AsQueryable();
        if (line is not null) query = query.Where(x => x.line == line);
        if (equipment is not null) query = query.Where(x => x.equipment == equipment);
        if (status is not null) query = query.Where(x => x.status == status);
        if (!string.IsNullOrWhiteSpace(keyword))
            query = query.Where(x => x.fault.Contains(keyword.Trim(), StringComparison.OrdinalIgnoreCase));

        return JsonSerializer.Serialize(new
        {
            count = query.Count(),
            orders = query.Take(limit).Select(x => new
            {
                x.no, line = x.line.ToString(), equipment = x.equipment.ToString(), x.fault, status = x.status.ToString()
            })
        }, JsonOptions);
    }

    private static void Invalid(string field, string value, string[] allowed) =>
        throw new InvalidOperationException(JsonSerializer.Serialize(
            new { error = "invalid_enum", field, value, allowed }, JsonOptions));

    private sealed record WorkOrder(
        string no, LineCode line, EquipmentKind equipment, string fault, OrderStatus status);
}
