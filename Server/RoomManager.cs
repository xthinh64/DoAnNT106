using System.Collections.Concurrent;
using System.Net.Sockets;
using System.Threading.Channels;
using OnlineChessGame.Network;

namespace OnlineChessGame.Server;

public sealed class ClientSession
{
    internal volatile bool Disconnecting;
    public long ClientNumber { get; init; }
    public string LogIdentity => $"Client #{ClientNumber} user={Player?.UserId} session={SessionId} name={OperationalLog.Safe(Username)}";
    public string SessionId { get; } = Guid.NewGuid().ToString("N")[..8];
    public string Username { get; set; } = "Player";
    public int Elo { get; set; } = 600;
    private volatile string currentRoomId = string.Empty;
    public string CurrentRoomId
    {
        get => currentRoomId;
        set => currentRoomId = value;
    }
    public TcpClient Tcp { get; }
    public Stream Stream { get; }
    public PlayerProfile? Player { get; set; }
    private readonly SemaphoreSlim _writeLock = new(1, 1);

    public ClientSession(TcpClient tcp, Stream stream)
    {
        Tcp = tcp;
        Stream = stream;
    }

    public async Task SendAsync(GamePacket packet, CancellationToken ct = default)
    {
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(ct);
        deadline.CancelAfter(TimeSpan.FromSeconds(3));
        bool entered = false;
        try
        {
            await _writeLock.WaitAsync(deadline.Token);
            entered = true;
            if (Tcp.Connected)
                await GameWire.WriteAsync(Stream, packet, deadline.Token);
        }
        catch (Exception ex) when (ex is IOException or SocketException or ObjectDisposedException or
            InvalidDataException or OperationCanceledException)
        {
            // A timed-out frame may be only partially written.
            if (entered || !ct.IsCancellationRequested) Tcp.Dispose();
        }
        finally
        {
            if (entered) _writeLock.Release();
        }
    }
}

public sealed class GameRoom
{
    internal bool LoggedAdmission { get; set; }
    internal IOperationalLog? Log { get; set; }
    private int terminalLogged;
    private int startupAbortedNotified;
    internal void LogEvent(string kind) => OperationalLog.Write(Log, $"{kind} room={OperationalLog.Safe(RoomId)} game={OperationalLog.Safe(GameMode)} first=({Player1.LogIdentity}) second=({Player2.LogIdentity})");
    internal bool TryMarkStartupAborted() => !IsReady && Interlocked.Exchange(ref startupAbortedNotified, 1) == 0;
    internal void LogAdmission()
    {
        lock (workerGate)
        {
            if (closed || Closing || Recovering || Player1.Disconnecting || Player2.Disconnecting ||
                Player1.CurrentRoomId != RoomId || Player2.CurrentRoomId != RoomId || LoggedAdmission) return;
            LoggedAdmission = true;
            LogEvent("room.created");
        }
    }
    internal void LogTerminal(MatchState? terminalState = null, string? causeCode = null)
    {
        var current = terminalState ?? state;
        if (current is not { Result: { } result }) return;
        if (Interlocked.Exchange(ref terminalLogged, 1) != 0) return;
        string resolvedCause = OperationalLog.Safe(string.IsNullOrWhiteSpace(causeCode)
            ? DurableMatches.ResolveCauseCode(current)
            : causeCode);
        OperationalLog.Write(Log,
            $"room.ended room={OperationalLog.Safe(RoomId)} game={OperationalLog.Safe(GameMode)} first=({Player1.LogIdentity}) second=({Player2.LogIdentity}) cause_code={resolvedCause} result={OperationalLog.Safe(result)} generation={current.Generation} revision={current.Revision}");
    }
    private readonly object workerGate = new();
    private readonly TaskCompletionSource<bool> ready = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private WorkerRoom? worker;
    private bool closed;
    private volatile MatchState? state;
    private volatile bool closing;
    internal SemaphoreSlim MatchGate { get; } = new(1, 1);
    internal MatchState? State { get => state; set => state = value; }
    internal bool NeedsReload { get; set; }
    internal bool Recovering { get; set; }
    internal long? RecoveryStartedAt { get; set; }
    internal string? RecoveryMessage { get; set; }
    internal bool Closing { get => closing; set => closing = value; }
    internal bool IsClosed { get { lock (workerGate) return closed; } }
    internal WorkerRoom? Worker { get { lock (workerGate) return worker; } }
    internal Task<bool> WaitUntilReadyAsync(CancellationToken ct) => ready.Task.WaitAsync(ct);
    internal bool IsReady => ready.Task.IsCompletedSuccessfully && ready.Task.Result;
    internal void MarkReady() => ready.TrySetResult(true);
    internal bool TryMarkReady()
    {
        lock (workerGate)
        {
            if (closed || closing || Player1.Disconnecting || Player2.Disconnecting ||
                !Player1.Tcp.Connected || !Player2.Tcp.Connected)
                return false;
            return ready.TrySetResult(true);
        }
    }

