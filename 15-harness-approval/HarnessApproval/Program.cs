using System.ClientModel;
using System.ComponentModel;
using HarnessApproval;
using Microsoft.Agents.AI;
using Microsoft.Extensions.AI;
using OpenAI;

// Harness 的默认组件里不少仍标着「仅供评估」，开了就是编译错误，不是警告。
#pragma warning disable MAAI001, MEAI001

Console.OutputEncoding = System.Text.Encoding.UTF8;

var approved = !args.Contains("--reject");
var wrapApproval = !args.Contains("--plain");
var useRealModel = args.Contains("--real");
var model = useRealModel ? Require("LLM_MODEL") : "mock-model";

// 敏感工具：提交工单到 ERP，会写生产库，不能让模型自己说了算。
AIFunction submit = AIFunctionFactory.Create(
    (Func<string, string>)SubmitWorkOrder,
    name: "submit_workorder",
    description: "把工单提交到 ERP 系统，会不可逆地写入生产库。");

// 包一层：模型照常看见这个工具，但调用时不会立即执行。
// --plain 时不包，用来对照：同一个工具，不包就直接执行。
AITool gated = wrapApproval ? new ApprovalRequiredAIFunction(submit) : submit;

// 真实端点走 OpenAIClient，否则用本地 mock。审批链路两者共用，不受影响。
IChatClient inner = useRealModel
    ? new OpenAIClient(
        new ApiKeyCredential(Require("LLM_API_KEY")),
        new OpenAIClientOptions { Endpoint = new Uri(Require("LLM_BASE_URL")) })
        .GetChatClient(model)
        .AsIChatClient()
    : new ApprovalMockChatClient(approveThenText: approved);

AIAgent agent = inner.AsHarnessAgent(new HarnessAgentOptions
{
    Name = "WorkOrderApprovalAgent",
    ChatOptions = new ChatOptions
    {
        Instructions = "你是售后工单助手。用户要求提交工单时调用 submit_workorder。",
        Tools = [gated]
    },
    // 车间示例只演示审批，把默认带的 planner / 文件记忆 / 联网等关掉，免得噪声盖住主线。
    DisableTodoProvider = true,
    DisableAgentModeProvider = true,
    DisableFileMemory = true,
    DisableAgentSkillsProvider = true,
    DisableWebSearch = true,
    DisableOpenTelemetry = true,
    DisableCompaction = true
});

// 审批响应必须回到同一个 session，否则框架认不出这次中断。
AgentSession session = await agent.CreateSessionAsync();

Console.WriteLine($"模型：{model}");
Console.WriteLine($"场景：用户要求提交工单 WO-2601；是否包审批层：{wrapApproval}；人工决定：{(approved ? "同意" : "拒绝")}");
Console.WriteLine();

Console.WriteLine("--- 第一轮：模型请求调用工具 ---");
AgentResponse first = await agent.RunAsync("把 WO-2601 提交到 ERP。", session);

var requests = first.Messages
    .SelectMany(m => m.Contents)
    .OfType<ToolApprovalRequestContent>()
    .ToList();

if (requests.Count == 0)
{
    Console.WriteLine($"没有收到审批请求。模型回复：{first.Text}");
    return;
}

foreach (var request in requests)
{
    // ToolCall 是基类，实际内容是 FunctionCallContent，要向下转型才能读到名字和参数。
    var call = request.ToolCall as FunctionCallContent;
    var callArgs = call?.Arguments ?? new Dictionary<string, object?>();
    Console.WriteLine($"审批请求：{call?.Name}({string.Join(", ", callArgs)})");
    Console.WriteLine($"RequiresConfirmation：{request.RequiresConfirmation}");
}

var decision = requests[0].CreateResponse(
    approved: approved,
    reason: approved ? "工单内容已核对" : "故障描述不完整，先不提交");

ChatMessage resume = new(ChatRole.User, [decision]);

Console.WriteLine();
Console.WriteLine("--- 第二轮：把决定送回同一个 session ---");
AgentResponse second = await agent.RunAsync([resume], session);
Console.WriteLine($"模型回复：{second.Text}");
Console.WriteLine($"submit_workorder 实际执行次数：{SubmitCounter.Count}");

[Description("把工单提交到 ERP 系统")]
static string SubmitWorkOrder(string ticketId)
{
    SubmitCounter.Count++;
    return $"{ticketId} 已写入 ERP。";
}

static string Require(string name) =>
    Environment.GetEnvironmentVariable(name)
    ?? throw new InvalidOperationException($"未设置环境变量 {name}");
