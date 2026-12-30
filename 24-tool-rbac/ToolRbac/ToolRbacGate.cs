#pragma warning disable MAAI001, MEAI001
using System.Text.Json;
using Microsoft.Agents.AI;
using Microsoft.Extensions.AI;

namespace ToolRbac;

/// <summary>工具风险等级：只读 / 一般写 / 高危写。数值越大越敏感。</summary>
public enum ToolRisk
{
    Read = 0,
    Write = 1,
    Sensitive = 2,
}

/// <summary>一个工具的定义：名字、描述、风险等级、参数 schema、真正干活的处理函数。</summary>
public sealed record ToolSpec(
    string Name,
    string Description,
    ToolRisk Risk,
    string ParametersJson,
    IReadOnlySet<string> Required,
    Func<AIFunctionArguments, CancellationToken, Task<string>> Handler);

/// <summary>
/// 一个角色能看到哪些工具、哪些工具要审批、能批到哪个风险等级。
/// ApprovalAbove：风险 >= 该等级的非只读工具由宿主包审批层；CanApproveUpTo：该角色能审批的最高风险。
/// </summary>
public sealed record RoleSpec(
    string Role,
    IReadOnlySet<string> AllowedTools,
    ToolRisk ApprovalAbove,
    ToolRisk CanApproveUpTo);

/// <summary>发起调用的人（班组/岗位），权限跟着人走，不跟着智能体走。</summary>
public sealed record Actor(string UserId, string Role, string DisplayName);

/// <summary>一轮 run 停下来后挂起的审批请求，等有权限的人来点头。</summary>
public sealed record PendingApproval(
    string Id,
    string AgentId,
    string ConversationId,
    string Role,
    string ToolName,
    ToolRisk Risk,
    Actor Requester,
    string ArgumentsText,
    ToolApprovalRequestContent Request);

/// <summary>统一审计账本的一行：谁、什么角色、调了什么工具、发生了什么。</summary>
public sealed record AuditEntry(
    string Actor,
    string Role,
    string Tool,
    string Action,
    string Detail,
    bool Allowed);

/// <summary>
/// 工具级 RBAC + 分级审批闸门。
/// 三道口子：1) 按角色决定模型能看到哪些工具；2) 执行前二次校验；3) 审批人权限与禁止自批校验。
/// </summary>
public sealed class ToolRbacGate
{
    private readonly Dictionary<string, ToolSpec> _tools = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, RoleSpec> _roles = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<AuditEntry> _audit = [];
    private readonly Dictionary<string, PendingApproval> _pending = [];
    private readonly HashSet<string> _seenApprovalCalls = [];
    private readonly AsyncLocal<Actor?> _currentActor = new();
    private int _seq;

    public IReadOnlyList<AuditEntry> Audit => _audit;
    public IReadOnlyCollection<PendingApproval> Pending => _pending.Values;

    public void Register(ToolSpec spec) => _tools[spec.Name] = spec;
    public void DefineRole(RoleSpec spec) => _roles[spec.Role] = spec;

    /// <summary>当前调用者由宿主在每次 RunAsync 前放入 AsyncLocal，工具真正执行时读它做二次校验。</summary>
    public void SetCurrentActor(Actor? actor) => _currentActor.Value = actor;

    /// <summary>按角色装配给模型的工具集：看不见无权工具，敏感工具由宿主统一包审批层。</summary>
    public IList<AITool> ToolsFor(string role)
    {
        var policy = _roles[role];
        var result = new List<AITool>();
        foreach (var (name, spec) in _tools)
        {
            if (!policy.AllowedTools.Contains(name))
                continue;

            AIFunction fn = new GuardedAIFunction(spec, this);
            if (spec.Risk != ToolRisk.Read && spec.Risk >= policy.ApprovalAbove)
                result.Add(new ApprovalRequiredAIFunction(fn));
            else
                result.Add(fn);
        }
        return result;
    }

    /// <summary>服务端二次校验：不管工具是模型调的还是代码直调，执行前都过这一道。</summary>
    public (bool Allowed, string Reason) Authorize(string role, string toolName)
    {
        if (!_roles.TryGetValue(role, out var policy))
            return (false, $"未知角色「{role}」");
        if (!_tools.TryGetValue(toolName, out var spec))
            return (false, $"未知工具「{toolName}」");
        if (!policy.AllowedTools.Contains(spec.Name))
            return (false, $"角色「{role}」不在工具「{spec.Name}」的白名单内");
        return (true, "放行");
    }

