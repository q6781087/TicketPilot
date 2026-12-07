using System.ClientModel;
using Microsoft.Agents.AI;
using Microsoft.Extensions.AI;
using ModelContextProtocol.Client;
using OpenAI;

// 三个变量都从环境变量读；少一个，第一时间报错
static string Require(string name) =>
    Environment.GetEnvironmentVariable(name)
    ?? throw new InvalidOperationException($"未设置环境变量 {name}");

IChatClient chatClient = new OpenAIClient(
    new ApiKeyCredential(Require("LLM_API_KEY")),
    new OpenAIClientOptions { Endpoint = new Uri(Require("LLM_BASE_URL")) })
    .GetChatClient(Require("LLM_MODEL"))
    .AsIChatClient();

// 连接上一节的只读 MCP Server（stdio，自动拉起子进程）
var projectDir = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", ".."));
var serverProject = Path.GetFullPath(Path.Combine(projectDir, "..", "WorkOrderMcp.Server"));

await using var mcpClient = await McpClient.CreateAsync(new StdioClientTransport(new()
{
    Name = "WorkOrderServer",
    Command = "dotnet",
    Arguments = ["run", "--project", serverProject],
}));

// ListToolsAsync 返回的 MCP 工具已是 AIFunction，直接放进 ChatOptions.Tools
var tools = await mcpClient.ListToolsAsync();

AIAgent agent = chatClient.AsAIAgent(new ChatClientAgentOptions
{
    Name = "WorkOrderAgent",
    ChatOptions = new ChatOptions
    {
        Instructions = "你是设备售后助手。查设备先调 SearchEquipment，查工单用拿到的设备编号调 GetWorkOrders。回答简洁，用中文。",
        Tools = [.. tools],
    }
});

var response = await agent.RunAsync("3 号线的空压机最近有哪些工单？");
Console.WriteLine(response.Text);
