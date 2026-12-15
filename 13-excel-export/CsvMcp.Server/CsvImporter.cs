using System.Text.RegularExpressions;
using Microsoft.VisualBasic.FileIO;

namespace CsvMcp.Server;

public sealed record EquipmentRow(
    string AssetId,
    string Name,
    string Line,
    string Owner,
    DateOnly LastMaintenance,
    string Remark);

public sealed record ImportResult(
    IReadOnlyList<EquipmentRow> Rows,
    IReadOnlyList<string> Errors);

// Excel 导出的 CSV 属于外部数据：先按表头映射，再逐行校验。
// 不猜字段，不吞掉坏行，不让坏数据悄悄进查询工具。
public static partial class CsvImporter
{
    private static readonly Dictionary<string, string> RequiredHeaders = new(StringComparer.Ordinal)
    {
        ["资产编号"] = "asset",
        ["设备名称"] = "name",
        ["所属产线"] = "line",
        ["负责人"] = "owner",
        ["上次保养"] = "maintenance"
    };

    public static ImportResult Load(string path)
    {
        var rows = new List<EquipmentRow>();
        var errors = new List<string>();

        using var parser = new TextFieldParser(path);
        parser.TextFieldType = FieldType.Delimited;
        parser.SetDelimiters(",");
        parser.HasFieldsEnclosedInQuotes = true;
        parser.TrimWhiteSpace = true;

        var header = parser.ReadFields()
            ?? throw new InvalidOperationException("CSV 没有表头。");
        var indexes = new Dictionary<string, int>(StringComparer.Ordinal);
        for (var i = 0; i < header.Length; i++)
            indexes[header[i].Trim()] = i;

        foreach (var required in RequiredHeaders.Keys)
            if (!indexes.ContainsKey(required))
                throw new InvalidOperationException($"CSV 缺少必需列：{required}");

        var remarkIndex = indexes.GetValueOrDefault("备注", -1);
        var lineNo = 1;
        while (!parser.EndOfData)
        {
            lineNo++;
            string[] fields;
            try
            {
                fields = parser.ReadFields() ?? [];
            }
            catch (MalformedLineException ex)
            {
                errors.Add($"第 {lineNo} 行：CSV 格式错误（{ex.Message}）");
                continue;
            }

            if (fields.All(string.IsNullOrWhiteSpace)) continue;
            if (fields.Length <= indexes.Max(x => x.Value))
            {
                errors.Add($"第 {lineNo} 行：字段数不足");
                continue;
            }

            var assetId = fields[indexes["资产编号"]].Trim().ToUpperInvariant();
            if (!AssetId().IsMatch(assetId))
            {
                errors.Add($"第 {lineNo} 行：资产编号格式不合法（{assetId}）");
                continue;
            }

            var dateText = fields[indexes["上次保养"]].Trim();
            if (!DateOnly.TryParseExact(dateText, "yyyy-MM-dd", out var maintenance))
            {
                errors.Add($"第 {lineNo} 行：上次保养日期格式不合法（{dateText}）");
                continue;
            }

            rows.Add(new EquipmentRow(
                assetId,
                fields[indexes["设备名称"]].Trim(),
                fields[indexes["所属产线"]].Trim(),
                fields[indexes["负责人"]].Trim(),
                maintenance,
                remarkIndex >= 0 && remarkIndex < fields.Length ? fields[remarkIndex].Trim() : ""));
        }

        return new ImportResult(rows, errors);
    }

    [GeneratedRegex(@"^TP-\d{4}$", RegexOptions.CultureInvariant)]
    private static partial Regex AssetId();
}
