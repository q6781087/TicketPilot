using System.ClientModel;
using CallTrace;
using Microsoft.Agents.AI;
using Microsoft.Extensions.AI;
using OpenAI;

Console.OutputEncoding = System.Text.Encoding.UTF8;

var ticketId = args.FirstOrDefault(a => !a.StartsWith("--")) ?? "WO-2601";
var useRealModel = args.Contains("--real");
var promptVersion = "workorder-summary-v3";
var model = useRealModel
    ? Require("LLM_MODEL")
    : "mock-model";

IChatClient inner = useRealModel
    ? new OpenAIClient(
        new ApiKeyCredential(Require("LLM_API_KEY")),
        new OpenAIClientOptions { Endpoint = new Uri(Require("LLM_BASE_URL")) })
        .GetChatClient(model)
        .AsIChatClient()
    : new MockChatClient();

var logPath = Path.Combine(Directory.GetCurrentDirectory(), "App_Data", "model-calls.jsonl");
var writer = new TraceWriter(logPath);
IChatClient observed = new ObservingChatClient(
    inner, writer, ticketId, promptVersion, model);

AIAgent agent = observed.AsAIAgent(new ChatClientAgentOptions
{
    Name = "WorkOrderSummaryAgent",
    ChatOptions = new ChatOptions
    {
        Instructions = "根据维修记录生成一段不超过 80 字的中文摘要，只写事实。",
        Tools = [AIFunctionFactory.Create((Func<string, string>)LookupPressure, "lookup_pressure")]
    }
});

Console.WriteLine($"工单：{ticketId}");
Console.WriteLine($"模型：{model}");
await RunAsync("工单 WO-2601：压力上不去，已换滤芯。生成摘要。");
await RunAsync("工单 WO-2601：模拟失败，不要记录完整密钥。");

Console.WriteLine($"--- 调用记录：{logPath} ---");
foreach (var line in File.ReadLines(logPath).TakeLast(2)) Console.WriteLine(line);

async Task RunAsync(string input)
{
    try
    {
        var response = await agent.RunAsync(input);
        Console.WriteLine($"回答：{response.Text}");
    }
    catch (Exception ex)
    {
        Console.WriteLine($"调用失败：{ex.GetType().Name}（日志里只留脱敏信息）");
    }
}

static string Require(string name) =>
    Environment.GetEnvironmentVariable(name)
    ?? throw new InvalidOperationException($"未设置环境变量 {name}");

static string LookupPressure(string assetId) =>
    $"{assetId} 的当前压力记录需要从现场仪表人工确认。";
