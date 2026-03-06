using System.Diagnostics;
using System.IO.Pipes;
using System.Text.Json;
using RoslynMcp.Contracts.IPC;
using RoslynMcp.Contracts.Constants;
using Xunit;
using Xunit.Abstractions;

namespace RoslynMcp.Tests;

/// <summary>
/// Integration tests: launch a real Worker process and communicate via Named Pipe.
/// </summary>
public class WorkerIntegrationTests : IAsyncLifetime
{
    private readonly ITestOutputHelper _output;
    private Process? _workerProcess;
    private NamedPipeClientStream? _pipe;
    private readonly string _pipeName = $"test-worker-{Guid.NewGuid():N}";

    private const string WorkerDllRelativePath =
        @"..\..\..\..\..\src\RoslynMcp.Worker\bin\Debug\net9.0\RoslynMcp.Worker.dll";
    private const string DotnetSdkPath = @"C:\Program Files\dotnet\sdk";

    public WorkerIntegrationTests(ITestOutputHelper output)
    {
        _output = output;
    }

    public async Task InitializeAsync()
    {
        var workerDll = Path.GetFullPath(
            Path.Combine(AppContext.BaseDirectory, WorkerDllRelativePath));
        _output.WriteLine($"Worker DLL: {workerDll}");
        Assert.True(File.Exists(workerDll), $"Worker DLL not found: {workerDll}");

        // Start Worker with SDK 9
        var sdk9Path = Directory.GetDirectories(DotnetSdkPath, "9.*")
            .OrderByDescending(d => d).FirstOrDefault();
        _output.WriteLine($"SDK 9 path: {sdk9Path}");
        Assert.NotNull(sdk9Path);

        _workerProcess = new Process
        {
            StartInfo = new ProcessStartInfo
            {
                FileName = "dotnet",
                Arguments = $"exec \"{workerDll}\" --pipe-name \"{_pipeName}\" " +
                           $"--sdk-path \"{sdk9Path}\" --sdk-version \"9\"",
                UseShellExecute = false,
                RedirectStandardError = true,
                CreateNoWindow = true
            }
        };

        _workerProcess.ErrorDataReceived += (_, e) =>
        {
            if (e.Data != null) _output.WriteLine($"[Worker] {e.Data}");
        };

        _workerProcess.Start();
        _workerProcess.BeginErrorReadLine();

        _pipe = new NamedPipeClientStream(".", _pipeName,
            PipeDirection.InOut, PipeOptions.Asynchronous);

        await _pipe.ConnectAsync(10_000);
        _output.WriteLine("Connected to Worker pipe");
    }

    public async Task DisposeAsync()
    {
        if (_pipe is { IsConnected: true })
        {
            try { await IpcProtocol.WriteMessageAsync(_pipe, IpcMessage.CreateShutdown()); }
            catch { }
        }
        _pipe?.Dispose();

        if (_workerProcess is { HasExited: false })
        {
            _workerProcess.Kill();
            await _workerProcess.WaitForExitAsync();
        }
        _workerProcess?.Dispose();
    }

    [Fact]
    public async Task Ping_ReturnsPong()
    {
        var ping = IpcMessage.CreatePing();
        await IpcProtocol.WriteMessageAsync(_pipe!, ping);

        var pong = await IpcProtocol.ReadMessageAsync(_pipe!);

        Assert.NotNull(pong);
        Assert.Equal(IpcMessageType.Pong, pong!.Type);
    }

    [Fact]
    public async Task GetStatus_ReturnsInfo()
    {
        var response = await SendCommandAsync(WorkerCommands.GetStatus);

        Assert.True(response.Success);
        Assert.NotNull(response.Text);
        _output.WriteLine($"Status: {response.Text}");
    }

    // Helper
    private async Task<WorkerResponse> SendCommandAsync(
        string command, Action<WorkerRequest>? configure = null)
    {
        var request = new WorkerRequest { Command = command };
        configure?.Invoke(request);

        var msg = IpcMessage.CreateRequest(Guid.NewGuid().ToString("N"), request);
        await IpcProtocol.WriteMessageAsync(_pipe!, msg);

        var responseMsg = await IpcProtocol.ReadMessageAsync(_pipe!);
        Assert.NotNull(responseMsg);
        Assert.Equal(IpcMessageType.Response, responseMsg!.Type);

        var response = responseMsg.Payload!.Value.Deserialize<WorkerResponse>();
        Assert.NotNull(response);
        return response!;
    }
}
