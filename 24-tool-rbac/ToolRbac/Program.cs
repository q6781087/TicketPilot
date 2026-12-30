using ScenarioContracts;
using ToolRbac;

Console.OutputEncoding = System.Text.Encoding.UTF8;

var sink = ReportSink.For("24", "工具级权限与审批",
    "按人分权限 / 工具风险分级 / 敏感工具分级审批 / 审计账本", useMock: false);
var report = await ToolRbacRunner.RunAsync(sink);
ConsoleRenderer.Write(report);
