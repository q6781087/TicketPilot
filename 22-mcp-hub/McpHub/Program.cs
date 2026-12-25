using ScenarioContracts;
using McpHub;

var useMock = args.Contains("--mock");
var sink = ReportSink.For("22", "MCP 注册中心：把只读 Server 变成 MCP Hub",
    "注册/按角色发现/策略二次校验/审计，接真实 AI 端到端", useMock);
var report = await McpHubRunner.RunAsync(sink, useMock);
ConsoleRenderer.Write(report);
