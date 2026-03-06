using RoslynMcp.Worker;

// Все логи — ТОЛЬКО в stderr!
var logger = Console.Error;

// Парсинг аргументов: --pipe-name <name> --sdk-path <path> --sdk-version <version>
string? pipeName = null;
string? sdkPath = null;
string? sdkVersion = null;

for (int i = 0; i < args.Length - 1; i++)
{
    switch (args[i])
    {
        case "--pipe-name": pipeName = args[++i]; break;
        case "--sdk-path": sdkPath = args[++i]; break;
        case "--sdk-version": sdkVersion = args[++i]; break;
    }
}

if (string.IsNullOrEmpty(pipeName))
{
    logger.WriteLine("ERROR: --pipe-name is required");
    logger.WriteLine("Usage: RoslynMcp.Worker --pipe-name <name> --sdk-path <path> --sdk-version <ver>");
    return 1;
}

logger.WriteLine($"[Worker] Starting: pipe={pipeName}, sdk={sdkVersion ?? "auto"}, path={sdkPath ?? "auto"}");

// Шаг 1: Зарегистрировать MSBuild SDK (ДО любого using Microsoft.CodeAnalysis!)
try
{
    SdkBootstrapper.Initialize(sdkPath, sdkVersion);
    logger.WriteLine($"[Worker] MSBuild registered successfully");
}
catch (Exception ex)
{
    logger.WriteLine($"[Worker] FATAL: MSBuild registration failed: {ex.Message}");
    return 2;
}

// Шаг 2: Запустить IPC-хост (Named Pipe server)
using var cts = new CancellationTokenSource();
Console.CancelKeyPress += (_, e) => { e.Cancel = true; cts.Cancel(); };

try
{
    var host = new WorkerHost(pipeName, logger);
    await host.RunAsync(cts.Token);
    return 0;
}
catch (OperationCanceledException)
{
    logger.WriteLine("[Worker] Shutting down gracefully");
    return 0;
}
catch (Exception ex)
{
    logger.WriteLine($"[Worker] FATAL: {ex}");
    return 3;
}
