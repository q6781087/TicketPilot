using System.ClientModel;
using Microsoft.Agents.AI;
using Microsoft.Extensions.AI;
using OpenAI;

// 三个变量都从环境变量读；少一个，第一时间报错
static string Require(string name) =>
    Environment.GetEnvironmentVariable(name)
    ?? throw new InvalidOperationException($"未设置环境变量 {name}");

var sss= Require("LLM_API_KEY");
IChatClient chatClient = new OpenAIClient(
    new ApiKeyCredential(Require("LLM_API_KEY")),
    new OpenAIClientOptions { Endpoint = new Uri(Require("LLM_BASE_URL")) })
    .GetChatClient(Require("LLM_MODEL"))
    .AsIChatClient();

// ChatHistoryProvider 明确指定本地内存历史，不依赖服务端托管会话
AIAgent agent = chatClient.AsAIAgent(new ChatClientAgentOptions
{
    Name = "SessionAgent",
    ChatOptions = new ChatOptions
    {
        Instructions = "你是设备售后助手。回答简洁，用中文。"
    },
    ChatHistoryProvider = new InMemoryChatHistoryProvider()
});

var session = await agent.CreateSessionAsync();

// 把已有的消息灌回会话。真实项目里从数据库或本地缓存读出来即可。
var history = new List<ChatMessage>
{
    new(ChatRole.User, "3 号线空压机压力上不去，我换了滤芯。")
};
session.SetInMemoryChatHistory(history);

var response = await agent.RunAsync("我刚才说换了什么？", session);
Console.WriteLine(response.Text);
