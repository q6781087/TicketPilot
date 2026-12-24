using Microsoft.Extensions.AI;

namespace ModelGateway;

/// <summary>给任意 IChatClient 记调用次数，真实端点下也能看清故障转移走了哪几个模型。</summary>
public sealed class CountingChatClient(IChatClient inner) : DelegatingChatClient(inner)
{
    public int Calls { get; private set; }

    public override Task<ChatResponse> GetResponseAsync(
        IEnumerable<ChatMessage> messages,
        ChatOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        Calls++;
        return base.GetResponseAsync(messages, options, cancellationToken);
    }
}
