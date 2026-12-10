using System.Net.Sockets;

namespace Yamb.Presentation.Wpf.Lan;

public sealed class LanClientConnection : IAsyncDisposable
{
    private readonly TcpClient _client;
    private readonly NetworkStream _stream;
    private readonly SemaphoreSlim _gate = new(1, 1);

    private LanClientConnection(TcpClient client)
    {
        _client = client;
        _stream = client.GetStream();
        _client.ReceiveTimeout = 10000;
        _client.SendTimeout = 10000;
    }

    public static async Task<(LanClientConnection Connection, LanWelcome Welcome)> ConnectAsync(
        string host,
        int port,
        string playerName,
        CancellationToken ct)
    {
        var client = new TcpClient();
        using var connectCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        connectCts.CancelAfter(TimeSpan.FromSeconds(5));
        await client.ConnectAsync(host, port, connectCts.Token);
        var connection = new LanClientConnection(client);
        try
        {
            await LanJson.WriteAsync(connection._stream, new LanHello
            {
                Kind = "yamb-lan",
                ProtocolVersion = 1,
                PlayerName = playerName
            }, connectCts.Token);

            var welcome = await LanJson.ReadAsync<LanWelcome>(connection._stream, connectCts.Token)
                ?? throw new InvalidOperationException("Host did not respond.");
            if (!welcome.Ok)
                throw new InvalidOperationException(welcome.Error ?? "Host rejected the connection.");

            return (connection, welcome);
        }
        catch
        {
            await connection.DisposeAsync();
            throw;
        }
    }

    public async Task<LanResponse> SendAsync(LanRequest request, CancellationToken ct = default)
    {
        await _gate.WaitAsync(ct);
        try
        {
            using var ioCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            ioCts.CancelAfter(TimeSpan.FromSeconds(10));
            await LanJson.WriteAsync(_stream, request, ioCts.Token);
            var response = await LanJson.ReadAsync<LanResponse>(_stream, ioCts.Token)
                ?? throw new InvalidOperationException("No response from host.");
            return response;
        }
        finally
        {
            _gate.Release();
        }
    }

    public async ValueTask DisposeAsync()
    {
        _gate.Dispose();
        await _stream.DisposeAsync();
        _client.Dispose();
    }
}
