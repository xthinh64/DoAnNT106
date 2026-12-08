using System.Collections;
using System.Net;
using System.Net.Security;
using System.Net.Sockets;
using System.Reflection;
using System.Security.Cryptography.X509Certificates;
using System.Text.Json;
using OnlineChessGame.Network;
using OnlineChessGame.Server;
using OnlineChessGame.ServerManager;
using Xunit;

public sealed partial class MatchRecoveryTests
{
    private sealed class CountingEnrichingStore : IMatchStore
    {
        private readonly Dictionary<string, OpenMatchRecord> _matches = new();
        private int _readCalls;
        private int _updateCalls;
        public int ReadCalls => Volatile.Read(ref _readCalls);
        public int UpdateCalls => Volatile.Read(ref _updateCalls);
        public TaskCompletionSource? BlockNextReadEntered;
        public TaskCompletionSource? BlockNextReadRelease;

        public Task CreateAsync(string roomId, string mode, int firstId, int secondId, MatchState initial, CancellationToken ct)
        {
            lock (_matches)
            {
                _matches[roomId] = new OpenMatchRecord(roomId, mode, firstId, secondId,
                    checked((int)initial.Generation), checked((int)initial.Revision), initial);
            }
            return Task.CompletedTask;
        }

        public async Task<MatchState?> ReadAsync(string roomId, CancellationToken ct)
        {
            Interlocked.Increment(ref _readCalls);
            var entered = Interlocked.Exchange(ref BlockNextReadEntered, null);
            var release = BlockNextReadRelease;
            if (entered is not null && release is not null)
            {
                entered.TrySetResult();
                await release.Task.WaitAsync(ct);
            }
            lock (_matches) return _matches.GetValueOrDefault(roomId)?.State;
        }

        public Task<bool> UpdateAsync(string roomId, MatchState previous, MatchState next, CancellationToken ct)
        {
            Interlocked.Increment(ref _updateCalls);
            lock (_matches)
            {
                if (!_matches.TryGetValue(roomId, out var match) || match.State.Result is not null ||
                    match.Generation != previous.Generation || match.Revision != previous.Revision)
                    return Task.FromResult(false);

                MatchState persisted = next with { Rating = null };
                if (next.Result is "FIRST" or "SECOND" or "DRAW")
                {
                    persisted = persisted with
                    {
                        Rating = new RatingSettlement(EloPolicy.Version, match.GameType, match.FirstUserId, match.SecondUserId, 600, 600, 16)
                    };
                }
                _matches[roomId] = match with
                {
                    Generation = checked((int)persisted.Generation),
                    Revision = checked((int)persisted.Revision),
                    State = persisted
                };
                return Task.FromResult(true);
            }
        }

        public Task<IReadOnlyList<OpenMatchRecord>> ReadOpenMatchesAsync(CancellationToken ct)
        {
            lock (_matches)
                return Task.FromResult<IReadOnlyList<OpenMatchRecord>>(_matches.Values.Where(m => m.State.Result is null).ToArray());
        }

        public Task<bool> TryReclaimAsync(string roomId, int expectedGeneration, MatchState next, CancellationToken ct)
        {
            lock (_matches)
            {
                if (!_matches.TryGetValue(roomId, out var match) || match.State.Result is not null || match.Generation != expectedGeneration)
                    return Task.FromResult(false);
                _matches[roomId] = match with { Generation = checked((int)next.Generation), Revision = checked((int)next.Revision), State = next };
                return Task.FromResult(true);
            }
        }

        public Task<bool> AbortMatchAsync(string roomId, int expectedGeneration, MatchState aborted, CancellationToken ct)
        {
            lock (_matches)
            {
                if (!_matches.TryGetValue(roomId, out var match) || match.State.Result is not null || match.Generation != expectedGeneration)
                    return Task.FromResult(false);
                _matches[roomId] = match with { Generation = checked((int)aborted.Generation), Revision = checked((int)aborted.Revision), State = aborted };
                return Task.FromResult(true);
            }
        }
    }

