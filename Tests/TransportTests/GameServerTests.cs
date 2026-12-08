using System.Net.Security;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Net;
using System.Net.Sockets;
using OnlineChessGame.Network;
using OnlineChessGame.Server;
using Xunit;

namespace TransportTests;

public class GameServerTests
{
    [Fact]
    public async Task WrongCertificatePinRejectsGameConnection()
    {
        using var cert = ClusterTests.Certificate();
        var sessions = new GameSessions(new ClusterTests.Service());
        await using var server = new GameServer(IPAddress.Loopback, cert, sessions, 0);
        server.Start();
        using var tcp = new TcpClient();
        await tcp.ConnectAsync(IPAddress.Loopback, server.Port);
        using var tls = new SslStream(tcp.GetStream(), false, (_, actual, _, _) => actual is not null &&
            CryptographicOperations.FixedTimeEquals(SHA256.HashData(actual.GetRawCertData()), new byte[32]));
        await Assert.ThrowsAsync<System.Security.Authentication.AuthenticationException>(() => tls.AuthenticateAsClientAsync("localhost"));
    }

    [Fact]
    public async Task TokenIsSingleUseAndIdentityComesFromLogin()
    {
        var sessions = new GameSessions(new ClusterTests.Service());
        Assert.Null(sessions.Consume(new string('0', 64)));
        var response = await sessions.HandleAsync(new AuthRequest("signin", "Alice", "secret"), default);
        Assert.Equal("Alice", sessions.Consume(response.GameToken!)?.Username);
        Assert.Null(sessions.Consume(response.GameToken!));
        var failed = await sessions.HandleAsync(new AuthRequest("invalid", "Alice", "secret"), default);
        Assert.Null(failed.GameToken);
    }

    [Fact]
    public async Task TwoPlayersMatchAndExchangeMoveChatAndLeave()
    {
        using var cert = ClusterTests.Certificate();
        var sessions = new GameSessions(new ClusterTests.Service());
        await using var server = new GameServer(IPAddress.Loopback, cert, sessions, 0);
        server.Start();
        using var first = new TcpClient();
        using var second = new TcpClient();
        await first.ConnectAsync(IPAddress.Loopback, server.Port);
        await second.ConnectAsync(IPAddress.Loopback, server.Port);
        await using var a = await Connect(first, cert, sessions, "Alice");
        await using var b = await Connect(second, cert, sessions, "Bob");

        await GameWire.WriteAsync(a, new GamePacket(PacketType.FIND_MATCH, "Alice", GameMode: "CHESS", Payload: "1200"));
        await GameWire.WriteAsync(b, new GamePacket(PacketType.FIND_MATCH, "Bob", GameMode: "CHESS", Payload: "1250"));

        var matchedA = await GameWire.ReadAsync<GamePacket>(a).WaitAsync(TimeSpan.FromSeconds(5));
        var matchedB = await GameWire.ReadAsync<GamePacket>(b).WaitAsync(TimeSpan.FromSeconds(5));
        Assert.NotNull(matchedA);
        Assert.NotNull(matchedB);
        Assert.Equal(PacketType.MATCH_FOUND, matchedA.Type);
        Assert.Equal(matchedA.RoomId, matchedB.RoomId);
        Assert.EndsWith("|1200", matchedA.Payload);
        Assert.EndsWith("|1200", matchedB.Payload);
        Assert.NotEqual(matchedA.Payload.Split('|')[0], matchedB.Payload.Split('|')[0]);

        await GameWire.WriteAsync(a, new GamePacket(PacketType.MOVE, "Alice", matchedA.RoomId, "CHESS", "e2e4"));
        var move = await GameWire.ReadAsync<GamePacket>(b).WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Equal(PacketType.MOVE, move?.Type);
        Assert.Equal("e2e4", move?.Payload);

        await GameWire.WriteAsync(b, new GamePacket(PacketType.CHAT, "Bob", matchedB.RoomId, "CHESS", "Xin chào"));
        var chat = await GameWire.ReadAsync<GamePacket>(a).WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Equal(PacketType.CHAT, chat?.Type);
        Assert.Equal("Xin chào", chat?.Payload);

        await GameWire.WriteAsync(a, new GamePacket(PacketType.LEAVE_ROOM, "Alice", matchedA.RoomId));
        var left = await GameWire.ReadAsync<GamePacket>(b).WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Equal(PacketType.OPPONENT_LEFT, left?.Type);
    }
    private static async Task<SslStream> Connect(TcpClient tcp, X509Certificate2 cert, GameSessions sessions, string username)
    {
        var tls = new SslStream(tcp.GetStream(), false, (_, actual, _, _) => actual is not null &&
            CryptographicOperations.FixedTimeEquals(SHA256.HashData(actual.GetRawCertData()), SHA256.HashData(cert.RawData)));
        await tls.AuthenticateAsClientAsync("localhost");
        var response = await sessions.HandleAsync(new AuthRequest("signin", username, "secret"), default);
        await GameWire.WriteAsync(tls, new GamePacket(PacketType.AUTHENTICATE, Payload: response.GameToken!));
        var ack = await GameWire.ReadAsync<GamePacket>(tls).WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Equal(PacketType.AUTHENTICATED, ack?.Type);
        Assert.Null(sessions.Consume(response.GameToken!));
        return tls;
    }

