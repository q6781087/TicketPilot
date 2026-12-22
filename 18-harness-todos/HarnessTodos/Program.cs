using HarnessTodos;
using Microsoft.Agents.AI;
using Microsoft.Extensions.AI;

// Harness 的待办、模式、循环组件仍带实验标记，开了就是编译错误，不是警告。
#pragma warning disable MAAI001, MEAI001

Console.OutputEncoding = System.Text.Encoding.UTF8;

var mock = new TodoMockChatClient();
var agent = mock.AsHarnessAgent(new HarnessAgentOptions
{
    Name = "WorkOrderPlanningAgent",
    ChatOptions = new ChatOptions
    {
        Instructions = "你是工厂维修助手。先把多步维修工作拆成待办，再按用户指示执行。",
    },
    // 默认 plan 模式：模型先规划，切到 execute 后循环才开始驱动待办。
    AgentModeProviderOptions = new AgentModeProviderOptions { DefaultMode = "plan" },
    // 循环判定：只在 execute 模式下按「待办是否清空」决定要不要再来一轮。
    LoopEvaluators =
    [
        new TodoCompletionLoopEvaluator(
            new TodoCompletionLoopEvaluatorOptions { Modes = ["execute"] })
    ],
    // 默认 false：response.Text 会把每轮文本和循环反馈全拼起来。
    // 设 true 只取最后一轮，最终回复才干净。--all-text 可对照默认行为。
    LoopAgentOptions = new LoopAgentOptions
    {
        MaxIterations = 6,
        NonStreamingReturnsLastResponseOnly = !args.Contains("--all-text"),
    },
    // 车间示例只演示待办规划，把默认带的记忆/联网/遥测等关掉，免得噪声盖住主线。
    DisableFileMemory = true,
    DisableAgentSkillsProvider = true,
    DisableWebSearch = true,
    DisableOpenTelemetry = true,
    DisableCompaction = true,
});

AgentSession session = await agent.CreateSessionAsync();

Console.WriteLine("场景：为 EQ-1001 制定更换滤芯的检查计划。");
Console.WriteLine("模型：本地 mock（不连真实端点）。");
Console.WriteLine("链路：plan 拆待办 → mode_set(execute) → 循环逐条完成 → 待办清空后停止。");
Console.WriteLine();

Console.WriteLine("=== 一次 RunAsync，内部由 LoopAgent 驱动多轮 ===");
AgentResponse response = await agent.RunAsync(
    "为设备 EQ-1001 制定更换滤芯的检查计划，先列步骤，再逐条执行。", session);

Console.WriteLine();
Console.WriteLine("=== 循环结束后，从 session 读回待办与模式 ===");
var todos = agent.GetService<TodoProvider>()!;
var all = await todos.GetAllTodosAsync(session);
foreach (var item in all)
{
    Console.WriteLine($"  [{item.Id}] {(item.IsComplete ? "✓" : " ")} {item.Title}");
}
Console.WriteLine($"  剩余未完成：{(await todos.GetRemainingTodosAsync(session)).Count} 条");

var mode = agent.GetService<AgentModeProvider>()!;
Console.WriteLine($"  当前模式：{await mode.GetModeAsync(session)}");

Console.WriteLine();
Console.WriteLine($"最终回复：{response.Text}");