    [Fact]
    public async Task NonTerminalMoveSkipsStoreReadAndTerminalMoveReadsBackRatingAndCleansRoom()
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(25));
        var ct = deadline.Token;
        using var cert = CreateCertificate();
        using var trust = new X509Certificate2(cert.RawData);
        await using var workers = await StartWorkersAsync(ct);
        var auth = new FixtureAuth();
        var monitor = new AuthMonitor(auth);
        var store = new CountingEnrichingStore();
        await using var gateway = new GameServer(IPAddress.Loopback,
            SslStreamCertificateContext.Create(cert, null, offline: true), new GameSessions(auth), monitor, workers, 0, store);
        await gateway.StartAsync(ct);

        var client = new GatewayClient($"127.0.0.1:{gateway.Port}", trust);
        using var aTcp = new TcpClient();
        using var bTcp = new TcpClient();
        using var a = await ConnectAsync(client, aTcp, "a", ct);
        using var b = await ConnectAsync(client, bTcp, "b", ct);

        await GameWire.WriteAsync(a, new GamePacket(PacketType.FIND_MATCH, GameMode: "CHESS"), ct);
        await GameWire.WriteAsync(b, new GamePacket(PacketType.FIND_MATCH, GameMode: "CHESS"), ct);
        var matchA = await ReadAsync(a, PacketType.MATCH_FOUND, ct);
        var matchB = await ReadAsync(b, PacketType.MATCH_FOUND, ct);
        Stream one = matchA.Payload.StartsWith("FIRST|", StringComparison.Ordinal) ? a : b;
        Stream two = ReferenceEquals(one, a) ? b : a;
        string roomId = matchA.RoomId;

        Assert.Equal(0, store.ReadCalls);
        Assert.Equal(0, store.UpdateCalls);

        // Normal move: 1 UpdateAsync, 0 redundant ReadAsync
        await MoveAsync(one, roomId, "e2e4", 0, ct);
        var moveState1 = (await ReadAsync(one, PacketType.STATE, ct)).State!;
        var moveState2 = (await ReadAsync(two, PacketType.STATE, ct)).State!;
        Assert.Equal(1, moveState1.Revision);
        Assert.Equal(moveState1, moveState2);
        Assert.Null(moveState1.Rating);
        Assert.Equal(1, store.UpdateCalls);
        Assert.Equal(0, store.ReadCalls);

        // Second normal move: still 0 ReadAsync
        await MoveAsync(two, roomId, "e7e5", 1, ct);
        Assert.Equal(2, (await ReadAsync(one, PacketType.STATE, ct)).State!.Revision);
        Assert.Equal(2, (await ReadAsync(two, PacketType.STATE, ct)).State!.Revision);
        Assert.Equal(2, store.UpdateCalls);
        Assert.Equal(0, store.ReadCalls);

        // Terminal move (surrender): reads back store-enriched Rating and cleans room out of _rooms
        await GameWire.WriteAsync(two, new GamePacket(PacketType.SURRENDER, RoomId: roomId, ExpectedRevision: 2), ct);
        var end1 = (await ReadAsync(one, PacketType.STATE, ct)).State!;
        var end2 = (await ReadAsync(two, PacketType.STATE, ct)).State!;
        Assert.Equal("FIRST", end1.Result);
        Assert.Equal(end1, end2);
        Assert.NotNull(end1.Rating);
        Assert.Equal(16, end1.Rating!.Delta);
        Assert.Equal(3, store.UpdateCalls);
        Assert.Equal(1, store.ReadCalls);

        var rooms = (RoomManager)typeof(GameServer).GetField("_roomManager", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(gateway)!;
        Assert.Null(rooms.GetRoom(roomId));
        Assert.Empty(rooms.ActiveRooms());

        // Both players' CurrentRoomId are cleared so they can immediately start another match on the same sockets
        await GameWire.WriteAsync(a, new GamePacket(PacketType.FIND_MATCH, GameMode: "CARO"), ct);
        await GameWire.WriteAsync(b, new GamePacket(PacketType.FIND_MATCH, GameMode: "CARO"), ct);
        var nextMatchA = await ReadAsync(a, PacketType.MATCH_FOUND, ct);
        var nextMatchB = await ReadAsync(b, PacketType.MATCH_FOUND, ct);
        Assert.NotEqual(roomId, nextMatchA.RoomId);
        Assert.Equal(nextMatchA.RoomId, nextMatchB.RoomId);
    }

    [Fact]
    public async Task PerUserResumeLockDoesNotBlockUnrelatedUsersAndCleansUpAfterUse()
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(25));
        var ct = deadline.Token;
        using var cert = CreateCertificate();
        using var trust = new X509Certificate2(cert.RawData);
        await using var workers = await StartWorkersAsync(ct);
        var auth = new FixtureAuth();
        var store = new CountingEnrichingStore();
        await store.CreateAsync("pending-hol", "CARO", 'a', 'b', new MatchState(1, 1, "7,7", 2, 600_000, 600_000, 0, 0), ct);

        await using var gateway = new GameServer(IPAddress.Loopback,
            SslStreamCertificateContext.Create(cert, null, offline: true), new GameSessions(auth), auth, workers, 0, store);
        await gateway.StartAsync(ct);
        var client = new GatewayClient($"127.0.0.1:{gateway.Port}", trust);

        // First player ('a') reconnects into pending recovery
        using var aTcp = new TcpClient();
        using var a = await ConnectAsync(client, aTcp, "a", ct);
        await ReadAsync(a, PacketType.MATCH_FOUND, ct);
        await ReadAsync(a, PacketType.RECOVERING, ct);

        // Block store.ReadAsync when second player ('b') triggers AdvancePendingAsync inside b's resume lock
        var readEntered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var readRelease = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        store.BlockNextReadEntered = readEntered;
        store.BlockNextReadRelease = readRelease;

        using var bTcp = new TcpClient();
        var bConnectTask = ConnectAsync(client, bTcp, "b", ct);
        await readEntered.Task.WaitAsync(ct);

        // While 'b' is blocked mid-resume, unrelated user 'c' must connect and get active rooms immediately
        using var cTcp = new TcpClient();
        using var c = await ConnectAsync(client, cTcp, "c", ct);
        await GameWire.WriteAsync(c, new GamePacket(PacketType.GET_ACTIVE_ROOMS), ct);
        var activeReply = await ReadAsync(c, PacketType.ACTIVE_ROOMS_DATA, ct);
        Assert.NotNull(activeReply.Rooms);

        // Unblock 'b' and verify resume completes cleanly
        readRelease.TrySetResult();
        using var b = await bConnectTask;
        await ReadAsync(b, PacketType.MATCH_FOUND, ct);
        await ReadAsync(a, PacketType.STATE, ct);
        await ReadAsync(b, PacketType.STATE, ct);

        // Per-user lock table must have zero leaked entries after all resumes complete
        var resumeGates = (IDictionary)typeof(GameServer).GetField("_resumeGates", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(gateway)!;
        var resumeGatesLock = typeof(GameServer).GetField("_resumeGatesLock", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(gateway)!;
        int remainingLocks;
        lock (resumeGatesLock) remainingLocks = resumeGates.Count;
        Assert.Equal(0, remainingLocks);
    }

    [Fact]
    public void GetActiveRoomInfosCapsAtFiftySupportsPaginationAndFitsMaxFrame()
    {
        var rooms = new RoomManager();
        var clients = new List<TcpClient>();
        try
        {
            for (int i = 0; i < 70; i++)
            {
                var t1 = new TcpClient();
                var t2 = new TcpClient();
                clients.Add(t1);
                clients.Add(t2);
                var p1 = new ClientSession(t1, Stream.Null) { Username = $"Nguyễn_Văn_Kỳ_Thủ_Một_Chuyên_Nghiệp_{i:D3}_Đấu_Hạng_Cao_Vô_Địch" };
                var p2 = new ClientSession(t2, Stream.Null) { Username = $"Trần_Thị_Kỳ_Thủ_Hai_Chuyên_Nghiệp_{i:D3}_Đấu_Hạng_Cao_Vô_Địch" };
                var room = new GameRoom
                {
                    RoomId = $"room-{i:D3}-{Guid.NewGuid():N}",
                    GameMode = i % 2 == 0 ? "CHESS" : "CARO",
                    Player1 = p1,
                    Player2 = p2,
                    State = new MatchState(1, 0, "", 1, 600_000, 600_000, 0, 0)
                };
                room.MarkReady();
                rooms.RegisterRecoveredRoom(room);
            }

            var page1 = rooms.GetActiveRoomInfos();
            Assert.Equal(RoomManager.MaxActiveRoomsSnapshot, page1.Count);

            var page2 = rooms.GetActiveRoomInfos(skip: RoomManager.MaxActiveRoomsSnapshot, maxCount: RoomManager.MaxActiveRoomsSnapshot);
            Assert.Equal(20, page2.Count);
            Assert.Empty(page1.Select(r => r.RoomId).Intersect(page2.Select(r => r.RoomId)));

            var fitted = GameServer.FitActiveRoomsToFrame(page1);
            Assert.NotEmpty(fitted);
            int fullBytes = JsonSerializer.SerializeToUtf8Bytes(new GamePacket(PacketType.ACTIVE_ROOMS_DATA, Rooms: page1)).Length;
            Assert.True(fullBytes > GameWire.MaxFrame, "Test fixture should exceed 16 KiB to exercise trimming.");
            Assert.True(fitted.Count < page1.Count);
            int bytes = JsonSerializer.SerializeToUtf8Bytes(new GamePacket(PacketType.ACTIVE_ROOMS_DATA, Rooms: fitted)).Length;
            Assert.True(bytes <= GameWire.MaxFrame, $"ACTIVE_ROOMS_DATA frame ({bytes} bytes) exceeded {GameWire.MaxFrame} bytes.");
            // Binary search optimality: adding 1 more room would exceed MaxFrame
            int nextBytes = JsonSerializer.SerializeToUtf8Bytes(new GamePacket(PacketType.ACTIVE_ROOMS_DATA, Rooms: page1.Take(fitted.Count + 1).ToArray())).Length;
            Assert.True(nextBytes > GameWire.MaxFrame);
        }
        finally
        {
            foreach (var tcp in clients) tcp.Dispose();
        }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task DisconnectBeforeStartNotifiesSurvivingPlayerInsteadOfHangingQueue(bool durableMode)
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(25));
        var ct = deadline.Token;
        using var cert = CreateCertificate();
        using var trust = new X509Certificate2(cert.RawData);
        await using var workers = await StartWorkersAsync(ct);
        var auth = new FixtureAuth();
        var store = durableMode ? new FixtureStore() : null;
        await using var gateway = new GameServer(IPAddress.Loopback,
            SslStreamCertificateContext.Create(cert, null, offline: true), new GameSessions(auth), auth, workers, 0, store);
        await gateway.StartAsync(ct);

        var rooms = (RoomManager)typeof(GameServer).GetField("_roomManager", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(gateway)!;
        var queue = (ICollection)typeof(RoomManager).GetField("_waitingQueue", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(rooms)!;

        var openEntered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var openRelease = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        workers.BeforeOpenRoomHook = async (_, token) =>
        {
            workers.BeforeOpenRoomHook = null;
            openEntered.TrySetResult();
            await openRelease.Task.WaitAsync(token);
        };

        var client = new GatewayClient($"127.0.0.1:{gateway.Port}", trust);
        using var aTcp = new TcpClient();
        using var bTcp = new TcpClient();
        using var a = await ConnectAsync(client, aTcp, "a", ct);
        using var b = await ConnectAsync(client, bTcp, "b", ct);

        await GameWire.WriteAsync(a, new GamePacket(PacketType.FIND_MATCH, GameMode: "CHESS"), ct);
        while (queue.Count != 1) await Task.Delay(10, ct);

        await GameWire.WriteAsync(b, new GamePacket(PacketType.FIND_MATCH, GameMode: "CHESS"), ct);
        await openEntered.Task.WaitAsync(ct);

        // Player 1 ('a') disconnects while Player 2 ('b') is in the middle of OpenRoomAsync
        aTcp.Dispose();
        while (gateway.ClientCount != 1) await Task.Delay(10, ct);

        openRelease.TrySetResult();

        // Player 2 ('b') MUST receive PacketType.ERROR instead of hanging on the matchmaking screen
        var err = await ReadAsync(b, PacketType.ERROR, ct);
        Assert.NotEmpty(err.Payload);
        Assert.Empty(rooms.ActiveRooms());

        // Player 2 ('b') can immediately match with Player 3 ('c')
        using var cTcp = new TcpClient();
        using var c = await ConnectAsync(client, cTcp, "c", ct);
        await GameWire.WriteAsync(b, new GamePacket(PacketType.FIND_MATCH, GameMode: "CHESS"), ct);
        await GameWire.WriteAsync(c, new GamePacket(PacketType.FIND_MATCH, GameMode: "CHESS"), ct);
        var mb = await ReadAsync(b, PacketType.MATCH_FOUND, ct);
        var mc = await ReadAsync(c, PacketType.MATCH_FOUND, ct);
        Assert.Equal(mb.RoomId, mc.RoomId);
    }

    [Fact]
    public async Task TerminalEventDeduplicationSetIsBounded()
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(20));
        var ct = deadline.Token;
        await using var workers = await StartWorkersAsync(ct);
        var durable = new DurableMatches(new FixtureStore(), workers);

        var recordMethod = typeof(DurableMatches).GetMethod("TryRecordTerminalEvent", BindingFlags.NonPublic | BindingFlags.Instance)!;
        var keysField = typeof(DurableMatches).GetField("_terminalEventKeys", BindingFlags.NonPublic | BindingFlags.Instance)!;

        for (int i = 0; i < 5000; i++)
            Assert.True((bool)recordMethod.Invoke(durable, [$"room-{i}:1:1"])!);

        // Recent key is still deduplicated; oldest key (room-0:1:1) was FIFO-evicted
        Assert.False((bool)recordMethod.Invoke(durable, ["room-4999:1:1"])!);
        Assert.True((bool)recordMethod.Invoke(durable, ["room-0:1:1"])!);

        var keys = (HashSet<string>)keysField.GetValue(durable)!;
        Assert.True(keys.Count <= 4096, $"Expected bounded terminal event set (<= 4096), actual={keys.Count}.");
    }

    [Fact]
    public async Task SameUserConcurrentResumesAreSerializedWithoutDisposalErrors()
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(25));
        var ct = deadline.Token;
        using var cert = CreateCertificate();
        using var trust = new X509Certificate2(cert.RawData);
        await using var workers = await StartWorkersAsync(ct);
        var auth = new FixtureAuth();
        var store = new CountingEnrichingStore();
        await store.CreateAsync("same-user-lock", "CARO", 'a', 'b', new MatchState(1, 1, "7,7", 2, 600_000, 600_000, 0, 0), ct);

        await using var gateway = new GameServer(IPAddress.Loopback,
            SslStreamCertificateContext.Create(cert, null, offline: true), new GameSessions(auth), auth, workers, 0, store);
        await gateway.StartAsync(ct);
        var client = new GatewayClient($"127.0.0.1:{gateway.Port}", trust);

        using var a1Tcp = new TcpClient();
        using var a2Tcp = new TcpClient();
        using var bTcp = new TcpClient();

        // Two concurrent logins for the same user 'a' race into RunWithUserResumeLockAsync
        var t1 = ConnectAsync(client, a1Tcp, "a", ct);
        var t2 = ConnectAsync(client, a2Tcp, "a", ct);
        using var a1 = await t1;
        using var a2 = await t2;

        // Wait until 'a1' and 'a2' have settled so one owns the seat, then connect 'b'
        using var b = await ConnectAsync(client, bTcp, "b", ct);
        await ReadAsync(b, PacketType.MATCH_FOUND, ct);
        var stateB = await ReadAsync(b, PacketType.STATE, ct);
        Assert.Equal("same-user-lock", stateB.RoomId);

        var resumeGates = (IDictionary)typeof(GameServer).GetField("_resumeGates", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(gateway)!;
        var resumeGatesLock = typeof(GameServer).GetField("_resumeGatesLock", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(gateway)!;
        int remainingLocks;
        lock (resumeGatesLock) remainingLocks = resumeGates.Count;
        Assert.Equal(0, remainingLocks);
    }

    [Fact]
    public async Task SpectatorReceivesTerminalStateWithRatingOnceAndCanRejoinLobbyAfterRemoveTerminalRoom()
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(25));
        var ct = deadline.Token;
        using var cert = CreateCertificate();
        using var trust = new X509Certificate2(cert.RawData);
        await using var workers = await StartWorkersAsync(ct);
        var auth = new FixtureAuth();
        var store = new CountingEnrichingStore();
        await using var gateway = new GameServer(IPAddress.Loopback,
            SslStreamCertificateContext.Create(cert, null, offline: true), new GameSessions(auth), auth, workers, 0, store);
        await gateway.StartAsync(ct);

        var client = new GatewayClient($"127.0.0.1:{gateway.Port}", trust);
        using var aTcp = new TcpClient();
        using var bTcp = new TcpClient();
        using var sTcp = new TcpClient();
        using var a = await ConnectAsync(client, aTcp, "a", ct);
        using var b = await ConnectAsync(client, bTcp, "b", ct);
        using var s = await ConnectAsync(client, sTcp, "s", ct);

        await GameWire.WriteAsync(a, new GamePacket(PacketType.FIND_MATCH, GameMode: "CHESS"), ct);
        await GameWire.WriteAsync(b, new GamePacket(PacketType.FIND_MATCH, GameMode: "CHESS"), ct);
        var matchA = await ReadAsync(a, PacketType.MATCH_FOUND, ct);
        await ReadAsync(b, PacketType.MATCH_FOUND, ct);

        await GameWire.WriteAsync(s, new GamePacket(PacketType.SPECTATE_ROOM, RoomId: matchA.RoomId), ct);
        var joined = await ReadAsync(s, PacketType.SPECTATE_JOINED, ct);
        Assert.Equal(matchA.RoomId, joined.RoomId);

        // Player surrenders -> terminal STATE with Rating delivered to both players and spectator, room removed
        await GameWire.WriteAsync(a, new GamePacket(PacketType.SURRENDER, RoomId: matchA.RoomId, ExpectedRevision: 0), ct);
        await ReadAsync(a, PacketType.STATE, ct);
        await ReadAsync(b, PacketType.STATE, ct);
        var specEnd = await ReadAsync(s, PacketType.STATE, ct);
        Assert.NotNull(specEnd.State?.Result);
        Assert.NotNull(specEnd.State?.Rating);

        // Room is gone from GET_ACTIVE_ROOMS and spectator's CurrentRoomId is cleared (can query & match immediately)
        await GameWire.WriteAsync(s, new GamePacket(PacketType.GET_ACTIVE_ROOMS), ct);
        var roomsReply = await ReadAsync(s, PacketType.ACTIVE_ROOMS_DATA, ct);
        Assert.NotNull(roomsReply.Rooms);
        Assert.Empty(roomsReply.Rooms!);
    }
}
