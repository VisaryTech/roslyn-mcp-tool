using System.Diagnostics;
using System.IO.Pipes;
using System.Text.Json;
using RoslynMcp.Contracts.IPC;

namespace RoslynMcp.Worker;

/// <summary>
/// Named Pipe сервер — принимает подключение от Dispatcher, обрабатывает сообщения.
/// </summary>
public sealed class WorkerHost
{
    private readonly string _pipeName;
    private readonly TextWriter _logger;
    private readonly CommandDispatcher _dispatcher;

    public WorkerHost(string pipeName, TextWriter logger)
    {
        _pipeName = pipeName;
        _logger = logger;
        _dispatcher = new CommandDispatcher(logger);
    }

    public async Task RunAsync(CancellationToken ct)
    {
        _logger.WriteLine($"[WorkerHost] Creating Named Pipe server: {_pipeName}");

        using var pipeServer = new NamedPipeServerStream(
            _pipeName,
            PipeDirection.InOut,
            1, // maxConnections
            PipeTransmissionMode.Byte,
            PipeOptions.Asynchronous);

        _logger.WriteLine("[WorkerHost] Waiting for Dispatcher connection...");
        await pipeServer.WaitForConnectionAsync(ct);
        _logger.WriteLine("[WorkerHost] Dispatcher connected!");

        try
        {
            await MessageLoopAsync(pipeServer, ct);
        }
        finally
        {
            _dispatcher.Dispose();
            _logger.WriteLine("[WorkerHost] Message loop ended");
        }
    }

    private async Task MessageLoopAsync(NamedPipeServerStream pipe, CancellationToken ct)
    {
        while (!ct.IsCancellationRequested && pipe.IsConnected)
        {
            IpcMessage? message;
            try
            {
                message = await IpcProtocol.ReadMessageAsync(pipe, ct);
            }
            catch (OperationCanceledException) { break; }
            catch (IOException ex)
            {
                _logger.WriteLine($"[WorkerHost] Pipe read error: {ex.Message}");
                break;
            }

            if (message == null)
            {
                _logger.WriteLine("[WorkerHost] EOF — Dispatcher disconnected");
                break;
            }

            IpcMessage response;
            switch (message.Type)
            {
                case IpcMessageType.Ping:
                    response = IpcMessage.CreatePong();
                    response.Id = message.Id;
                    break;

                case IpcMessageType.Shutdown:
                    _logger.WriteLine("[WorkerHost] Shutdown requested");
                    return;

                case IpcMessageType.Request:
                    response = await HandleRequestAsync(message, ct);
                    break;

                default:
                    response = IpcMessage.CreateError(message.Id, $"Unknown message type: {message.Type}");
                    break;
            }

            try
            {
                await IpcProtocol.WriteMessageAsync(pipe, response, ct);
            }
            catch (IOException ex)
            {
                _logger.WriteLine($"[WorkerHost] Pipe write error: {ex.Message}");
                break;
            }
        }
    }

    private async Task<IpcMessage> HandleRequestAsync(IpcMessage message, CancellationToken ct)
    {
        var sw = Stopwatch.StartNew();
        try
        {
            var request = message.Payload?.Deserialize<WorkerRequest>();
            if (request == null)
                return IpcMessage.CreateError(message.Id, "Invalid request payload");

            _logger.WriteLine($"[WorkerHost] Command: {request.Command}");

            var result = await _dispatcher.HandleAsync(request, ct);
            result.ElapsedMs = sw.ElapsedMilliseconds;
            result.MemoryMb = Math.Round(
                GC.GetTotalMemory(false) / 1024.0 / 1024.0, 1);

            return IpcMessage.CreateResponse(message.Id, result);
        }
        catch (Exception ex)
        {
            _logger.WriteLine($"[WorkerHost] Error: {ex}");
            return IpcMessage.CreateError(message.Id, ex.Message);
        }
    }
}
