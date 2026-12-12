using System.IO.Pipes;
using System.Text;
using Asher.Patching.RichPresence;

namespace Asher.Services.Tests;

public sealed class DiscordIpcTransportTests
{
    [Fact]
    public async Task Connect_and_send_success_use_simulated_pipe()
    {
        if (!OperatingSystem.IsWindows())
            return;

        var prefix = "asher-test-" + Guid.NewGuid().ToString("N") + "-";
        using var server = CreateServer(prefix);
        var serverTask = RunServer(
            server,
            _ => """{"cmd":"SET_ACTIVITY","evt":null,"data":{"details":"Exploring Dust"},"nonce":"1"}""");

        var transport = new DiscordIpcTransport(
            applicationId: "123",
            processId: 456,
            pipeNamePrefix: prefix);

        Assert.True(transport.Connect());
        var result = transport.Send(new PresenceActivity("Exploring Dust", "The Glade", null));

        Assert.True(result.Success);
        Assert.Equal(PresenceSendStatus.Sent, result.Status);
        await serverTask.WaitAsync(TimeSpan.FromSeconds(2));
        transport.Disconnect();
    }

    [Fact]
    public async Task Explicit_discord_error_is_rejected_and_keeps_connection()
    {
        if (!OperatingSystem.IsWindows())
            return;

        var prefix = "asher-test-" + Guid.NewGuid().ToString("N") + "-";
        using var server = CreateServer(prefix);
        var serverTask = RunServer(
            server,
            _ => """{"cmd":"SET_ACTIVITY","evt":"ERROR","data":{"code":4000,"message":"invalid activity"},"nonce":"1"}""");

        var transport = new DiscordIpcTransport(
            applicationId: "123",
            processId: 456,
            pipeNamePrefix: prefix);

        Assert.True(transport.Connect());
        var result = transport.Send(new PresenceActivity("Exploring Dust", "The Glade", null));

        Assert.False(result.Success);
        Assert.Equal(PresenceSendStatus.Rejected, result.Status);
        Assert.Contains("invalid activity", result.Error ?? string.Empty);
        Assert.True(transport.IsConnected);
        await serverTask.WaitAsync(TimeSpan.FromSeconds(2));
        transport.Disconnect();
    }

    [Fact]
    public async Task Closed_pipe_is_a_transport_failure()
    {
        if (!OperatingSystem.IsWindows())
            return;

        var prefix = "asher-test-" + Guid.NewGuid().ToString("N") + "-";
        using var server = CreateServer(prefix);
        var serverTask = RunServer(server, closeAfterHandshake: true);

        var transport = new DiscordIpcTransport(
            applicationId: "123",
            processId: 456,
            pipeNamePrefix: prefix);

        Assert.True(transport.Connect());
        var result = transport.Send(new PresenceActivity("Exploring Dust", "The Glade", null));

        Assert.False(result.Success);
        Assert.Equal(PresenceSendStatus.TransportFailure, result.Status);
        Assert.False(transport.IsConnected);
        await serverTask.WaitAsync(TimeSpan.FromSeconds(2));
    }

    private static NamedPipeServerStream CreateServer(string prefix) =>
        new(prefix + "0", PipeDirection.InOut, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous);

    private static Task RunServer(
        NamedPipeServerStream server,
        Func<string, string>? responseFactory = null,
        bool closeAfterHandshake = false)
    {
        return Task.Run(async () =>
        {
            await server.WaitForConnectionAsync();
            var handshake = ReadFrame(server);
            Assert.Contains("client_id", handshake);
            WriteFrame(server, 1, """{"cmd":"DISPATCH","evt":"READY","data":{"v":1},"nonce":null}""");

            if (closeAfterHandshake)
            {
                server.Dispose();
                return;
            }

            var request = ReadFrame(server);
            Assert.Contains("SET_ACTIVITY", request);
            var response = responseFactory?.Invoke(request)
                ?? """{"cmd":"SET_ACTIVITY","evt":null,"data":{},"nonce":"1"}""";
            WriteFrame(server, 1, response);
        });
    }

    private static string ReadFrame(Stream stream)
    {
        var header = new byte[8];
        ReadExactly(stream, header, 0, header.Length);
        var length = BitConverter.ToInt32(header, 4);
        var payload = new byte[length];
        ReadExactly(stream, payload, 0, length);
        return Encoding.UTF8.GetString(payload);
    }

    private static void ReadExactly(Stream stream, byte[] buffer, int offset, int count)
    {
        var total = 0;
        while (total < count)
        {
            var read = stream.Read(buffer, offset + total, count - total);
            if (read <= 0)
                throw new EndOfStreamException();
            total += read;
        }
    }

    private static void WriteFrame(Stream stream, int opcode, string json)
    {
        var payload = Encoding.UTF8.GetBytes(json);
        var header = new byte[8];
        BitConverter.TryWriteBytes(header.AsSpan(0, 4), opcode);
        BitConverter.TryWriteBytes(header.AsSpan(4, 4), payload.Length);
        stream.Write(header, 0, header.Length);
        stream.Write(payload, 0, payload.Length);
        stream.Flush();
    }
}
