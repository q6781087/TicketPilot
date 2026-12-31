using ScenarioContracts;
using CostLedger;

Console.OutputEncoding = System.Text.Encoding.UTF8;

var sink = ReportSink.For("25", "成本账单：把调用审计升级成按租户出账",
    "token 计量 / 按模型计价 / 按租户汇总 / 预算告警 / 账本持久化", useMock: false);
var report = await CostLedgerRunner.RunAsync(sink);
ConsoleRenderer.Write(report);
