using System.IO;
using System.Net;
using System.Net.Sockets;
using Yamb.Application.DTOs;
using Yamb.Application.Exceptions;
using Yamb.Application.Interfaces;
using Yamb.Domain.Exceptions;

namespace Yamb.Presentation.Wpf.Lan;

public sealed class LanHostServer : IAsyncDisposable
{
    private readonly IGameService _gameService;
    private readonly string _hostName;
    private readonly TcpListener _listener;
    private readonly CancellationTokenSource _cts = new();
    private readonly TaskCompletionSource<string> _guestHello = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly TaskCompletionSource<Guid> _gameReady = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private Task? _acceptTask;
    private TcpClient? _client;
    private Guid _gameId;

    public LanHostServer(IGameService gameService, string hostName)
    {
        _gameService = gameService;
        _hostName = hostName;
        _listener = new TcpListener(IPAddress.Any, 0);
        _listener.Start();
        Port = ((IPEndPoint)_listener.LocalEndpoint).Port;
    }

    public int Port { get; }
    public Task<string> GuestHello => _guestHello.Task;

    public void Start()
    {
        _acceptTask = Task.Run(AcceptLoopAsync);
    }

    public void SetGame(Guid gameId)
    {
        _gameId = gameId;
        _gameReady.TrySetResult(gameId);
    }

    private async Task AcceptLoopAsync()
    {
        try
        {
            _client = await _listener.AcceptTcpClientAsync(_cts.Token);
            _listener.Stop();
            using NetworkStream stream = _client.GetStream();

            var hello = await LanJson.ReadAsync<LanHello>(stream, _cts.Token);
            if (hello is null || hello.Kind != "yamb-lan" || hello.ProtocolVersion != 1)
            {
                await LanJson.WriteAsync(stream, new LanWelcome { Ok = false, Error = "Incompatible client." }, _cts.Token);
                return;
            }

            string guestName = string.IsNullOrWhiteSpace(hello.PlayerName) ? "Guest" : hello.PlayerName.Trim();
            _guestHello.TrySetResult(guestName);

            // Wait until host creates the game (so we can include real gameId).
            var gameId = await _gameReady.Task.WaitAsync(_cts.Token);

            await LanJson.WriteAsync(stream, new LanWelcome
            {
                Ok = true,
                GameId = gameId,
                PlayerIndex = 1,
                HostName = _hostName,
                GuestName = guestName
            }, _cts.Token);

            while (!_cts.IsCancellationRequested)
            {
                LanRequest? request;
                try
                {
                    request = await LanJson.ReadAsync<LanRequest>(stream, _cts.Token);
                }
                catch (IOException)
                {
                    break;
                }
                catch (OperationCanceledException)
                {
                    break;
                }

                if (request is null) break;
                LanResponse response = await HandleAsync(request);
                await LanJson.WriteAsync(stream, response, _cts.Token);
            }
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception ex)
        {
            _guestHello.TrySetException(ex);
            _gameReady.TrySetException(ex);
        }
    }

    private async Task<LanResponse> HandleAsync(LanRequest request)
    {
        try
        {
            if (request.GameId != _gameId)
                return Error(request, "Invalid game.");

            switch (request.Method)
            {
                case LanMethod.Ping:
                    return new LanResponse { Id = request.Id, Ok = true };
                case LanMethod.GetGame:
                    return Ok(request, await _gameService.GetGameAsync(request.GameId));
                case LanMethod.RollDice:
                    return Ok(request, await _gameService.RollDiceAsync(request.GameId, request.PlayerIndex));
                case LanMethod.ToggleHold:
                    return Ok(request, await _gameService.ToggleHoldAsync(request.GameId, request.PlayerIndex, request.DieIndex));
                case LanMethod.Announce:
                    return Ok(request, await _gameService.AnnounceAsync(request.GameId, request.PlayerIndex, request.Row));
                case LanMethod.WriteScore:
                    return Ok(request, await _gameService.WriteScoreAsync(request.GameId, request.PlayerIndex, request.Column, request.Row));
                case LanMethod.GetAvailableMoves:
                    return Moves(request, await _gameService.GetAvailableMovesAsync(request.GameId, request.PlayerIndex));
                case LanMethod.GetAnnouncementCandidates:
                    return Moves(request, await _gameService.GetAnnouncementCandidatesAsync(request.GameId, request.PlayerIndex));
                default:
                    return Error(request, "Unknown request.");
            }
        }
        catch (Exception ex) when (ex is DomainException or GameException or ArgumentException or InvalidOperationException)
        {
            return Error(request, ex.Message);
        }
        catch (Exception ex)
        {
            return Error(request, "Server error: " + ex.Message);
        }
    }

    private static LanResponse Ok(LanRequest request, GameDto game) =>
        new() { Id = request.Id, Ok = true, Game = game };

    private static LanResponse Moves(LanRequest request, IReadOnlyList<AvailableMoveDto> moves) =>
        new() { Id = request.Id, Ok = true, Moves = moves.ToList() };

    private static LanResponse Error(LanRequest request, string message) =>
        new() { Id = request.Id, Ok = false, Error = message };

    public async ValueTask DisposeAsync()
    {
        _cts.Cancel();
        try { _listener.Stop(); } catch { }
        try { _client?.Close(); } catch { }
        if (_acceptTask is not null)
        {
            try { await _acceptTask; } catch { }
        }
        _cts.Dispose();
        _client?.Dispose();
    }
}
