// 虚构示例：Excel 规范里写的是中文业务名，Oracle 表里是英文列名。
// 映射表是唯一事实来源。规范名进，真实列名出；查不到就报错，绝不猜。

var specToColumn = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
{
    ["设备编号"] = "EQUIPMENT_NO",
    ["设备名称"] = "EQUIPMENT_NAME",
    ["故障现象"] = "FAULT_DESC",
    ["所属产线"] = "LINE_ID",
    ["报修日期"] = "REPORT_DATE",
};

// 规范名 → 真实列名。查不到直接抛，不静默返回原字符串。
static string Resolve(Dictionary<string, string> map, string specName) =>
    map.TryGetValue(specName, out var column)
        ? column
        : throw new InvalidOperationException(
            $"Excel 规范里没有「{specName}」这个字段，拒绝生成 SQL。请核对规范文档。");

Console.WriteLine("--- 按 Excel 规范名解析真实列名 ---");
foreach (var name in new[] { "设备编号", "故障现象", "所属产线" })
    Console.WriteLine($"{name}  →  {Resolve(specToColumn, name)}");

Console.WriteLine("--- 报告一个规范里没有的字段 ---");
try
{
    Resolve(specToColumn, "负责人电话");
}
catch (InvalidOperationException ex)
{
    Console.WriteLine(ex.Message);
}

// 只让映射表里存在的字段进入查询，模型或用户给的名字一律先过这一关。
Console.WriteLine("--- 拼一条只读 SQL（字段来自映射表，不来自用户输入） ---");
var wanted = new[] { "设备编号", "故障现象", "报修日期" };
var columns = string.Join(", ", wanted.Select(n => Resolve(specToColumn, n)));
var sql = $"SELECT {columns} FROM EQUIPMENT_REPAIR WHERE ROWNUM <= 20";
Console.WriteLine(sql);
