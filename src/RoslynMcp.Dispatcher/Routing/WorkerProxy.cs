using System.Diagnostics;
using System.IO.Pipes;
using System.Text.Json;
using RoslynMcp.Contracts.IPC;

namespace RoslynMcp.Dispatcher.Routing;

/// <summary>
/// Прокси для одного Worker-процесса. Управляет запуском процесса и IPC через Named Pipe.
/// </summary>
public sealed class WorkerProxy : IAsyncDisposable
{
    private Process? _process;
    private NamedPipeClientStream? _pipe;
    private readonly string _sdkMajor;
    private readonly string _sdkPath;
    private readonly string _workerDllPath;
    private readonly int _connectTimeoutMs;
    private readonly TextWriter _logger;
    private readonly SemaphoreSlim _sendLock = new(1, 1);
    private string? _pipeName;

    public string SdkMajor => _sdkMajor;
    public bool IsRunning => _process is { HasExited: false };
    public DateTime LastUsed { get; private set; } = DateTime.UtcNow;

    public WorkerProxy(string sdkMajor, string sdkPath, string workerDllPath,
        int connectTimeoutMs, TextWriter logger)
    {
        _sdkMajor = sdkMajor;
        _sdkPath = sdkPath;
        _workerDllPath = workerDllPath;
        _connectTimeoutMs = connectTimeoutMs;
        _logger = logger;
    }

    public async Task StartAsync(CancellationToken ct)
    {
        _pipeName = $"roslyn-mcp-worker-{_sdkMajor}-{Guid.NewGuid():N}";

        _logger.WriteLine($"[WorkerProxy] Starting Worker SDK {_sdkMajor} (pipe: {_pipeName})");

        _process = new Process
        {
            StartInfo = new ProcessStartInfo
            {
                FileName = "dotnet",
                Arguments = $"exec \"{_workerDllPath}\" " +
                           $"--pipe-name \"{_pipeName}\" " +
                           $"--sdk-path \"{_sdkPath}\" " +
                           $"--sdk-version \"{_sdkMajor}\"",
                UseShellExecute = false,
                RedirectStandardError = true,
                CreateNoWindow = true
            }
        };

        // Переменные окружения для MSBuild
        _process.StartInfo.Environment["MSBUILD_EXE_PATH"] =
            Path.Combine(_sdkPath, "MSBuild.dll");
        _process.StartInfo.Environment["MSBuildSDKsPath"] =
            Path.Combine(_sdkPath, "Sdks");
        _process.StartInfo.Environment["MSBuildEnableWorkloadResolver"] = "false";

        // DOTNET_ROOT нужен для SDK 3.1 — без него не находятся runtime packs
        var dotnetRoot = Environment.GetEnvironmentVariable("DOTNET_ROOT")
            ?? Path.GetFullPath(Path.Combine(_sdkPath, "..", ".."));
        _process.StartInfo.Environment["DOTNET_ROOT"] = dotnetRoot;

        _process.ErrorDataReceived += (_, e) =>
        {
            if (e.Data != null)
                _logger.WriteLine($"[Worker-{_sdkMajor}] {e.Data}");
        };

        _process.Start();
        _process.BeginErrorReadLine();

        // Подключиться к Named Pipe
        _pipe = new NamedPipeClientStream(".", _pipeName,
            PipeDirection.InOut, PipeOptions.Asynchronous);

        try
        {
            await _pipe.ConnectAsync(_connectTimeoutMs, ct);
            _logger.WriteLine($"[WorkerProxy] Connected to Worker SDK {_sdkMajor}");
        }
        catch (TimeoutException)
        {
            _logger.WriteLine($"[WorkerProxy] TIMEOUT connecting to Worker SDK {_sdkMajor}");
            await DisposeAsync();
            throw;
        }

        // Ping-проверка
        var pong = await SendAsync(IpcMessage.CreatePing(), ct);
        if (pong?.Type != IpcMessageType.Pong)
        {
            _logger.WriteLine($"[WorkerProxy] Ping failed for Worker SDK {_sdkMajor}");
            await DisposeAsync();
            throw new InvalidOperationException("Worker did not respond to ping");
        }

        _logger.WriteLine($"[WorkerProxy] Worker SDK {_sdkMajor} ready!");
    }

    /// <summary>
    /// Отправить команду Worker'у и получить ответ.
    /// Thread-safe: запросы сериализуются через SemaphoreSlim.
    /// </summary>
    public async Task<WorkerResponse> SendCommandAsync(
        WorkerRequest request, int timeoutMs, CancellationToken ct)
    {
        LastUsed = DateTime.UtcNow;

        await _sendLock.WaitAsync(ct);
        try
        {
            var message = IpcMessage.CreateRequest(
                Guid.NewGuid().ToString("N"),
                request);

            using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            cts.CancelAfter(timeoutMs);

            var response = await SendAsync(message, cts.Token);

            if (response == null)
                return WorkerResponse.Fail("No response from Worker (connection closed)");

            if (response.Type == IpcMessageType.Error)
                return WorkerResponse.Fail(response.Error ?? "Worker error");

            if (response.Payload == null)
                return WorkerResponse.Fail("Empty payload from Worker");

            return response.Payload.Value.Deserialize<WorkerResponse>()
                ?? WorkerResponse.Fail("Failed to deserialize Worker response");
        }
        finally
        {
            _sendLock.Release();
        }
    }

    private async Task<IpcMessage?> SendAsync(IpcMessage message, CancellationToken ct)
    {
        if (_pipe == null || !_pipe.IsConnected)
            throw new InvalidOperationException("Worker pipe not connected");

        await IpcProtocol.WriteMessageAsync(_pipe, message, ct);
        return await IpcProtocol.ReadMessageAsync(_pipe, ct);
    }

    public async ValueTask DisposeAsync()
    {
        try
        {
            if (_pipe is { IsConnected: true })
            {
                try
                {
                    await IpcProtocol.WriteMessageAsync(_pipe, IpcMessage.CreateShutdown());
                    await Task.Delay(500);
                }
                catch { }
            }

            _pipe?.Dispose();
            _pipe = null;

            if (_process is { HasExited: false })
            {
                _process.Kill(entireProcessTree: true);
                await _process.WaitForExitAsync();
            }
            _process?.Dispose();
            _process = null;
        }
        catch (Exception ex)
        {
            _logger.WriteLine($"[WorkerProxy] Dispose error: {ex.Message}");
        }

        _sendLock.Dispose();
    }
}
