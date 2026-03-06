using System.Collections.Concurrent;
using RoslynMcp.Contracts.IPC;
using RoslynMcp.Dispatcher.Config;

namespace RoslynMcp.Dispatcher.Routing;

/// <summary>
/// Управляет пулом Worker-процессов: создание по требованию, кэширование, idle shutdown.
/// </summary>
public sealed class WorkerProcessManager : IAsyncDisposable
{
    private readonly ConcurrentDictionary<string, WorkerProxy> _workers = new();
    private readonly SdkVersionResolver _resolver;
    private readonly DispatcherConfig _config;
    private readonly TextWriter _logger;
    private readonly SemaphoreSlim _createLock = new(1, 1);

    public WorkerProcessManager(SdkVersionResolver resolver, DispatcherConfig config, TextWriter logger)
    {
        _resolver = resolver;
        _config = config;
        _logger = logger;
    }

    /// <summary>
    /// Получить Worker для TFM. Создаёт/запускает Worker-процесс если нужно.
    /// </summary>
    public async Task<WorkerProxy> GetWorkerAsync(string tfm, CancellationToken ct)
    {
        var major = SdkVersionResolver.TfmToSdkMajor(tfm);

        // Проверить кэш
        if (_workers.TryGetValue(major, out var existing) && existing.IsRunning)
            return existing;

        // Создать новый (с блокировкой)
        await _createLock.WaitAsync(ct);
        try
        {
            // Повторная проверка после блокировки
            if (_workers.TryGetValue(major, out existing) && existing.IsRunning)
                return existing;

            // Остановить старый если есть
            if (existing != null)
            {
                _workers.TryRemove(major, out _);
                await existing.DisposeAsync();
            }

            var sdkPath = _resolver.FindSdkPath(major);
            if (sdkPath == null)
                throw new InvalidOperationException(
                    $"SDK for .NET {major} not found. Installed SDKs: " +
                    string.Join(", ", _resolver.GetInstalledSdks().Select(s => s.Version)));

            var proxy = new WorkerProxy(
                major, sdkPath, _config.WorkerDllPath,
                _config.WorkerConnectTimeoutMs, _logger);

            await proxy.StartAsync(ct);
            _workers[major] = proxy;
            return proxy;
        }
        finally
        {
            _createLock.Release();
        }
    }

    /// <summary>
    /// Получить Worker по .csproj файлу.
    /// </summary>
    public async Task<WorkerProxy> GetWorkerForProjectAsync(string csprojPath, CancellationToken ct)
    {
        var tfm = _resolver.ParseTargetFramework(csprojPath);
        return await GetWorkerAsync(tfm, ct);
    }

    /// <summary>
    /// Получить Worker по major-версии SDK (например "3" для .NET Core 3.1).
    /// </summary>
    public async Task<WorkerProxy> GetWorkerForSdkAsync(string sdkMajor, CancellationToken ct)
    {
        var tfm = sdkMajor switch
        {
            "2" => "netcoreapp2.2",
            "3" => "netcoreapp3.1",
            "5" => "net5.0",
            "6" => "net6.0",
            "7" => "net7.0",
            "8" => "net8.0",
            "9" => "net9.0",
            "10" => "net10.0",
            _ => $"net{sdkMajor}.0"
        };
        return await GetWorkerAsync(tfm, ct);
    }

    /// <summary>
    /// Отправить команду Worker'у для конкретного проекта.
    /// Автоматически определяет нужный SDK по .csproj/.sln.
    /// </summary>
    public async Task<WorkerResponse> SendCommandAsync(
        WorkerRequest request, string projectOrSolutionPath, CancellationToken ct)
    {
        // Определить TFM
        string tfm;
        if (projectOrSolutionPath.EndsWith(".sln", StringComparison.OrdinalIgnoreCase))
        {
            // Для solution — используем SDK самого нового runtime-проекта
            // Отфильтровываем netstandard/netframework (они не привязаны к конкретному SDK)
            var tfms = _resolver.ResolveSolutionTfms(projectOrSolutionPath);
            tfm = tfms.Values
                .Where(SdkVersionResolver.IsRuntimeTfm)
                .OrderByDescending(t =>
                {
                    var major = SdkVersionResolver.TfmToSdkMajor(t);
                    return int.TryParse(major, out var num) ? num : 0;
                })
                .FirstOrDefault() ?? "net9.0";
        }
        else
        {
            tfm = _resolver.ParseTargetFramework(projectOrSolutionPath);
        }

        var worker = await GetWorkerAsync(tfm, ct);
        return await worker.SendCommandAsync(request, _config.WorkerCommandTimeoutMs, ct);
    }

    /// <summary>Список запущенных Worker'ов.</summary>
    public IReadOnlyDictionary<string, bool> GetWorkerStatuses()
    {
        return _workers.ToDictionary(
            kv => $"SDK {kv.Key} ({kv.Value.SdkMajor})",
            kv => kv.Value.IsRunning);
    }

    public async ValueTask DisposeAsync()
    {
        foreach (var (_, worker) in _workers)
        {
            await worker.DisposeAsync();
        }
        _workers.Clear();
        _createLock.Dispose();
    }
}
