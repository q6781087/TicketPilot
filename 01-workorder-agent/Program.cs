using System.ClientModel;
using System.ComponentModel;
using Microsoft.Agents.AI;
using Microsoft.Extensions.AI;
using OpenAI;

var baseUrl = Environment.GetEnvironmentVariable("LLM_BASE_URL")
    ?? throw new InvalidOperationException("未设置 LLM_BASE_URL");
var apiKey = Environment.GetEnvironmentVariable("LLM_API_KEY")
    ?? throw new InvalidOperationException("未设置 LLM_API_KEY");
var model = Environment.GetEnvironmentVariable("LLM_MODEL")
    ?? throw new InvalidOperationException("未设置 LLM_MODEL");

IChatClient chatClient = new OpenAIClient(
    new ApiKeyCredential(apiKey),
    new OpenAIClientOptions { Endpoint = new Uri(baseUrl) })
    .GetChatClient(model)
    .AsIChatClient();

AIAgent agent = chatClient.AsAIAgent(new ChatClientAgentOptions
{
    Name = "WorkOrderAgent",
    Description = "把口语化的报修整理成工单草稿",
    ChatOptions = new ChatOptions
    {
        Instructions = """
            你是设备售后工单助手。把报修消息整理成工单草稿，字段包括：
            设备、故障现象、已做处理、负责人。
            消息里没有的信息写「待确认」，不要编造。
            需要设备编号时先调用查设备的工具。
            """,
        Tools = [AIFunctionFactory.Create(SearchEquipment)]
    }
});

var response = await agent.RunAsync(
    "3 号线空压机压力上不去，老张下午去看过，换了滤芯还是不行。");

Console.WriteLine(response.Text);

[Description("按设备名称关键词查询设备档案，返回设备编号和型号")]
static string SearchEquipment(string keyword)
{
    // 这里换成你自己的查询
    return "SB-2037，螺杆空压机，3 号线";
}
