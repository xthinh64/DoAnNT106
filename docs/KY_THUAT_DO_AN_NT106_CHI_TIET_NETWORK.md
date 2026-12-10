# Giải thích chi tiết từng File Mã nguồn — Tầng `Network/` (OnlineChessGame)

Tài liệu bổ trợ cho [KY_THUAT_DO_AN_NT106_ONLINE_CHESS.md](./KY_THUAT_DO_AN_NT106_ONLINE_CHESS.md).  
Phạm vi: toàn bộ **8 file `.cs`** trong thư mục `Network/` (`OnlineChessGame.Network.csproj`) — tầng giao thức, khung truyền tải TLS, định danh phiên và logging vận hành dùng chung giữa **Client (`Design`)**, **Server (`Server`)**, **Auth (`Auth`)** và **ServerManager (`ServerManager`)**, nhưng hoàn toàn **không phụ thuộc WinForms hay MySQL**.

---

## Tổng quan 8 file trong `Network/`

| STT | File | Số dòng | Vai trò cốt lõi | Nơi ứng dụng |
| :-: | --- | :-: | --- | --- |
| 1 | `Network/Contracts.cs` | 45 | Hợp đồng DTO & Interface xác thực, hồ sơ, BXH Top 5, danh sách phòng | `Auth`, `Server`, `ServerManager`, `Design` |
| 2 | `Network/GameProtocol.cs` | 115 | Giao thức game (23 loại gói tin `PacketType`), `MatchState`, `RatingSettlement`, khung nhị phân `GameWire` | `Design/GameClient`, `Server/GameServer`, `Server/DurableMatches`, `Server/GameWorker*` |
| 3 | `Network/GatewayProtocol.cs` | 81 | Giao thức Gateway v3 (`auth` / `ticket` / `game`) & `GatewayClient` (TLS 1.2/1.3 + CustomRootTrust) | `Design/GameClient`, `Design/LoginForm`, `Design/RegisterForm`, `Server/GameServer` |
| 4 | `Network/GameSessions.cs` | 62 | Quản lý phiên 2 lớp trong RAM: `SessionToken` (8 giờ) → `GameToken`/ticket dùng 1 lần (30 giây / 15 phút) | `Server/GameServer`, `Server/Program`, `ServerManager` |
| 5 | `Network/Transport.cs` | 75 | Khung truyền `Wire` (internal) & `AuthClient` xác thực bằng SHA-256 certificate pinning | `Network/AuthCluster`, `Tests/AuthTests`, `Tests/TransportTests` |
| 6 | `Network/AuthCluster.cs` | 166 | Cụm TCP pass-through Gateway + 2 TLS worker loopback cân bằng tải round-robin + fallback | Kênh Auth độc lập (`AuthCluster`) & bộ kiểm thử tích hợp TLS |
| 7 | `Network/OperationalLog.cs` | 31 | Giao diện `IOperationalLog` & bộ lọc `OperationalLog.Safe` chống Log Injection | `Server/GameServer`, `Server/RoomManager`, `Server/DurableMatches`, `ServerManager/AuthMonitor` |
| 8 | `Network/EnvironmentFile.cs` | 74 | Bộ nạp file `.env` cục bộ không ghi đè biến môi trường OS | `Server/Program`, `ServerManager/Program` |

---

## 1. `Network/Contracts.cs`

### Ứng dụng trong hệ thống
- Định nghĩa các **record bất biến (immutable DTO)** và **interface trừu tượng** làm ranh giới phụ thuộc (Dependency Inversion):
  - `Design` (Client) chỉ cần tham chiếu `Network` để gửi `AuthRequest`, nhận `AuthResponse`, hiển thị `PlayerProfile`, `LeaderboardEntry` và `ActiveRoomInfo` mà không bao giờ thấy code MySQL.
  - `Server` và `ServerManager` chỉ gọi qua `IAuthService`, `IPlayerProfileReader`, `ILeaderboardReader` nên dễ dàng bọc các lớp Decorator (`AuthAdmissionService`, `AuthMonitor`) và viết Unit Test bằng fake service không cần DB thật.
