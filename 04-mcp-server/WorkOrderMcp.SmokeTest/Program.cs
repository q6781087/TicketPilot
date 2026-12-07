using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;

// 冒烟测试：不接模型，直接验证 MCP 链路。
// 启动 Server 子进程 → 列出工具 → 手工调用一次。通了再挂给智能体。

var projectDir = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", ".."));
var serverProject = Path.GetFullPath(Path.Combine(projectDir, "..", "WorkOrderMcp.Server"));

await using var mcpClient = await McpClient.CreateAsync(new StdioClientTransport(new()
{
    Name = "WorkOrderServer",
    Command = "dotnet",
    Arguments = ["run", "--project", serverProject],
}));

Console.WriteLine("--- 服务端暴露的工具 ---");
var tools = await mcpClient.ListToolsAsync();
foreach (var tool in tools)
    Console.WriteLine($"{tool.Name}：{tool.Description}");

Console.WriteLine("--- 手工调用 search_equipment ---");
var result = await mcpClient.CallToolAsync(
    "search_equipment",
    new Dictionary<string, object?> { ["keyword"] = "空压机" });

foreach (var block in result.Content.OfType<TextContentBlock>())
    Console.WriteLine(block.Text);

Console.WriteLine("--- 手工调用 get_work_orders ---");
var orders = await mcpClient.CallToolAsync(
    "get_work_orders",
    new Dictionary<string, object?> { ["equipmentId"] = "EQ-1001" });

foreach (var block in orders.Content.OfType<TextContentBlock>())
    Console.WriteLine(block.Text);