    /// <summary>模型/宿主正常调用路径：读 AsyncLocal 的当前调用者，二次校验后执行。</summary>
    public async Task<string> InvokeCurrentAsync(ToolSpec spec, AIFunctionArguments arguments, CancellationToken ct)
    {
        var actor = _currentActor.Value ?? new Actor("unknown", "anonymous", "未知");
        return await InvokeAsAsync(actor, spec.Name, arguments, ct);
    }

    /// <summary>显式以某个身份调用（供服务端直调与越权对照测试），同样走二次校验与审计。</summary>
    public async Task<string> InvokeAsAsync(
        Actor actor, string toolName, AIFunctionArguments arguments, CancellationToken ct = default)
    {
        var (allowed, reason) = Authorize(actor.Role, toolName);
        if (!allowed)
        {
            _audit.Add(new AuditEntry(actor.DisplayName, actor.Role, toolName, "策略拦截", reason, false));
            return $"【RBAC 拦截】{reason}";
        }

        var spec = _tools[toolName];
        var result = await spec.Handler(arguments, ct);
        _audit.Add(new AuditEntry(
            actor.DisplayName, actor.Role, toolName, "放行",
            $"风险={spec.Risk}，参数={Brief(arguments)}", true));
        return result;
    }

    /// <summary>从一轮 AgentResponse 里把本轮新增的审批请求登记成待办（按 CallId 去重）。</summary>
    public IReadOnlyList<PendingApproval> RegisterApprovals(
        string agentId, string conversationId, string role, Actor requester, AgentResponse response)
    {
        var added = new List<PendingApproval>();
        foreach (var req in response.Messages
                     .SelectMany(m => m.Contents)
                     .OfType<ToolApprovalRequestContent>())
        {
            if (req.ToolCall is not FunctionCallContent fc || !_seenApprovalCalls.Add(fc.CallId))
                continue;

            var id = $"AP-{++_seq:D3}";
            var pending = new PendingApproval(
                id, agentId, conversationId, role, fc.Name,
                _tools.TryGetValue(fc.Name, out var spec) ? spec.Risk : ToolRisk.Sensitive,
                requester, Brief(fc.Arguments), req);
            _pending[id] = pending;
            added.Add(pending);
        }
        return added;
    }

    /// <summary>
    /// 审批人表态。权限不足或高危自批时返回 null（不改变挂起状态，可换人再审）；
    /// 通过校验则生成 ToolApprovalResponseContent，由宿主送回同一个 session。
    /// </summary>
    public ChatMessage? Decide(PendingApproval p, Actor approver, bool approved, string reason)
    {
        var policy = _roles[approver.Role];
        if (approved && policy.CanApproveUpTo < p.Risk)
        {
            _audit.Add(new AuditEntry(
                approver.DisplayName, approver.Role, p.ToolName, "审批越权",
                $"该角色最多批到 {policy.CanApproveUpTo}，此工具风险 {p.Risk}", false));
            return null;
        }
        if (approved && p.Risk == ToolRisk.Sensitive && approver.UserId == p.Requester.UserId)
        {
            _audit.Add(new AuditEntry(
                approver.DisplayName, approver.Role, p.ToolName, "禁止自批",
                $"高危工具不允许发起人「{approver.DisplayName}」自己批准", false));
            return null;
        }

        _pending.Remove(p.Id);
        var decision = p.Request.CreateResponse(approved, reason);
        _audit.Add(new AuditEntry(
            approver.DisplayName, approver.Role, p.ToolName,
            approved ? "审批同意" : "审批拒绝",
            $"审批 {p.Id}，理由={reason}", approved));
        return new ChatMessage(ChatRole.User, [decision]);
    }

    private static string Brief(IDictionary<string, object?>? args)
    {
        if (args is null || args.Count == 0) return "{}";
        return string.Join(", ", args.Select(kv => $"{kv.Key}={kv.Value}"));
    }

    /// <summary>生成带参数 schema 的 AIFunction，执行时强制走闸门。</summary>
    private sealed class GuardedAIFunction(ToolSpec spec, ToolRbacGate gate) : AIFunction
    {
        public override string Name => spec.Name;
        public override string Description => spec.Description;

        public override JsonElement JsonSchema { get; } = JsonDocument.Parse(
            "{\"type\":\"object\",\"properties\":{" + spec.ParametersJson + "},\"required\":[" +
            string.Join(",", spec.Required.Select(r => JsonSerializer.Serialize(r))) + "]}")
            .RootElement.Clone();

        protected override ValueTask<object?> InvokeCoreAsync(
            AIFunctionArguments arguments, CancellationToken cancellationToken)
            => new(gate.InvokeCurrentAsync(spec, arguments, cancellationToken));
    }
}
