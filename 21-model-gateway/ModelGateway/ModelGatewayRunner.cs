#pragma warning disable MEAI001
using System.ClientModel;
using Microsoft.Extensions.AI;
using OpenAI;
using ScenarioContracts;

namespace ModelGateway;

/// <summary>场景逻辑：供控制台与统一看板共用同一份产出。</summary>
public static class ModelGatewayRunner
{
    static string Require(string name) =>
        Environment.GetEnvironmentVariable(name)
        ?? throw new InvalidOperationException($"缺少环境变量 {name}，请先设置再运行真实端点");

    static IChatClient Real(string model) => new OpenAIClient(
            new ApiKeyCredential(Require("LLM_API_KEY")),
            new OpenAIClientOptions { Endpoint = new Uri(Require("LLM_BASE_URL")) })
        .GetChatClient(model)
        .AsIChatClient();

    static ChatOptions For(string workshop) => new()
    {
        AdditionalProperties = new AdditionalPropertiesDictionary { ["workshop"] = workshop }
    };

    static string Trim(string? s) => s is null ? "" : (s.Length > 90 ? s[..90] + "…" : s);

    public static async Task<ScenarioReport> RunAsync(ReportSink sink, bool useMock = false)
    {
        var sw = System.Diagnostics.Stopwatch.StartNew();
        string good = useMock ? "mock-good" : Require("LLM_MODEL");
        const string bad = "glm-nonexistent-for-failover-test";

        var primary = new CountingChatClient(useMock ? new MockModelClient("主-智谱GLM", fail: true) : Real(bad));
        var backup = new CountingChatClient(useMock ? new MockModelClient("备-备用端点", fail: true) : Real(bad));
        var fallback = new CountingChatClient(useMock ? new MockModelClient("兜底-可用模型") : Real(good));

        var gate = new WorkshopGateClient(
            new OrderedFailoverChatClient([primary, backup, fallback], leaveOpen: false));
        IChatClient gateway = gate;
        var prompt = new[] { new ChatMessage(ChatRole.User, "用一句话说明空压机排气温度过高的常见原因") };

        sink.Section($"场景 A｜主模型挂了，自动切备、再切兜底，业务只调一次（{(useMock ? "mock" : "真实 AI")}）");
        var r1 = await gateway.GetResponseAsync(prompt, For("一车间"));
        sink.Kv("业务拿到的回复", Trim(r1.Text));
        sink.Kv("最终应答模型", $"{r1.ModelId}；token：{r1.Usage?.TotalTokenCount}", "ok");
        sink.Kv("各模型调用次数", $"主={primary.Calls} 备={backup.Calls} 兜底={fallback.Calls}", "ok");

        sink.Section("场景 B｜所有模型全挂，把最后一次异常抛给业务");
        var allFail = new OrderedFailoverChatClient(
            useMock ? [new MockModelClient("A", fail: true), new MockModelClient("B", fail: true)]
                    : [Real(bad), Real(bad)], leaveOpen: false);
        try
        {
            await allFail.GetResponseAsync(prompt, For("二车间"));
        }
        catch (Exception ex)
        {
            sink.Kv("业务捕获", $"{ex.GetType().Name} - {Trim(ex.Message)}", "danger");
        }

        sink.Section("场景 C｜按车间限流：一车间每分钟最多 2 次，超了不打到模型");
        var ok = new CountingChatClient(useMock ? new MockModelClient("主-健康") : Real(good));
        var limited = new WorkshopGateClient(ok) { LimitPerMinute = 2 };
        for (int i = 1; i <= 3; i++)
        {
            try
            {
                var r = await limited.GetResponseAsync(prompt, For("一车间"));
                sink.Text($"  第 {i} 次：{r.ModelId} 应答，token {r.Usage?.TotalTokenCount}", "ok");
            }
            catch (Exception ex)
            {
                sink.Text($"  第 {i} 次：{ex.Message}", "warn");
            }
        }
        sink.Kv("实际打到模型的次数", $"{ok.Calls}（第 3 次被网关挡下，没进模型）", "ok");

        sink.Section($"场景 D｜按车间计量账本（以上{(useMock ? "mock" : "真实")}调用的累计）");
        sink.Table(["车间", "请求", "失败", "token", "耗时 ms"],
            gate.Stats.Select(kv => new[] { kv.Key, kv.Value.Requests.ToString(), kv.Value.Failures.ToString(),
                kv.Value.Tokens.ToString(), kv.Value.TotalMs.ToString() }).ToArray());

        sw.Stop();
        sink.Report.ElapsedMs = sw.ElapsedMilliseconds;
        return sink.Build();
    }
}
