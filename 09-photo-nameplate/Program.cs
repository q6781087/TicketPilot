using System.ClientModel;
using System.Text.Json;
using ApprovalPage.Services;
using Microsoft.Agents.AI;
using Microsoft.Extensions.AI;
using OpenAI;

// ① 读配置：Key 只走环境变量（第 03 篇的规矩）
var baseUrl = Environment.GetEnvironmentVariable("LLM_BASE_URL")
    ?? throw new InvalidOperationException("未设置 LLM_BASE_URL");
var apiKey = Environment.GetEnvironmentVariable("LLM_API_KEY")
    ?? throw new InvalidOperationException("未设置 LLM_API_KEY");
var model = Environment.GetEnvironmentVariable("LLM_MODEL")
    ?? throw new InvalidOperationException("未设置 LLM_MODEL");

// ② 接模型 + 建智能体。Instructions 里钉死「只输出 JSON」，不给它自由发挥的空间。
IChatClient chatClient = new OpenAIClient(
    new ApiKeyCredential(apiKey),
    new OpenAIClientOptions { Endpoint = new Uri(baseUrl) })
    .GetChatClient(model)
    .AsIChatClient();

AIAgent agent = chatClient.AsAIAgent(new ChatClientAgentOptions
{
    Name = "NameplateReader",
    Description = "从设备铭牌照片里读出设备档案",
    ChatOptions = new ChatOptions
    {
        Instructions = """
            你是设备铭牌识别助手。只根据照片里能看清的文字回答，不要猜测、不要补全。
            严格输出一行 JSON，字段固定为 equipment（设备名称）、model（型号）、line（产线）。
            看不清的字段输出空字符串 ""。不要输出 JSON 以外的任何文字、解释或代码块标记。
            """
    }
});

// ③ 图片路径从命令行传：dotnet run -- <图片路径>
var photoPath = args.Length > 0 ? args[0] : "sample-nameplate.png";
if (!File.Exists(photoPath))
    throw new FileNotFoundException($"找不到铭牌照片：{photoPath}");

// ④ 关键：一条 ChatMessage 里放两块内容——文字指令 + 图片字节。
// DataContent 装二进制，mediaType 必须和真实格式一致。
var image = await DataContent.LoadFromAsync(
    photoPath,
    Path.GetExtension(photoPath).Equals(".jpg", StringComparison.OrdinalIgnoreCase)
        ? "image/jpeg" : "image/png");

var message = new ChatMessage(ChatRole.User,
[
    new TextContent("读出这张铭牌上的设备名称、型号、产线。"),
    image
]);

// ⑤ 跑一次，拿文本
var response = await agent.RunAsync(message);
Console.WriteLine("--- 模型原始输出 ---");
Console.WriteLine(response.Text);

// ⑥ 解析 JSON。模型偶尔会带 ```json 代码块标记，先剥掉再解析。
var json = response.Text.Trim();
if (json.StartsWith("```"))
{
    var firstLine = json.IndexOf('\n');
    var lastFence = json.LastIndexOf("```");
    if (firstLine >= 0 && lastFence > firstLine)
        json = json[(firstLine + 1)..lastFence].Trim();
}

using var doc = JsonDocument.Parse(json);
var root = doc.RootElement;
var equipment = root.GetProperty("equipment").GetString() ?? "";
var modelNo = root.GetProperty("model").GetString() ?? "";
var line = root.GetProperty("line").GetString() ?? "";

Console.WriteLine("--- 解析结果 ---");
Console.WriteLine($"设备：{equipment}");
Console.WriteLine($"型号：{modelNo}");
Console.WriteLine($"产线：{line}");

// ⑦ 灌进第 07 篇的草稿状态机：识别结果只是草稿，人还要确认。
// 这里用一个独立的库文件，不污染第 07 篇的演示数据。
var store = new DraftStore(Path.Combine(Directory.GetCurrentDirectory(), "App_Data", "photo-drafts.db"));
var no = $"WO-P{DateTimeOffset.UtcNow:yyyyMMddHHmmss}";
store.Add(new WorkOrderDraft(
    No: no,
    Equipment: string.IsNullOrEmpty(equipment) ? "待人工确认" : equipment,
    Fault: "铭牌识别预填，故障现象待人工补充",
    Line: string.IsNullOrEmpty(line) ? "待人工确认" : line,
    Owner: "",
    Suggestion: $"型号：{(string.IsNullOrEmpty(modelNo) ? "未识别" : modelNo)}；来源：铭牌照片 {Path.GetFileName(photoPath)}"));

Console.WriteLine("--- 已写入待确认页 ---");
Console.WriteLine($"草稿编号：{no}");
Console.WriteLine($"状态：{store.Get(no)!.Status}");