    [Fact]
    public async Task MissingTokenCannotEnterQueue()
    {
        using var cert = ClusterTests.Certificate();
        var sessions = new GameSessions(new ClusterTests.Service());
        await using var server = new GameServer(IPAddress.Loopback, cert, sessions, 0);
        server.Start();
        using var tcp = new TcpClient();
        await tcp.ConnectAsync(IPAddress.Loopback, server.Port);
        using var tls = new SslStream(tcp.GetStream(), false, (_, _, _, _) => true);
        await tls.AuthenticateAsClientAsync("localhost");
        await GameWire.WriteAsync(tls, new GamePacket(PacketType.FIND_MATCH, Sender: "Impersonated"));
        var reply = await GameWire.ReadAsync<GamePacket>(tls).WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Equal(PacketType.ERROR, reply?.Type);
    }

    [Fact]
    public async Task ActiveRoomsListTracksLiveMatchesSpectatorsAndRoomClosure()
    {
        using var cert = ClusterTests.Certificate();
        var sessions = new GameSessions(new ClusterTests.Service());
        await using var server = new GameServer(IPAddress.Loopback, cert, sessions, 0);
        server.Start();

        using var tcpA = new TcpClient();
        using var tcpB = new TcpClient();
        using var tcpC = new TcpClient();
        await tcpA.ConnectAsync(IPAddress.Loopback, server.Port);
        await tcpB.ConnectAsync(IPAddress.Loopback, server.Port);
        await tcpC.ConnectAsync(IPAddress.Loopback, server.Port);
        await using var a = await Connect(tcpA, cert, sessions, "Alice");
        await using var b = await Connect(tcpB, cert, sessions, "Bob");
        await using var c = await Connect(tcpC, cert, sessions, "Charlie");

        await GameWire.WriteAsync(c, new GamePacket(PacketType.GET_ACTIVE_ROOMS));
        var initialRooms = await GameWire.ReadAsync<GamePacket>(c).WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Equal(PacketType.ACTIVE_ROOMS_DATA, initialRooms?.Type);
        Assert.Empty(initialRooms!.Rooms!);

        await GameWire.WriteAsync(a, new GamePacket(PacketType.FIND_MATCH, "Alice", GameMode: "CHESS"));
        await GameWire.WriteAsync(b, new GamePacket(PacketType.FIND_MATCH, "Bob", GameMode: "CHESS"));
        var matchedA = await GameWire.ReadAsync<GamePacket>(a).WaitAsync(TimeSpan.FromSeconds(5));
        await GameWire.ReadAsync<GamePacket>(b).WaitAsync(TimeSpan.FromSeconds(5));

        await GameWire.WriteAsync(c, new GamePacket(PacketType.GET_ACTIVE_ROOMS));
        var activeReply = await GameWire.ReadAsync<GamePacket>(c).WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Equal(PacketType.ACTIVE_ROOMS_DATA, activeReply?.Type);
        var roomInfo = Assert.Single(activeReply!.Rooms!);
        Assert.Equal(matchedA!.RoomId, roomInfo.RoomId);
        Assert.Equal("CHESS", roomInfo.GameMode);
        Assert.Equal(0, roomInfo.SpectatorCount);
        Assert.False(roomInfo.IsRecovering);

        await GameWire.WriteAsync(c, new GamePacket(PacketType.SPECTATE_ROOM, RoomId: roomInfo.RoomId));
        var joined = await GameWire.ReadAsync<GamePacket>(c).WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Equal(PacketType.SPECTATE_JOINED, joined?.Type);

        await GameWire.WriteAsync(c, new GamePacket(PacketType.GET_ACTIVE_ROOMS));
        var withSpec = await GameWire.ReadAsync<GamePacket>(c).WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Equal(1, Assert.Single(withSpec!.Rooms!).SpectatorCount);

        await GameWire.WriteAsync(c, new GamePacket(PacketType.LEAVE_SPECTATE, RoomId: roomInfo.RoomId));
        var leftSpec = await GameWire.ReadAsync<GamePacket>(c).WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Equal(PacketType.LEAVE_SPECTATE, leftSpec?.Type);

        await GameWire.WriteAsync(a, new GamePacket(PacketType.LEAVE_ROOM, "Alice", roomInfo.RoomId));
        await GameWire.ReadAsync<GamePacket>(b).WaitAsync(TimeSpan.FromSeconds(5));

        await GameWire.WriteAsync(c, new GamePacket(PacketType.GET_ACTIVE_ROOMS));
        var afterClose = await GameWire.ReadAsync<GamePacket>(c).WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Empty(afterClose!.Rooms!);
    }

