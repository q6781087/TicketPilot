using Microsoft.Extensions.AI;

namespace HarnessApproval;

// 工具方法内部计数，只有真正执行才加一，不能数消息历史里的 function call。
public static class SubmitCounter
{
    public static int Count;
}

/// <summary>
/// 本地模拟模型：第一轮请求调用 submit_workorder，之后返回文本。
/// 用它把审批链路跑起来，不需要真实 Key。
/// </summary>
public sealed class ApprovalMockChatClient(bool approveThenText) : IChatClient
{
    private bool _callRequested;

    public Task<ChatResponse> GetResponseAsync(
        IEnumerable<ChatMessage> messages,
        ChatOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        if (!_callRequested)
        {
            _callRequested = true;
            var call = new FunctionCallContent(
                callId: "call-submit-1",
                name: "submit_workorder",
                arguments: new Dictionary<string, object?> { ["ticketId"] = "WO-2601" });

            return Task.FromResult(new ChatResponse
            {
                Messages = [new ChatMessage(ChatRole.Assistant, [call])]
            });
        }

        var text = approveThenText
            ? "工单 WO-2601 已提交，审批通过。"
            : "本次提交被拒绝，工单仍是草稿，没有写入 ERP。";

        return Task.FromResult(new ChatResponse
        {
            Messages = [new ChatMessage(ChatRole.Assistant, text)]
        });
    }

    public IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(
        IEnumerable<ChatMessage> messages,
        ChatOptions? options = null,
        CancellationToken cancellationToken = default) =>
        throw new NotSupportedException("示例只演示非流式审批。");

    public object? GetService(Type serviceType, object? serviceKey = null) => null;

    public void Dispose()
    {
    }
}
