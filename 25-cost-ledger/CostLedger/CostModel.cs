namespace CostLedger;

/// <summary>某模型的计价（示例单价，每百万 token，人民币；换成合同价即可）。</summary>
public sealed record ModelPrice(string Model, decimal InputPerMillion, decimal OutputPerMillion)
{
    public decimal CostOf(long inputTokens, long outputTokens) =>
        inputTokens / 1_000_000m * InputPerMillion + outputTokens / 1_000_000m * OutputPerMillion;
}

/// <summary>价目表：按模型名找单价，找不到用兜底价。</summary>
public sealed class PriceTable
{
    private readonly Dictionary<string, ModelPrice> _prices = new(StringComparer.OrdinalIgnoreCase);
    public ModelPrice Fallback { get; set; } = new("(兜底价)", 4m, 12m);

    public void Add(ModelPrice price) => _prices[price.Model] = price;
    public IReadOnlyCollection<ModelPrice> All => _prices.Values;

    public ModelPrice For(string model) =>
        _prices.TryGetValue(model, out var p) ? p : Fallback with { Model = model };
}

/// <summary>一次模型调用的账目：从第 14 篇的 callId 长出来，多记了 token 和钱。</summary>
public sealed record CostEntry(
    string CallId,
    string Tenant,
    string Agent,
    string Model,
    long InputTokens,
    long OutputTokens,
    decimal Cost,
    DateTimeOffset StartedAt,
    long ElapsedMs,
    bool Success)
{
    public long TotalTokens => InputTokens + OutputTokens;
}

/// <summary>按租户汇总的一张账单。</summary>
public sealed record TenantBill(
    string Tenant,
    int Calls,
    long InputTokens,
    long OutputTokens,
    decimal Cost,
    decimal Budget,
    bool OverBudget)
{
    public long TotalTokens => InputTokens + OutputTokens;
    public decimal UsagePercent => Budget > 0 ? Cost / Budget * 100m : 0m;
}

/// <summary>调用上下文：由宿主在跑之前放入 AsyncLocal，计量包装读它知道这次是谁、哪个租户。</summary>
public sealed record CallContext(string Tenant, string Agent);