    private sealed class ProfileOnlyAuthFixture : IAuthService, IPlayerProfileReader
    {
        public Task<AuthResponse> HandleAsync(AuthRequest request, CancellationToken ct) =>
            Task.FromResult(new AuthResponse(true, "ok", "", new PlayerProfile(1, request.Username, request.Username, 600, 600)));

        public Task<PlayerProfile?> ReadProfileAsync(int userId, CancellationToken ct) =>
            Task.FromResult<PlayerProfile?>(new PlayerProfile(userId, "Alice", "Alice", 600, 600));
    }

    private sealed class LeaderboardAuthFixture(bool failReads = false) : IAuthService, IPlayerProfileReader, ILeaderboardReader
    {
        public Task<AuthResponse> HandleAsync(AuthRequest request, CancellationToken ct) =>
            Task.FromResult(new AuthResponse(true, "ok", "", new PlayerProfile(1, request.Username, request.Username, 600, 600)));

        public Task<PlayerProfile?> ReadProfileAsync(int userId, CancellationToken ct) =>
            Task.FromResult<PlayerProfile?>(new PlayerProfile(userId, "Alice", "Alice", 600, 600));

        public Task<IReadOnlyList<LeaderboardEntry>> GetTopEloAsync(string gameMode, int limit = 5, CancellationToken ct = default)
        {
            if (failReads) throw new InvalidOperationException("Simulated DB failure");
            return Task.FromResult<IReadOnlyList<LeaderboardEntry>>(new[]
            {
                new LeaderboardEntry(1, 1, "Alice", "Alice", 632, gameMode),
                new LeaderboardEntry(2, 2, "Bob", "Bob", 584, gameMode)
            });
        }
    }

