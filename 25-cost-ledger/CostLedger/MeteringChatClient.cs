using System.Diagnostics;
using Microsoft.Extensions.AI;

namespace CostLedger;

/// <summary>
/// 计量包装：从 ChatResponse.Usage 取真实 token，按价目表算钱，记到租户账上。
/// 业务代码拿的还是同一个 IChatClient，感知不到被包了一层（同第 14 篇 ObservingChatClient 的思路）。
/// </summary>
public sealed class MeteringChatClient(
    IChatClient inner,
    CostLedger ledger,
    PriceTable prices,
    AsyncLocal<CallContext?> context)
    : DelegatingChatClient(inner)
{
    private int _seq;

    public override async Task<ChatResponse> GetResponseAsync(
        IEnumerable<ChatMessage> messages,
        ChatOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        var ctx = context.Value ?? new CallContext("未标注", "unknown");
        var started = DateTimeOffset.Now;
        var sw = Stopwatch.StartNew();
        var model = options?.ModelId ?? "unknown";
        var callId = $"CL-{++_seq:D3}";

        try
        {
            var response = await base.GetResponseAsync(messages, options, cancellationToken);
            sw.Stop();
            model = string.IsNullOrWhiteSpace(response.ModelId) ? model : response.ModelId;

            // 真实端点在 Usage 里给 InputTokenCount / OutputTokenCount；没有就按 0 记，不臆造。
            long input = response.Usage?.InputTokenCount ?? 0;
            long output = response.Usage?.OutputTokenCount ?? 0;
            var price = prices.For(model);
            var cost = price.CostOf(input, output);

            await ledger.RecordAsync(new CostEntry(
                callId, ctx.Tenant, ctx.Agent, model, input, output, cost,
                started, sw.ElapsedMilliseconds, true));
            return response;
        }
        catch
        {
            sw.Stop();
            await ledger.RecordAsync(new CostEntry(
                callId, ctx.Tenant, ctx.Agent, model, 0, 0, 0m,
                started, sw.ElapsedMilliseconds, false));
            throw;
        }
    }
}