    internal void SetRecoverySnapshot(MatchState? state, bool recovering, long? recoveryStartedAt, string? recoveryMessage, GamePacket? spectatorBroadcast = null)
    {
        lock (workerGate)
        {
            if (state is not null) State = state;
            Recovering = recovering;
            RecoveryStartedAt = recoveryStartedAt;
            RecoveryMessage = recoveryMessage;
            if (spectatorBroadcast is not null)
                EnqueueSpectatorBroadcastLocked(spectatorBroadcast);
        }
    }

    internal void UpdateStateAndEnqueueSpectators(MatchState state, GamePacket spectatorBroadcast)
    {
        lock (workerGate)
        {
            State = state;
            EnqueueSpectatorBroadcastLocked(spectatorBroadcast);
        }
    }

    internal bool TryGetActiveRoomInfo(out ActiveRoomInfo info)
    {
        lock (workerGate)
        {
            if (closed || Closing || !IsReady || State?.Result is not null)
            {
                info = default!;
                return false;
            }
            info = new ActiveRoomInfo(
                RoomId: RoomId,
                GameMode: GameMode,
                Player1: Player1.Username,
                Player1Elo: Player1.Elo,
                Player2: Player2.Username,
                Player2Elo: Player2.Elo,
                SpectatorCount: _spectators.Count,
                IsRecovering: Recovering);
            return true;
        }
    }

    internal bool AttachWorker(WorkerRoom value)
    {
        lock (workerGate)
        {
            if (closed) return false;
            worker?.Dispose();
            worker = value;
            return true;
        }
    }

    internal void DetachWorker()
    {
        lock (workerGate)
        {
            worker?.Dispose();
            worker = null;
        }
    }

    internal void Close(bool logExit = false, GamePacket? spectatorNotice = null)
    {
        lock (workerGate)
        {
            if (logExit && !closed && LoggedAdmission) LogEvent("room.exited");
            closed = true;
            Closing = true;
            ready.TrySetResult(false);
            worker?.Dispose();
            worker = null;

            GamePacket? effectiveNotice = spectatorNotice ?? (State?.Result is not null
                ? new GamePacket(PacketType.STATE, RoomId: RoomId, GameMode: GameMode,
                    State: State with { ObservedAt = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() })
                : null);

            foreach (var sub in _spectators.Values)
            {
                if (sub.Session.CurrentRoomId == RoomId) sub.Session.CurrentRoomId = string.Empty;
                if (effectiveNotice is not null)
                    sub.TerminalNotice = effectiveNotice;
                sub.Channel.Writer.TryComplete();
            }
            _spectators.Clear();
        }
    }

    public required string RoomId { get; init; }
    public required string GameMode { get; init; }
    public required ClientSession Player1 { get; set; } // Đi trước (Trắng / X)
    public required ClientSession Player2 { get; set; } // Đi sau (Đen / O)
    public string? Player1QueueAttemptId { get; init; }
    public string? Player2QueueAttemptId { get; init; }

    public ClientSession GetOpponent(ClientSession me) =>
        me.SessionId == Player1.SessionId ? Player2 : Player1;

    // ================= QUẢN LÝ KHÁN GIẢ (CÔ LẬP BẰNG CHANNEL RIÊNG) =================
    public const int MaxSpectatorsPerRoom = 20;
    private const int SpectatorQueueCapacity = 16;

    private sealed class SpectatorSubscription(ClientSession session, Channel<GamePacket> channel)
    {
        public ClientSession Session { get; } = session;
        public Channel<GamePacket> Channel { get; } = channel;
        public volatile GamePacket? TerminalNotice;
    }

    private readonly ConcurrentDictionary<string, SpectatorSubscription> _spectators = new();

    public int SpectatorCount => _spectators.Count;

    public bool IsSpectator(ClientSession session) =>
        _spectators.ContainsKey(session.SessionId);

    // Thêm khách vào phòng (chặn nếu phòng đã đóng, kết thúc, đủ giới hạn hoặc là đấu thủ)
    public bool AddSpectator(ClientSession session, int maxSpectators = MaxSpectatorsPerRoom, bool distinctAccounts = false) =>
        TryJoinSpectator(session, enqueueInitialState: false, maxSpectators: maxSpectators, distinctAccounts: distinctAccounts);

