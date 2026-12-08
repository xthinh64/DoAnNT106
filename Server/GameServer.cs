using System.Net.Security;
using System.Security.Authentication;
using System.Security.Cryptography.X509Certificates;
using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;
using System.Text.Json;
using MySqlConnector;
using OnlineChessGame.Network;

namespace OnlineChessGame.Server;

public sealed class GameServer : IAsyncDisposable
{
    private readonly TcpListener _listener;
    private long nextClientNumber;
    private IOperationalLog? log;
    private readonly SslStreamCertificateContext certificate;
    private readonly GameSessions sessions;
    private readonly GameWorkerPool? workers;
    private readonly IAuthService? auth;
    private readonly DurableMatches? durable;
    private readonly RoomManager _roomManager = new();
    private readonly ConcurrentDictionary<string, ClientSession> _clients = new();
    private readonly ConcurrentDictionary<TcpClient, Task> connections = new();
    private readonly SemaphoreSlim slots = new(256);
    private readonly CancellationTokenSource _stop = new();
    private readonly object lifecycleGate = new();
    private Task? startupTask;
    private Task? disposalTask;
    private bool disposing;
    private CancellationTokenRegistration lifetimeCancellation;
    private Task? _acceptLoop;
    private Task? matchMonitor;
    private sealed class UserResumeLock
    {
        public SemaphoreSlim Gate { get; } = new(1, 1);
        public int RefCount;
    }
    private readonly object _resumeGatesLock = new();
    private readonly Dictionary<int, UserResumeLock> _resumeGates = new();

    public int Port => ((IPEndPoint)_listener.LocalEndpoint).Port;
    public int ClientCount => _clients.Count;
    public int ConnectionCount => connections.Count;

    public GameServer(IPAddress bindAddress, X509Certificate2 certificate, GameSessions sessions, int port = 9000)
        : this(bindAddress, SslStreamCertificateContext.Create(certificate, null, offline: true), sessions, port)
    {
    }

    private GameServer(IPAddress bindAddress, SslStreamCertificateContext certificate, GameSessions sessions, int port)
    {
        this.certificate = certificate;
        this.sessions = sessions;
        _listener = new TcpListener(bindAddress, port);
    }

    public GameServer(IPAddress bindAddress, SslStreamCertificateContext certificate, GameSessions sessions,
        IAuthService auth, GameWorkerPool workers, int port = 8888, IMatchStore? matchStore = null, TimeSpan? reconnectWindow = null) : this(bindAddress, certificate, sessions, port)
    {
        this.auth = auth;
        log = auth as IOperationalLog;
        _roomManager = new RoomManager(log);
        this.workers = workers;
        if (matchStore is not null) durable = new DurableMatches(matchStore, workers, reconnectWindow, log);
    }

    // Compatibility for synchronous callers. Run the entire async operation off the
    // caller's synchronization context; WinForms callers should await StartAsync.
    public void Start(CancellationToken ct = default) =>
        Task.Run(() => StartAsync(ct), CancellationToken.None).GetAwaiter().GetResult();

    // One startup attempt per server; repeated calls share its outcome and the
    // first caller's lifetime token. Disposal prevents any later startup.
    public Task StartAsync(CancellationToken ct = default)
    {
        lock (lifecycleGate)
        {
            ObjectDisposedException.ThrowIf(disposing, this);
            return startupTask ??= StartCoreAsync(ct);
        }
    }

    private async Task StartCoreAsync(CancellationToken ct)
    {
        lifetimeCancellation = ct.Register(() => _stop.Cancel());
        try
        {
            // No game or auth request can race the startup scan. Bound only the
            // recovery phase, not the lifetime of the successfully started server.
            using var startup = CancellationTokenSource.CreateLinkedTokenSource(_stop.Token);
            startup.CancelAfter(TimeSpan.FromSeconds(30));
            if (durable is not null)
                await durable.RecoverOnStartupAsync(startup.Token).ConfigureAwait(false);
            startup.Token.ThrowIfCancellationRequested();
            _listener.Start(128);
            _acceptLoop = Task.Run(() => AcceptLoopAsync(_stop.Token));
            if (durable is not null)
                matchMonitor = Task.Run(() => durable.RunAsync(_roomManager, _stop.Token));
        }
        catch
        {
            _stop.Cancel();
            _listener.Stop();
            durable?.StopRecovery();
            throw;
        }
    }

