#pragma warning disable MAAI001, MEAI001
using Microsoft.Agents.AI;
using Microsoft.Extensions.AI;

namespace ToolRbac;

/// <summary>业务智能体只声明自己需要哪些工具；谁能用、谁要审批，全由宿主按调用者角色决定。</summary>
public sealed record AgentSpec(
    string Id,
    string Name,
    string Instructions,
    IReadOnlySet<string> ToolNames);

/// <summary>一次工具调用审批的结果。</summary>
public sealed record ApprovalOutcome(
    bool Accepted,
    string Message,
    AgentResponse? Response,
    IReadOnlyList<PendingApproval> NewApprovals);

/// <summary>
/// 宿主：按「业务声明 ∩ 角色白名单」动态装配工具，会话按「智能体 + 会话号 + 角色」隔离，
/// 审批决定由宿主校验审批人权限后回送同一个 session。
/// </summary>
public sealed class ToolRbacRuntime
{
    private readonly IChatClient _chat;
    private readonly ToolRbacGate _gate;
    private readonly Dictionary<string, AgentSpec> _specs = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, AIAgent> _agents = new();
    private readonly Dictionary<string, AgentSession> _sessions = new();

    public ToolRbacRuntime(IChatClient chat, ToolRbacGate gate)
    {
        _chat = chat;
        _gate = gate;
    }

    public IReadOnlyCollection<string> AgentIds => _specs.Keys;

    public void Register(AgentSpec spec) => _specs[spec.Id] = spec;

    /// <summary>同一业务智能体、不同角色，装配出不同工具集的 AIAgent（ChatOptions.Tools 建时固定）。</summary>
    private AIAgent AgentFor(string agentId, string role)
    {
        var key = $"{agentId}::{role}";
        if (_agents.TryGetValue(key, out var existing))
            return existing;

        var spec = _specs[agentId];
        var tools = _gate.ToolsFor(role)
            .Where(t => t is AIFunction f && spec.ToolNames.Contains(f.Name))
            .ToList();

        var agent = _chat.AsHarnessAgent(new HarnessAgentOptions
        {
            Name = spec.Name,
            ChatOptions = new ChatOptions
            {
                Instructions = spec.Instructions,
                Tools = tools,
            },
            DisableTodoProvider = true,
            DisableCompaction = true,
            DisableFileMemory = true,
            DisableAgentSkillsProvider = true,
            DisableWebSearch = true,
            DisableOpenTelemetry = true,
            DisableAgentModeProvider = true,
        });

        _agents[key] = agent;
        return agent;
    }

    private AgentSession SessionFor(string agentId, string conversationId, string role)
    {
        var key = $"{agentId}::{conversationId}::{role}";
        if (!_sessions.TryGetValue(key, out var session))
        {
            session = AgentFor(agentId, role).CreateSessionAsync().GetAwaiter().GetResult();
            _sessions[key] = session;
        }
        return session;
    }

    /// <summary>模型这一轮能看到的工具名（业务声明 ∩ 角色白名单），供场景表展示。</summary>
    public IReadOnlyList<string> VisibleTools(string agentId, string role)
    {
        var spec = _specs[agentId];
        return _gate.ToolsFor(role)
            .OfType<AIFunction>()
            .Select(f => f.Name)
            .Where(spec.ToolNames.Contains)
            .ToArray();
    }

    public async Task<(AgentResponse Response, IReadOnlyList<PendingApproval> Approvals)> RunAsync(
        string agentId, string conversationId, Actor actor, string prompt)
    {
        // 工具真正执行时按发起人身份做二次校验，不能用审批人的身份。
        _gate.SetCurrentActor(actor);
        var response = await AgentFor(agentId, role: actor.Role)
            .RunAsync([new ChatMessage(ChatRole.User, prompt)], SessionFor(agentId, conversationId, actor.Role));
        var approvals = _gate.RegisterApprovals(agentId, conversationId, actor.Role, actor, response);
        return (response, approvals);
    }

    /// <summary>审批人表态；权限校验通过后把决定送回发起人的同一个 session。</summary>
    public async Task<ApprovalOutcome> ApproveAsync(
        PendingApproval p, Actor approver, bool approved, string reason)
    {
        var decision = _gate.Decide(p, approver, approved, reason);
        if (decision is null)
            return new ApprovalOutcome(false, "审批被拒：权限不足或禁止自批，挂起状态未改变", null, []);

        // resume 轮执行被包工具时，二次校验仍按发起人身份。
        _gate.SetCurrentActor(p.Requester);
        var response = await AgentFor(p.AgentId, p.Role)
            .RunAsync([decision], SessionFor(p.AgentId, p.ConversationId, p.Role));
        var newApprovals = _gate.RegisterApprovals(p.AgentId, p.ConversationId, p.Role, p.Requester, response);
        return new ApprovalOutcome(true, "决定已回送同一个 session", response, newApprovals);
    }
}
