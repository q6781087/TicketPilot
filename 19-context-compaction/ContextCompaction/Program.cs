using Microsoft.Agents.AI.Compaction;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Logging.Abstractions;

// 上下文压缩：车间排障对话越拖越长，把老消息压掉，但保住 system 指令和人工确认草稿。
// 不接真实端点：摘要用一个本地 mock；token 计数走框架默认（ByteCount/4 估算）。
#pragma warning disable MAAI001, MEAI001

Console.OutputEncoding = System.Text.Encoding.UTF8;

var messages = BuildTroubleshootConversation();
var draft = "工单草稿 WO-2601：EQ-1001 更换滤芯，待人工确认"; // 存在草稿库，不在对话历史里

PrintHeader("原始对话");
PrintMessages(messages);
Console.WriteLine($"草稿（独立存储，不进对话）：{draft}");

// 策略一：滑动窗口——按「用户轮次」删最老的整轮，system 与最近 N 轮硬保留。
await RunStrategy(
    "滑动窗口 SlidingWindow：超过 5 轮触发，至少保留最近 2 轮",
    new SlidingWindowCompactionStrategy(CompactionTriggers.TurnsExceed(5), minimumPreservedTurns: 2),
    messages);

// 策略二：截断——删最老的非 system 组，工具调用与结果成对删。
await RunStrategy(
    "截断 Truncation：消息数超过 8 触发，至少保留最近 4 组",
    new TruncationCompactionStrategy(CompactionTriggers.MessagesExceed(8), minimumPreservedGroups: 4),
    messages);

// 策略三：摘要——老消息交给一个小模型压成一条摘要，system 与最近 N 组硬保留。
var summarizer = new MockSummarizerClient();
await RunStrategy(
    "摘要 Summarization：超过 6 轮触发，最近 4 组原样保留",
    new SummarizationCompactionStrategy(summarizer, CompactionTriggers.TurnsExceed(6), minimumPreservedGroups: 4),
    messages);
Console.WriteLine($"摘要模型被调用 {summarizer.Calls} 次");

Console.WriteLine();
Console.WriteLine($"压缩后草稿仍在：{draft}");

static async Task RunStrategy(string title, CompactionStrategy strategy, IList<ChatMessage> messages)
{
    PrintHeader(title);
    // 公开入口是 CompactionProvider.CompactAsync(静态)。
    // 文档里的 CompactionMessageIndex.Create 其实是 internal，直接调会编译不过。
    var result = (await CompactionProvider.CompactAsync(strategy, messages, NullLogger.Instance)).ToList();
    Console.WriteLine($"消息数 {messages.Count} → {result.Count}");
    PrintMessages(result);
}

static void PrintMessages(IEnumerable<ChatMessage> messages)
{
    foreach (var m in messages)
    {
        var text = string.Concat(m.Contents.Select(c => c switch
        {
            TextContent t => t.Text,
            FunctionCallContent f => $"[调用 {f.Name}]",
            FunctionResultContent => "[工具结果]",
            _ => "",
        }));
        if (text.Length > 60) text = text[..60] + "…";
        Console.WriteLine($"  {m.Role,-10} {text}");
    }
}

static void PrintHeader(string text)
{
    Console.WriteLine();
    Console.WriteLine($"=== {text} ===");
}

static List<ChatMessage> BuildTroubleshootConversation()
{
    return
    [
        new ChatMessage(ChatRole.System, "你是工厂设备维修助手。只输出草稿，提交由人确认。"),
        // turn 1：带一次工具调用，验证工具调用与结果成对处理
        new ChatMessage(ChatRole.User, "EQ-1001 又报 E27 了，上周刚修过。"),
        new ChatMessage(ChatRole.Assistant, [new FunctionCallContent("call-1", "get_history", new Dictionary<string, object?> { ["asset"] = "EQ-1001" })]),
        new ChatMessage(ChatRole.Tool, [new FunctionResultContent("call-1", "上周更换滤芯，故障代码 E27")]),
        new ChatMessage(ChatRole.Assistant, "查到上周换了滤芯，先确认是不是同一位置。"),
        // turn 2
        new ChatMessage(ChatRole.User, "是同一个，换完三天又报。"),
        new ChatMessage(ChatRole.Assistant, "可能是滤芯型号不对，我核对一下铭牌。"),
        // turn 3
        new ChatMessage(ChatRole.User, "铭牌是 F-204。"),
        new ChatMessage(ChatRole.Assistant, "记录 F-204，继续排查气路。"),
        // turn 4
        new ChatMessage(ChatRole.User, "气路压力正常。"),
        new ChatMessage(ChatRole.Assistant, "那重点看密封圈，老化会导致泄漏。"),
        // turn 5
        new ChatMessage(ChatRole.User, "密封圈确实老化了。"),
        new ChatMessage(ChatRole.Assistant, "建议更换密封圈并复测。"),
        // turn 6
        new ChatMessage(ChatRole.User, "换了，还是报。"),
        new ChatMessage(ChatRole.Assistant, "先别下结论，把这几轮结论整理一下。"),
        // turn 7
        new ChatMessage(ChatRole.User, "整理一下当前排查结论。"),
        new ChatMessage(ChatRole.Assistant, "目前确认：滤芯型号 F-204、密封圈老化，气路正常。"),
        // turn 8
        new ChatMessage(ChatRole.User, "那就按这个出工单草稿。"),
        new ChatMessage(ChatRole.Assistant, "已生成草稿：更换滤芯与密封圈，待人工确认。"),
    ];
}

/// <summary>本地假摘要器：不连模型，固定返回一段摘要文本，用来验证摘要策略的链路。</summary>
internal sealed class MockSummarizerClient : IChatClient
{
    public int Calls { get; private set; }

    public Task<ChatResponse> GetResponseAsync(
        IEnumerable<ChatMessage> messages,
        ChatOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        Calls++;
        return Task.FromResult(new ChatResponse
        {
            Messages = [new ChatMessage(ChatRole.Assistant, "历史结论：EQ-1001 反复报 E27，滤芯 F-204，密封圈老化，气路正常。")]
        });
    }

    public IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(
        IEnumerable<ChatMessage> messages,
        ChatOptions? options = null,
        CancellationToken cancellationToken = default) =>
        throw new NotSupportedException("示例只演示非流式摘要。");

    public object? GetService(Type serviceType, object? serviceKey = null) => null;

    public void Dispose()
    {
    }
}
