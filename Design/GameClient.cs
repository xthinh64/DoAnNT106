using System.Net.Security;
using System.Net.Sockets;
using OnlineChessGame.Network;

namespace OnlineChessGame;

public sealed class GameClient
{
    public static GameClient Instance { get; } = new();
    private static TimeSpan _sendTimeout = TimeSpan.FromSeconds(5);
    public static TimeSpan SendTimeout => _sendTimeout;

    private volatile TcpClient? _tcp;
    private volatile SslStream? _stream;
    private readonly SemaphoreSlim _sendLock = new(1, 1);
    private readonly SemaphoreSlim _connectLock = new(1, 1);
    private CancellationTokenSource _lifetime = new();
    private CancellationTokenSource? _retryDelayCts;
    private Task? _reconnectTask;
    public long ConnectionVersion { get; private set; }
    private string? authenticatedSession;
    private string? abandonedRoomId;
    private string? _pendingResumeProbeRoomId;
    public bool IsConnected => _stream is not null && _tcp is { Connected: true };
    public bool IsReconnecting => _reconnectTask is { IsCompleted: false };
    public DateTimeOffset? ReconnectDeadlineUtc { get; private set; }
    public int ReconnectRemainingSeconds => ReconnectDeadlineUtc is { } deadline
        ? Math.Max(0, (int)Math.Ceiling((deadline - DateTimeOffset.UtcNow).TotalSeconds))
        : 0;
    public string RecoveryStatusMessage { get; private set; } = string.Empty;
    public event Action<string>? OnRecoveryFailed;
    public event Action? OnReconnected;

    public string CurrentUsername { get; private set; } = string.Empty;
    public string CurrentRoomId { get; set; } = string.Empty;
    public MatchState? CurrentMatchState { get; private set; }
    public bool IsResumedMatch { get; private set; }
    public string? MatchQueueAttemptId { get; private set; }
    public bool IsRecovering { get; private set; }
    public int MatchSide { get; private set; }
    public bool IsSpectating { get; private set; }
    public event Action<string, string, int, bool, string>? OnMatchFound; // roomId, opponent, elo, first, mode
    public event Action<string>? OnMoveReceived;
    public event Action<string, string>? OnChatReceived;
    public event Action<string>? OnSurrenderReceived;
    public event Action<string>? OnDrawRequestReceived;
    public event Action<bool>? OnDrawResponseReceived;
    public event Action<string>? OnOpponentLeft;
    public event Action? OnDisconnected;
    public event Action<string>? OnMatchUnavailable;
    public event Action<string>? OnErrorReceived;
    public event Action<MatchState, string>? OnMatchState;
    public event Action? OnRecovering;

    // --- THÊM EVENT CHO BẢNG XẾP HẠNG & CHẾ ĐỘ KHÁCH ---
    public event Action<string, IReadOnlyList<LeaderboardEntry>>? OnLeaderboardReceived;
    public event Action<string>? OnLeaderboardError;
    public event Action<IReadOnlyList<ActiveRoomInfo>>? OnActiveRoomsReceived;
    // Tham số: roomId, player1, player1Elo, player2, player2Elo, gameMode, state
    public event Action<string, string, int, string, int, string, MatchState?>? OnSpectateJoined;
    public event Action? OnSpectateLeft;

