using System.IO;
using System.Threading.Tasks;
using RoslynMcp.Contracts.IPC;
using Xunit;

namespace RoslynMcp.Tests;

public class IpcProtocolTests
{
    [Fact]
    public async Task WriteAndRead_RoundTrip_Success()
    {
        using var stream = new MemoryStream();
        var original = IpcMessage.CreateRequest("test-1", new { foo = "bar" });

        await IpcProtocol.WriteMessageAsync(stream, original);
        stream.Position = 0;

        var received = await IpcProtocol.ReadMessageAsync(stream);

        Assert.NotNull(received);
        Assert.Equal("test-1", received!.Id);
        Assert.Equal(IpcMessageType.Request, received.Type);
    }

    [Fact]
    public async Task ReadFromEmptyStream_ReturnsNull()
    {
        using var stream = new MemoryStream();
        var result = await IpcProtocol.ReadMessageAsync(stream);
        Assert.Null(result);
    }

    [Fact]
    public async Task MultipleMessages_AllDelivered()
    {
        using var stream = new MemoryStream();

        await IpcProtocol.WriteMessageAsync(stream, IpcMessage.CreatePing());
        await IpcProtocol.WriteMessageAsync(stream, IpcMessage.CreatePong());
        await IpcProtocol.WriteMessageAsync(stream,
            IpcMessage.CreateError("err-1", "test error"));

        stream.Position = 0;

        var msg1 = await IpcProtocol.ReadMessageAsync(stream);
        var msg2 = await IpcProtocol.ReadMessageAsync(stream);
        var msg3 = await IpcProtocol.ReadMessageAsync(stream);

        Assert.Equal(IpcMessageType.Ping, msg1!.Type);
        Assert.Equal(IpcMessageType.Pong, msg2!.Type);
        Assert.Equal(IpcMessageType.Error, msg3!.Type);
        Assert.Equal("test error", msg3.Error);
    }
}
