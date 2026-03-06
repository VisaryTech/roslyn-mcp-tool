using System;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace RoslynMcp.Contracts.IPC;

/// <summary>
/// Конверт IPC-сообщения между Dispatcher и Worker.
/// Сериализуется в JSON, передаётся через Named Pipe с length-prefix.
/// </summary>
public sealed class IpcMessage
{
    [JsonPropertyName("id")]
    public string Id { get; set; } = Guid.NewGuid().ToString("N");

    [JsonPropertyName("type")]
    public IpcMessageType Type { get; set; }

    [JsonPropertyName("payload")]
    public JsonElement? Payload { get; set; }

    [JsonPropertyName("error")]
    public string? Error { get; set; }

    [JsonPropertyName("timestamp")]
    public DateTimeOffset Timestamp { get; set; } = DateTimeOffset.UtcNow;

    public static IpcMessage CreateRequest(string id, object payload)
    {
        return new IpcMessage
        {
            Id = id,
            Type = IpcMessageType.Request,
            Payload = JsonSerializer.SerializeToElement(payload)
        };
    }

    public static IpcMessage CreateResponse(string requestId, object payload)
    {
        return new IpcMessage
        {
            Id = requestId,
            Type = IpcMessageType.Response,
            Payload = JsonSerializer.SerializeToElement(payload)
        };
    }

    public static IpcMessage CreateError(string requestId, string error)
    {
        return new IpcMessage
        {
            Id = requestId,
            Type = IpcMessageType.Error,
            Error = error
        };
    }

    public static IpcMessage CreatePing() =>
        new() { Type = IpcMessageType.Ping };

    public static IpcMessage CreatePong() =>
        new() { Type = IpcMessageType.Pong };

    public static IpcMessage CreateShutdown() =>
        new() { Type = IpcMessageType.Shutdown };
}

public enum IpcMessageType
{
    Request = 0,
    Response = 1,
    Error = 2,
    Ping = 3,
    Pong = 4,
    Shutdown = 5
}