    public bool TryJoinSpectator(ClientSession session, bool enqueueInitialState = true, int maxSpectators = MaxSpectatorsPerRoom, bool distinctAccounts = false)
    {
        SpectatorSubscription sub;
        GamePacket? initialJoined = null;
        GamePacket? initialRecovering = null;
        lock (workerGate)
        {
            if (closed || Closing || !IsReady || State?.Result is not null) return false;
            if (ReferenceEquals(Player1, session) || ReferenceEquals(Player2, session)) return false;
            if (distinctAccounts && session.Player is not null &&
                (session.Player.UserId == Player1.Player?.UserId || session.Player.UserId == Player2.Player?.UserId))
                return false;
            if (!_spectators.ContainsKey(session.SessionId) && _spectators.Count >= maxSpectators) return false;

            if (_spectators.TryGetValue(session.SessionId, out var existing))
            {
                existing.Channel.Writer.TryComplete();
            }

            var channel = Channel.CreateBounded<GamePacket>(new BoundedChannelOptions(SpectatorQueueCapacity)
            {
                SingleReader = true,
                SingleWriter = false,
                FullMode = BoundedChannelFullMode.DropOldest
            });
            sub = new SpectatorSubscription(session, channel);

            if (enqueueInitialState)
            {
                long now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
                MatchState? snapshot = State is { } s ? BuildSpectatorSnapshot(s, now) : null;
                initialJoined = new GamePacket(
                    Type: PacketType.SPECTATE_JOINED,
                    Sender: $"{Player1.Username}|{Player2.Username}",
                    RoomId: RoomId,
                    GameMode: GameMode,
                    Payload: $"{Player1.Elo}|{Player2.Elo}",
                    State: snapshot);

                if (Recovering)
                {
                    initialRecovering = new GamePacket(
                        Type: PacketType.RECOVERING,
                        RoomId: RoomId,
                        GameMode: GameMode,
                        Payload: RecoveryMessage ?? "Phòng đang tạm dừng để khôi phục…");
                }
            }

            session.CurrentRoomId = RoomId;
            _spectators[session.SessionId] = sub;
        }

        _ = PumpSpectatorAsync(sub, initialJoined, initialRecovering);
        return true;
    }

    private MatchState BuildSpectatorSnapshot(MatchState state, long now)
    {
        if (Recovering)
        {
            long freezeAt = RecoveryStartedAt ?? now;
            return state with
            {
                FirstMilliseconds = state.Remaining(1, freezeAt),
                SecondMilliseconds = state.Remaining(2, freezeAt),
                TurnStartedAt = now,
                ObservedAt = now
            };
        }
        return state with { ObservedAt = now };
    }

    // Xóa khách khỏi phòng khi khách thoát hoặc mất kết nối (đồng bộ dưới workerGate để tránh TOCTOU)
    public bool RemoveSpectator(ClientSession session) => RemoveSpectatorCore(session, expected: null);

    private bool RemoveSpectatorCore(ClientSession session, SpectatorSubscription? expected)
    {
        lock (workerGate)
        {
            if (!_spectators.TryGetValue(session.SessionId, out var current)) return false;
            if (expected is not null && !ReferenceEquals(current, expected)) return false;
            _spectators.TryRemove(session.SessionId, out _);
            if (session.CurrentRoomId == RoomId)
                session.CurrentRoomId = string.Empty;
            current.Channel.Writer.TryComplete();
            return true;
        }
    }

    // Đẩy gói tin vào channel riêng của từng khán giả (O(K) non-blocking, không chặn MatchGate/pending.Gate)
    public void EnqueueSpectatorBroadcast(GamePacket packet)
    {
        lock (workerGate) EnqueueSpectatorBroadcastLocked(packet);
    }

    private void EnqueueSpectatorBroadcastLocked(GamePacket packet)
    {
        foreach (var sub in _spectators.Values)
            sub.Channel.Writer.TryWrite(packet);
    }

    // Giữ tương thích chữ ký cũ nhưng không chặn trên I/O mạng của khán giả chậm
    public Task BroadcastToSpectatorsAsync(GamePacket packet, CancellationToken ct = default)
    {
        EnqueueSpectatorBroadcast(packet);
        return Task.CompletedTask;
    }

    private bool IsActiveSubscription(SpectatorSubscription sub) =>
        _spectators.TryGetValue(sub.Session.SessionId, out var current) && ReferenceEquals(current, sub);

