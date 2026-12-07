using System.ClientModel;
using Microsoft.Agents.AI;
using Microsoft.Extensions.AI;
using OpenAI;

// ① 读配置：缺一个就直接报错，别等到请求发出去才发现
var baseUrl = Environment.GetEnvironmentVariable("LLM_BASE_URL")
    ?? throw new InvalidOperationException("未设置 LLM_BASE_URL");
var apiKey = Environment.GetEnvironmentVariable("LLM_API_KEY")
    ?? throw new InvalidOperationException("未设置 LLM_API_KEY");
var model = Environment.GetEnvironmentVariable("LLM_MODEL")
    ?? throw new InvalidOperationException("未设置 LLM_MODEL");

// ② 接模型：任何 OpenAI 兼容接口都从这里进
IChatClient chatClient = new OpenAIClient(
    new ApiKeyCredential(apiKey),
    new OpenAIClientOptions { Endpoint = new Uri(baseUrl) })
    .GetChatClient(model)
    .AsIChatClient();

// ③ 建智能体：Instructions 就是系统提示词
AIAgent agent = chatClient.AsAIAgent(new ChatClientAgentOptions
{
    Name = "HelloAgent",
    Description = "设备售后助手",
    ChatOptions = new ChatOptions
    {
        Instructions = "你是设备售后助手。回答简洁，用中文。"
    }
});

// ④ 单轮
Console.WriteLine("--- 单轮 ---");
var response = await agent.RunAsync("3 号线空压机压力上不去，先帮我判断可能原因。");
Console.WriteLine(response.Text);

// ⑤ 多轮：同一 session 里问第二句，它记得上一句
Console.WriteLine("--- 多轮 ---");
var session = await agent.CreateSessionAsync();
var first = await agent.RunAsync("3 号线空压机压力上不去，我换了滤芯。", session);
var second = await agent.RunAsync("我刚才说换了什么？", session);
Console.WriteLine(first.Text);
Console.WriteLine(second.Text);

// ⑥ 流式：边生成边打印
Console.WriteLine("--- 流式 ---");
await foreach (var update in agent.RunStreamingAsync("说说排查空压机压力的步骤。"))
{
    Console.Write(update);
}
Console.WriteLine();
