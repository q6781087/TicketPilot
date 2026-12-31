#pragma warning disable MAAI001, MEAI001
using System.ClientModel;
using Microsoft.Extensions.AI;
using OpenAI;
using ScenarioContracts;

namespace CostLedger;

/// <summary>场景逻辑：供控制台与统一看板共用同一份结构化产出，默认接真实 AI 端点。</summary>
public static class CostLedgerRunner
{
    static string Require(string name) =>
        Environment.GetEnvironmentVariable(name)
        ?? throw new InvalidOperationException($"缺少环境变量 {name}，请先设置再运行真实端点");

    static IChatClient Real() => new OpenAIClient(
            new ApiKeyCredential(Require("LLM_API_KEY")),
            new OpenAIClientOptions { Endpoint = new Uri(Require("LLM_BASE_URL")) })
        .GetChatClient(Require("LLM_MODEL"))
        .AsIChatClient();

    static string Money(decimal v) => $"¥{v:F6}";

    static string Trim(string? s, int max = 90) =>
        string.IsNullOrWhiteSpace(s) ? "" : (s.Length > max ? s[..max] + "…" : s);

    public static async Task<ScenarioReport> RunAsync(ReportSink sink, bool useMock = false)
    {
        var sw = System.Diagnostics.Stopwatch.StartNew();
        var model = Require("LLM_MODEL");

        var prices = new PriceTable();
        prices.Add(new ModelPrice("Qwen/Qwen3.8-27B", 2m, 8m));
        prices.Add(new ModelPrice("glm-5.3-flash", 0.5m, 2m));

        var ledgerPath = Path.Combine(AppContext.BaseDirectory, "App_Data", "cost-ledger.jsonl");
        if (File.Exists(ledgerPath)) File.Delete(ledgerPath);
        var ledger = new CostLedger(ledgerPath);
        var context = new AsyncLocal<CallContext?>();
        var chat = new MeteringChatClient(Real(), ledger, prices, context);

        async Task<ChatResponse> Call(string tenant, string agent, string prompt)
        {
            context.Value = new CallContext(tenant, agent);
            return await chat.GetResponseAsync([new ChatMessage(ChatRole.User, prompt)]);
        }

        sink.Section("场景 A｜计量包装：一次真实调用拆出 token 与费用");
        sink.Text($"模型 {model}；价目表按输入/输出分别计价，示例单价换成合同价即可出账。");
        var r1 = await Call("装配一组", "工单助手", "用一句话说明泵机异响的常见原因。");
        var e1 = ledger.Entries[0];
        sink.Kv("callId", e1.CallId, "ok");
        sink.Kv("输入 token", e1.InputTokens.ToString(), "ok");
        sink.Kv("输出 token", e1.OutputTokens.ToString(), "ok");
        sink.Kv("总 token", e1.TotalTokens.ToString(), "ok");
        sink.Kv("本次费用", Money(e1.Cost), "ok");
        sink.Kv("模型回复", Trim(r1.Text), "ok");

        sink.Section("场景 B｜多租户多轮真实调用：账本逐条记");
        await Call("装配一组", "工单助手", "工单 WO-2601 是泵机异响，用一句话给排查建议。");
        await Call("装配二组", "备件助手", "备件 BRG-6205 库存 12 件，是否够用？");
        await Call("夜班巡检", "排障助手", "故障码 E-204 代表什么？");
        await Call("夜班巡检", "排障助手", "再补充一句夜间处置要点。");
        sink.Table(["callId", "租户", "智能体", "输入", "输出", "费用", "耗时 ms"],
            ledger.Entries.Select(e => new[]
            {
                e.CallId, e.Tenant, e.Agent, e.InputTokens.ToString(),
                e.OutputTokens.ToString(), Money(e.Cost), e.ElapsedMs.ToString(),
            }).ToArray());
        sink.Callout($"一次用户请求对应一条模型调用；{ledger.Entries.Count} 条账目全部来自真实端点的 Usage。", "info");

        // 预算按实测用量量级设：给夜班巡检一个紧额度，演示超支告警；真实出账换成月度合同预算。
        ledger.SetBudget("装配一组", 0.01m);
        ledger.SetBudget("装配二组", 0.01m);
        ledger.SetBudget("夜班巡检", 0.0003m);

        sink.Section("场景 C｜按租户出账：账单汇总");
        sink.Table(["租户", "调用数", "输入 token", "输出 token", "总 token", "费用", "预算"],
            ledger.Bills().Select(b => new[]
            {
                b.Tenant, b.Calls.ToString(), b.InputTokens.ToString(),
                b.OutputTokens.ToString(), b.TotalTokens.ToString(),
                Money(b.Cost), Money(b.Budget),
            }).ToArray());

        sink.Section("场景 D｜预算告警：超支租户标出来");
        var over = ledger.Bills().Where(b => b.OverBudget).ToArray();
        if (over.Length > 0)
        {
            foreach (var b in over)
                sink.Kv($"{b.Tenant} 超预算", $"已用 {Money(b.Cost)} / 预算 {Money(b.Budget)}（{b.UsagePercent:F0}%）", "danger");
        }
        else
        {
            sink.Kv("超预算租户", "无（预算均充足）", "ok");
        }
        sink.Callout("告警只是读账单的一行判断，出账前改预算阈值即可，不动计量代码。", "info");

        sink.Section("场景 E｜账本持久化与重载对账");
        var reloaded = CostLedger.Load(ledgerPath);
        var sumMemory = ledger.Entries.Sum(e => e.Cost);
        var sumFile = reloaded.Sum(e => e.Cost);
        sink.Kv("账本文件", ledgerPath, "ok");
        sink.Kv("内存条数 / 文件条数", $"{ledger.Entries.Count} / {reloaded.Count}", "ok");
        sink.Kv("内存费用 / 文件费用", $"{Money(sumMemory)} / {Money(sumFile)}", "ok");
        sink.Kv("对账结果", sumMemory == sumFile && ledger.Entries.Count == reloaded.Count ? "一致" : "不一致（错）", "ok");

        sink.Section("场景 F｜单价表：同一段用量，不同模型差多少");
        var sampleIn = ledger.Entries.Sum(e => e.InputTokens);
        var sampleOut = ledger.Entries.Sum(e => e.OutputTokens);
        sink.Text($"拿本次累计的 {sampleIn} 输入 + {sampleOut} 输出 token，套不同模型单价：");
        sink.Table(["模型", "输入 ¥/百万", "输出 ¥/百万", "同样用量费用"],
            prices.All.Select(p => new[]
            {
                p.Model, p.InputPerMillion.ToString("F2"), p.OutputPerMillion.ToString("F2"),
                Money(p.CostOf(sampleIn, sampleOut)),
            }).ToArray());
        sink.Callout("换个便宜模型，同样的用量费用直接降下来；这也是第 21 篇模型网关该接成本账的原因。", "info");

        sw.Stop();
        sink.Report.ElapsedMs = sw.ElapsedMilliseconds;
        return sink.Build();
    }
}