    private static async Task<SslStream> ConnectGatewayAsync(TcpClient tcp, X509Certificate2 cert, GameSessions sessions, string username)
    {
        var tls = new SslStream(tcp.GetStream(), false, (_, actual, _, _) => actual is not null &&
            CryptographicOperations.FixedTimeEquals(SHA256.HashData(actual.GetRawCertData()), SHA256.HashData(cert.RawData)));
        await tls.AuthenticateAsClientAsync("localhost");
        var response = await sessions.HandleAsync(new AuthRequest("signin", username, "secret"), default);
        await GameWire.WriteAsync(tls, new GatewayRequest(GatewayRequest.CurrentVersion, "game", Token: response.GameToken!));
        var ack = await GameWire.ReadAsync<GamePacket>(tls).WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Equal(PacketType.AUTHENTICATED, ack?.Type);
        Assert.Null(sessions.Consume(response.GameToken!));
        return tls;
    }

    [Fact]
    public async Task LeaderboardThroughAuthMonitorValidatesModeAndKeepsConnectionAliveOnError()
    {
        using var cert = ClusterTests.Certificate();
        await using var workers = new GameWorkerPool();
        var inner = new LeaderboardAuthFixture();
        var auth = new OnlineChessGame.ServerManager.AuthMonitor(new OnlineChessGame.Auth.AuthAdmissionService(inner));
        var sessions = new GameSessions(auth);
        var context = SslStreamCertificateContext.Create(cert, null, offline: true);
        await using var server = new GameServer(IPAddress.Loopback, context, sessions, auth, workers, 0);
        await server.StartAsync();

        using var tcp = new TcpClient();
        await tcp.ConnectAsync(IPAddress.Loopback, server.Port);
        await using var stream = await ConnectGatewayAsync(tcp, cert, sessions, "Alice");

        // Invalid mode returns ERROR and keeps TCP connection alive.
        await GameWire.WriteAsync(stream, new GamePacket(PacketType.GET_LEADERBOARD, GameMode: "XYZ"));
        var invalidReply = await GameWire.ReadAsync<GamePacket>(stream).WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Equal(PacketType.ERROR, invalidReply?.Type);
        Assert.Equal("LEADERBOARD", invalidReply?.Sender);

        // Valid mode works on the same connection through AuthMonitor -> AuthAdmissionService -> fixture.
        await GameWire.WriteAsync(stream, new GamePacket(PacketType.GET_LEADERBOARD, GameMode: " chess "));
        var validReply = await GameWire.ReadAsync<GamePacket>(stream).WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Equal(PacketType.LEADERBOARD_DATA, validReply?.Type);
        Assert.Equal("CHESS", validReply?.GameMode);
        Assert.Equal(2, validReply?.Leaderboard?.Count);
        Assert.Equal(632, validReply!.Leaderboard![0].Elo);

        // Failure in leaderboard reader returns ERROR without dropping the socket.
        var failingAuth = new OnlineChessGame.ServerManager.AuthMonitor(new OnlineChessGame.Auth.AuthAdmissionService(new LeaderboardAuthFixture(failReads: true)));
        var failingSessions = new GameSessions(failingAuth);
        await using var failingServer = new GameServer(IPAddress.Loopback, context, failingSessions, failingAuth, workers, 0);
        await failingServer.StartAsync();

        using var failTcp = new TcpClient();
        await failTcp.ConnectAsync(IPAddress.Loopback, failingServer.Port);
        await using var failStream = await ConnectGatewayAsync(failTcp, cert, failingSessions, "Alice");

        await GameWire.WriteAsync(failStream, new GamePacket(PacketType.GET_LEADERBOARD, GameMode: "CARO"));
        var errReply = await GameWire.ReadAsync<GamePacket>(failStream).WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Equal(PacketType.ERROR, errReply?.Type);
        Assert.Equal("LEADERBOARD", errReply?.Sender);

        await GameWire.WriteAsync(failStream, new GamePacket(PacketType.GET_ACTIVE_ROOMS));
        var stillAlive = await GameWire.ReadAsync<GamePacket>(failStream).WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Equal(PacketType.ACTIVE_ROOMS_DATA, stillAlive?.Type);

        // AuthMonitor wrapping a service without ILeaderboardReader returns ERROR and keeps connection alive.
        var noLbAuth = new OnlineChessGame.ServerManager.AuthMonitor(new ProfileOnlyAuthFixture());
        var noLbSessions = new GameSessions(noLbAuth);
        await using var noLbServer = new GameServer(IPAddress.Loopback, context, noLbSessions, noLbAuth, workers, 0);
        await noLbServer.StartAsync();

        using var noLbTcp = new TcpClient();
        await noLbTcp.ConnectAsync(IPAddress.Loopback, noLbServer.Port);
        await using var noLbStream = await ConnectGatewayAsync(noLbTcp, cert, noLbSessions, "Alice");

        await GameWire.WriteAsync(noLbStream, new GamePacket(PacketType.GET_LEADERBOARD, GameMode: "ALL"));
        var noLbErr = await GameWire.ReadAsync<GamePacket>(noLbStream).WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Equal(PacketType.ERROR, noLbErr?.Type);
        Assert.Equal("LEADERBOARD", noLbErr?.Sender);

        await GameWire.WriteAsync(noLbStream, new GamePacket(PacketType.GET_ACTIVE_ROOMS));
        var noLbAlive = await GameWire.ReadAsync<GamePacket>(noLbStream).WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Equal(PacketType.ACTIVE_ROOMS_DATA, noLbAlive?.Type);
    }

