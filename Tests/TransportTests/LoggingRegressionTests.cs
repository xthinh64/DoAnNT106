using System.Net.Sockets;
using OnlineChessGame.Network;
using OnlineChessGame.Server;
using OnlineChessGame.ServerManager;
using Xunit;

public sealed partial class MatchRecoveryTests
{
    [Fact]
    public async Task DisconnectDuringPersistenceNeverAnnouncesCreated()
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(20)); var ct = deadline.Token;
        using var cert = CreateCertificate(); using var trust = new System.Security.Cryptography.X509Certificates.X509Certificate2(cert.RawData);
        await using var workers = await StartWorkersAsync(ct);
        var auth = new FixtureAuth(); var monitor = new AuthMonitor(auth); var store = new FixtureStore { DelayCreate = true };
        await using var gateway = new GameServer(System.Net.IPAddress.Loopback,
            System.Net.Security.SslStreamCertificateContext.Create(cert, null, offline: true), new GameSessions(auth), monitor, workers, 0, store);
        await gateway.StartAsync(ct);
        var client = new GatewayClient($"127.0.0.1:{gateway.Port}", trust);
        using var aTcp = new TcpClient(); using var bTcp = new TcpClient();
        using var a = await ConnectAsync(client, aTcp, "a", ct); using var b = await ConnectAsync(client, bTcp, "b", ct);
        await GameWire.WriteAsync(a, new GamePacket(PacketType.FIND_MATCH, GameMode: "CHESS"), ct);
        // Ensure a owns the waiting side, not the admission handler.
        var rooms = (RoomManager)typeof(GameServer).GetField("_roomManager", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.GetValue(gateway)!;
        var queue = (System.Collections.ICollection)typeof(RoomManager).GetField("_waitingQueue", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.GetValue(rooms)!;
        while (queue.Count != 1) await Task.Delay(10, ct);
        await GameWire.WriteAsync(b, new GamePacket(PacketType.FIND_MATCH, GameMode: "CHESS"), ct);
        await store.CreateEntered.Task.WaitAsync(ct);
        aTcp.Dispose();
        while (gateway.ClientCount != 1) await Task.Delay(10, ct);
        store.CreateRelease.TrySetResult();
        await ReadAsync(b, PacketType.MATCH_FOUND, ct);
        await ReadAsync(b, PacketType.RECOVERING, ct);
        Assert.DoesNotContain(monitor.DrainEvents(), x => x.Contains("room.created"));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task CleanupFailureStillDisconnectsAndDisposesSocket(bool cancellation)
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(20));
        var ct = deadline.Token;
        using var cert = CreateCertificate(); using var trust = new System.Security.Cryptography.X509Certificates.X509Certificate2(cert.RawData);
        await using var workers = await StartWorkersAsync(ct);
        var auth = new FixtureAuth(); var monitor = new AuthMonitor(auth); var store = new FixtureStore();
        await using var gateway = new GameServer(System.Net.IPAddress.Loopback,
            System.Net.Security.SslStreamCertificateContext.Create(cert, null, offline: true), new GameSessions(auth), monitor, workers, 0, store);
        await gateway.StartAsync(ct);
        var client = new GatewayClient($"127.0.0.1:{gateway.Port}", trust);
        using var aTcp = new TcpClient(); using var bTcp = new TcpClient();
        using var a = await ConnectAsync(client, aTcp, "a", ct); using var b = await ConnectAsync(client, bTcp, "b", ct);
        await GameWire.WriteAsync(a, new GamePacket(PacketType.FIND_MATCH, GameMode: "CHESS"), ct);
        await GameWire.WriteAsync(b, new GamePacket(PacketType.FIND_MATCH, GameMode: "CHESS"), ct);
        var match = await ReadAsync(a, PacketType.MATCH_FOUND, ct); await ReadAsync(b, PacketType.MATCH_FOUND, ct);
        var rooms = (RoomManager)typeof(GameServer).GetField("_roomManager", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.GetValue(gateway)!;
        var room = rooms.GetRoom(match.RoomId)!;
        var session = room.Player1.Player!.UserId == 'a' ? room.Player1 : room.Player2;
        var serverSocket = session.Tcp.Client;
        room.NeedsReload = true;
        store.ReadFailure = cancellation ? new OperationCanceledException() : new IOException("cleanup failed");
        monitor.DrainEvents(); aTcp.Dispose();
        while (gateway.ClientCount != 1 || gateway.ConnectionCount != 1) await Task.Delay(10, ct);
        Assert.Contains(monitor.DrainEvents(), x => x.Contains("client.disconnected") && x.Contains($"Client #{session.ClientNumber}"));
        Assert.True(serverSocket.SafeHandle.IsClosed);
        store.ReadFailure = null;
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task StartupAbortLogsConfirmedPersistedMembershipOnce(bool lostReply)
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(20));
        var ct = deadline.Token;
        await using var workers = await StartWorkersAsync(ct);
        var store = new FixtureStore();
        var monitor = new AuthMonitor(new FixtureAuth());
        await store.CreateAsync("abort-log", "CARO", 31, 32, new MatchState(1, 0, "", 1, 600000, 600000, 0, 0), ct);
        var durable = new DurableMatches(store, workers, log: monitor);
        store.RejectAbort = true;
        await durable.RecoverOnStartupAsync(ct);
        Assert.DoesNotContain(monitor.DrainEvents(), x => x.Contains("room.ended"));
        store.RejectAbort = false;
        store.LoseAbortResponse = lostReply;
        await durable.RecoverOnStartupAsync(ct);
        await durable.RecoverOnStartupAsync(ct);
        var ended = Assert.Single(monitor.DrainEvents(), x => x.Contains("room.ended"));
        Assert.Contains("room=abort-log game=CARO", ended);
        Assert.Contains("first_user=31 second_user=32", ended);
        Assert.Contains("cause_code=startup_unstarted result=ABORTED generation=1 revision=1", ended);
        Assert.Equal("ABORTED", (await store.ReadAsync("abort-log", ct))?.Result);
    }

    [Fact]
    public async Task PendingExpiryLogsPersistedMembershipWithoutGameRoom()
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(20)); var ct = deadline.Token;
        await using var workers = await StartWorkersAsync(ct);
        var store = new FixtureStore(); var monitor = new AuthMonitor(new FixtureAuth());
        await store.CreateAsync("expired-log", "CARO", 31, 32, new MatchState(1, 1, "7,7", 2, 600000, 600000, 0, 0), ct);
        var durable = new DurableMatches(store, workers, TimeSpan.Zero, monitor);
        await durable.RecoverOnStartupAsync(ct);
        using var run = CancellationTokenSource.CreateLinkedTokenSource(ct);
        var loop = durable.RunAsync(new RoomManager(), run.Token);
        try
        {
            while ((await store.ReadAsync("expired-log", ct))?.Result is null) await Task.Delay(10, ct);
            // RunAsync owns the persistence/event interval; cancel and await it before inspecting.
            run.Cancel(); await loop;
            var ended = Assert.Single(monitor.DrainEvents(), x => x.Contains("room.ended"));
            Assert.Contains("room=expired-log game=CARO first_user=31 second_user=32", ended);
            Assert.Contains("cause_code=reconnect_expired result=ABORTED generation=2 revision=2", ended);
            Assert.Equal("Hết thời gian chờ kết nối lại (90 giây).", (await store.ReadAsync("expired-log", ct))?.Reason);
        }
        finally { run.Cancel(); await loop; }
    }

    [Fact]
    public async Task PendingReplacementLogsDepartureBeforeRejoinAndExpiryLogsTerminal()
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(20));
        var ct = deadline.Token;
        await using var workers = await StartWorkersAsync(ct);
        var store = new FixtureStore();
        var monitor = new AuthMonitor(new FixtureAuth());
        await store.CreateAsync("pending-log", "CHESS", 31, 32, new MatchState(1, 1, "e2e4", 2, 600000, 600000, 0, 0), ct);
        var durable = new DurableMatches(store, workers, TimeSpan.FromMinutes(1), monitor);
        var rooms = new RoomManager();
        await durable.RecoverOnStartupAsync(ct);
        using var oldTcp = new TcpClient(); using var newTcp = new TcpClient();
        var old = new ClientSession(oldTcp, Stream.Null) { ClientNumber = 1, Player = new PlayerProfile(31, "a", "", 1200, 1200) };
        var fresh = new ClientSession(newTcp, Stream.Null) { ClientNumber = 2, Player = old.Player };
        Assert.True(await durable.TryResumePlayerAsync(old, rooms, ct));
        monitor.DrainEvents();
        Assert.True(await durable.TryResumePlayerAsync(fresh, rooms, ct));
        var lines = monitor.DrainEvents();
        int departed = Array.FindIndex(lines, x => x.Contains("room.departed") && x.Contains("Client #1"));
        int rejoined = Array.FindIndex(lines, x => x.Contains("room.rejoined") && x.Contains("Client #2"));
        Assert.True(departed >= 0 && rejoined > departed);
        Assert.Empty(old.CurrentRoomId);
        store.LoseNextCommitResponse = true;
        await durable.LeavePendingAsync(fresh, rooms, ct);
        await durable.LeavePendingAsync(fresh, rooms, ct);
        var ended = Assert.Single(monitor.DrainEvents(), x => x.Contains("room.ended"));
        Assert.Contains("first_user=31 second_user=32", ended);
        Assert.Contains("cause_code=explicit_leave result=ABORTED generation=2 revision=2", ended);
        var persisted = await store.ReadAsync("pending-log", ct);
        Assert.Equal("ABORTED", persisted?.Result);
        Assert.Equal("Người chơi đã rời phòng.", persisted?.Reason);
    }

    [Theory]
    [InlineData("Đầu hàng.", "FIRST", "surrender")]
    [InlineData("Hết giờ.", "SECOND", "clock_timeout")]
    [InlineData("Ván đấu chưa bắt đầu trước khi Gateway khởi động lại.", "ABORTED", "startup_unstarted")]
    [InlineData("Người chơi đã rời phòng.", "ABORTED", "explicit_leave")]
    [InlineData("Hết thời gian chờ kết nối lại (90 giây).", "ABORTED", "reconnect_expired")]
    [InlineData("Hai bên đồng ý hòa.", "DRAW", "draw_agreed")]
    [InlineData("Checkmate", "FIRST", "checkmate")]
    [InlineData("Stalemate", "DRAW", "stalemate")]
    [InlineData("InsufficientMaterial", "DRAW", "draw_rule")]
    [InlineData("FiftyMoveRule", "DRAW", "draw_rule")]
    [InlineData("Repetition", "DRAW", "draw_rule")]
    [InlineData("Năm quân liên tiếp.", "FIRST", "five_in_a_row")]
    [InlineData("Bàn cờ đã kín.", "DRAW", "board_full")]
    [InlineData("Đạt giới hạn số nước của trận online.", "DRAW", "max_moves")]
    public void ResolveCauseCodeMapsAllTerminalReasonsAccurately(string reason, string result, string expectedCause)
    {
        var state = new MatchState(2, 5, "e2e4", 2, 600_000, 600_000, 0, 0, Result: result, Reason: reason);
        Assert.Equal(expectedCause, DurableMatches.ResolveCauseCode(state));
    }

    [Fact]
    public async Task SurrenderLogsStructuredCauseCodeResultGenerationAndRevision()
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(20));
        var ct = deadline.Token;
        using var cert = CreateCertificate();
        using var trust = new System.Security.Cryptography.X509Certificates.X509Certificate2(cert.RawData);
        await using var workers = await StartWorkersAsync(ct);
        var auth = new FixtureAuth();
        var monitor = new AuthMonitor(auth);
        var store = new FixtureStore();
        await using var gateway = new GameServer(System.Net.IPAddress.Loopback,
            System.Net.Security.SslStreamCertificateContext.Create(cert, null, offline: true), new GameSessions(auth), monitor, workers, 0, store);
        await gateway.StartAsync(ct);

        var client = new GatewayClient($"127.0.0.1:{gateway.Port}", trust);
        using var aTcp = new TcpClient();
        using var bTcp = new TcpClient();
        using var a = await ConnectAsync(client, aTcp, "a", ct);
        using var b = await ConnectAsync(client, bTcp, "b", ct);
        await GameWire.WriteAsync(a, new GamePacket(PacketType.FIND_MATCH, GameMode: "CHESS"), ct);
        await GameWire.WriteAsync(b, new GamePacket(PacketType.FIND_MATCH, GameMode: "CHESS"), ct);
        var matchA = await ReadAsync(a, PacketType.MATCH_FOUND, ct);
        await ReadAsync(b, PacketType.MATCH_FOUND, ct);
        monitor.DrainEvents();

        await GameWire.WriteAsync(a, new GamePacket(PacketType.SURRENDER, RoomId: matchA.RoomId, ExpectedRevision: 0), ct);
        var endState = (await ReadAsync(a, PacketType.STATE, ct)).State!;
        await ReadAsync(b, PacketType.STATE, ct);

        var ended = Assert.Single(monitor.DrainEvents(), x => x.Contains("room.ended"));
        Assert.Contains($"room={matchA.RoomId}", ended);
        Assert.Contains($"cause_code=surrender result={endState.Result} generation={endState.Generation} revision={endState.Revision}", ended);
    }
}
