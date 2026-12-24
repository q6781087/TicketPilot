using System.Diagnostics;
using Microsoft.Extensions.AI;

namespace ModelGateway;

/// <summary>按车间统计的计量账本。</summary>
public sealed class WorkshopStats
{
    public int Requests;
    public int Failures;
    public long Tokens;
    public long TotalMs;
}

/// <summary>
/// 模型网关的限流 + 计量中间件：从 ChatOptions 里取车间标识，
/// 挡掉超额请求，并把成功/失败、token、耗时记到车间账上。
/// 业务智能体只拿一个 IChatClient，感知不到背后有几个模型。
/// </summary>
public sealed class WorkshopGateClient(IChatClient inner) : DelegatingChatClient(inner)
{
    private readonly Dictionary<string, List<DateTimeOffset>> _windows = new();
    private readonly Dictionary<string, WorkshopStats> _stats = new();

    public int LimitPerMinute { get; set; } = 3;
    public IReadOnlyDictionary<string, WorkshopStats> Stats => _stats;

    public override async Task<ChatResponse> GetResponseAsync(
        IEnumerable<ChatMessage> messages,
        ChatOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        var workshop = GetWorkshop(options);
        var sw = Stopwatch.StartNew();

        if (!Allow(workshop))
        {
            var s = GetStats(workshop);
            s.Requests++;
            s.Failures++;
            throw new InvalidOperationException($"车间「{workshop}」超过限流 {LimitPerMinute} 次/分钟");
        }

        try
        {
            var response = await base.GetResponseAsync(messages, options, cancellationToken);
            sw.Stop();
            var s = GetStats(workshop);
            s.Requests++;
            s.TotalMs += sw.ElapsedMilliseconds;
            s.Tokens += response.Usage?.TotalTokenCount ?? 0;
            return response;
        }
        catch
        {
            var s = GetStats(workshop);
            s.Requests++;
            s.Failures++;
            s.TotalMs += sw.ElapsedMilliseconds;
            throw;
        }
    }

    private static string GetWorkshop(ChatOptions? options) =>
        options?.AdditionalProperties?.TryGetValue("workshop", out var v) == true && v is string s && s.Length > 0
            ? s
            : "未标注";

    private bool Allow(string workshop)
    {
        var now = DateTimeOffset.UtcNow;
        if (!_windows.TryGetValue(workshop, out var hits))
            _windows[workshop] = hits = new List<DateTimeOffset>();
        hits.RemoveAll(t => now - t > TimeSpan.FromMinutes(1));
        if (hits.Count >= LimitPerMinute) return false;
        hits.Add(now);
        return true;
    }

    private WorkshopStats GetStats(string workshop)
    {
        if (!_stats.TryGetValue(workshop, out var s))
            _stats[workshop] = s = new WorkshopStats();
        return s;
    }
}
