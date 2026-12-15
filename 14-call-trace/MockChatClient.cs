using Microsoft.Extensions.AI;

namespace CallTrace;

// 本地模拟模型：不联网、不需要 Key，也能验证包装器和日志链路。
public sealed class MockChatClient : IChatClient
{
    public Task<ChatResponse> GetResponseAsync(
        IEnumerable<ChatMessage> messages,
        ChatOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        var last = messages.Last().Text ?? "";
        if (last.Contains("模拟失败", StringComparison.Ordinal))
            throw new InvalidOperationException("Bearer sk-test-123456 调用超时");

        return Task.FromResult(new ChatResponse
        {
            Messages = [new ChatMessage(ChatRole.Assistant, "压力异常，建议人工检查进气阀。")]
        });
    }

    public IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(
        IEnumerable<ChatMessage> messages,
        ChatOptions? options = null,
        CancellationToken cancellationToken = default) =>
        throw new NotSupportedException("示例只跟踪非流式调用。");

    public object? GetService(Type serviceType, object? serviceKey = null) => null;

    public void Dispose()
    {
    }
}