    public async Task ConnectAsync(string username, CancellationToken ct = default, bool forceReconnect = false)
    {
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(ct, _lifetime.Token);
        ct = linked.Token;
        await _connectLock.WaitAsync(ct);
        try
        {
            ct.ThrowIfCancellationRequested();
            if (!forceReconnect && IsConnected && authenticatedSession == AuthConnection.SessionToken) return;
            if (authenticatedSession != AuthConnection.SessionToken)
            {
                abandonedRoomId = null;
                _pendingResumeProbeRoomId = null;
                CurrentRoomId = string.Empty;
                CurrentMatchState = null;
            }
            if (_tcp is not null || _stream is not null)
                CloseTransport();
            CurrentUsername = string.IsNullOrWhiteSpace(username) ? "Player" : username;
            var tcp = new TcpClient();
            SslStream? tls = null;
            try
            {
                using var deadline = CancellationTokenSource.CreateLinkedTokenSource(ct);
                deadline.CancelAfter(TimeSpan.FromSeconds(10));
                var gateway = AuthConnection.CreateClient();
                string session = AuthConnection.SessionToken ?? throw new InvalidOperationException("Vui lòng đăng nhập lại.");
                var ticket = await gateway.RequestTicketAsync(session, deadline.Token);
                if (ticket.Token is null) throw new InvalidOperationException("Phiên game hết hạn. Vui lòng đăng nhập lại.");
                tls = await gateway.ConnectAsync(tcp, deadline.Token);
                ConfigureKeepAlive(tcp);
                await GameWire.WriteAsync(tls, new GatewayRequest(GatewayRequest.CurrentVersion, "game", Token: ticket.Token), deadline.Token);
                var reply = await GameWire.ReadAsync<GamePacket>(tls, deadline.Token);
                if (reply?.Type != PacketType.AUTHENTICATED)
                    throw new InvalidOperationException("Phiên game hết hạn. Vui lòng đăng nhập lại.");
                ct.ThrowIfCancellationRequested();
                if (AuthConnection.SessionToken != session) throw new OperationCanceledException();
                if (reply.Player is { } refreshed && AuthConnection.Player?.UserId == refreshed.UserId)
                    AuthConnection.Player = refreshed;
                authenticatedSession = session;
                _tcp = tcp;
                _stream = tls;
                _ = Task.Run(() => ListenLoopAsync(tcp, tls));
                OnReconnected?.Invoke();
            }
            catch (OperationCanceledException ex) when (!ct.IsCancellationRequested)
            {
                if (ReferenceEquals(tcp, _tcp)) CloseTransport();
                tls?.Dispose();
                tcp.Dispose();
                throw new TimeoutException("Kết nối tới máy chủ quá thời gian chờ.", ex);
            }
            catch
            {
                if (ReferenceEquals(tcp, _tcp)) CloseTransport();
                tls?.Dispose();
                tcp.Dispose();
                throw;
            }
        }
        finally { _connectLock.Release(); }
    }

    public void TriggerReconnectNow(string? usernameFallback = null)
    {
        if (!string.IsNullOrWhiteSpace(usernameFallback) && string.IsNullOrWhiteSpace(CurrentUsername))
            CurrentUsername = usernameFallback;
        try { _retryDelayCts?.Cancel(); }
        catch (ObjectDisposedException) { }
        if (!IsConnected && AuthConnection.SessionToken is not null)
            StartReconnect();
    }

    private void StartReconnect()
    {
        if (_reconnectTask is { IsCompleted: false }) return;
        var token = _lifetime.Token;
        _reconnectTask = Task.Run(() => ReconnectAsync(token));
    }

