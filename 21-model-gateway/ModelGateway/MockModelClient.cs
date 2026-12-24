using System.Runtime.CompilerServices;
using Microsoft.Extensions.AI;

namespace ModelGateway;

/// <summary>一个可编排的假模型：能开关故障、记次数、带 token 用量，不连真实端点。</summary>
public sealed class MockModelClient(string name, bool fail = false) : IChatClient
{
    public string Name { get; } = name;
    public int Calls { get; private set; }

    public Task<ChatResponse> GetResponseAsync(
        IEnumerable<ChatMessage> messages,
        ChatOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        Calls++;
        if (fail)
            throw new InvalidOperationException($"{Name} 不可用（模拟 503）");

        var prompt = messages.LastOrDefault()?.Text ?? "";
        var response = new ChatResponse(new ChatMessage(ChatRole.Assistant, $"[{Name}] 已处理：{prompt}"))
        {
            ModelId = Name,
            Usage = new UsageDetails { InputTokenCount = 12, OutputTokenCount = 8, TotalTokenCount = 20 }
        };
        return Task.FromResult(response);
    }

    public async IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(
        IEnumerable<ChatMessage> messages,
        ChatOptions? options = null,
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        var r = await GetResponseAsync(messages, options, cancellationToken);
        foreach (var m in r.Messages)
            yield return new ChatResponseUpdate(ChatRole.Assistant, m.Text) { ModelId = Name };
    }

    public object? GetService(Type serviceType, object? serviceKey = null) => null;
    public void Dispose() { }
}