    private async Task AcceptLoopAsync(CancellationToken ct)
    {
        try
        {
            while (!ct.IsCancellationRequested)
            {
                var tcp = await _listener.AcceptTcpClientAsync(ct);
                if (!slots.Wait(0)) { tcp.Dispose(); continue; }
                var task = HandleClientAsync(tcp, ct);
                connections[tcp] = task;
                _ = task.ContinueWith(_ =>
                {
                    slots.Release();
                    connections.TryRemove(tcp, out var ignored);
                }, CancellationToken.None, TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
            }
        }
        catch (Exception ex) when (ex is OperationCanceledException or SocketException or ObjectDisposedException)
        {
        }
    }

    private async Task HandleClientAsync(TcpClient tcp, CancellationToken ct)
    {
        ClientSession? session = null;
        long number = 0;

        try
        {
            using var tls = new SslStream(tcp.GetStream(), false);
            using var handshake = CancellationTokenSource.CreateLinkedTokenSource(ct);
            handshake.CancelAfter(TimeSpan.FromSeconds(10));
            await tls.AuthenticateAsServerAsync(new SslServerAuthenticationOptions
            {
                ServerCertificateContext = certificate,
                EnabledSslProtocols = SslProtocols.Tls12 | SslProtocols.Tls13
            }, handshake.Token);
            string? ticket;
            if (auth is not null)
            {
                var request = await GameWire.ReadAsync<GatewayRequest>(tls, handshake.Token);
                if (request?.Version != GatewayRequest.CurrentVersion) return;
                switch (request.Operation)
                {
                    case "auth" when request.Auth is { } login:
                        var result = await auth.HandleAsync(login, handshake.Token);
                        if (result is { Success: true, Player: { } profile } && login.Action == "signin")
                            result = result with { SessionToken = sessions.CreateSession(profile) };
                        await GameWire.WriteAsync(tls, result, handshake.Token);
                        return;
                    case "ticket":
                        await GameWire.WriteAsync(tls, new GameTicket(sessions.IssueTicket(request.Token)), handshake.Token);
                        return;
                    case "game":
                        ticket = request.Token;
                        break;
                    default:
                        return;
                }
            }
            else
            {
                var login = await GameWire.ReadAsync<GamePacket>(tls, handshake.Token);
                ticket = login?.Type == PacketType.AUTHENTICATE ? login.Payload : null;
            }
            number = Interlocked.Increment(ref nextClientNumber);
            OperationalLog.Write(log, $"client.connected Client #{number}");
            var player = ticket is not null ? sessions.Consume(ticket) : null;
            if (player is null)
            {
                OperationalLog.Write(log, $"client.auth_rejected Client #{number}");
                await GameWire.WriteAsync(tls, new GamePacket(PacketType.ERROR, Payload: "Phiên game không hợp lệ. Đăng nhập lại."), handshake.Token);
                return;
            }
            player = await sessions.RefreshAsync(player, handshake.Token);
            session = new ClientSession(tcp, tls) { Username = player.Username, Player = player, ClientNumber = number };
            _clients[session.SessionId] = session;
            OperationalLog.Write(log, $"client.authenticated {session.LogIdentity}");
            await session.SendAsync(new GamePacket(PacketType.AUTHENTICATED, Player: player), handshake.Token);

            if (durable is not null)
            {
                await RunWithUserResumeLockAsync(player.UserId,
                    () => durable.TryResumePlayerAsync(session, _roomManager, ct), ct);
            }

            using var lifetime = CancellationTokenSource.CreateLinkedTokenSource(ct);
            lifetime.CancelAfter(TimeSpan.FromHours(8));
            ct = lifetime.Token;
            while (!ct.IsCancellationRequested && tcp.Connected)
            {
                var packet = await GameWire.ReadAsync<GamePacket>(session.Stream, ct);
                if (packet is null) break;


                await RoutePacketAsync(session, packet, ct);
            }
        }
        catch (Exception)
        {
        }
        finally
        {
            try
            {
                if (session is not null)
                {
                    session.Disconnecting = true;
                    _clients.TryRemove(session.SessionId, out _);

                    var currentRoom = _roomManager.GetRoom(session.CurrentRoomId);
                    if (currentRoom is not null && currentRoom.RemoveSpectator(session))
                    {
                        // Khách thoát đột ngột: đã xóa khỏi danh sách xem, không động vào ván đấu
                    }
                    else if (durable is not null && !_stop.IsCancellationRequested)
                        await durable.DisconnectAsync(session, _roomManager, _stop.Token);
                    else if (durable is null)
                        await _roomManager.RemoveClientAsync(session, notifyOpponent: true);
                }
            }
            finally
            {
                try
                {
                    if (number != 0) OperationalLog.Write(log, $"client.disconnected Client #{number} user={session?.Player?.UserId} session={session?.SessionId}");
                }
                finally { tcp.Dispose(); }
            }
        }
    }

    private async Task RoutePacketAsync(ClientSession session, GamePacket packet, CancellationToken ct)
    {
        switch (packet.Type)
        {
            case PacketType.FIND_MATCH:
                {
                    if (!string.IsNullOrEmpty(session.CurrentRoomId) || packet.GameMode is not ("CHESS" or "CARO")) return;
                    session.Player = await sessions.RefreshAsync(session.Player!, ct);
                    session.Elo = packet.GameMode == "CARO" ? session.Player!.CaroElo : session.Player!.ChessElo;

                    var room = _roomManager.EnqueueOrMatch(session, packet.GameMode, distinctAccounts: durable is not null, queueAttemptId: packet.QueueAttemptId);
                    if (room is not null)
                    {
                        bool matchFoundSent = false;
                        if (workers is not null)
                        {
                            try
                            {
                                var worker = await workers.OpenRoomAsync(room, ct);
                                if (room.Player1.Disconnecting || !room.Player1.Tcp.Connected ||
                                    room.Player2.Disconnecting || !room.Player2.Tcp.Connected ||
                                    !room.AttachWorker(worker))
                                {
                                    worker.Dispose();
                                    await AbortUnreadyRoomAsync(room);
                                    return;
                                }
                                if (durable is not null)
                                {
                                    using var start = CancellationTokenSource.CreateLinkedTokenSource(ct);
                                    start.CancelAfter(TimeSpan.FromSeconds(5));
                                    await room.MatchGate.WaitAsync(start.Token);
                                    bool abortedBeforeStart = false;
                                    try
                                    {
                                        if (room.Closing || room.Worker is null ||
                                            room.Player1.Disconnecting || !room.Player1.Tcp.Connected ||
                                            room.Player2.Disconnecting || !room.Player2.Tcp.Connected)
                                        {
                                            abortedBeforeStart = true;
                                        }
                                        else
                                        {
                                            await durable.StartAsync(room, start.Token);
                                            room.LogAdmission();
                                            room.MarkReady();
                                            await SendMatchFoundAsync(room, _stop.Token);
                                            matchFoundSent = true;
                                        }
                                    }
                                    finally { room.MatchGate.Release(); }
                                    if (abortedBeforeStart)
                                    {
                                        await AbortUnreadyRoomAsync(room);
                                        return;
                                    }
                                }
                            }
                            catch (Exception ex) when (ex is IOException or MySqlConnector.MySqlException or OperationCanceledException)
                            {
                                bool notify = room.TryMarkStartupAborted();
                                _roomManager.RemoveUnreadyRoom(room);
                                if (!notify || _stop.IsCancellationRequested) return;
                                var unavailable = new GamePacket(PacketType.ERROR, GameMode: room.GameMode,
                                    Payload: ex is MySqlConnector.MySqlException
                                        ? "Kho lưu trận đang lỗi. Liên hệ quản trị viên."
                                        : "Game server đang bận hoặc bảo trì. Vui lòng tìm trận lại.");
                                await NotifyConnectedPlayersAsync(room, unavailable, _stop.Token);
                                return;
                            }
                        }
                        if (!matchFoundSent)
                        {
                            if (!room.TryMarkReady())
                            {
                                await AbortUnreadyRoomAsync(room);
                                return;
                            }
                            if (durable is null) room.LogAdmission();
                            await SendMatchFoundAsync(room, _stop.Token);
                        }
                    }
                    break;
                }

            case PacketType.CANCEL_MATCH:
                {
                    _roomManager.CancelQueue(session);
                    break;
                }

            case PacketType.MOVE:
            case PacketType.CHAT:
            case PacketType.SURRENDER:
            case PacketType.DRAW_REQUEST:
            case PacketType.DRAW_RESPONSE:
                {
                    var room = _roomManager.GetRoom(session.CurrentRoomId);
                    if (room is null || (durable is not null && packet.RoomId != room.RoomId) ||
                        !await room.WaitUntilReadyAsync(ct)) return;

                    // CHẶN QUYỀN KHÁCH: Khách chỉ được xem, không được đi cờ / đầu hàng / cầu hòa
                    if (room.IsSpectator(session))
                    {
                        if (packet.Type != PacketType.CHAT)
                            await session.SendAsync(new GamePacket(PacketType.ERROR, Payload: "Chế độ khách không thể thao tác trên bàn cờ."), ct);
                        return;
                    }

                    if (durable is not null)
                    {
                        if (packet.Type == PacketType.CHAT) await durable.RelayAsync(room, session, packet, ct);
                        else await durable.HandleAsync(room, session, packet with { Payload = packet.Payload ?? "" }, _roomManager, ct);
                        return;
                    }

                    var opponent = room.GetOpponent(session);
                    var message = packet with { Sender = session.Username, RoomId = room.RoomId, GameMode = room.GameMode };
                    if (workers is not null)
                    {
                        var worker = room.Worker;
                        if (worker is null) return;
                        try
                        {
                            var forwarded = await worker.RelayAsync(message with { Sender = session.SessionId }, ct);
                            message = forwarded with { Sender = session.Username };
                        }
                        catch (Exception ex) when (ex is IOException or InvalidDataException or SocketException or InvalidOperationException or OperationCanceledException)
                        {
                            ct.ThrowIfCancellationRequested();
                            await session.SendAsync(new GamePacket(PacketType.ERROR, Payload: "Mất kết nối tới game worker."), ct);
                            await _roomManager.RemoveClientAsync(session, notifyOpponent: true);
                            return;
                        }
                    }
                    await opponent.SendAsync(message, ct);
                    // Đẩy bản sao nước đi / chat sang channel riêng của khán giả (không chặn đấu thủ)
                    room.EnqueueSpectatorBroadcast(message);
                    break;
                }

            case PacketType.LEAVE_ROOM:
                {
                    if (string.IsNullOrEmpty(session.CurrentRoomId))
                        return;

                    // Nếu là khách đang xem thì chỉ rời phòng xem, không kết thúc trận của 2 người chơi
                    if (_roomManager.GetRoom(session.CurrentRoomId) is { } spectatingRoom &&
                        (string.IsNullOrEmpty(packet.RoomId) || packet.RoomId == spectatingRoom.RoomId) &&
                        spectatingRoom.RemoveSpectator(session))
                    {
                        await session.SendAsync(new GamePacket(PacketType.LEAVE_SPECTATE, RoomId: spectatingRoom.RoomId), ct);
                        return;
                    }

                    if (durable is not null && packet.RoomId == session.CurrentRoomId &&
                        await durable.LeavePendingAsync(session, _roomManager, ct)) return;
                    if (durable is not null && _roomManager.GetRoom(session.CurrentRoomId) is { } room)
                    {
                        if (packet.RoomId != room.RoomId ||
                            (!ReferenceEquals(room.Player1, session) && !ReferenceEquals(room.Player2, session))) return;
                        await durable.LeaveAsync(room, session, _roomManager, ct);
                        return;
                    }
                    if (string.IsNullOrEmpty(packet.RoomId) || packet.RoomId == session.CurrentRoomId)
                        await _roomManager.RemoveClientAsync(session, notifyOpponent: true);
                    break;
                }

            // 1. Lấy bảng xếp hạng Top 5 Elo cao nhất
            case PacketType.GET_LEADERBOARD:
                {
                    string mode = string.IsNullOrWhiteSpace(packet.GameMode)
                        ? "CHESS"
                        : packet.GameMode.Trim().ToUpperInvariant();
                    if (mode is not ("CHESS" or "CARO" or "ALL"))
                    {
                        await session.SendAsync(new GamePacket(
                            Type: PacketType.ERROR,
                            Sender: "LEADERBOARD",
                            GameMode: mode,
                            Payload: "Chế độ bảng xếp hạng không hợp lệ."
                        ), ct);
                        break;
                    }

                    IReadOnlyList<LeaderboardEntry> top;
                    try
                    {
                        using var leaderboardTimeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
                        leaderboardTimeout.CancelAfter(TimeSpan.FromSeconds(5));
                        top = auth is ILeaderboardReader reader
                            ? await reader.GetTopEloAsync(mode, 5, leaderboardTimeout.Token)
                            : Array.Empty<LeaderboardEntry>();
                    }
                    catch (Exception ex) when ((ex is MySqlException or InvalidOperationException or TimeoutException or ArgumentException or OperationCanceledException) && !ct.IsCancellationRequested)
                    {
                        OperationalLog.Write(log, $"leaderboard.error mode={mode} {session.LogIdentity}");
                        await session.SendAsync(new GamePacket(
                            Type: PacketType.ERROR,
                            Sender: "LEADERBOARD",
                            GameMode: mode,
                            Payload: "Dịch vụ bảng xếp hạng tạm thời không khả dụng."
                        ), ct);
                        break;
                    }

                    await session.SendAsync(new GamePacket(
                        Type: PacketType.LEADERBOARD_DATA,
                        GameMode: mode,
                        Leaderboard: top
                    ), ct);
                    break;
                }

            // 2. Lấy danh sách các phòng đang hoạt động
            case PacketType.GET_ACTIVE_ROOMS:
                {
                    var activeRooms = FitActiveRoomsToFrame(_roomManager.GetActiveRoomInfos());
                    await session.SendAsync(new GamePacket(
                        Type: PacketType.ACTIVE_ROOMS_DATA,
                        Rooms: activeRooms
                    ), ct);
                    break;
                }

            // 3. Khách xin vào xem một phòng đang hoạt động
            case PacketType.SPECTATE_ROOM:
                {
                    _roomManager.CancelQueue(session); // Đảm bảo thoát hàng chờ trước khi kiểm tra CurrentRoomId
                    if (!string.IsNullOrEmpty(session.CurrentRoomId))
                    {
                        await session.SendAsync(new GamePacket(PacketType.ERROR, Payload: "Bạn đang ở trong một phòng khác."), ct);
                        return;
                    }

                    var targetRoom = _roomManager.GetRoom(packet.RoomId);

                    if (targetRoom is null || targetRoom.IsClosed || targetRoom.Closing || !targetRoom.IsReady || targetRoom.State?.Result is not null)
                    {
                        await session.SendAsync(new GamePacket(PacketType.ERROR, Payload: "Phòng không tồn tại hoặc trận đấu đã kết thúc."), ct);
                        return;
                    }

                    if (!targetRoom.TryJoinSpectator(session, enqueueInitialState: true, distinctAccounts: durable is not null))
                    {
                        await session.SendAsync(new GamePacket(PacketType.ERROR, Payload: "Không thể vào xem phòng này (phòng đã đầy hoặc không hợp lệ)."), ct);
                        return;
                    }
                    break;
                }

            // 4. Khách chủ động rời phòng xem
            case PacketType.LEAVE_SPECTATE:
                {
                    var room = _roomManager.GetRoom(session.CurrentRoomId);
                    if (room is not null)
                        room.RemoveSpectator(session);

                    await session.SendAsync(new GamePacket(PacketType.LEAVE_SPECTATE, RoomId: packet.RoomId), ct);
                    break;
                }
        }
    }

    private async Task RunWithUserResumeLockAsync(int userId, Func<Task> action, CancellationToken ct)
    {
        UserResumeLock entry;
        lock (_resumeGatesLock)
        {
            if (!_resumeGates.TryGetValue(userId, out entry!))
            {
                entry = new UserResumeLock();
                _resumeGates[userId] = entry;
            }
            entry.RefCount++;
        }

        bool entered = false;
        try
        {
            await entry.Gate.WaitAsync(ct);
            entered = true;
            await action();
        }
        finally
        {
            if (entered) entry.Gate.Release();
            bool shouldDispose = false;
            lock (_resumeGatesLock)
            {
                entry.RefCount--;
                if (entry.RefCount == 0)
                {
                    _resumeGates.Remove(userId);
                    shouldDispose = true;
                }
            }
            if (shouldDispose) entry.Gate.Dispose();
        }
    }

    private static Task SendMatchFoundAsync(GameRoom room, CancellationToken ct) =>
        Task.WhenAll(
            room.Player1.SendAsync(new GamePacket(
                PacketType.MATCH_FOUND,
                Sender: room.Player2.Username,
                RoomId: room.RoomId,
                GameMode: room.GameMode,
                Payload: $"FIRST|{room.Player2.Elo}", State: room.State, QueueAttemptId: room.Player1QueueAttemptId
            ), ct),
            room.Player2.SendAsync(new GamePacket(
                PacketType.MATCH_FOUND,
                Sender: room.Player1.Username,
                RoomId: room.RoomId,
                GameMode: room.GameMode,
                Payload: $"SECOND|{room.Player1.Elo}", State: room.State, QueueAttemptId: room.Player2QueueAttemptId
            ), ct));

    private static Task NotifyConnectedPlayersAsync(GameRoom room, GamePacket packet, CancellationToken ct)
    {
        var sends = new List<Task>(2);
        if (!room.Player1.Disconnecting && room.Player1.Tcp.Connected)
            sends.Add(room.Player1.SendAsync(packet, ct));
        if (!room.Player2.Disconnecting && room.Player2.Tcp.Connected)
            sends.Add(room.Player2.SendAsync(packet, ct));
        return sends.Count > 0 ? Task.WhenAll(sends) : Task.CompletedTask;
    }

    private async Task AbortUnreadyRoomAsync(GameRoom room)
    {
        _roomManager.RemoveUnreadyRoom(room);
        if (_stop.IsCancellationRequested || !room.TryMarkStartupAborted()) return;

        var notice = new GamePacket(
            PacketType.ERROR,
            GameMode: room.GameMode,
            Payload: "Đối thủ đã ngắt kết nối khi tạo phòng. Vui lòng tìm trận lại.");
        await NotifyConnectedPlayersAsync(room, notice, _stop.Token);
    }

    internal static IReadOnlyList<ActiveRoomInfo> FitActiveRoomsToFrame(IReadOnlyList<ActiveRoomInfo> rooms)
    {
        if (rooms.Count == 0) return rooms;
        if (JsonSerializer.SerializeToUtf8Bytes(new GamePacket(Type: PacketType.ACTIVE_ROOMS_DATA, Rooms: rooms)).Length <= GameWire.MaxFrame)
            return rooms;

        int lo = 0, hi = rooms.Count - 1, best = 0;
        while (lo <= hi)
        {
            int mid = lo + (hi - lo) / 2;
            var candidate = mid == 0 ? Array.Empty<ActiveRoomInfo>() : rooms.Take(mid).ToArray();
            int bytes = JsonSerializer.SerializeToUtf8Bytes(new GamePacket(Type: PacketType.ACTIVE_ROOMS_DATA, Rooms: candidate)).Length;
            if (bytes <= GameWire.MaxFrame)
            {
                best = mid;
                lo = mid + 1;
            }
            else
            {
                hi = mid - 1;
            }
        }
        return best == 0 ? Array.Empty<ActiveRoomInfo>() : rooms.Take(best).ToArray();
    }

    public ValueTask DisposeAsync()
    {
        lock (lifecycleGate)
        {
            disposing = true;
            return new ValueTask(disposalTask ??= DisposeCoreAsync());
        }
    }

    private async Task DisposeCoreAsync()
    {
        _stop.Cancel();
        // Startup owns recovery cleanup and may still use _stop in its catch.
        // Observe its failure here; StartAsync remains responsible for reporting it.
        if (startupTask is not null)
        {
            try { await startupTask.ConfigureAwait(false); }
            catch { }
        }
        _listener.Stop();
        if (_acceptLoop is not null)
            await _acceptLoop;
        foreach (var tcp in connections.Keys) tcp.Dispose();
        await Task.WhenAll(connections.Values);
        if (matchMonitor is not null) await matchMonitor;
        durable?.StopRecovery();
        foreach (var room in _roomManager.ActiveRooms()) room.Close();
        lifetimeCancellation.Dispose();
        _stop.Dispose();
    }
}