    private async Task ReconnectAsync(CancellationToken ct)
    {
        ReconnectDeadlineUtc = DateTimeOffset.UtcNow.AddSeconds(90);
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(ct);
        deadline.CancelAfter(TimeSpan.FromSeconds(90));
        var retry = deadline.Token;
        try
        {
            while (true)
            {
                retry.ThrowIfCancellationRequested();
                try
                {
                    string expectedRoom = CurrentRoomId;
                    await ConnectAsync(CurrentUsername, retry);
                    if (!string.IsNullOrEmpty(expectedRoom) && IsConnected)
                    {
                        _pendingResumeProbeRoomId = expectedRoom;
                        try { await RequestActiveRoomsAsync(); }
                        catch (IOException) { }
                    }
                    // AUTHENTICATED alone does not prove that a retained room resumed.
                    while (IsConnected && IsRecovering && !string.IsNullOrEmpty(_pendingResumeProbeRoomId))
                        await Task.Delay(250, retry);
                    if (IsConnected)
                    {
                        ReconnectDeadlineUtc = null;
                        return;
                    }
                }
                catch (Exception ex) when (ex is IOException or SocketException or TimeoutException or OperationCanceledException)
                {
                    if (retry.IsCancellationRequested) throw;
                }
                using var delayWake = CancellationTokenSource.CreateLinkedTokenSource(retry);
                _retryDelayCts = delayWake;
                try { await Task.Delay(1000, delayWake.Token); }
                catch (OperationCanceledException) when (!retry.IsCancellationRequested) { }
                finally { if (ReferenceEquals(_retryDelayCts, delayWake)) _retryDelayCts = null; }
            }
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            ReconnectDeadlineUtc = null;
        }
        catch (Exception ex) when (ex is OperationCanceledException or InvalidOperationException or ArgumentException or System.Security.Authentication.AuthenticationException)
        {
            ReconnectDeadlineUtc = null;
            if (ct.IsCancellationRequested) return;
            CloseTransport();
            IsRecovering = false;
            OnRecoveryFailed?.Invoke("Không thể khôi phục phiên. Vui lòng đăng nhập lại (thời hạn 90 giây).");
        }
    }

