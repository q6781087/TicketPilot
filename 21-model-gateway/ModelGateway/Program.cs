#pragma warning disable MEAI001
using Microsoft.Extensions.AI;
using ModelGateway;

// 三个模型：主、备、兜底。前两个模拟故障，兜底可用。
var primary = new MockModelClient("主-智谱GLM", fail: true);
var backup = new MockModelClient("备-通义兼容", fail: true);
var fallback = new MockModelClient("兜底-本地小模型", fail: false);

// 一个 IChatClient 对上多个模型：按序故障转移，外层挂限流与计量。
IChatClient gateway = new WorkshopGateClient(
    new OrderedFailoverChatClient([primary, backup, fallback], leaveOpen: false));

static ChatOptions For(string workshop) => new()
{
    AdditionalProperties = new AdditionalPropertiesDictionary { ["workshop"] = workshop }
};

var prompt = new[] { new ChatMessage(ChatRole.User, "查一下 3 号线空压机的最新工单") };

Console.WriteLine("============================================================");
Console.WriteLine(" 场景 A｜主模型挂了，自动切备、再切兜底，业务只调一次");
Console.WriteLine("============================================================");
var r1 = await gateway.GetResponseAsync(prompt, For("一车间"));
Console.WriteLine($"  业务拿到的回复：{r1.Text}");
Console.WriteLine($"  最终应答模型：{r1.ModelId}；各模型调用次数 主={primary.Calls} 备={backup.Calls} 兜底={fallback.Calls}");

Console.WriteLine();
Console.WriteLine("============================================================");
Console.WriteLine(" 场景 B｜所有模型全挂，把最后一次异常抛给业务");
Console.WriteLine("============================================================");
var allFail = new OrderedFailoverChatClient(
    [new MockModelClient("A", fail: true), new MockModelClient("B", fail: true)], leaveOpen: false);
try
{
    await allFail.GetResponseAsync(prompt, For("二车间"));
}
catch (Exception ex)
{
    Console.WriteLine($"  业务捕获：{ex.GetType().Name} - {ex.Message}");
}

Console.WriteLine();
Console.WriteLine("============================================================");
Console.WriteLine(" 场景 C｜按车间限流：一车间每分钟最多 3 次，超了不打到模型");
Console.WriteLine("============================================================");
var ok = new MockModelClient("主-健康", fail: false);
var limited = new WorkshopGateClient(ok) { LimitPerMinute = 3 };
for (int i = 1; i <= 4; i++)
{
    try
    {
        var r = await limited.GetResponseAsync(prompt, For("一车间"));
        Console.WriteLine($"  第 {i} 次：{r.ModelId} 应答");
    }
    catch (Exception ex)
    {
        Console.WriteLine($"  第 {i} 次：{ex.Message}");
    }
}
Console.WriteLine($"  实际打到模型的次数：{ok.Calls}（第 4 次被网关挡下，没进模型）");

Console.WriteLine();
Console.WriteLine("============================================================");
Console.WriteLine(" 场景 D｜按车间计量账本");
Console.WriteLine("============================================================");
var gateway2 = new WorkshopGateClient(
    new OrderedFailoverChatClient([primary, backup, fallback], leaveOpen: false));
await gateway2.GetResponseAsync(prompt, For("一车间"));
await gateway2.GetResponseAsync(prompt, For("二车间"));
await gateway2.GetResponseAsync(prompt, For("二车间"));
foreach (var (shop, s) in gateway2.Stats)
    Console.WriteLine($"  {shop}：请求 {s.Requests} 失败 {s.Failures} token {s.Tokens} 耗时 {s.TotalMs}ms");
