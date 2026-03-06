using System;
using System.Buffers;
using System.IO;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace RoslynMcp.Contracts.IPC;

/// <summary>
/// Протокол IPC: length-prefixed JSON через любой Stream.
/// Формат: [4 bytes LE length][UTF-8 JSON payload]
/// </summary>
public static class IpcProtocol
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = false,
        DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull
    };

    private const int MaxMessageSize = 50 * 1024 * 1024; // 50 MB

    /// <summary>
    /// Записать сообщение в поток.
    /// </summary>
    public static async Task WriteMessageAsync(
        Stream stream, IpcMessage message, CancellationToken ct = default)
    {
        var json = JsonSerializer.SerializeToUtf8Bytes(message, JsonOptions);

        if (json.Length > MaxMessageSize)
            throw new InvalidOperationException(
                $"Message too large: {json.Length} bytes (max {MaxMessageSize})");

        var lengthPrefix = BitConverter.GetBytes(json.Length);
        if (!BitConverter.IsLittleEndian)
            Array.Reverse(lengthPrefix);

        await stream.WriteAsync(lengthPrefix, 0, 4, ct).ConfigureAwait(false);
        await stream.WriteAsync(json, 0, json.Length, ct).ConfigureAwait(false);
        await stream.FlushAsync(ct).ConfigureAwait(false);
    }

    /// <summary>
    /// Прочитать сообщение из потока. Возвращает null при EOF.
    /// </summary>
    public static async Task<IpcMessage?> ReadMessageAsync(
        Stream stream, CancellationToken ct = default)
    {
        var lengthBuffer = new byte[4];
        var bytesRead = await ReadExactlyAsync(stream, lengthBuffer, 4, ct)
            .ConfigureAwait(false);

        if (bytesRead == 0)
            return null; // EOF — другая сторона закрыла соединение

        if (bytesRead < 4)
            throw new InvalidOperationException(
                $"Incomplete length prefix: got {bytesRead} bytes");

        if (!BitConverter.IsLittleEndian)
            Array.Reverse(lengthBuffer);

        var length = BitConverter.ToInt32(lengthBuffer, 0);

        if (length <= 0 || length > MaxMessageSize)
            throw new InvalidOperationException(
                $"Invalid message length: {length}");

        var payloadBuffer = ArrayPool<byte>.Shared.Rent(length);
        try
        {
            bytesRead = await ReadExactlyAsync(stream, payloadBuffer, length, ct)
                .ConfigureAwait(false);

            if (bytesRead < length)
                throw new InvalidOperationException(
                    $"Incomplete payload: expected {length}, got {bytesRead}");

            return JsonSerializer.Deserialize<IpcMessage>(
                new ReadOnlySpan<byte>(payloadBuffer, 0, length), JsonOptions);
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(payloadBuffer);
        }
    }

    /// <summary>
    /// Считать ровно count байт из потока. Возвращает 0 при EOF на первом чтении.
    /// </summary>
    private static async Task<int> ReadExactlyAsync(
        Stream stream, byte[] buffer, int count, CancellationToken ct)
    {
        int totalRead = 0;
        while (totalRead < count)
        {
            var read = await stream.ReadAsync(
                buffer, totalRead, count - totalRead, ct).ConfigureAwait(false);

            if (read == 0)
                return totalRead; // EOF

            totalRead += read;
        }
        return totalRead;
    }
}