    private async Task ListenLoopAsync(TcpClient tcp, SslStream stream)
    {
        try
        {
            while (ReferenceEquals(_tcp, tcp))
            {
                var packet = await GameWire.ReadAsync<GamePacket>(stream);
                if (!ReferenceEquals(_tcp, tcp)) break;
                if (packet is null) break;
                if (packet.Type is not (PacketType.MATCH_FOUND or PacketType.ERROR or PacketType.AUTHENTICATED or PacketType.LEADERBOARD_DATA or PacketType.ACTIVE_ROOMS_DATA
                    or PacketType.SPECTATE_JOINED or PacketType.LEAVE_SPECTATE) &&
                    packet.RoomId != CurrentRoomId) continue;

                switch (packet.Type)
                {
                    case PacketType.ERROR:
                        if (string.Equals(packet.Sender, "LEADERBOARD", StringComparison.OrdinalIgnoreCase))
                        {
                            OnLeaderboardError?.Invoke(string.IsNullOrWhiteSpace(packet.Payload)
                                ? "Không thể tải bảng xếp hạng."
                                : packet.Payload);
                        }
                        else if (string.IsNullOrEmpty(CurrentRoomId))
                        {
                            OnMatchUnavailable?.Invoke(packet.Payload);
                        }
                        else
                        {
                            OnErrorReceived?.Invoke(string.IsNullOrWhiteSpace(packet.Payload)
                                ? "Đã xảy ra lỗi từ máy chủ."
                                : packet.Payload);
                        }
                        break;
                    case PacketType.MATCH_FOUND:
                        {
                            _pendingResumeProbeRoomId = null;
                            if (packet.RoomId == abandonedRoomId)
                            {
                                await SendAsync(new GamePacket(PacketType.LEAVE_ROOM, RoomId: packet.RoomId));
                                abandonedRoomId = null;
                                break;
                            }
                            CurrentRoomId = packet.RoomId;
                            IsSpectating = false;
                            MatchQueueAttemptId = packet.QueueAttemptId;
                            var parts = packet.Payload.Split('|');
                            IsResumedMatch = parts.Length > 2 && parts[2] == "RESUME";
                            bool isFirst = parts.Length > 0 && parts[0] == "FIRST";
                            MatchSide = isFirst ? 1 : 2;
                            CurrentMatchState = packet.State;
                            IsRecovering = false;
                            RecoveryStatusMessage = string.Empty;
                            int oppElo = parts.Length > 1 && int.TryParse(parts[1], out int e) ? e : 600;
                            OnMatchFound?.Invoke(packet.RoomId, packet.Sender, oppElo, isFirst, packet.GameMode);
                            if (packet.State is { } restored) OnMatchState?.Invoke(restored, "");
                            break;
                        }
                    case PacketType.RECOVERING when packet.RoomId == CurrentRoomId:
                        IsRecovering = true;
                        RecoveryStatusMessage = string.IsNullOrWhiteSpace(packet.Payload)
                            ? "Đang khôi phục phòng chơi, đồng hồ tạm dừng…"
                            : packet.Payload;
                        OnRecovering?.Invoke();
                        break;
                    case PacketType.STATE when packet.RoomId == CurrentRoomId && packet.State is { } state:
                    {
                        var previous = CurrentMatchState;
                        if (previous is not null && (state.Generation < previous.Generation || state.Revision < previous.Revision)) break;
                        CurrentMatchState = state;
                        IsRecovering = false;
                        RecoveryStatusMessage = string.Empty;
                        if (state.Rating is { } rating && AuthConnection.Player is { } player)
                            AuthConnection.Player = rating.Apply(player);
                        OnMatchState?.Invoke(state, packet.Payload);
                        if (state.DrawOfferedBy != 0 && state.DrawOfferedBy != MatchSide && state.DrawOfferedBy != previous?.DrawOfferedBy)
                            OnDrawRequestReceived?.Invoke("");
                        break;
                    }
                    case PacketType.MOVE:
                        OnMoveReceived?.Invoke(packet.Payload);
                        break;
                    case PacketType.CHAT:
                        OnChatReceived?.Invoke(packet.Sender, packet.Payload);
                        break;
                    case PacketType.SURRENDER:
                        OnSurrenderReceived?.Invoke(packet.Sender);
                        break;
                    case PacketType.DRAW_REQUEST:
                        OnDrawRequestReceived?.Invoke(packet.Sender);
                        break;
                    case PacketType.DRAW_RESPONSE:
                        OnDrawResponseReceived?.Invoke(packet.Payload == "ACCEPT");
                        break;
                    case PacketType.OPPONENT_LEFT:
                        if (packet.RoomId != CurrentRoomId) break;
                        _pendingResumeProbeRoomId = null;
                        CurrentRoomId = string.Empty;
                        IsSpectating = false;
                        CurrentMatchState = null;
                        IsRecovering = false;
                        RecoveryStatusMessage = string.Empty;
                        OnOpponentLeft?.Invoke(packet.Payload);
                        break;
                    case PacketType.LEADERBOARD_DATA:
                        {
                            var entries = packet.Leaderboard ?? Array.Empty<LeaderboardEntry>();
                            string mode = !string.IsNullOrWhiteSpace(packet.GameMode)
                                ? packet.GameMode
                                : (entries.Count > 0 ? entries[0].GameMode : "CHESS");
                            OnLeaderboardReceived?.Invoke(mode, entries);
                            break;
                        }

                    case PacketType.ACTIVE_ROOMS_DATA:
                        if (!string.IsNullOrEmpty(_pendingResumeProbeRoomId))
                        {
                            string missingRoom = _pendingResumeProbeRoomId;
                            _pendingResumeProbeRoomId = null;
                            if (CurrentRoomId == missingRoom)
                            {
                                CurrentRoomId = string.Empty;
                                CurrentMatchState = null;
                                IsResumedMatch = false;
                                IsRecovering = false;
                                RecoveryStatusMessage = string.Empty;
                                OnOpponentLeft?.Invoke("Phòng chơi đã kết thúc hoặc hết thời gian chờ kết nối lại (90 giây) khi bạn mất mạng.");
                            }
                        }
                        OnActiveRoomsReceived?.Invoke(packet.Rooms ?? Array.Empty<ActiveRoomInfo>());
                        break;

                    case PacketType.SPECTATE_JOINED:
                        {
                            CurrentRoomId = packet.RoomId;
                            IsSpectating = true;
                            IsResumedMatch = false;
                            MatchSide = 0;
                            CurrentMatchState = packet.State;
                            IsRecovering = false;
                            RecoveryStatusMessage = string.Empty;

                            var names = (packet.Sender ?? "").Split('|');
                            string p1 = names.Length > 0 && !string.IsNullOrWhiteSpace(names[0]) ? names[0] : "Player 1";
                            string p2 = names.Length > 1 && !string.IsNullOrWhiteSpace(names[1]) ? names[1] : "Player 2";

                            var elos = (packet.Payload ?? "").Split('|');
                            int p1Elo = elos.Length > 0 && int.TryParse(elos[0], out int e1) ? e1 : 600;
                            int p2Elo = elos.Length > 1 && int.TryParse(elos[1], out int e2) ? e2 : 600; 

                            OnSpectateJoined?.Invoke(packet.RoomId, p1, p1Elo, p2, p2Elo, packet.GameMode, packet.State);
                            if (packet.State is { } currentState)
                                OnMatchState?.Invoke(currentState, "");
                            break;
                        }

                    case PacketType.LEAVE_SPECTATE:
                        {
                            if (IsSpectating || packet.RoomId == CurrentRoomId)
                            {
                                CurrentRoomId = string.Empty;
                                CurrentMatchState = null;
                                IsSpectating = false;
                                IsRecovering = false;
                                OnSpectateLeft?.Invoke();
                            }
                            break;
                        }
                }
            }
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or ObjectDisposedException or System.Text.Json.JsonException) { }
        finally
        {
            if (ReferenceEquals(_tcp, tcp))
            {
                CloseTransport();
                if (IsSpectating)
                {
                    CurrentRoomId = string.Empty;
                    IsSpectating = false;
                }
                IsRecovering = !string.IsNullOrEmpty(CurrentRoomId);
                OnDisconnected?.Invoke();
                StartReconnect();
            }
        }
    }