- Hợp nhất hằng số Elo khởi điểm `PlayerProfile.DefaultElo = 600` cho toàn bộ dự án (Client, Auth và Server).

### Đoạn code kỹ thuật chính (`Network/Contracts.cs:3-45`)
```csharp
public sealed record AuthRequest(string Action, string Username, string Password, string? DisplayName = null);
public sealed record PlayerProfile(int UserId, string Username, string DisplayName, int ChessElo, int CaroElo)
{
    public const int DefaultElo = 600;
}
public sealed record AuthResponse(bool Success, string Code, string Message,
    PlayerProfile? Player = null, string? GameToken = null, string? SessionToken = null);

public interface IPlayerProfileReader
{
    Task<PlayerProfile?> ReadProfileAsync(int userId, CancellationToken ct);
}

public interface IAuthService
{
    Task<AuthResponse> HandleAsync(AuthRequest request, CancellationToken ct);
}

public sealed record LeaderboardEntry(
    int Rank, int UserId, string Username, string DisplayName, int Elo, string GameMode);

public sealed record ActiveRoomInfo(
    string RoomId, string GameMode, string Player1, int Player1Elo,
    string Player2, int Player2Elo, int SpectatorCount, bool IsRecovering = false);

public interface ILeaderboardReader
{
    Task<IReadOnlyList<LeaderboardEntry>> GetTopEloAsync(string gameMode, int limit = 5, CancellationToken ct = default);
}
```
- **Điểm kỹ thuật đáng chú ý:** `ActiveRoomInfo` chứa cờ `IsRecovering` để sảnh (`DashboardForm`) nhận biết phòng đang chờ đối thủ kết nối lại hay đang diễn ra bình thường; toàn bộ DTO đều là `sealed record` giúp tối ưu so sánh theo giá trị (value equality) và hỗ trợ biểu thức `with` tạo bản sao an toàn trong đa luồng.

---

## 2. `Network/GameProtocol.cs`

### Ứng dụng trong hệ thống
- Là **ngôn ngữ chung duy nhất** của toàn bộ luồng chơi game thời gian thực (tìm trận, nước đi, chat, cầu hòa, đầu hàng, đồng bộ trạng thái sau reconnect/failover, bảng xếp hạng Top 5 và chế độ khán giả Spectator).
- Cung cấp hàm đóng khung nhị phân `GameWire` (4-byte Big-Endian length prefix + JSON UTF-8, trần `16 KiB`) dùng cho **cả kết nối Client ↔ Gateway lẫn kênh IPC nội bộ Gateway ↔ GameWorker**.
- Tích hợp sẵn công thức tính đồng hồ còn lại (`MatchState.Remaining`) và áp dụng kết quả chốt điểm Elo (`RatingSettlement.Apply`) để cả Server và Client tính toán nhất quán.