    private async Task PumpSpectatorAsync(SpectatorSubscription sub, GamePacket? initialJoined, GamePacket? initialRecovering)
    {
        bool sentTerminalState = false;
        try
        {
            if (initialJoined is not null)
            {
                if (!IsActiveSubscription(sub))
                {
                    if (sub.TerminalNotice is not null && sub.Session.Tcp.Connected)
                        await sub.Session.SendAsync(new GamePacket(PacketType.ERROR, Payload: "Phòng không tồn tại hoặc trận đấu đã kết thúc."));
                    return;
                }
                if (!sub.Session.Tcp.Connected)
                    return;
                await sub.Session.SendAsync(initialJoined);
            }

            if (initialRecovering is not null)
            {
                if (!IsActiveSubscription(sub) || !sub.Session.Tcp.Connected)
                    goto Terminal;
                await sub.Session.SendAsync(initialRecovering);
            }

            await foreach (var packet in sub.Channel.Reader.ReadAllAsync())
            {
                if (!IsActiveSubscription(sub) || !sub.Session.Tcp.Connected)
                    break;

                await sub.Session.SendAsync(packet);
                if (packet.Type == PacketType.STATE && packet.State?.Result is not null)
                    sentTerminalState = true;
                if (!sub.Session.Tcp.Connected)
                    break;
            }

        Terminal:
            if (sub.TerminalNotice is { } terminal && sub.Session.Tcp.Connected &&
                !(sentTerminalState && terminal.Type == PacketType.STATE && terminal.State?.Result is not null))
                await sub.Session.SendAsync(terminal);
        }
        catch (Exception)
        {
        }
        finally
        {
            RemoveSpectatorCore(sub.Session, expected: sub);
        }
    }
}

public sealed class RoomManager(IOperationalLog? log = null)
{
    private readonly ConcurrentDictionary<string, GameRoom> _rooms = new();
    private readonly List<(ClientSession Session, string GameMode, string? QueueAttemptId)> _waitingQueue = new();
    private readonly object _queueLock = new();

    /// <summary>
    /// Đưa người chơi vào hàng chờ; nếu đã có người chờ cùng chế độ chơi thì ghép thành 1 phòng ngay.
    /// </summary>
    public GameRoom? EnqueueOrMatch(ClientSession player, string gameMode, bool distinctAccounts = false, string? queueAttemptId = null)
    {
        string mode = string.IsNullOrWhiteSpace(gameMode) ? "CHESS" : gameMode.ToUpperInvariant();

        lock (_queueLock)
        {
            if (!string.IsNullOrEmpty(player.CurrentRoomId) || player.Disconnecting || !player.Tcp.Connected)
                return null;
            _waitingQueue.RemoveAll(x => x.Session.SessionId == player.SessionId || x.Session.Disconnecting || !x.Session.Tcp.Connected);

            int idx = _waitingQueue.FindIndex(x => x.GameMode == mode &&
                (!distinctAccounts || x.Session.Player?.UserId != player.Player?.UserId));
            if (idx >= 0)
            {
                var waiting = _waitingQueue[idx];
                var opponent = waiting.Session;
                _waitingQueue.RemoveAt(idx);

                string roomId = Guid.NewGuid().ToString("N");
                var room = new GameRoom
                {
                    RoomId = roomId,
                    Log = log,
                    GameMode = mode,
                    Player1 = opponent,
                    Player2 = player,
                    Player1QueueAttemptId = waiting.QueueAttemptId,
                    Player2QueueAttemptId = queueAttemptId
                };

                opponent.CurrentRoomId = roomId;
                player.CurrentRoomId = roomId;
                _rooms[roomId] = room;
                return room;
            }

            _waitingQueue.Add((player, mode, queueAttemptId));
            return null;
        }
    }

    public void CancelQueue(ClientSession player)
    {
        lock (_queueLock)
        {
            _waitingQueue.RemoveAll(x => x.Session.SessionId == player.SessionId);
        }
    }

    public GameRoom? GetRoom(string roomId) =>
        !string.IsNullOrEmpty(roomId) && _rooms.TryGetValue(roomId, out var room) ? room : null;