    [Fact]
    public async Task NonDurableRoomClosureNotifiesSpectators()
    {
        using var cert = ClusterTests.Certificate();
        var sessions = new GameSessions(new ClusterTests.Service());
        await using var server = new GameServer(IPAddress.Loopback, cert, sessions, 0);
        server.Start();

        using var tcpA = new TcpClient();
        using var tcpB = new TcpClient();
        using var tcpSpec = new TcpClient();
        await tcpA.ConnectAsync(IPAddress.Loopback, server.Port);
        await tcpB.ConnectAsync(IPAddress.Loopback, server.Port);
        await tcpSpec.ConnectAsync(IPAddress.Loopback, server.Port);
        await using var a = await Connect(tcpA, cert, sessions, "Alice");
        await using var b = await Connect(tcpB, cert, sessions, "Bob");
        await using var spec = await Connect(tcpSpec, cert, sessions, "Watcher");

        await GameWire.WriteAsync(a, new GamePacket(PacketType.FIND_MATCH, "Alice", GameMode: "CHESS"));
        await GameWire.WriteAsync(b, new GamePacket(PacketType.FIND_MATCH, "Bob", GameMode: "CHESS"));
        var matchedA = await GameWire.ReadAsync<GamePacket>(a).WaitAsync(TimeSpan.FromSeconds(5));
        await GameWire.ReadAsync<GamePacket>(b).WaitAsync(TimeSpan.FromSeconds(5));

        await GameWire.WriteAsync(spec, new GamePacket(PacketType.SPECTATE_ROOM, RoomId: matchedA!.RoomId));
        var joined = await GameWire.ReadAsync<GamePacket>(spec).WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Equal(PacketType.SPECTATE_JOINED, joined?.Type);

        await GameWire.WriteAsync(a, new GamePacket(PacketType.LEAVE_ROOM, "Alice", matchedA.RoomId));
        var opponentLeft = await GameWire.ReadAsync<GamePacket>(b).WaitAsync(TimeSpan.FromSeconds(5));
        var spectatorLeft = await GameWire.ReadAsync<GamePacket>(spec).WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Equal(PacketType.OPPONENT_LEFT, opponentLeft?.Type);
        Assert.Equal(PacketType.OPPONENT_LEFT, spectatorLeft?.Type);
    }

    private sealed class BlockingWriteStream : Stream
    {
        private readonly TaskCompletionSource _release = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource WriteStarted { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public void Release() => _release.TrySetResult();
        public override bool CanRead => false;
        public override bool CanSeek => false;
        public override bool CanWrite => true;
        public override long Length => 0;
        public override long Position { get => 0; set => throw new NotSupportedException(); }
        public override void Flush() { }
        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        public override async ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default)
        {
            WriteStarted.TrySetResult();
            await _release.Task.WaitAsync(cancellationToken);
        }
    }

