#pragma warning disable MAAI001, MEAI001
using Microsoft.Agents.AI;
using Microsoft.Agents.AI.Compaction;
using Microsoft.Extensions.AI;

namespace AgentRuntime;

/// <summary>业务智能体只需声明这四项，横切能力由宿主统一装配。</summary>
/// <param name="ApprovalTools">需要人工审批的工具名，由宿主统一包裹；其余工具直接执行。</param>
public sealed record AgentSpec(
    string Id,
    string Name,
    string Instructions,
    IReadOnlyList<AITool> Tools,
    IReadOnlySet<string>? ApprovalTools = null);

/// <summary>一次调用的可观测记录，统一由宿主产生。</summary>
public sealed record InvocationRecord(
    string AgentId,
    string ConversationId,
    int Turn,
    long ElapsedMs,
    int NewApprovalRequests,
    bool Completed);

/// <summary>
/// 车间智能体运行时宿主：一个 IChatClient + 一套 Harness 中间件，托管多个业务智能体。
/// 会话隔离、待办、压缩、审批、调用追踪都在这里装配一次，业务 spec 不碰。
/// </summary>
public sealed class WorkshopRuntime
{
    private readonly IChatClient _chat;
    private readonly Dictionary<string, AIAgent> _agents = new();
    private readonly Dictionary<string, AgentSession> _sessions = new();
    private readonly List<InvocationRecord> _invocations = [];
    private readonly HashSet<string> _seenApprovalCalls = [];
    private int _turn;

    public IReadOnlyCollection<string> AgentIds => _agents.Keys;
    public IReadOnlyList<InvocationRecord> Invocations => _invocations;

    /// <summary>宿主统一装配的压缩策略：超过 20 轮时滑动窗口保留最近 6 轮。</summary>
    public CompactionStrategy Compaction { get; } =
        new SlidingWindowCompactionStrategy(
            CompactionTriggers.TurnsExceed(20),
            minimumPreservedTurns: 6);

    public WorkshopRuntime(IChatClient chat) => _chat = chat;

    /// <summary>注册一个业务智能体：仅对 ApprovalTools 里的工具由宿主统一包审批，其余中间件全宿主决定。</summary>
    public void Register(AgentSpec spec)
    {
        IList<AITool> tools = spec.Tools
            .Select(t => t is AIFunction f && (spec.ApprovalTools?.Contains(f.Name) ?? false)
                ? new ApprovalRequiredAIFunction(f)
                : t)
            .ToList();

        // 这一段是基础设施：所有智能体共用同一套 Harness 中间件配置，只换 Name / Instructions / Tools。
        AIAgent agent = _chat.AsHarnessAgent(new HarnessAgentOptions
        {
            Name = spec.Name,
            ChatOptions = new ChatOptions
            {
                Instructions = spec.Instructions,
                Tools = tools,
            },
            CompactionStrategy = Compaction,
            DisableCompaction = false,
            // 车间示例把默认带的记忆/技能/联网/遥测/模式切换关掉，避免噪声盖住主线。
            DisableFileMemory = true,
            DisableAgentSkillsProvider = true,
            DisableWebSearch = true,
            DisableOpenTelemetry = true,
            DisableAgentModeProvider = true,
        });

        _agents[spec.Id] = agent;
    }

    /// <summary>会话按「智能体 + 会话号」隔离，不同业务、不同班组互不串历史。</summary>
    public AgentSession SessionFor(string agentId, string conversationId)
    {
        var key = $"{agentId}::{conversationId}";
        if (!_sessions.TryGetValue(key, out var session))
        {
            session = _agents[agentId].CreateSessionAsync().GetAwaiter().GetResult();
            _sessions[key] = session;
        }
        return session;
    }

    public Task<AgentResponse> RunAsync(string agentId, string conversationId, string prompt) =>
        ExecuteAsync(agentId, conversationId, [new ChatMessage(ChatRole.User, prompt)]);

    public Task<AgentResponse> ResumeAsync(string agentId, string conversationId, ChatMessage decision) =>
        ExecuteAsync(agentId, conversationId, [decision]);

    private async Task<AgentResponse> ExecuteAsync(
        string agentId, string conversationId, IReadOnlyList<ChatMessage> messages)
    {
        var agent = _agents[agentId];
        var session = SessionFor(agentId, conversationId);
        var sw = System.Diagnostics.Stopwatch.StartNew();
        var response = await agent.RunAsync(messages, session);
        sw.Stop();

        // response.Messages 含整段历史，按 CallId 去重只计本轮新增审批请求，避免重复入账。
        var newApprovals = ApprovalsOf(response)
            .Count(a => a.ToolCall is FunctionCallContent fc && _seenApprovalCalls.Add(fc.CallId));

        _invocations.Add(new InvocationRecord(
            agentId, conversationId, ++_turn, sw.ElapsedMilliseconds, newApprovals,
            Completed: newApprovals == 0));
        return response;
    }

    /// <summary>取某个智能体的待办组件，供验证宿主统一装配生效。</summary>
    public TodoProvider? TodosOf(string agentId) => _agents[agentId].GetService<TodoProvider>();

    public static IReadOnlyList<ToolApprovalRequestContent> ApprovalsOf(AgentResponse response) =>
        response.Messages.SelectMany(m => m.Contents).OfType<ToolApprovalRequestContent>().ToArray();
}
