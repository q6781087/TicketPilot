using AgentRuntime;
using ScenarioContracts;

Console.OutputEncoding = System.Text.Encoding.UTF8;

var sink = ReportSink.For("23", "运行时：一个宿主托管多个智能体",
    "会话 / 待办 / 压缩 / 审批统一走 Harness 中间件", args.Contains("--mock"));
var report = await AgentRuntimeRunner.RunAsync(sink, useMock: args.Contains("--mock"));
ConsoleRenderer.Write(report);
