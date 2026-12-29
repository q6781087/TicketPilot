using Microsoft.Extensions.AI;

namespace AgentRuntime;

/// <summary>
/// 离线对照模型：按当前智能体的指令和用户输入决定发哪个工具调用，
/// 让审批/会话链路不依赖真实 Key 也能跑。真实端点模式下不会被实例化。
/// </summary>
public sealed class RuntimeMockChatClient : IChatClient
{
    private int _round;
    private bool _approvalRequested;

    public Task<ChatResponse> GetResponseAsync(
        IEnumerable<ChatMessage> messages,
        ChatOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        var list = messages.ToList();
        var instructions = options?.Instructions ?? "";

        // 只看最后一条真正的用户输入及其之后的反馈：
        // Harness 的待办组件会在每条 user 消息后注入「### Current todo list」，要排除，
        // 否则读到的最后一条 user 是 todo 提示而非用户指令。
        var lastUserIdx = list.FindLastIndex(m => m.Role == ChatRole.User &&
            !m.Contents.OfType<TextContent>().Any(c => c.Text?.StartsWith("### Current todo list") == true));
        var tail = lastUserIdx >= 0 ? list.Skip(lastUserIdx) : list;
        var userText = string.Join(" ", tail.Where(m => m.Role == ChatRole.User)
            .SelectMany(m => m.Contents).OfType<TextContent>()
            .Select(c => c.Text ?? "")
            .Where(t => !t.StartsWith("### Current todo list")));

        // 本轮已拿到工具执行结果，或整个会话已送回过审批决定 → 回文本，结束本轮。
        // 审批决定是终态：一旦人工点头，框架会执行工具并把结果塞进历史，模型不该再请求工具。
        if (tail.Any(m => m.Contents.Any(c => c is FunctionResultContent)) ||
            list.Any(m => m.Contents.Any(c => c is ToolApprovalResponseContent)))
            return Task.FromResult(new ChatResponse
            {
                Messages = [new ChatMessage(ChatRole.Assistant, "已根据工具结果整理答复。")]
            });

        // 审批决定在框架层被消费并直接执行工具，不会以消息形式回传给模型；
        // 所以 resume 轮收到的历史与上一轮一模一样，只能靠状态位判断「已经请求过审批」。
        if (_approvalRequested)
            return Task.FromResult(new ChatResponse
            {
                Messages = [new ChatMessage(ChatRole.Assistant, "已根据工具结果整理答复。")]
            });

        // 按宿主注入的指令判断当前是哪个业务智能体，发对应工具调用。
        string name = instructions.Contains("工单助手") ? "工单助手"
            : instructions.Contains("备件助手") ? "备件助手"
            : "排障助手";

        string tool = name switch
        {
            "工单助手" => userText.Contains("提交") ? "submit_workorder" : "query_ticket",
            "备件助手" => "check_stock",
            _ => "lookup_fault_code",
        };

        if (tool == "submit_workorder") _approvalRequested = true;

        var args = tool switch
        {
            "submit_workorder" => new Dictionary<string, object?> { ["ticketId"] = "WO-2601" },
            "check_stock" => new Dictionary<string, object?> { ["partNo"] = "FILTER-1001" },
            "lookup_fault_code" => new Dictionary<string, object?> { ["code"] = "E-204" },
            _ => new Dictionary<string, object?> { ["ticketId"] = "WO-2601" },
        };

        var call = new FunctionCallContent($"call-{++_round}", tool, args);
        return Task.FromResult(new ChatResponse
        {
            Messages = [new ChatMessage(ChatRole.Assistant, [call])]
        });
    }

    public IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(
        IEnumerable<ChatMessage> messages,
        ChatOptions? options = null,
        CancellationToken cancellationToken = default) =>
        throw new NotSupportedException("示例只演示非流式。");

    public object? GetService(Type serviceType, object? serviceKey = null) => null;
    public void Dispose() { }
}
