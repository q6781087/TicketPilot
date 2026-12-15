using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using CsvMcp.Server;

var csvPath = Path.Combine(AppContext.BaseDirectory, "data", "equipment-export.csv");
var import = CsvImporter.Load(csvPath);

var builder = Host.CreateApplicationBuilder(args);
builder.Services.AddSingleton(import);
builder.Services
    .AddMcpServer()
    .WithStdioServerTransport()
    .WithTools<EquipmentTools>();

// stdout 是 MCP 协议通道；导入报告也走 stderr，避免污染协议。
builder.Logging.AddConsole(options =>
{
    options.LogToStandardErrorThreshold = LogLevel.Trace;
});

await builder.Build().RunAsync();