    public async Task RemoveClientAsync(ClientSession client, bool notifyOpponent = true)
    {
        GameRoom? room;
        ClientSession opponent;
        GamePacket? leaveNotice;
        GamePacket? opponentNotice;
        lock (_queueLock)
        {
            _waitingQueue.RemoveAll(x => x.Session.SessionId == client.SessionId);
            if (string.IsNullOrEmpty(client.CurrentRoomId)) return;
            string id = client.CurrentRoomId;
            client.CurrentRoomId = string.Empty;
            if (!_rooms.TryGetValue(id, out room)) return;

            // Nếu client là khách đang xem thì chỉ xóa khỏi danh sách khách, giữ nguyên ván đấu
            if (room.RemoveSpectator(client)) return;

            if (!ReferenceEquals(room.Player1, client) && !ReferenceEquals(room.Player2, client)) return;

            if (!_rooms.TryRemove(id, out room)) return;
            bool wasReady = room.IsReady;
            leaveNotice = notifyOpponent && wasReady && room.State?.Result is (null or "ABORTED")
                ? new GamePacket(
                    PacketType.OPPONENT_LEFT,
                    Sender: client.Username,
                    RoomId: room.RoomId,
                    GameMode: room.GameMode,
                    Payload: $"{client.Username} đã rời khỏi trận đấu.")
                : null;
            opponentNotice = leaveNotice ?? (notifyOpponent && !wasReady && room.TryMarkStartupAborted()
                ? new GamePacket(
                    PacketType.ERROR,
                    GameMode: room.GameMode,
                    Payload: "Đối thủ đã ngắt kết nối khi tạo phòng. Vui lòng tìm trận lại.")
                : null);
            room.Close(logExit: true, spectatorNotice: leaveNotice);
            opponent = room.GetOpponent(client);
            if (opponent.CurrentRoomId == id)
                opponent.CurrentRoomId = string.Empty;
        }
        if (opponentNotice is not null)
            await opponent.SendAsync(opponentNotice);
    }

    internal void RemoveClosedRoom(GameRoom room, GamePacket? spectatorNotice = null)
    {
        room.Close(spectatorNotice: spectatorNotice);
        _rooms.TryRemove(new KeyValuePair<string, GameRoom>(room.RoomId, room));
    }

    internal void RemoveTerminalRoom(GameRoom room, GamePacket? spectatorNotice = null)
    {
        lock (_queueLock)
        {
            room.Close(spectatorNotice: spectatorNotice);
            _rooms.TryRemove(new KeyValuePair<string, GameRoom>(room.RoomId, room));
            if (room.Player1.CurrentRoomId == room.RoomId)
                room.Player1.CurrentRoomId = string.Empty;
            if (room.Player2.CurrentRoomId == room.RoomId)
                room.Player2.CurrentRoomId = string.Empty;
        }
    }

    internal void RemoveUnreadyRoom(GameRoom room)
    {
        lock (_queueLock)
        {
            room.Close();
            _rooms.TryRemove(new KeyValuePair<string, GameRoom>(room.RoomId, room));
            if (room.Player1.CurrentRoomId == room.RoomId)
                room.Player1.CurrentRoomId = string.Empty;
            if (room.Player2.CurrentRoomId == room.RoomId)
                room.Player2.CurrentRoomId = string.Empty;
        }
    }

    internal GameRoom[] ActiveRooms() => _rooms.Values.ToArray();

    internal void RegisterRecoveredRoom(GameRoom room) => _rooms[room.RoomId] = room;

    public const int MaxActiveRoomsSnapshot = 50;

    // Lấy danh sách các phòng đang diễn ra (có giới hạn & phân trang để không vượt khung 16 KiB)
    public IReadOnlyList<ActiveRoomInfo> GetActiveRoomInfos(int skip = 0, int maxCount = MaxActiveRoomsSnapshot)
    {
        int safeSkip = Math.Max(0, skip);
        int safeTake = Math.Clamp(maxCount, 1, MaxActiveRoomsSnapshot);
        var list = new List<ActiveRoomInfo>();
        foreach (var room in _rooms.Values)
        {
            if (room.TryGetActiveRoomInfo(out var info))
                list.Add(info);
        }
        if (list.Count <= 1)
            return safeSkip == 0 ? list : Array.Empty<ActiveRoomInfo>();

        list.Sort(static (a, b) =>
        {
            int rec = a.IsRecovering.CompareTo(b.IsRecovering);
            if (rec != 0) return rec;
            int specs = b.SpectatorCount.CompareTo(a.SpectatorCount);
            if (specs != 0) return specs;
            return StringComparer.Ordinal.Compare(a.RoomId, b.RoomId);
        });

        if (safeSkip >= list.Count) return Array.Empty<ActiveRoomInfo>();
        int take = Math.Min(safeTake, list.Count - safeSkip);
        return list.GetRange(safeSkip, take);
    }
}
