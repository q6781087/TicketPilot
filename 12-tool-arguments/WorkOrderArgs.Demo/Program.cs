using System.ClientModel;
using System.Text.Json;
using Microsoft.Agents.AI;
using Microsoft.Extensions.AI;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;
using OpenAI;

Console.OutputEncoding = System.Text.Encoding.UTF8;

var projectDir = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", ".."));
var serverProject = Path.GetFullPath(Path.Combine(projectDir, "..", "WorkOrderArgs.Server"));

await using var mcpClient = await McpClient.CreateAsync(new StdioClientTransport(new()
{
    Name = "WorkOrderArgsServer",
    Command = "dotnet",
    Arguments = ["run", "--project", serverProject, "-c", "Release"]
}));

var tools = await mcpClient.ListToolsAsync();
var tool = tools.Single(x => x.Name == "search_work_orders");
Console.WriteLine("--- 工具 schema ---");
Console.WriteLine(tool.JsonSchema);

if (args.Contains("--agent"))
{
    await RunAgentAsync(tools);
    return;
}

var cases = new (string Name, Dictionary<string, object?> Args, bool ExpectValid)[]
{
    ("合法枚举", new() { ["line"] = "Line3", ["status"] = "InProgress" }, true),
    ("小写枚举被归一", new() { ["line"] = "line3" }, true),
    ("数字枚举被归一", new() { ["status"] = 1 }, true),
    ("未定义数字枚举", new() { ["status"] = 999 }, false),
    ("中文产线", new() { ["line"] = "3号线" }, false),
    ("不存在的设备类型", new() { ["equipment"] = "Conveyor" }, false),
    ("SQL 注入样式文本", new() { ["status"] = "Open' OR 1=1 --" }, false),
    ("返回条数超上限", new() { ["limit"] = 500 }, false),
    ("返回条数为零", new() { ["limit"] = 0 }, false),
    ("正常文本关键字", new() { ["keyword"] = "异响" }, true),
    ("关键字按文本处理", new() { ["keyword"] = "' OR 1=1 --" }, true)
};

foreach (var item in cases)
{
    var result = await CallAsync(mcpClient, item.Args);
    var passed = result.IsError != item.ExpectValid;
    Console.WriteLine($"{(passed ? "通过" : "失败")}｜{item.Name}");
    Console.WriteLine(Text(result));
}

static async Task<CallToolResult> CallAsync(
    McpClient client, Dictionary<string, object?> args) =>
    await client.CallToolAsync("search_work_orders", args);

static string Text(CallToolResult result) =>
    string.Join('\n', result.Content.OfType<TextContentBlock>().Select(x => x.Text));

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
        Name = "WorkOrderSearchAgent",
        ChatOptions = new ChatOptions
        {
            Instructions = """
                你是售后工单查询助手。产线、设备类型、状态必须使用工具 schema 中的枚举名。
                用户说“3号线”时选择 Line3，不要说工具不支持，也不要自造参数。
                查询结果只用于展示，不声称已诊断设备故障。
                """,
            Tools = [.. functions]
        }
    });

    var response = await agent.RunAsync("帮我查一下 3 号线空压机还没关闭的工单。");
    Console.WriteLine("--- 智能体回答 ---");
    Console.WriteLine(response.Text);
}