### Đoạn code kỹ thuật chính 1 — Cấu trúc gói tin & trạng thái trận (`Network/GameProtocol.cs:35-76`)
```csharp
public sealed record GamePacket(
    PacketType Type,
    string Sender = "",
    string RoomId = "",
    string GameMode = "CHESS", // "CHESS" hoặc "CARO"
    string Payload = "",
    long? ExpectedRevision = null,
    MatchState? State = null,
    string? QueueAttemptId = null,
    PlayerProfile? Player = null,
    IReadOnlyList<LeaderboardEntry>? Leaderboard = null,
    IReadOnlyList<ActiveRoomInfo>? Rooms = null
);

public sealed record MatchState(long Generation, long Revision, string Moves, int Turn,
    long FirstMilliseconds, long SecondMilliseconds, long TurnStartedAt, long ObservedAt,
    string? Result = null, string? Reason = null, int DrawOfferedBy = 0, RatingSettlement? Rating = null)
{
    public const int MaxMoves = 1024;

    public long Remaining(int side, long now) =>
        Math.Max(0, (side == 1 ? FirstMilliseconds : SecondMilliseconds) -
            (Result is null && Turn == side ? Math.Max(0, now - TurnStartedAt) : 0));
}

public sealed record RatingSettlement(string Policy, string GameType, int FirstUserId, int SecondUserId,
    int FirstBefore, int SecondBefore, int Delta)
{
    public int FirstAfter => FirstBefore + Delta;
    public int SecondAfter => SecondBefore - Delta;
    public PlayerProfile Apply(PlayerProfile player)
    {
        if (player.UserId != FirstUserId && player.UserId != SecondUserId) return player;
        int elo = player.UserId == FirstUserId ? FirstAfter : SecondAfter;
        return GameType switch
        {
            "CHESS" => player with { ChessElo = elo },
            "CARO" => player with { CaroElo = elo },
            _ => player
        };
    }
}
```
- **Điểm kỹ thuật đáng chú ý:**
  - `ExpectedRevision` cho phép server kiểm tra điều kiện lạc quan (optimistic concurrency): bác bỏ gói nước đi lặp/cũ khi mạng lag.
  - `QueueAttemptId` gắn định danh lượt tìm trận để `DashboardForm` loại bỏ `MATCH_FOUND` muộn nếu người chơi đã kịp bấm Hủy tìm trận.
  - `Generation` và `Revision` tạo thành **fencing token** 2 chiều: `Generation` tăng mỗi lần chuyển giao sang worker mới (failover), `Revision` tăng đơn điệu theo từng bước đi hoặc thay đổi đồng hồ.

### Đoạn code kỹ thuật chính 2 — Framing nhị phân chống phân mảnh & OOM (`Network/GameProtocol.cs:78-115`)
```csharp
public static class GameWire
{
    public const int MaxFrame = 16 * 1024;

    public static async Task<T?> ReadAsync<T>(Stream stream, CancellationToken ct = default)
    {
        var header = new byte[4];
        try { await stream.ReadExactlyAsync(header, ct); }
        catch (EndOfStreamException) { return default; }

        int size = BinaryPrimitives.ReadInt32BigEndian(header);
        if (size <= 0 || size > MaxFrame)
            throw new InvalidDataException("Invalid game frame length.");

        var payload = new byte[size];
        await stream.ReadExactlyAsync(payload, ct);
        return JsonSerializer.Deserialize<T>(payload);
    }

    public static async Task WriteAsync<T>(Stream stream, T value, CancellationToken ct = default)
    {
        var payload = JsonSerializer.SerializeToUtf8Bytes(value);
        if (payload.Length > MaxFrame)
            throw new InvalidDataException("Game frame exceeds 16 KiB.");

        var header = new byte[4];
        BinaryPrimitives.WriteInt32BigEndian(header, payload.Length);
        await stream.WriteAsync(header, ct);
        await stream.WriteAsync(payload, ct);
        await stream.FlushAsync(ct);
    }
}
```
- **Điểm kỹ thuật đáng chú ý:** `ReadExactlyAsync` giải quyết triệt để bài toán TCP stream fragmentation/coalescing; kiểm tra `size <= 0 || size > MaxFrame` **trước** khi cấp phát mảng `new byte[size]` chặn hoàn toàn tấn công Memory Exhaustion (gửi header `0x7FFFFFFF` làm sập RAM server).

---

## 3. `Network/GatewayProtocol.cs`

