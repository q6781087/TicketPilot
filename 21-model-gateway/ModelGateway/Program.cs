#pragma warning disable MEAI001
using System.ClientModel;
using Microsoft.Extensions.AI;
using ModelGateway;
using OpenAI;

Console.OutputEncoding = System.Text.Encoding.UTF8;

var useMock = args.Contains("--mock");

static string Require(string name) =>
    Environment.GetEnvironmentVariable(name)
    ?? throw new InvalidOperationException($"缺少环境变量 {name}，请先设置再运行真实端点");

// 真实端点走 OpenAI 兼容接口（Key 只走环境变量）。
// 故障转移用「不存在的模型名」触发真实的 HTTP 400，不是 mock 假异常。
IChatClient Real(string model) => new OpenAIClient(
        new ApiKeyCredential(Require("LLM_API_KEY")),
        new OpenAIClientOptions { Endpoint = new Uri(Require("LLM_BASE_URL")) })
    .GetChatClient(model)
    .AsIChatClient();

string good = useMock ? "mock-good" : Require("LLM_MODEL");
const string bad = "glm-nonexistent-for-failover-test";

var primary = new CountingChatClient(useMock ? new MockModelClient("主-智谱GLM", fail: true) : Real(bad));
var backup = new CountingChatClient(useMock ? new MockModelClient("备-备用端点", fail: true) : Real(bad));
var fallback = new CountingChatClient(useMock ? new MockModelClient("兜底-可用模型") : Real(good));

// 一个 IChatClient 对上多个模型：按序故障转移，外层挂限流与计量。
var gate = new WorkshopGateClient(
    new OrderedFailoverChatClient([primary, backup, fallback], leaveOpen: false));
IChatClient gateway = gate;

static ChatOptions For(string workshop) => new()
{
    AdditionalProperties = new AdditionalPropertiesDictionary { ["workshop"] = workshop }
};

var prompt = new[] { new ChatMessage(ChatRole.User, "用一句话说明空压机排气温度过高的常见原因") };
static string Trim(string? s) => s is null ? "" : (s.Length > 90 ? s[..90] + "…" : s);

Console.WriteLine("============================================================");
Console.WriteLine($" 场景 A｜主模型挂了，自动切备、再切兜底，业务只调一次（{(useMock ? "mock" : "真实 AI")}）");
Console.WriteLine("============================================================");
var r1 = await gateway.GetResponseAsync(prompt, For("一车间"));
Console.WriteLine($"  业务拿到的回复：{Trim(r1.Text)}");
Console.WriteLine($"  最终应答模型：{r1.ModelId}；token：{r1.Usage?.TotalTokenCount}");
Console.WriteLine($"  各模型调用次数 主={primary.Calls} 备={backup.Calls} 兜底={fallback.Calls}");

Console.WriteLine();
Console.WriteLine("============================================================");
Console.WriteLine(" 场景 B｜所有模型全挂，把最后一次异常抛给业务");
Console.WriteLine("============================================================");
var allFail = new OrderedFailoverChatClient(
    useMock ? [new MockModelClient("A", fail: true), new MockModelClient("B", fail: true)]
            : [Real(bad), Real(bad)], leaveOpen: false);
try
{
    await allFail.GetResponseAsync(prompt, For("二车间"));
}
catch (Exception ex)
{
    Console.WriteLine($"  业务捕获：{ex.GetType().Name} - {Trim(ex.Message)}");
}

Console.WriteLine();
Console.WriteLine("============================================================");
Console.WriteLine(" 场景 C｜按车间限流：一车间每分钟最多 2 次，超了不打到模型");
Console.WriteLine("============================================================");
var ok = new CountingChatClient(useMock ? new MockModelClient("主-健康") : Real(good));
var limited = new WorkshopGateClient(ok) { LimitPerMinute = 2 };
for (int i = 1; i <= 3; i++)
{
    try
    {
        var r = await limited.GetResponseAsync(prompt, For("一车间"));
        Console.WriteLine($"  第 {i} 次：{r.ModelId} 应答，token {r.Usage?.TotalTokenCount}");
    }
    catch (Exception ex)
    {
        Console.WriteLine($"  第 {i} 次：{ex.Message}");
    }
}
Console.WriteLine($"  实际打到模型的次数：{ok.Calls}（第 3 次被网关挡下，没进模型）");

Console.WriteLine();
Console.WriteLine("============================================================");
Console.WriteLine($" 场景 D｜按车间计量账本（以上{(useMock ? "mock" : "真实")}调用的累计）");
Console.WriteLine("============================================================");
foreach (var (shop, s) in gate.Stats)
    Console.WriteLine($"  {shop}：请求 {s.Requests} 失败 {s.Failures} token {s.Tokens} 耗时 {s.TotalMs}ms");
