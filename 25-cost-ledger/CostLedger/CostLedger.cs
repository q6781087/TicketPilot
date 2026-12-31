using System.Text.Json;

namespace CostLedger;

/// <summary>
/// 成本账本：每次模型调用记一条，可按租户汇总出账，也可落 JSONL 后重载对账。
/// 账目是「模型调用级」，不是「用户请求级」——一次请求可能触发多轮模型调用。
/// </summary>
public sealed class CostLedger
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    };

    private readonly List<CostEntry> _entries = [];
    private readonly Dictionary<string, decimal> _budgets = new(StringComparer.OrdinalIgnoreCase);
    private readonly string? _path;
    private readonly SemaphoreSlim _gate = new(1, 1);

    public CostLedger(string? path = null) => _path = path;

    public IReadOnlyList<CostEntry> Entries => _entries;
    public IReadOnlyDictionary<string, decimal> Budgets => _budgets;

    public void SetBudget(string tenant, decimal budget) => _budgets[tenant] = budget;

    public async Task RecordAsync(CostEntry entry)
    {
        _entries.Add(entry);
        if (_path is null) return;

        await _gate.WaitAsync();
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
            await File.AppendAllTextAsync(
                _path, JsonSerializer.Serialize(entry, JsonOptions) + Environment.NewLine);
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>按租户汇总账单，费用按调用逐条累加；超预算的租户标出来。</summary>
    public IReadOnlyList<TenantBill> Bills()
    {
        var bills = new Dictionary<string, TenantBill>(StringComparer.OrdinalIgnoreCase);
        foreach (var e in _entries)
        {
            if (!bills.TryGetValue(e.Tenant, out var b))
                bills[e.Tenant] = b = new TenantBill(e.Tenant, 0, 0, 0, 0m,
                    _budgets.GetValueOrDefault(e.Tenant, 0m), false);
            bills[e.Tenant] = b with
            {
                Calls = b.Calls + 1,
                InputTokens = b.InputTokens + e.InputTokens,
                OutputTokens = b.OutputTokens + e.OutputTokens,
                Cost = b.Cost + e.Cost,
            };
        }
        return bills.Values
            .Select(b => b with { OverBudget = b.Budget > 0 && b.Cost > b.Budget })
            .OrderByDescending(b => b.Cost)
            .ToArray();
    }

    /// <summary>从 JSONL 重载账目，用于重启后对账。</summary>
    public static List<CostEntry> Load(string path)
    {
        if (!File.Exists(path)) return [];
        return File.ReadAllLines(path)
            .Where(l => !string.IsNullOrWhiteSpace(l))
            .Select(l => JsonSerializer.Deserialize<CostEntry>(l, JsonOptions)!)
            .ToList();
    }
}
