namespace RoslynMcp.Dispatcher.Config;

public sealed class DispatcherConfig
{
    /// <summary>Корневая директория .NET SDK.</summary>
    public string DotnetRoot { get; set; } =
        Environment.GetEnvironmentVariable("DOTNET_ROOT")
        ?? @"C:\Program Files\dotnet";

    /// <summary>Путь к скомпилированному Worker DLL.</summary>
    public string WorkerDllPath { get; set; } = "";

    /// <summary>Таймаут подключения к Worker (мс).</summary>
    public int WorkerConnectTimeoutMs { get; set; } = 15_000;

    /// <summary>Таймаут выполнения команды Worker'ом (мс). 5 минут для больших solution (200+ проектов).</summary>
    public int WorkerCommandTimeoutMs { get; set; } = 300_000;

    /// <summary>Авто-остановка idle Worker через N минут.</summary>
    public int WorkerIdleTimeoutMinutes { get; set; } = 30;

    /// <summary>
    /// Маппинг TFM → конкретная версия SDK.
    /// Если не указан, используется автоопределение.
    /// </summary>
    public Dictionary<string, string> SdkOverrides { get; set; } = new();

    /// <summary>Найти путь к Worker DLL автоматически (рядом с Dispatcher).</summary>
    public void AutoDetectWorkerPath()
    {
        if (!string.IsNullOrEmpty(WorkerDllPath) && File.Exists(WorkerDllPath))
            return;

        // Worker собран рядом: ../RoslynMcp.Worker/bin/Debug/net9.0/RoslynMcp.Worker.dll
        var dispatcherDir = AppContext.BaseDirectory;
        var candidates = new[]
        {
            Path.Combine(dispatcherDir, "..", "..", "..", "..",
                "RoslynMcp.Worker", "bin", "Debug", "net9.0", "RoslynMcp.Worker.dll"),
            Path.Combine(dispatcherDir, "..", "..", "..", "..",
                "RoslynMcp.Worker", "bin", "Release", "net9.0", "RoslynMcp.Worker.dll"),
            Path.Combine(dispatcherDir, "RoslynMcp.Worker.dll"),
        };

        WorkerDllPath = candidates
            .Select(Path.GetFullPath)
            .FirstOrDefault(File.Exists)
            ?? throw new FileNotFoundException(
                "Cannot find RoslynMcp.Worker.dll. Build Worker first: dotnet build src/RoslynMcp.Worker");
    }
}
