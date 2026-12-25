using ScenarioContracts;
using ThinBase;

var sink = ReportSink.For("20", "一个智能体不需要底座，三个就需要",
    "薄底座边界：三智能体只写业务、改规则一处生效、接入第 4 个零改动", useMock: false);
var report = await ThinBaseRunner.RunAsync(sink);
ConsoleRenderer.Write(report);