### Ứng dụng trong hệ thống
- Định nghĩa phong bì mở đầu **Gateway v3** (`GatewayRequest`) để gộp toàn bộ 3 nghiệp vụ (`auth`, `ticket`, `game`) lên **1 cổng TCP/TLS duy nhất `8888`**:
  - `Operation = "auth"`: Đăng nhập / đăng ký (kết nối ngắn, 1 request – 1 response).
  - `Operation = "ticket"`: Đổi `SessionToken` lấy vé vào phòng game dùng 1 lần (`GameTicket`).
  - `Operation = "game"`: Nâng cấp cùng kênh TLS đó thành kết nối dài hạn truyền các `GamePacket`.
- Cung cấp lớp `GatewayClient` dùng trong `Design/LoginForm`, `Design/RegisterForm` và `Design/GameClient` để thiết lập TLS 1.2/1.3, kiểm tra endpoint chặt chẽ và hỗ trợ cả CA công cộng (VPS/Let's Encrypt) lẫn CA nội bộ (`CustomRootTrust` cho LAN).

### Đoạn code kỹ thuật chính (`Network/GatewayProtocol.cs:8-63`)
```csharp
public sealed record GatewayRequest(int Version, string Operation, AuthRequest? Auth = null, string? Token = null)
{
    public const int CurrentVersion = 3;
}

public sealed record GameTicket(string? Token);

public sealed class GatewayClient(string endpoint, X509Certificate2? trustedRoot = null)
{
    public async Task<SslStream> ConnectAsync(TcpClient tcp, CancellationToken ct)
    {
        if (!Uri.TryCreate($"tcp://{endpoint}", UriKind.Absolute, out var uri) ||
            uri.Port is < 1 or > 65535 || uri.Host.Length == 0 ||
            uri.AbsolutePath != "/" || uri.UserInfo.Length != 0 || uri.Query.Length != 0 || uri.Fragment.Length != 0)
            throw new ArgumentException("Expected host:port.", nameof(endpoint));

        await tcp.ConnectAsync(uri.IdnHost, uri.Port, ct);
        var tls = new SslStream(tcp.GetStream());
        try
        {
            var options = new SslClientAuthenticationOptions
            {
                TargetHost = uri.IdnHost, EnabledSslProtocols = SslProtocols.Tls12 | SslProtocols.Tls13
            };
            if (trustedRoot is not null)
            {
                // App-local LAN CAs can be provisioned without an online revocation service.
                options.CertificateChainPolicy = new X509ChainPolicy
                {
                    TrustMode = X509ChainTrustMode.CustomRootTrust,
                    RevocationMode = X509RevocationMode.NoCheck
                };
                options.CertificateChainPolicy.CustomTrustStore.Add(trustedRoot);
            }
            await tls.AuthenticateAsClientAsync(options, ct);
            return tls;
        }
        catch { tls.Dispose(); throw; }
    }

    public async Task<AuthResponse> SendAsync(AuthRequest request, CancellationToken ct = default)
    {
        var response = await ExchangeAsync<AuthResponse>(new(GatewayRequest.CurrentVersion, "auth", Auth: request), ct);
        if (response.Code is null || response.Message is null ||
            (response.Success && (response.Player is null || (request.Action == "signin" && response.SessionToken is null))))
            throw new IOException("Invalid gateway authentication response.");
        return response;
    }

    public Task<GameTicket> RequestTicketAsync(string token, CancellationToken ct) =>
        ExchangeAsync<GameTicket>(new(GatewayRequest.CurrentVersion, "ticket", Token: token), ct);
}
```
- **Điểm kỹ thuật đáng chú ý:**
  - Phân tích endpoint bằng `Uri.TryCreate` và cấm đường dẫn/userinfo/query/fragment chống injection cấu hình.
  - Không bao giờ tắt kiểm tra chứng chỉ (không dùng callback `(_, _, _, _) => true`). Khi triển khai LAN không có internet, client nạp file `ca.cer` vào `CustomTrustStore` với `X509ChainTrustMode.CustomRootTrust` — vẫn xác thực đầy đủ chữ ký chuỗi chứng chỉ và hostname/IP SAN!
  - Mọi `ExchangeAsync` đều có deadline cứng `10s` qua `CancellationTokenSource.CreateLinkedTokenSource`.

---

## 4. `Network/GameSessions.cs`

### Ứng dụng trong hệ thống
- Quản lý vòng đời xác thực phiên trong bộ nhớ Gateway (`Server/GameServer`) theo mô hình **2 tầng token** để giảm thiểu rủi ro lộ thông tin đăng nhập và chống tấn công phát lại (replay attack):
  1. `SessionToken` (hạn 8 giờ): cấp sau khi đăng nhập thành công, giữ ở Client để xin vé kết nối lại khi đứt mạng mà **không cần lưu mật khẩu người dùng**.
  2. `GameToken` / Ticket dùng 1 lần (hạn 30 giây khi xin từ `IssueTicket`, hoặc 15 phút khi cấp trực tiếp qua `HandleAsync`): bị xóa nguyên tử ngay lập tức qua `tokens.TryRemove` khi `Consume()` gọi lần đầu.
- Chỉ lưu **mã băm SHA-256** (`Digest(token)`) làm khóa trong `ConcurrentDictionary`, không lưu token gốc trong bảng tra cứu RAM.
- Cung cấp `RefreshAsync` để đọc lại Elo mới nhất từ DB (`IPlayerProfileReader`) mỗi khi người chơi kết nối lại hoặc mở phiên mới.

### Đoạn code kỹ thuật chính (`Network/GameSessions.cs:7-62`)
```csharp
public sealed class GameSessions : IAuthService
{
    private readonly IAuthService auth;
    private readonly ConcurrentDictionary<string, (PlayerProfile Player, DateTimeOffset Expires)> tokens = new();
    private readonly ConcurrentDictionary<string, (PlayerProfile Player, DateTimeOffset Expires)> loginSessions = new();
    public GameSessions(IAuthService auth) => this.auth = auth;

    public async Task<PlayerProfile> RefreshAsync(PlayerProfile player, CancellationToken ct) =>
        auth is IPlayerProfileReader reader
            ? await reader.ReadProfileAsync(player.UserId, ct) ?? throw new IOException("Player no longer exists.")
            : player;

    public PlayerProfile? Consume(string token)
    {
        if (token.Length != 64) return null;
        return tokens.TryRemove(Digest(token), out var session) && session.Expires > DateTimeOffset.UtcNow
            ? session.Player : null;
    }

    public string CreateSession(PlayerProfile player)
    {
        var now = DateTimeOffset.UtcNow;
        foreach (var item in loginSessions)
            if (item.Value.Expires <= now) loginSessions.TryRemove(item.Key, out _);
        string token = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
        loginSessions[Digest(token)] = (player, now.AddHours(8));
        return token;
    }

    public string? IssueTicket(string? sessionToken)
    {
        var now = DateTimeOffset.UtcNow;
        if (sessionToken?.Length != 64 || !loginSessions.TryGetValue(Digest(sessionToken), out var session) ||
            session.Expires <= now)
            return null;
        foreach (var item in tokens)
            if (item.Value.Expires <= now) tokens.TryRemove(item.Key, out _);
        string ticket = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
        var expires = now.AddSeconds(30);
        tokens[Digest(ticket)] = (session.Player, expires < session.Expires ? expires : session.Expires);
        return ticket;
    }

    private static string Digest(string value) =>
        Convert.ToHexString(SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(value)));
}
```
- **Điểm kỹ thuật đáng chú ý:**
  - Sinh token bằng `RandomNumberGenerator.GetBytes(32)` (256-bit CSPRNG, 64 ký tự hex).
  - Hạn của ticket được kẹp không bao giờ vượt quá hạn của `SessionToken` (`expires < session.Expires ? expires : session.Expires`).
  - Tự động dọn các mục hết hạn ngay trong `CreateSession`/`IssueTicket`/`HandleAsync` để tránh rò rỉ bộ nhớ theo thời gian.

---

## 5. `Network/Transport.cs`

### Ứng dụng trong hệ thống
- Triển khai tầng truyền tải chuyên biệt cho kênh xác thực `AuthCluster` gồm:
  - `Wire` (internal): framing 4-byte Big-Endian + JSON UTF-8 trần `16 KiB` (độc lập với `GameWire`, ném `InvalidDataException` nếu gặp EOF/JSON null/sai định dạng).
  - `AuthClient`: client gọi xác thực 1 lần/1 kết nối (không bao giờ tự retry auth để tránh khuếch đại đăng nhập lặp), bảo vệ kênh TLS bằng **Certificate Pinning SHA-256 trên toàn bộ chứng chỉ DER** với so sánh hằng thời gian (`FixedTimeEquals`).

### Đoạn code kỹ thuật chính (`Network/Transport.cs:36-75`)
```csharp
public sealed class AuthClient
{
    private readonly string host;
    private readonly int port;
    private readonly byte[] pin;
    public AuthClient(string endpoint, string certificatePin)
    {
        // ... kiểm tra định dạng host:port, [IPv6]:port và đúng 32 byte SHA-256 hex ...
        pin = Convert.FromHexString(certificatePin);
        if (pin.Length != 32) throw new ArgumentException("Pin must contain 32 bytes.", nameof(certificatePin));
    }
    public async Task<AuthResponse> SendAsync(AuthRequest request, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(10));
        using var tcp = new TcpClient();
        await tcp.ConnectAsync(host, port, timeout.Token);
        using var tls = new SslStream(tcp.GetStream(), false, (_, certificate, _, _) =>
            certificate is not null &&
            CryptographicOperations.FixedTimeEquals(SHA256.HashData(certificate.GetRawCertData()), pin));
        await tls.AuthenticateAsClientAsync(new SslClientAuthenticationOptions
        {
            TargetHost = host,
            EnabledSslProtocols = SslProtocols.Tls12 | SslProtocols.Tls13
        }, timeout.Token);
        await Wire.WriteAsync(tls, request, timeout.Token);
        var response = await Wire.ReadAsync<AuthResponse>(tls, timeout.Token);
        if (response.Code is null || response.Message is null || (response.Success && response.Player is null))
            throw new InvalidDataException("Invalid authentication response contract.");
        return response;
    }
}
```
- **Điểm kỹ thuật đáng chú ý:** So sánh pin bằng `CryptographicOperations.FixedTimeEquals` ngăn chặn rò rỉ thông tin qua kênh thời gian (timing side-channel), đồng thời fail-closed ngay khi pin sai hoặc thiếu trước khi gửi bất kỳ byte mật khẩu nào.

---

## 6. `Network/AuthCluster.cs`

### Ứng dụng trong hệ thống
- Triển khai kiến trúc **TCP Pass-Through Gateway + 2 Loopback TLS Workers** (`8888` → `9001` / `9002`) phục vụ kiểm thử và triển khai mô hình cụm Auth có cân bằng tải (Round-Robin) và dự phòng (TCP-connect fallback):
  - Gateway **không giải mã TLS** — nó chỉ chuyển tiếp nguyên luồng byte mã hóa 2 chiều giữa client và worker loopback; TLS được kết thúc tại worker.
  - Hai cổng worker chỉ bind `IPAddress.Loopback` (`127.0.0.1`), không lộ ra mạng ngoài.
  - Ba `SemaphoreSlim(128)` **độc lập** cho Gateway, Worker 1 và Worker 2 giúp các kết nối rảnh rỗi ở Gateway không bao giờ làm đói (starve) suất tiếp nhận của Worker.

### Đoạn code kỹ thuật chính (`Network/AuthCluster.cs:112-159`)
```csharp
private async Task WorkerAsync(TcpClient tcp, bool first)
{
    using var deadline = Deadline();
    var ct = deadline.Token;
    using var tls = new SslStream(tcp.GetStream(), false);
    await tls.AuthenticateAsServerAsync(new SslServerAuthenticationOptions
    {
        ServerCertificate = certificate,
        EnabledSslProtocols = SslProtocols.Tls12 | SslProtocols.Tls13,
        ClientCertificateRequired = false
    }, ct);
    var request = await Wire.ReadAsync<AuthRequest>(tls, ct);
    if (string.IsNullOrWhiteSpace(request.Action) || string.IsNullOrWhiteSpace(request.Username) || request.Password is null)
    {
        await Wire.WriteAsync(tls, new AuthResponse(false, "INVALID_REQUEST", "Action, username and password are required."), ct);
        return;
    }
    if (first) Interlocked.Increment(ref worker1Requests); else Interlocked.Increment(ref worker2Requests);
    var response = await service.HandleAsync(request, ct).WaitAsync(ct);
    await Wire.WriteAsync(tls, response, ct);
}

private async Task GatewayAsync(TcpClient tcp)
{
    using var deadline = Deadline();
    var ct = deadline.Token;
    int first = (Interlocked.Increment(ref route) & 1) == 1 ? Worker1Port : Worker2Port;
    int second = first == Worker1Port ? Worker2Port : Worker1Port;
    using var upstream = new TcpClient();
    var address = IPAddress.Loopback;
    // No downstream bytes are read before a successful connect; fallback is safe only here.
    try { await upstream.ConnectAsync(address, first, ct); }
    catch (SocketException) { await upstream.ConnectAsync(address, second, ct); }
    using var downstream = tcp.GetStream();
    using var target = upstream.GetStream();
    var outgoing = downstream.CopyToAsync(target, ct);
    var incoming = target.CopyToAsync(downstream, ct);
    await Task.WhenAny(outgoing, incoming);
    deadline.Cancel();
    try { await Task.WhenAll(outgoing, incoming); }
    catch (OperationCanceledException) { }
}
```
- **Điểm kỹ thuật đáng chú ý:**
  - Fallback chỉ diễn ra đúng ở pha `upstream.ConnectAsync` **trước khi đọc bất kỳ byte nào** từ client — tuyệt đối không phát lại gói auth sau khi phiên TLS đã bắt đầu.
  - Khi một chiều `CopyToAsync` kết thúc (`Task.WhenAny`), `deadline.Cancel()` lập tức ngắt chiều còn lại để không bao giờ bị rò rỉ kết nối bán mở (half-open socket).
  - `StopAsync` dừng 3 listener, hủy token và `await Task.WhenAll(loops)` + `Task.WhenAll(connections.Values)` để tắt sạch (graceful shutdown).

---

## 7. `Network/OperationalLog.cs`

### Ứng dụng trong hệ thống
- Chuẩn hóa hệ thống ghi nhật ký vận hành an toàn cho cả console (`Server`) lẫn khung theo dõi thời gian thực (`ServerManager/AuthMonitor`).
- Chống lỗ hổng **Log Injection / CRLF Injection / Terminal Escape Injection / Bidi Spoofing** khi tên người dùng, mã phòng hoặc lý do chứa ký tự độc hại.
- Bảo đảm tính **không gây tác dụng phụ (fail-safe)**: lỗi ghi console hay sink không bao giờ được phép làm gián đoạn luồng trận đấu hay lưu DB.

### Đoạn code kỹ thuật chính (`Network/OperationalLog.cs:7-31`)
```csharp
public interface IOperationalLog
{
    void Log(string message);
}

public static class OperationalLog
{
    // Escape delimiters and format/control characters, including bidi and terminal escapes.
    public static string Safe(string? value, int limit = 96, bool field = true)
    {
        var text = new StringBuilder();
        foreach (char c in (value ?? "").Take(limit))
            text.Append(char.IsControl(c) || char.GetUnicodeCategory(c) == UnicodeCategory.Format ||
                c is '\u2028' or '\u2029' || field && c is ('=' or '[' or ']' or '|' or '"' or '\\') ? '_' : c);
        return text.ToString();
    }

    public static void Write(IOperationalLog? sink, string message)
    {
        string safe = Safe(message, 1024, field: false);
        // Logging must never change admission, persistence or transport outcomes.
        try { Console.WriteLine(safe); } catch { }
        try { sink?.Log(safe); } catch { }
    }
}
```
- **Điểm kỹ thuật đáng chú ý:** Phân biệt 2 chế độ: `field: true` (trần 96 ký tự, thay cả `=`, `[`, `]`, `|`, `"`, `\` bằng `_` để giữ cấu trúc `key=value` máy đọc được) và `field: false` (trần 1024 ký tự cho toàn dòng log).

---

## 8. `Network/EnvironmentFile.cs`

### Ứng dụng trong hệ thống
- Giúp cả `Server` (chạy trên Linux VPS / `dotnet run`) và `ServerManager` (chạy WinForms trên Windows) tự tìm và nạp file cấu hình `.env` chứa chuỗi kết nối MySQL, mật khẩu PFX và cổng lắng nghe mà **không hardcode bí mật trong mã nguồn**.
- Tuân thủ quy ước 12-Factor App: **biến môi trường do hệ điều hành / systemd / CI truyền vào luôn được ưu tiên cao hơn** file `.env` cục bộ.

### Đoạn code kỹ thuật chính (`Network/EnvironmentFile.cs:6-74`)
```csharp
public static string? LoadForServer()
{
    // 1. Ưu tiên .env nằm cạnh file thực thi (bản publish)
    string alongsideExecutable = Path.Combine(AppContext.BaseDirectory, ".env");
    if (File.Exists(alongsideExecutable)) { Load(alongsideExecutable); return alongsideExecutable; }

    // 2. Khi chạy dotnet run: đi ngược lên tới thư mục gốc chứa OnlineChessGame.slnx
    DirectoryInfo? directory = new(AppContext.BaseDirectory);
    while (directory is not null)
    {
        string path = Path.Combine(directory.FullName, ".env");
        if (File.Exists(path)) { Load(path); return path; }
        if (File.Exists(Path.Combine(directory.FullName, "OnlineChessGame.slnx"))) break;
        directory = directory.Parent;
    }

    // 3. Fallback thư mục làm việc hiện tại
    string currentDirectoryFile = Path.Combine(Environment.CurrentDirectory, ".env");
    if (File.Exists(currentDirectoryFile)) { Load(currentDirectoryFile); return currentDirectoryFile; }
    return null;
}

public static void Load(string path)
{
    foreach (string rawLine in File.ReadLines(path))
    {
        string line = rawLine.Trim();
        if (line.Length == 0 || line.StartsWith('#')) continue;
        if (line.StartsWith("export ", StringComparison.Ordinal)) line = line[7..].TrimStart();
        int separator = line.IndexOf('=');
        if (separator <= 0) continue;

        string name = line[..separator].Trim();
        if (name.Length == 0 || !IsValidName(name) || Environment.GetEnvironmentVariable(name) is not null)
            continue;

        string value = line[(separator + 1)..].Trim();
        if (value.Length >= 2 && ((value[0] == '"' && value[^1] == '"') ||
                                  (value[0] == '\'' && value[^1] == '\'')))
            value = value[1..^1];

        Environment.SetEnvironmentVariable(name, value);
    }
}
```
- **Điểm kỹ thuật đáng chú ý:** Kiểm tra `Environment.GetEnvironmentVariable(name) is not null` trước khi gán giúp biến môi trường của `systemd` hoặc GitHub Actions không bao giờ bị file `.env` cục bộ ghi đè; hỗ trợ cả cú pháp `export KEY="value"` trên Linux lẫn `KEY=value` trên Windows.