    public void Disconnect()
    {
        CloseTransport();
        _lifetime.Cancel();
        _lifetime = new CancellationTokenSource();
        try { _retryDelayCts?.Cancel(); } catch (ObjectDisposedException) { }
        _retryDelayCts = null;
        _reconnectTask = null;
        ReconnectDeadlineUtc = null;
        _pendingResumeProbeRoomId = null;
        CurrentRoomId = string.Empty;
        CurrentMatchState = null;
        IsResumedMatch = false;
        IsSpectating = false;
        IsRecovering = false;
        RecoveryStatusMessage = string.Empty;
    }

    public async Task LeaveRoomAsync()
    {
        string room = CurrentRoomId;
        if (!string.IsNullOrEmpty(room)) abandonedRoomId = room;
        _lifetime.Cancel();
        _lifetime = new CancellationTokenSource();
        try { _retryDelayCts?.Cancel(); } catch (ObjectDisposedException) { }
        _retryDelayCts = null;
        _reconnectTask = null;
        ReconnectDeadlineUtc = null;
        _pendingResumeProbeRoomId = null;
        ConnectionVersion++;
        CurrentRoomId = string.Empty;
        CurrentMatchState = null;
        IsResumedMatch = false;
        IsSpectating = false;
        IsRecovering = false;
        RecoveryStatusMessage = string.Empty;
        try
        {
            if (!string.IsNullOrEmpty(room) && IsConnected)
            {
                using var leaveTimeout = new CancellationTokenSource(TimeSpan.FromSeconds(3));
                await SendAsync(new GamePacket(PacketType.LEAVE_ROOM, RoomId: room), leaveTimeout.Token);
            }
        }
        catch (Exception ex) when (ex is IOException or TimeoutException or OperationCanceledException) { CloseTransport(); }
    }

    private void CloseTransport()
    {
        ConnectionVersion++;
        var tcp = _tcp;
        var stream = _stream;
        _stream = null;
        _tcp = null;
        stream?.Dispose();
        tcp?.Dispose();
    }

