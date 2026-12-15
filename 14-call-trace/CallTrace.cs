namespace CallTrace;

// 一条日志只回答三个问题：哪次调用、发生了什么、结果怎么样。
// 不保存完整 prompt、完整回答和 Key。
public sealed record CallTrace(
    string CallId,
    string TicketId,
    string PromptVersion,
    string Model,
    string Operation,
    DateTimeOffset StartedAt,
    long ElapsedMs,
    bool Success,
    string? ErrorType,
    string? ErrorMessage,
    int MessageCount,
    int InputChars,
    string InputSha256,
    int OutputChars,
    string OutputSha256,
    string[] OfferedTools);
