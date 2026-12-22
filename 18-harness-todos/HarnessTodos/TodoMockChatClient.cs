using System.Text.Json;
using Microsoft.Extensions.AI;

namespace HarnessTodos;

/// <summary>
/// 本地模拟模型：不连真实端点，用调用计数器按脚本返回工具调用。
/// 脚本模拟一次完整的多步维修规划：先拆待办、切 execute，再逐条完成。
/// 用它把 TodoProvider + ModeProvider + LoopAgent 的链路真实跑起来。
/// </summary>
public sealed class TodoMockChatClient : IChatClient
{
    private int _call;
    private int _round;
    private readonly HashSet<string> _printedCallIds = new();

    public Task<ChatResponse> GetResponseAsync(
        IEnumerable<ChatMessage> messages,
        ChatOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        _call++;

        // 把上一轮框架真正执行过的工具结果打出来，让链路可见。
        foreach (var m in messages)
        {
            foreach (var c in m.Contents)
            {
                if (c is FunctionResultContent fr && fr.CallId is not null && _printedCallIds.Add(fr.CallId))
                {
                    Console.WriteLine($"      工具结果 [{fr.CallId}]: {fr.Result}");
                }
            }
        }

        return Task.FromResult(BuildResponse());
    }

    private ChatResponse BuildResponse()
    {
        switch (_call)
        {
            case 1:
                // 第 1 轮：规划——加 3 条待办，再切到 execute 模式。
                _round = 1;
                Console.WriteLine($"  第 {_round} 轮（plan）：模型拆出 3 条待办并切到 execute");
                return Reply(
                    Call("todos_add", "plan-add", new Dictionary<string, object?>
                    {
                        ["todos"] = JsonSerializer.SerializeToElement(new[]
                        {
                            new { title = "停机断电并挂牌上锁", description = "切断 EQ-1001 气源与电源，挂 LOTO 牌，确认残压归零" },
                            new { title = "拆检旧滤芯并记录型号", description = "拍照铭牌，核对型号与密封圈状态" },
                            new { title = "装新滤芯并试运行", description = "按扭矩紧固，通气试运行 30 分钟无泄漏" },
                        })
                    }),
                    Call("mode_set", "plan-mode", new Dictionary<string, object?>
                    {
                        ["mode"] = "execute"
                    }));

            case 2:
                Console.WriteLine($"  第 {_round} 轮（plan）：计划列好，本轮结束，交给循环判定");
                return Text("已列出 3 步检查计划，进入执行模式。");

            case 3:
                _round = 2;
                Console.WriteLine($"  第 {_round} 轮（execute）：完成第 1 条待办");
                return Tool("todos_complete", "done-1", new Dictionary<string, object?>
                {
                    ["items"] = JsonSerializer.SerializeToElement(new[]
                    {
                        new { id = 1, reason = "已断电挂牌，残压归零，安全确认完成" },
                    })
                });

            case 4:
                return Text("第 1 步完成：安全确认已记录。");

            case 5:
                _round = 3;
                Console.WriteLine($"  第 {_round} 轮（execute）：完成第 2 条待办");
                return Tool("todos_complete", "done-2", new Dictionary<string, object?>
                {
                    ["items"] = JsonSerializer.SerializeToElement(new[]
                    {
                        new { id = 2, reason = "旧滤芯型号 F-204 已拍照归档，密封圈老化需更换" },
                    })
                });

            case 6:
                return Text("第 2 步完成：旧件型号已归档。");

            case 7:
                _round = 4;
                Console.WriteLine($"  第 {_round} 轮（execute）：完成第 3 条待办");
                return Tool("todos_complete", "done-3", new Dictionary<string, object?>
                {
                    ["items"] = JsonSerializer.SerializeToElement(new[]
                    {
                        new { id = 3, reason = "新滤芯按 25 N·m 紧固，试运行 30 分钟无泄漏" },
                    })
                });

            default:
                Console.WriteLine($"  第 {_round} 轮（execute）：待办已清空，循环停止");
                return Text("3 步检查全部完成，工单可提交人工终审。");
        }
    }

    private static ChatResponse Reply(params FunctionCallContent[] calls) =>
        new() { Messages = [new ChatMessage(ChatRole.Assistant, calls)] };

    private static ChatResponse Tool(string name, string callId, Dictionary<string, object?> args) =>
        Reply(Call(name, callId, args));

    private static FunctionCallContent Call(string name, string callId, Dictionary<string, object?> args) =>
        new(callId: callId, name: name, arguments: args);

    private static ChatResponse Text(string text) =>
        new() { Messages = [new ChatMessage(ChatRole.Assistant, text)] };

    public IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(
        IEnumerable<ChatMessage> messages,
        ChatOptions? options = null,
        CancellationToken cancellationToken = default) =>
        throw new NotSupportedException("示例只演示非流式。");

    public object? GetService(Type serviceType, object? serviceKey = null) => null;

    public void Dispose()
    {
    }
}