    private static void ConfigureKeepAlive(TcpClient tcp)
    {
        try
        {
            tcp.NoDelay = true;
            // 15s idle + 3 * 5s probes = ~30s silent-drop detection, well inside the 90s recovery window.
            tcp.Client.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.KeepAlive, true);
            tcp.Client.SetSocketOption(SocketOptionLevel.Tcp, SocketOptionName.TcpKeepAliveTime, 15);
            tcp.Client.SetSocketOption(SocketOptionLevel.Tcp, SocketOptionName.TcpKeepAliveInterval, 5);
            tcp.Client.SetSocketOption(SocketOptionLevel.Tcp, SocketOptionName.TcpKeepAliveRetryCount, 3);
        }
        catch (Exception ex) when (ex is SocketException or PlatformNotSupportedException or ObjectDisposedException)
        {
        }
    }

    public async Task SendAsync(GamePacket packet, CancellationToken ct = default)
    {
        var tcp = _tcp;
        var stream = _stream;
        if (stream is null || tcp is not { Connected: true })
            throw new IOException("Chưa kết nối game server.");

        var outbound = packet with
        {
            Sender = CurrentUsername,
            RoomId = string.IsNullOrEmpty(packet.RoomId) ? CurrentRoomId : packet.RoomId
        };

        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(ct);
        deadline.CancelAfter(_sendTimeout);
        bool entered = false;
        bool writeStarted = false;
        try
        {
            await _sendLock.WaitAsync(deadline.Token);
            entered = true;
            if (!ReferenceEquals(tcp, _tcp) || !ReferenceEquals(stream, _stream))
                throw new IOException("Kết nối game đã thay đổi.");
            writeStarted = true;
            await GameWire.WriteAsync(stream, outbound, deadline.Token);
        }
        catch (OperationCanceledException exception)
        {
            // Any cancellation after writeStarted may leave a partial TLS frame on the stream.
            // Dispose the socket without clearing _tcp so ListenLoopAsync triggers disconnect/reconnect cleanly.
            if (writeStarted && ReferenceEquals(tcp, _tcp) && ReferenceEquals(stream, _stream))
            {
                try { tcp.Dispose(); }
                catch (ObjectDisposedException) { }
            }
            if (ct.IsCancellationRequested) throw;
            throw new IOException("Gửi dữ liệu tới game server quá thời gian chờ.", exception);
        }
        catch (ObjectDisposedException exception)
        {
            throw new IOException("Kết nối game server đã đóng.", exception);
        }
        finally
        {
            if (entered) _sendLock.Release();
        }
    }

    // ================= CÁC HÀM GỌI TỪ GIAO DIỆN (UI) =================

    public Task RequestLeaderboardAsync(string gameMode = "CHESS") =>
        SendAsync(new GamePacket(PacketType.GET_LEADERBOARD, RoomId: "", GameMode: gameMode));

    public Task RequestActiveRoomsAsync() =>
        SendAsync(new GamePacket(PacketType.GET_ACTIVE_ROOMS, RoomId: ""));

    public Task JoinSpectateAsync(string roomId) =>
        SendAsync(new GamePacket(PacketType.SPECTATE_ROOM, RoomId: roomId));

    public async Task LeaveSpectateAsync()
    {
        string room = CurrentRoomId;
        CurrentRoomId = string.Empty;
        CurrentMatchState = null;
        IsSpectating = false;
        IsRecovering = false;

        if (!string.IsNullOrEmpty(room) && IsConnected)
        {
            try
            {
                using var leaveTimeout = new CancellationTokenSource(TimeSpan.FromSeconds(3));
                await SendAsync(new GamePacket(PacketType.LEAVE_SPECTATE, RoomId: room), leaveTimeout.Token);
            }
            catch (Exception ex) when (ex is IOException or TimeoutException or OperationCanceledException)
            {
                CloseTransport();
            }
        }
    }
}
