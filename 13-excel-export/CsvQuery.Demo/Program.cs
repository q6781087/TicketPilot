using System.ClientModel;
using Microsoft.Agents.AI;
using Microsoft.Extensions.AI;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;
using OpenAI;

Console.OutputEncoding = System.Text.Encoding.UTF8;

var projectDir = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", ".."));
var serverProject = Path.GetFullPath(Path.Combine(projectDir, "..", "CsvMcp.Server"));

await using var mcpClient = await McpClient.CreateAsync(new StdioClientTransport(new()
{
    Name = "CsvMcpServer",
    Command = "dotnet",
    Arguments = ["run", "--project", serverProject, "-c", "Release"]
}));

var tools = await mcpClient.ListToolsAsync();
Console.WriteLine("--- 工具 ---");
foreach (var tool in tools) Console.WriteLine($"{tool.Name}：{tool.Description}");

Console.WriteLine("--- 导入报告 ---");
await PrintAsync(mcpClient, "get_import_report", new Dictionary<string, object?>());

Console.WriteLine("--- 查空压机 ---");
await PrintAsync(mcpClient, "search_equipment",
    new Dictionary<string, object?> { ["keyword"] = "空压机" });

Console.WriteLine("--- 查备注里的关键字（引号字段含逗号） ---");
await PrintAsync(mcpClient, "search_equipment",
    new Dictionary<string, object?> { ["keyword"] = "压力上限" });

if (args.Contains("--agent"))
    await RunAgentAsync(tools);

static async Task PrintAsync(
    McpClient client, string tool, Dictionary<string, object?> args)
{
    var result = await client.CallToolAsync(tool, args);
    foreach (var block in result.Content.OfType<TextContentBlock>())
        Console.WriteLine(block.Text);
}

static async Task RunAgentAsync(IList<McpClientTool> functions)
{
    static string Require(string name) =>
        Environment.GetEnvironmentVariable(name)
        ?? throw new InvalidOperationException($"未设置环境变量 {name}");

    IChatClient chatClient = new OpenAIClient(
        new ApiKeyCredential(Require("LLM_API_KEY")),
        new OpenAIClientOptions { Endpoint = new Uri(Require("LLM_BASE_URL")) })
        .GetChatClient(Require("LLM_MODEL"))
        .AsIChatClient();

    AIAgent agent = chatClient.AsAIAgent(new ChatClientAgentOptions
    {
        Name = "CsvEquipmentAgent",
        ChatOptions = new ChatOptions
        {
            Instructions = """
                你是设备档案查询助手。只能根据工具返回的台账数据回答。
                数据来自 Excel 导出文件，可能过时；不要编造保养结果，不要声称已诊断故障。
                回答后提醒用户到现场核对设备铭牌。
                """,
            Tools = [.. functions]
        }
    });

    var response = await agent.RunAsync("查一下空压机的负责人和上次保养日期。");
    Console.WriteLine("--- 智能体回答 ---");
    Console.WriteLine(response.Text);
}
