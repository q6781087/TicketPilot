using System.ComponentModel;
using System.Text.Encodings.Web;
using System.Text.Json;
using ModelContextProtocol.Server;

namespace CsvMcp.Server;

[McpServerToolType]
public sealed class EquipmentTools
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    private readonly ImportResult _import;

    public EquipmentTools(ImportResult import)
    {
        _import = import;
    }

    [McpServerTool]
    [Description("按关键字查询设备台账，匹配资产编号、名称、产线、负责人和备注。只读。")]
    public string SearchEquipment(
        [Description("设备名称、产线或备注关键字，例如：空压机、3号线。")] string keyword,
        [Description("最多返回几条，1 到 20，默认 10。")] int limit = 10)
    {
        if (string.IsNullOrWhiteSpace(keyword))
            throw new InvalidOperationException("keyword_required");
        if (limit is < 1 or > 20)
            throw new InvalidOperationException("limit_out_of_range: allowed 1..20");

        var text = keyword.Trim();
        var hits = _import.Rows
            .Where(x => x.AssetId.Contains(text, StringComparison.OrdinalIgnoreCase)
                     || x.Name.Contains(text, StringComparison.OrdinalIgnoreCase)
                     || x.Line.Contains(text, StringComparison.OrdinalIgnoreCase)
                     || x.Owner.Contains(text, StringComparison.OrdinalIgnoreCase)
                     || x.Remark.Contains(text, StringComparison.OrdinalIgnoreCase))
            .Take(limit)
            .Select(x => new
            {
                x.AssetId,
                x.Name,
                x.Line,
                x.Owner,
                lastMaintenance = x.LastMaintenance.ToString("yyyy-MM-dd"),
                x.Remark
            });

        return JsonSerializer.Serialize(new { count = hits.Count(), items = hits }, JsonOptions);
    }

    [McpServerTool]
    [Description("查看本次台账导入了多少条有效数据，以及跳过了哪些坏行。")]
    public string GetImportReport() => JsonSerializer.Serialize(new
    {
        validRows = _import.Rows.Count,
        skippedRows = _import.Errors.Count,
        errors = _import.Errors
    }, JsonOptions);
}
