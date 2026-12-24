using ThinBase;

var defs = new[] { BusinessAgents.AfterSales(), BusinessAgents.Inspection(), BusinessAgents.SparePart() };

Console.WriteLine("============================================================");
Console.WriteLine(" 场景 A｜没有底座：第一个跑通后，复制给第二、第三个");
Console.WriteLine("============================================================");

var standalone = defs.Select(d => new StandaloneAgent(d)).ToList();
Console.WriteLine($"3 个智能体 = {standalone.Count * 4} 份基础设施（每个自带 注册表/审批/追踪/草稿）");
Console.WriteLine($"审批阈值散落 {standalone.Count} 处：");
foreach (var a in standalone)
    Console.WriteLine($"  {a.Name}：阈值 {a.ApprovalThreshold}");

// 现场需求：把审批门槛从 5000 降到 1000。这需要改 3 处，漏改一处就会漏审批。
Console.WriteLine("\n改规则：门槛 5000 -> 1000（要逐个改 3 个实例）");
standalone[0].ApprovalThreshold = 1000m;
standalone[1].ApprovalThreshold = 1000m;
// 故意漏改 standalone[2]，模拟真实事故
Console.WriteLine("  售后工单 / 设备巡检已改；备件申领漏改（真实项目里最常见的错）");
foreach (var a in standalone)
{
    var r = a.Run(a.Name == "备件申领" ? "submit_request"
                : a.Name == "设备巡检" ? "submit_inspection" : "submit_workorder",
               new ToolCall("submit", 2000));
    Console.WriteLine($"  {a.Name} 提交 ¥2000 -> {r}");
}

Console.WriteLine();
Console.WriteLine("============================================================");
Console.WriteLine(" 场景 B｜薄底座：三个智能体只写业务，基础设施只有一套");
Console.WriteLine("============================================================");

var host = new AgentHost();
foreach (var d in defs)
    host.Register(d);

Console.WriteLine($"3 个智能体 = 1 套基础设施（注册表 {host.ToolCount} 个工具，审批阈值 {host.ApprovalThreshold} 一处）");
Console.WriteLine("改规则：门槛 5000 -> 1000（只改 1 处）");
host.ApprovalThreshold = 1000m;

var calls = new (string Tool, decimal Amount)[]
{
    ("submit_workorder", 2000),
    ("submit_inspection", 2000),
    ("submit_request", 2000),
};
foreach (var (tool, amount) in calls)
{
    var r = host.Run(tool, new ToolCall(tool, amount));
    Console.WriteLine($"  {r}");
    // 第二轮带人工批准回来，草稿落库
    host.Run(tool, new ToolCall(tool, amount), approved: true);
}
Console.WriteLine($"  追踪 {host.TraceCount} 条，草稿 {host.DraftCount} 条（三个智能体自动共用）");

Console.WriteLine();
Console.WriteLine("============================================================");
Console.WriteLine(" 场景 C｜接入第 4 个智能体：只加业务代码，底座零改动");
Console.WriteLine("============================================================");

var beforeTools = host.ToolCount;
host.Register(BusinessAgents.ToolBorrow());
Console.WriteLine($"  新增业务：1 个 AgentDefinition、2 个 ToolSpec（约 10 行）");
Console.WriteLine($"  底座改动：0 行；工具数 {beforeTools} -> {host.ToolCount}");
Console.WriteLine($"  自动继承：审批阈值 {host.ApprovalThreshold}、追踪、草稿");
Console.WriteLine("  验证：" + host.Run("submit_borrow", new ToolCall("submit_borrow", 2000)));

Console.WriteLine();
Console.WriteLine("============================================================");
Console.WriteLine(" 对照小结");
Console.WriteLine("============================================================");
Console.WriteLine("| 项                     | 各写一遍         | 薄底座               |");
Console.WriteLine("|------------------------|------------------|----------------------|");
Console.WriteLine($"| 基础设施实例（3 个）    | {standalone.Count * 4,4} 份（各 4 个） | 1 套（4 个，共用）   |");
Console.WriteLine("| 改审批规则要动几处      | 3 处（易漏）     | 1 处                 |");
Console.WriteLine("| 接入第 4 个要动几处     | 4 份基础设施 + 业务 | 仅业务代码 1 段      |");