    [Fact]
    public async Task StalledSpectatorsDoNotBlockBroadcastAndRoomEnforcesSpectatorCap()
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        int port = ((IPEndPoint)listener.LocalEndpoint).Port;

        async Task<(TcpClient Client, TcpClient Server)> OpenPairAsync()
        {
            var accept = listener.AcceptTcpClientAsync();
            var client = new TcpClient();
            await client.ConnectAsync(IPAddress.Loopback, port);
            return (client, await accept);
        }

        var (p1c, p1s) = await OpenPairAsync();
        var (p2c, p2s) = await OpenPairAsync();
        var (fastClient, fastServer) = await OpenPairAsync();
        var (overflowClient, overflowServer) = await OpenPairAsync();
        var stalledPairs = new List<(TcpClient Client, TcpClient Server, BlockingWriteStream Stream)>();
        for (int i = 0; i < 10; i++)
        {
            var (sc, ss) = await OpenPairAsync();
            stalledPairs.Add((sc, ss, new BlockingWriteStream()));
        }

        using var _1 = p1c; using var _2 = p1s;
        using var _3 = p2c; using var _4 = p2s;
        using var _5 = fastClient; using var _6 = fastServer;
        using var _7 = overflowClient; using var _8 = overflowServer;

        var room = new GameRoom
        {
            RoomId = "spec-isolation",
            GameMode = "CHESS",
            Player1 = new ClientSession(p1s, p1s.GetStream()) { Username = "Alice" },
            Player2 = new ClientSession(p2s, p2s.GetStream()) { Username = "Bob" }
        };
        room.MarkReady();

        try
        {
            for (int i = 0; i < stalledPairs.Count; i++)
            {
                var slowSpec = new ClientSession(stalledPairs[i].Server, stalledPairs[i].Stream) { Username = $"SlowSpec{i}" };
                Assert.True(room.TryJoinSpectator(slowSpec, enqueueInitialState: false, maxSpectators: 11));
            }
            var fastSpec = new ClientSession(fastServer, fastServer.GetStream()) { Username = "FastSpec" };
            var overflowSpec = new ClientSession(overflowServer, overflowServer.GetStream()) { Username = "OverflowSpec" };

            Assert.True(room.TryJoinSpectator(fastSpec, enqueueInitialState: false, maxSpectators: 11));
            Assert.False(room.TryJoinSpectator(overflowSpec, enqueueInitialState: false, maxSpectators: 11));
            Assert.Equal(11, room.SpectatorCount);

            var sw = System.Diagnostics.Stopwatch.StartNew();
            for (int i = 1; i <= 5; i++)
                await room.BroadcastToSpectatorsAsync(new GamePacket(PacketType.CHAT, Sender: "Alice", RoomId: room.RoomId, Payload: $"msg-{i}"));
            sw.Stop();
            Assert.True(sw.ElapsedMilliseconds < 50, $"10 stalled spectators blocked broadcast for {sw.ElapsedMilliseconds}ms");

            await Task.WhenAll(stalledPairs.Select(p => p.Stream.WriteStarted.Task)).WaitAsync(TimeSpan.FromSeconds(5));
            for (int i = 1; i <= 5; i++)
            {
                var received = await GameWire.ReadAsync<GamePacket>(fastClient.GetStream()).WaitAsync(TimeSpan.FromSeconds(5));
                Assert.Equal(PacketType.CHAT, received?.Type);
                Assert.Equal($"msg-{i}", received?.Payload);
            }

            // RemoveClientAsync on a spectator must only remove the spectator without closing the room.
            var manager = new RoomManager();
            manager.RegisterRecoveredRoom(room);
            await manager.RemoveClientAsync(fastSpec);
            Assert.False(room.IsClosed);
            Assert.False(room.IsSpectator(fastSpec));
            Assert.Equal(string.Empty, fastSpec.CurrentRoomId);
        }
        finally
        {
            room.Close();
            foreach (var (sc, ss, stream) in stalledPairs)
            {
                stream.Release();
                sc.Dispose();
                ss.Dispose();
            }
        }
    }
}
