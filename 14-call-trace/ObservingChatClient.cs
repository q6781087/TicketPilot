using System.Diagnostics;
using Microsoft.Extensions.AI;

namespace CallTrace;

// 包装 IChatClient：Agent 不知道自己被包了一层，每次模型调用都会留下记录。
public sealed partial class ObservingChatClient : IChatClient
{
    private readonly IChatClient _inner;
    private readonly TraceWriter _writer;
    private readonly string _ticketId;
    private readonly string _promptVersion;
    private readonly string _model;

    public ObservingChatClient(
        IChatClient inner,
        TraceWriter writer,
        string ticketId,
        string promptVersion,
        string model)
    {
        _inner = inner;
        _writer = writer;
        _ticketId = ticketId;
        _promptVersion = promptVersion;
        _model = model;
    }

    public async Task<ChatResponse> GetResponseAsync(
        IEnumerable<ChatMessage> messages,
        ChatOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        var snapshot = messages.ToList();
        var inputText = string.Join('\n', snapshot.Select(m => $"{m.Role}:{m.Text}"));
        var started = DateTimeOffset.Now;
        var sw = Stopwatch.StartNew();
        var callId = Guid.NewGuid().ToString("N")[..12];

        try
        {
            var response = await _inner.GetResponseAsync(snapshot, options, cancellationToken);
            var output = response.Text ?? "";
            await _writer.AppendAsync(Build(
                callId, started, sw.ElapsedMilliseconds, true, null, null,
                snapshot, inputText, output, options));
            return response;
        }
        catch (Exception ex)
        {
            await _writer.AppendAsync(Build(
                callId, started, sw.ElapsedMilliseconds, false,
                ex.GetType().Name, ex.Message, snapshot, inputText, "", options));
            throw;
        }
    }

    public IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(
        IEnumerable<ChatMessage> messages,
        ChatOptions? options = null,
        CancellationToken cancellationToken = default) =>
        _inner.GetStreamingResponseAsync(messages, options, cancellationToken);

    public object? GetService(Type serviceType, object? serviceKey = null) =>
        _inner.GetService(serviceType, serviceKey);

    public void Dispose() => _inner.Dispose();

    private CallTrace Build(
        string callId,
        DateTimeOffset started,
        long elapsedMs,
        bool success,
        string? errorType,
        string? errorMessage,
        IReadOnlyList<ChatMessage> messages,
        string inputText,
        string outputText,
        ChatOptions? options) => new(
        CallId: callId,
        TicketId: _ticketId,
        PromptVersion: _promptVersion,
        Model: _model,
        Operation: "chat_completion",
        StartedAt: started,
        ElapsedMs: elapsedMs,
        Success: success,
        ErrorType: errorType,
        ErrorMessage: TraceWriter.Redact(errorMessage),
        MessageCount: messages.Count,
        InputChars: inputText.Length,
        InputSha256: TraceWriter.Hash(inputText),
        OutputChars: outputText.Length,
        OutputSha256: TraceWriter.Hash(outputText),
        OfferedTools: options?.Tools?.Select(t => t.Name).ToArray() ?? []);
}
