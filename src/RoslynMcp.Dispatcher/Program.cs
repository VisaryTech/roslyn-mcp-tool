using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using ModelContextProtocol.Server;
using RoslynMcp.Dispatcher.Config;
using RoslynMcp.Dispatcher.Routing;

// CRITICAL: all logs only to stderr!
Console.Error.WriteLine("[Dispatcher] Starting MCP Roslyn Tool...");

var config = new DispatcherConfig();

// Detect Worker DLL
try
{
    config.AutoDetectWorkerPath();
    Console.Error.WriteLine($"[Dispatcher] Worker DLL: {config.WorkerDllPath}");
}
catch (Exception ex)
{
    Console.Error.WriteLine($"[Dispatcher] FATAL: {ex.Message}");
    Console.Error.WriteLine("[Dispatcher] Build Worker first: dotnet build src/RoslynMcp.Worker");
    return 1;
}

// Environment variables
if (Environment.GetEnvironmentVariable("ROSLYN_MCP_WORKER_TIMEOUT") is { } timeout)
    config.WorkerCommandTimeoutMs = int.Parse(timeout);
if (Environment.GetEnvironmentVariable("ROSLYN_MCP_LOG_LEVEL") is { } logLevel)
    Console.Error.WriteLine($"[Dispatcher] Log level: {logLevel}");

// Create dependencies
var resolver = new SdkVersionResolver(config.DotnetRoot, config.SdkOverrides);
var workerManager = new WorkerProcessManager(resolver, config, Console.Error);

Console.Error.WriteLine($"[Dispatcher] Found {resolver.GetInstalledSdks().Count} SDKs:");
foreach (var sdk in resolver.GetInstalledSdks())
    Console.Error.WriteLine($"  - {sdk.Version}");

// Start MCP server
var builder = Host.CreateApplicationBuilder(args);

builder.Logging.ClearProviders();
builder.Logging.AddConsole(opts =>
{
    opts.LogToStandardErrorThreshold = LogLevel.Trace; // ALL to stderr
});

builder.Services.AddSingleton(config);
builder.Services.AddSingleton(resolver);
builder.Services.AddSingleton(workerManager);

builder.Services
    .AddMcpServer()
    .WithStdioServerTransport()
    .WithToolsFromAssembly();

var app = builder.Build();

Console.Error.WriteLine("[Dispatcher] MCP server starting on stdio...");

try
{
    await app.RunAsync();
}
finally
{
    Console.Error.WriteLine("[Dispatcher] Shutting down Workers...");
    await workerManager.DisposeAsync();
}

return 0;
