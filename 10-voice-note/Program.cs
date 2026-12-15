using System.ClientModel;
using System.Net.Http.Headers;
using System.Text.Json;
using ApprovalPage.Services;
using Microsoft.Agents.AI;
using Microsoft.Extensions.AI;
using OpenAI;

// ============ 配置 ============
// ASR 和 LLM 可能不是同一个端点/Key，所以分开两组变量。
// 如果你的服务两边通用（比如都走智谱），两组填一样即可。
var asrUrl = Environment.GetEnvironmentVariable("ASR_BASE_URL")
    ?? throw new InvalidOperationException("未设置 ASR_BASE_URL");
var asrKey = Environment.GetEnvironmentVariable("ASR_API_KEY")
    ?? throw new InvalidOperationException("未设置 ASR_API_KEY");
var asrModel = Environment.GetEnvironmentVariable("ASR_MODEL")
    ?? throw new InvalidOperationException("未设置 ASR_MODEL");

var baseUrl = Environment.GetEnvironmentVariable("LLM_BASE_URL")
    ?? throw new InvalidOperationException("未设置 LLM_BASE_URL");
var apiKey = Environment.GetEnvironmentVariable("LLM_API_KEY")
    ?? throw new InvalidOperationException("未设置 LLM_API_KEY");
var model = Environment.GetEnvironmentVariable("LLM_MODEL")
    ?? throw new InvalidOperationException("未设置 LLM_MODEL");

var audioPath = args.Length > 0 ? args[0] : "sample-voice.wav";
if (!File.Exists(audioPath))
    throw new FileNotFoundException($"找不到录音文件：{audioPath}");

// ============ 第一段：语音 → 文字 ============
// 用裸 HttpClient 发 multipart，端点可配置，各家兼容服务都能试。
// SDK 写法见文末：client.GetAudioClient(model).TranscribeAudioAsync(path)。
var transcript = await TranscribeAsync(asrUrl, asrKey, asrModel, audioPath);
Console.WriteLine("--- 转写结果 ---");
Console.WriteLine(transcript);

if (string.IsNullOrWhiteSpace(transcript))
{
    Console.WriteLine("转写为空，可能是占位音频或格式不支持，终止。");
    return;
}

// ============ 第二段：文字 → 结构化字段 → 草稿 ============
IChatClient chatClient = new OpenAIClient(
    new ApiKeyCredential(apiKey),
    new OpenAIClientOptions { Endpoint = new Uri(baseUrl) })
    .GetChatClient(model)
    .AsIChatClient();

AIAgent agent = chatClient.AsAIAgent(new ChatClientAgentOptions
{
    Name = "VoiceDraftExtractor",
    Description = "从口述故障里抽出工单字段",
    ChatOptions = new ChatOptions
    {
        Instructions = """
            你是售后工单助手。下面是一段工人对着手机的口述转写。
            只根据原文能确定的内容回答，不要猜测、不要补全。
            严格输出一行 JSON，字段固定为 fault（故障现象）、line（产线）、owner（负责人）。
            原文没提到的字段输出空字符串 ""。不要输出 JSON 以外的任何文字或代码块标记。
            """
    }
});

var response = await agent.RunAsync($"口述内容：{transcript}");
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
var fault = root.GetProperty("fault").GetString() ?? "";
var line = root.GetProperty("line").GetString() ?? "";
var owner = root.GetProperty("owner").GetString() ?? "";

Console.WriteLine("--- 解析结果 ---");
Console.WriteLine($"故障：{fault}");
Console.WriteLine($"产线：{line}");
Console.WriteLine($"负责人：{owner}");

// 灌进第 07 篇草稿仓库，独立库文件，不污染其他篇目数据。
var store = new DraftStore(Path.Combine(Directory.GetCurrentDirectory(), "App_Data", "voice-drafts.db"));
var no = $"WO-V{DateTimeOffset.UtcNow:yyyyMMddHHmmss}";
store.Add(new WorkOrderDraft(
    No: no,
    Equipment: "待人工确认",   // 口述未必说得清设备，留给人补
    Fault: string.IsNullOrEmpty(fault) ? transcript : fault,
    Line: string.IsNullOrEmpty(line) ? "待人工确认" : line,
    Owner: string.IsNullOrEmpty(owner) ? "" : owner,
    Suggestion: $"来源：语音口述 {Path.GetFileName(audioPath)}"));

Console.WriteLine("--- 已写入待确认页 ---");
Console.WriteLine($"草稿编号：{no}");
Console.WriteLine($"状态：{store.Get(no)!.Status}");

// ============ 语音转写方法 ============
static async Task<string> TranscribeAsync(string baseUrl, string key, string asrModel, string audioPath)
{
    // 端点写到版本段，SDK/HttpClient 自己拼 /audio/transcriptions。
    // 智谱的 GLM-ASR 走它自己的端点，按各家文档填 ASR_BASE_URL。
    var endpoint = baseUrl.TrimEnd('/') + "/audio/transcriptions";

    using var http = new HttpClient { Timeout = TimeSpan.FromMinutes(3) };
    http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", key);

    using var form = new MultipartFormDataContent();
    using var stream = File.OpenRead(audioPath);
    using var file = new StreamContent(stream);
    var ext = Path.GetExtension(audioPath).ToLowerInvariant();
    file.Headers.ContentType = new MediaTypeHeaderValue(ext == ".mp3" ? "audio/mpeg" : "audio/wav");
    // 第三个参数是文件名，服务端靠它判断格式，不能省。
    form.Add(file, "file", Path.GetFileName(audioPath));
    form.Add(new StringContent(asrModel), "model");

    using var resp = await http.PostAsync(endpoint, form);
    var body = await resp.Content.ReadAsStringAsync();
    if (!resp.IsSuccessStatusCode)
        throw new InvalidOperationException($"ASR 返回 {(int)resp.StatusCode}：{body}");

    using var doc = JsonDocument.Parse(body);
    return doc.RootElement.GetProperty("text").GetString() ?? "";
}
