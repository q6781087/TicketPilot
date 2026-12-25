using ScenarioContracts;
using ModelGateway;

var useMock = args.Contains("--mock");
var sink = ReportSink.For("21", "一个 IChatClient，对上多个模型",
    "模型网关：主备兜底故障转移 + 按车间限流与计量", useMock);
var report = await ModelGatewayRunner.RunAsync(sink, useMock);
ConsoleRenderer.Write(report);
