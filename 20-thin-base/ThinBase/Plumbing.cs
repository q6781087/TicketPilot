#pragma warning disable CS8618
namespace ThinBase;

// ============ 业务与基础设施共用的数据类型 ============

/// <summary>一次工具调用。Amount 供审批规则判断，只读工具为 0。</summary>
public sealed record ToolCall(string Tool, decimal Amount = 0);

/// <summary>工具定义：Name 供分发，Sensitive 标记是否写操作，Invoke 是业务代码。</summary>
public sealed record ToolSpec(string Name, bool Sensitive, Func<ToolCall, string> Invoke);

/// <summary>一个智能体的业务清单。注意：这里只有业务，没有任何基础设施字段。</summary>
public sealed class AgentDefinition
{
    public required string Name { get; init; }
    public required IReadOnlyList<ToolSpec> Tools { get; init; }
}

/// <summary>调用追踪记录（对应第 14 篇）。</summary>
public sealed record TraceEntry(string Agent, string Tool, string Outcome, long ElapsedMs, string Detail = "");

/// <summary>草稿（对应第 07 篇）：所有写操作先落草稿，人工确认后才真正提交。</summary>
public sealed record Draft(string Agent, string Tool, string Content, string Status = "Draft");

// ============ 四样基础设施：底座里只写一次 ============

public sealed class ToolRegistry
{
    private readonly Dictionary<string, (string Agent, ToolSpec Spec)> _tools = new(StringComparer.OrdinalIgnoreCase);
    public int Count => _tools.Count;

    public void Register(string agent, IEnumerable<ToolSpec> tools)
    {
        foreach (var t in tools)
        {
            if (!_tools.TryAdd(t.Name, (agent, t)))
                throw new InvalidOperationException($"工具重名：{t.Name}（{agent} / {_tools[t.Name].Agent}）");
        }
    }

    public bool TryGet(string name, out (string Agent, ToolSpec Spec) hit) => _tools.TryGetValue(name, out hit);
}

/// <summary>审批规则集中在这里。阈值一处改动，所有挂到底座的智能体同时生效。</summary>
public sealed class ApprovalGate
{
    public decimal Threshold { get; set; } = 5000m;

    public bool NeedsApproval(ToolSpec spec, ToolCall call) =>
        spec.Sensitive && call.Amount >= Threshold;
}

public sealed class CallTracer
{
    private readonly List<TraceEntry> _entries = new();
    public IReadOnlyList<TraceEntry> Entries => _entries;
    public void Record(TraceEntry e) => _entries.Add(e);
}

public sealed class DraftStore
{
    private readonly List<Draft> _drafts = new();
    public IReadOnlyList<Draft> Drafts => _drafts;
    public void Add(Draft d) => _drafts.Add(d);
}

/// <summary>薄底座：把四样基础设施串成一条统一管线，业务智能体只管声明工具。</summary>
public sealed class AgentHost
{
    private readonly ToolRegistry _registry = new();
    private readonly ApprovalGate _approval = new();
    private readonly CallTracer _tracer = new();
    private readonly DraftStore _drafts = new();

    public int ToolCount => _registry.Count;
    public int TraceCount => _tracer.Entries.Count;
    public int DraftCount => _drafts.Drafts.Count;
    public decimal ApprovalThreshold { get => _approval.Threshold; set => _approval.Threshold = value; }

    public void Register(AgentDefinition agent) => _registry.Register(agent.Name, agent.Tools);

    public string Run(string toolName, ToolCall call, bool? approved = null)
    {
        var sw = System.Diagnostics.Stopwatch.StartNew();

        if (!_registry.TryGet(toolName, out var hit))
        {
            _tracer.Record(new TraceEntry("-", toolName, "NotFound", sw.ElapsedMilliseconds));
            return $"拒绝：工具 {toolName} 未注册";
        }
        var (agent, spec) = hit;

        // 1) 敏感操作审批（规则只在 _approval 一处）
        if (_approval.NeedsApproval(spec, call))
        {
            if (approved is null)
            {
                _tracer.Record(new TraceEntry(agent, toolName, "PendingApproval", sw.ElapsedMilliseconds,
                    $"金额 {call.Amount} >= 阈值 {_approval.Threshold}"));
                return $"中断：{agent} / {toolName} 金额 {call.Amount} 需人工确认（阈值 {_approval.Threshold}）";
            }
            if (approved == false)
            {
                _tracer.Record(new TraceEntry(agent, toolName, "Rejected", sw.ElapsedMilliseconds));
                return $"拒绝：人工未批准 {agent} / {toolName}";
            }
        }

        // 2) 执行业务代码
        var result = spec.Invoke(call);
        sw.Stop();

        // 3) 写操作先落草稿，等人确认；只读直接返回
        if (spec.Sensitive)
        {
            _drafts.Add(new Draft(agent, toolName, result));
            _tracer.Record(new TraceEntry(agent, toolName, "Drafted", sw.ElapsedMilliseconds));
            return $"草稿已存：{agent} / {toolName} -> {result}";
        }

        _tracer.Record(new TraceEntry(agent, toolName, "Ok", sw.ElapsedMilliseconds));
        return result;
    }
}

// ============ 对照用：没有底座时，每个智能体各复制一套基础设施 ============

/// <summary>
/// 模拟「第一个智能体跑通后，复制粘贴给第二个、第三个」的真实成本：
/// 每个实例自带四样基础设施，审批阈值是各自独立的字段。
/// </summary>
public sealed class StandaloneAgent
{
    private readonly ToolRegistry _registry = new();
    private readonly ApprovalGate _approval = new();   // 每个智能体一份规则
    private readonly CallTracer _tracer = new();
    private readonly DraftStore _drafts = new();

    public string Name { get; }
    public decimal ApprovalThreshold { get => _approval.Threshold; set => _approval.Threshold = value; }
    public int TraceCount => _tracer.Entries.Count;
    public int DraftCount => _drafts.Drafts.Count;

    public StandaloneAgent(AgentDefinition def)
    {
        Name = def.Name;
        _registry.Register(def.Name, def.Tools);
    }

    public string Run(string toolName, ToolCall call, bool? approved = null)
    {
        var sw = System.Diagnostics.Stopwatch.StartNew();
        if (!_registry.TryGet(toolName, out var hit))
            return $"拒绝：工具 {toolName} 未注册";
        var (agent, spec) = hit;

        if (_approval.NeedsApproval(spec, call))
        {
            if (approved is null)
            {
                _tracer.Record(new TraceEntry(agent, toolName, "PendingApproval", sw.ElapsedMilliseconds));
                return $"中断：{agent} / {toolName} 金额 {call.Amount} 需人工确认（阈值 {_approval.Threshold}）";
            }
            if (approved == false)
            {
                _tracer.Record(new TraceEntry(agent, toolName, "Rejected", sw.ElapsedMilliseconds));
                return $"拒绝：人工未批准 {agent} / {toolName}";
            }
        }

        var result = spec.Invoke(call);
        sw.Stop();
        if (spec.Sensitive)
        {
            _drafts.Add(new Draft(agent, toolName, result));
            _tracer.Record(new TraceEntry(agent, toolName, "Drafted", sw.ElapsedMilliseconds));
            return $"草稿已存：{agent} / {toolName} -> {result}";
        }
        _tracer.Record(new TraceEntry(agent, toolName, "Ok", sw.ElapsedMilliseconds));
        return result;
    }
}
