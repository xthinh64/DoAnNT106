# Giải thích chi tiết từng File Mã nguồn — Tầng `Server/` (OnlineChessGame)

Tài liệu bổ trợ cho [KY_THUAT_DO_AN_NT106_ONLINE_CHESS.md](./KY_THUAT_DO_AN_NT106_ONLINE_CHESS.md) và [KY_THUAT_DO_AN_NT106_CHI_TIET_NETWORK.md](./KY_THUAT_DO_AN_NT106_CHI_TIET_NETWORK.md).  
Phạm vi: toàn bộ **12 file `.cs`** trong thư mục `Server/` (`OnlineChessGame.Server.csproj`) — tầng máy chủ hợp nhất chạy được trên cả Linux VPS và Windows (tích hợp cả tiến trình cha Gateway lẫn tiến trình con Game Worker).

---

## Tổng quan 12 file trong `Server/`

| STT | File | Số dòng | Vai trò cốt lõi | Nơi ứng dụng / Quan hệ |
| :-: | --- | :-: | --- | --- |
| 1 | `Server/Program.cs` | 81 | Điểm vào kép (Gateway / `--game-worker` / `--create-cert`), tuần tự khởi động fail-closed | Binary chạy trên Linux VPS hoặc CLI cục bộ |
| 2 | `Server/ServerNetworkOptions.cs` | 73 | Phân giải IP lắng nghe (`CHESS_BIND_ADDRESS`) và kiểm duyệt SAN (`CHESS_CERT_HOSTS`) | Dùng bởi `Server/Program` và `ServerManager` |
| 3 | `Server/GatewayCertificate.cs` | 45 | Nạp PFX đa nền tảng (`EphemeralKeySet` + `UserKeySet`), tạo `SslStreamCertificateContext`, xuất `.cer` LAN | Dùng bởi `Server/Program` và `ServerManager` |
| 4 | `Server/DatabaseReadiness.cs` | 56 | Preflight chỉ đọc (metadata + `LIMIT 0` + `EXPLAIN`) xác minh schema InnoDB & quyền tối thiểu | Chạy chặn trước khi mở cổng `8888` |
| 5 | `Server/EloPolicy.cs` | 13 | Chính sách tính điểm Elo nội bộ cố định `K=32`, mốc khởi điểm `600` (`internal-elo-k32-v1`) | Gọi bên trong transaction của `MySqlMatchStore` |
| 6 | `Server/MatchRules.cs` | 105 | Trọng tài nghiệp vụ thuần túy (pure function) kiểm luật Cờ vua / Caro, đồng hồ, cầu hòa, đầu hàng | Chạy tách biệt trong tiến trình con `GameWorker` |
| 7 | `Server/MatchStore.cs` | 187 | Giao diện `IMatchStore` & `MySqlMatchStore`: lưu snapshot CAS `(generation, revision)`, chốt Elo chống deadlock | Gọi bởi `DurableMatches` và `GameServer` |
| 8 | `Server/GameWorker.cs` | 171 | Tiến trình con loopback xử lý luật chơi, đo metric CPU/latency EMA, kết nối `WorkerRoom` từ phía Gateway | Spawn bởi `GameWorkerPool` qua `--game-worker` |
| 9 | `Server/GameWorkerPool.cs` | 386 | Quản lý cụm 2 worker (heartbeat 1s, auto-restart 3s, tuyển sinh N-1, định tuyến 5 tầng, loại bỏ secret) | Dùng bởi `GameServer` và `DurableMatches` |
| 10 | `Server/RoomManager.cs` | 573 | `ClientSession`, `GameRoom` (cô lập khán giả bằng bounded `Channel`), `RoomManager` (ghép cặp FIFO, Active Rooms) | Quản lý trạng thái phiên & phòng trong RAM Gateway |
| 11 | `Server/DurableMatches.cs` | 646 | Điều phối trận bền vững: startup recovery, ngắt/kết nối lại 90s, worker failover `Gen+1`, bù đồng hồ, `cause_code` | Lõi chịu lỗi của `GameServer` |
| 12 | `Server/GameServer.cs` | 639 | TLS Gateway v3 cổng `8888`, định tuyến toàn bộ 23 `PacketType`, per-user resume lock, binary-search frame `16 KiB` | Điểm tiếp nhận duy nhất cho mọi Client |

---

## 1. `Server/Program.cs`

### Ứng dụng trong hệ thống
- Là **executable đa chế độ** (single-binary multi-role):
  1. `--game-worker <port> <capacity>`: chạy ở chế độ tiến trình con `GameWorker` (nhận secret qua `stdin`, không đọc `.env`, không chạm DB/chứng chỉ).
  2. `--create-cert`: sinh chứng chỉ PFX RSA-3072 phục vụ phát triển/LAN với `FileMode.CreateNew` (từ chối ghi đè chứng chỉ đang có).
  3. Không tham số: khởi động cụm Gateway hoàn chỉnh theo thứ tự fail-closed: **nạp `.env` → kiểm tra PFX → `DatabaseReadiness.CheckAsync` → khởi động 2 worker `9001/9002` + `WaitUntilReadyAsync` → mở cổng Gateway TLS `8888`**.
- Bảo vệ chống lộ bí mật khi crash khởi động: mọi ngoại lệ hệ thống chỉ in tên kiểu lỗi (`ex.GetType().Name`), tuyệt đối không in chuỗi kết nối DB hay mật khẩu PFX.

### Đoạn code kỹ thuật chính (`Server/Program.cs:9-60, 73-78`)
```csharp
if (args is ["--game-worker", var workerPort, var workerCapacity])
{
    await GameWorker.RunAsync(int.Parse(workerPort, System.Globalization.CultureInfo.InvariantCulture),
        int.Parse(workerCapacity, System.Globalization.CultureInfo.InvariantCulture));
    return 0;
}
EnvironmentFile.LoadForServer();
var bind = ServerNetworkOptions.ResolveBindAddress(Environment.GetEnvironmentVariable("CHESS_BIND_ADDRESS"));
string certPath = Required("CHESS_CERT_PATH");
string certPassword = Required("CHESS_CERT_PASSWORD");
// ...
using var certificate = new GatewayCertificate(certPath, certPassword);
string connection = Required("CHESS_DB_CONNECTION");
bool allowLegacy = string.Equals(Environment.GetEnvironmentVariable("AUTH_ALLOW_LEGACY_MIGRATION"), "true", StringComparison.OrdinalIgnoreCase);
await DatabaseReadiness.CheckAsync(connection, allowLegacyMigration: allowLegacy);
var service = new DisplayNameFilterService(new AuthAdmissionService(new MySqlAuthService(connection, allowLegacyMigration: allowLegacy)));
var sessions = new GameSessions(service);
// ...
await using var workers = new GameWorkerPool(capacity);
workers.Start(9001, 9002);
await workers.WaitUntilReadyAsync(stop.Token);
await using var gateway = new GameServer(bind, certificate.Context, sessions, service, workers,
    matchStore: new MySqlMatchStore(connection));
await gateway.StartAsync(stop.Token);
```
```csharp
catch (Exception ex) when (ex is ArgumentException or FormatException or OverflowException or InvalidOperationException or IOException or CryptographicException or System.Net.Sockets.SocketException or OperationCanceledException or System.ComponentModel.Win32Exception)
{
    // Never print connection strings, passwords, or provider exception messages.
    Console.Error.WriteLine($"Server startup failed ({ex.GetType().Name}). Check required environment settings, certificate and available ports.");
    return 1;
}
```

---

## 2. `Server/ServerNetworkOptions.cs`

### Ứng dụng trong hệ thống
- Tách riêng logic phân tích và kiểm duyệt địa chỉ mạng (`CHESS_BIND_ADDRESS`) và danh sách định danh SAN (`CHESS_CERT_HOSTS`) để dùng chung giữa `Server` (CLI/VPS) và `ServerManager` (WinForms).
- Ngăn chặn lỗi bảo mật kinh điển khi tạo chứng chỉ tự ký: từ chối wildcard IP (`0.0.0.0`, `::`), từ chối IPv6 chứa scope ID (`fe80::1%eth0`), và kiểm tra chặt từng DNS label theo chuẩn RFC (không cho phép URI, cổng, dấu gạch dưới hay wildcard `*`).

### Đoạn code kỹ thuật chính (`Server/ServerNetworkOptions.cs:29-61`)
```csharp
AddDns("localhost");
AddIp(IPAddress.Loopback);
AddIp(IPAddress.IPv6Loopback);
if (!IsWildcard(bindAddress)) AddIp(bindAddress);

if (string.IsNullOrWhiteSpace(certificateHosts)) return san;
foreach (var entry in certificateHosts.Split(','))
{
    var host = entry.Trim();
    if (IPAddress.TryParse(host, out var ip))
    {
        if (IsWildcard(ip) || (ip.AddressFamily == System.Net.Sockets.AddressFamily.InterNetworkV6 && ip.ScopeId != 0))
            throw InvalidCertificateHost();
        AddIp(ip);
    }
    else
    {
        var dns = host.EndsWith('.') ? host[..^1] : host;
        if (dns.Length is 0 or > 253 || dns.All(c => char.IsAsciiDigit(c) || c == '.') ||
            dns.Split('.').Any(label => label.Length is 0 or > 63 ||
                label[0] == '-' || label[^1] == '-' ||
                label.Any(c => !char.IsAsciiLetterOrDigit(c) && c != '-')))
            throw InvalidCertificateHost();
        AddDns(host);
    }
}
```

---

## 3. `Server/GatewayCertificate.cs`

### Ứng dụng trong hệ thống
- Xử lý sự khác biệt tinh vi giữa **Windows Schannel** và **Linux OpenSSL** khi nạp chứng chỉ PFX:
  - Nạp tập chứng chỉ trung gian (intermediates) bằng `EphemeralKeySet` và chứng chỉ lá (leaf) chứa khóa riêng bằng `UserKeySet` (vì Windows Schannel từ chối khóa ephemeral khi bắt tay TLS).
  - Xác nhận PFX chứa đúng 1 khóa riêng và đang nằm trong thời hạn `NotBefore..NotAfter`, sau đó đóng gói thành `SslStreamCertificateContext.Create(leaf, intermediates, offline: true)` để gửi kèm đầy đủ chuỗi chứng chỉ (full chain) khi triển khai Let's Encrypt trên VPS mà không cần tải mạng ngoài lúc handshake.
- Cung cấp `ExportLanTrustCertificate()` để xuất file `.cer` công khai (chỉ khi chứng chỉ tự ký và có SAN OID `2.5.29.17`) cho các máy Client LAN nạp vào `CustomTrustStore`.

### Đoạn code kỹ thuật chính (`Server/GatewayCertificate.cs:12-28, 36-44`)
```csharp
public GatewayCertificate(string path, string password)
{
    try
    {
        // Load the server key separately so Windows Schannel can use the leaf key handle.
        certificates.Import(path, password, X509KeyStorageFlags.EphemeralKeySet);
        leaf = new X509Certificate2(path, password, X509KeyStorageFlags.UserKeySet);
        if (certificates.Cast<X509Certificate2>().Count(c => c.HasPrivateKey) != 1 || !leaf.HasPrivateKey)
            throw new InvalidOperationException("PFX must contain one server certificate with a private key.");
        if (DateTime.UtcNow < leaf.NotBefore.ToUniversalTime() || DateTime.UtcNow > leaf.NotAfter.ToUniversalTime())
            throw new InvalidOperationException("Certificate is outside its validity period.");
        var intermediates = new X509Certificate2Collection(certificates);
        intermediates.Remove(leaf);
        Context = SslStreamCertificateContext.Create(leaf, intermediates, offline: true);
    }
    catch { Dispose(); throw; }
}

public byte[] ExportLanTrustCertificate()
{
    var certificate = Context.TargetCertificate;
    if (!certificate.SubjectName.RawData.AsSpan().SequenceEqual(certificate.IssuerName.RawData))
        throw new InvalidOperationException("PFX này do CA cấp. Hãy dùng tệp .cer của CA gốc cho client LAN.");
    if (certificate.Extensions["2.5.29.17"] is null)
        throw new InvalidOperationException("PFX hiện tại thiếu SAN. Hãy đặt IP LAN và tạo PFX mới trước khi xuất .cer.");
    return certificate.Export(X509ContentType.Cert);
}
```

---

## 4. `Server/DatabaseReadiness.cs`

### Ứng dụng trong hệ thống
- Chạy **preflight kiểm tra sẵn sàng DB hoàn toàn chỉ đọc** trong giới hạn 5 giây ngay lúc khởi động Server (`Program.cs` & `ServerManager`), bảo đảm nguyên tắc **fail-fast & least privilege**:
  - Xác nhận đủ 3 bảng (`Users`, `UserGameStats`, `OnlineMatches`) với các cột bắt buộc (`SELECT ... LIMIT 0`) và đều dùng engine **`InnoDB`** (cần cho transaction & row lock).
  - Xác nhận `UserGameStats` có chỉ mục **UNIQUE toàn cột** trên `(user_id, game_type)` (để `ON DUPLICATE KEY UPDATE` và `FOR UPDATE` hoạt động đúng).
  - Dùng kỹ thuật **`EXPLAIN INSERT/UPDATE`** (tuyệt đối không dùng `EXPLAIN ANALYZE` hay chạy DML thật) để MySQL kiểm tra toàn bộ quyền thực thi hiệu lực (kể cả qua Role) mà **không ghi 1 dòng rác nào, không bắn trigger, không xin write lock**.

### Đoạn code kỹ thuật chính (`Server/DatabaseReadiness.cs:30-54`)
```csharp
await Read("SELECT user_id,username,display_name,password_hash FROM Users LIMIT 0");
await Read("SELECT user_id,game_type,elo,wins,losses,draws FROM UserGameStats LIMIT 0");
await Read("SELECT room_id,game_type,first_user_id,second_user_id,generation,revision,snapshot,result FROM OnlineMatches LIMIT 0");
if (Convert.ToInt32(await Scalar("SELECT COUNT(*) FROM information_schema.TABLES WHERE TABLE_SCHEMA=DATABASE() AND TABLE_NAME IN ('Users','UserGameStats','OnlineMatches') AND ENGINE='InnoDB'")) != 3)
    throw new DatabaseReadinessException();
if (Convert.ToInt32(await Scalar("""
    SELECT COUNT(*) FROM (
      SELECT INDEX_NAME FROM information_schema.STATISTICS
      WHERE TABLE_SCHEMA=DATABASE() AND TABLE_NAME='UserGameStats' AND NON_UNIQUE=0
      GROUP BY INDEX_NAME
      HAVING COUNT(*)=2 AND GROUP_CONCAT(COLUMN_NAME ORDER BY SEQ_IN_INDEX) IN ('user_id,game_type','game_type,user_id')
        AND SUM(SUB_PART IS NOT NULL)=0
    ) AS keys_ready
    """)) < 1) throw new DatabaseReadinessException();
// EXPLAIN (never EXPLAIN ANALYZE) checks effective grants, including active roles,
// without executing DML, firing triggers, acquiring write locks or touching rows.
await Read("EXPLAIN INSERT INTO Users(username,password_hash,display_name) VALUES ('readiness','unused','unused')");
if (allowLegacyMigration) await Read("EXPLAIN UPDATE Users SET password_hash='unused' WHERE user_id=0");
await Read($"EXPLAIN INSERT INTO UserGameStats(user_id,game_type,elo,wins,losses,draws) VALUES (0,'CHESS',{EloPolicy.DefaultRating},0,0,0)");
await Read($"EXPLAIN UPDATE UserGameStats SET user_id=user_id,elo={EloPolicy.DefaultRating},wins=0,losses=0,draws=0 WHERE user_id=0 AND game_type='CHESS'");
await Read("EXPLAIN INSERT INTO OnlineMatches(room_id,game_type,first_user_id,second_user_id,generation,revision,snapshot,result) VALUES ('readiness','CHESS',0,0,1,0,'{}',NULL)");
await Read("EXPLAIN UPDATE OnlineMatches SET generation=1,revision=0,snapshot='{}',result=NULL WHERE room_id='readiness'");
```

---

## 5. `Server/EloPolicy.cs`

### Ứng dụng trong hệ thống
- Đóng gói công thức tính điểm **Elo tổng bằng 0 (zero-sum)** duy nhất của máy chủ (`internal-elo-k32-v1`, mốc khởi điểm `600`, hệ số `K=32`).
- Dùng `MidpointRounding.AwayFromZero` để làm tròn nhất quán (không lệch chẵn/lẻ kiểu banker's rounding) và `checked(...)` để phát hiện sớm tràn số nguyên nếu có bất thường.

### Đoạn code kỹ thuật chính (`Server/EloPolicy.cs:6-13`)
```csharp
public static class EloPolicy
{
    public const int DefaultRating = PlayerProfile.DefaultElo;
    public const string Version = "internal-elo-k32-v1";
    public static int Delta(int own, int opponent, double score) =>
        checked((int)Math.Round(32 * (score - 1 / (1 + Math.Pow(10, ((double)opponent - own) / 400))),
            MidpointRounding.AwayFromZero));
}
```

---

## 6. `Server/MatchRules.cs`

### Ứng dụng trong hệ thống
- Là **trọng tài luật chơi thuần hàm (pure stateless engine)** chạy trong tiến trình con `GameWorker`: nhận `MatchState` hiện tại + `GamePacket` → trả về `MatchState` kế tiếp (`Revision + 1`) hoặc ném `InvalidOperationException` khi phạm luật.
- Mọi tính toán luật chơi (hết giờ, đúng lượt, hợp lệ cờ vua UCI qua `ChessGameState`, kiểm tra 5 quân liên tiếp Caro qua `CaroEngine.HasFive`, cầu hòa, đầu hàng, giới hạn `MaxMoves = 1024`) đều do Server quyết định (**Server-authoritative**), Client không thể gian lận đi sai lượt hoặc sửa đồng hồ.
- Vì hàm hoàn toàn không giữ trạng thái trong RAM worker, bất kỳ worker nào cũng có thể nhận lại trận đấu chỉ bằng cách đọc `MatchState` từ MySQL (`Moves` dạng chuỗi lịch sử nước đi) và dựng lại bàn cờ tức thời.

### Đoạn code kỹ thuật chính (`Server/MatchRules.cs:10-47, 53-93`)
```csharp
public static MatchState Apply(MatchState state, string mode, int side, GamePacket packet)
{
    long now = state.ObservedAt;
    if (state.Result is not null) throw new InvalidOperationException("Trận đã kết thúc.");
    long first = state.Remaining(1, now), second = state.Remaining(2, now);
    var next = state with
    {
        Revision = state.Revision + 1,
        FirstMilliseconds = first,
        SecondMilliseconds = second,
        TurnStartedAt = now
    };
    if (first == 0 || second == 0)
        return next with { Result = first == 0 ? "SECOND" : "FIRST", Reason = "Hết giờ." };
    if (packet.Type == PacketType.CLOCK_EXPIRED) return state;
    if (packet.ExpectedRevision != state.Revision)
        throw new InvalidOperationException("Trạng thái đã thay đổi. Hãy thử lại.");

    switch (packet.Type)
    {
        case PacketType.SURRENDER:
            return next with { Result = side == 1 ? "SECOND" : "FIRST", Reason = "Đầu hàng." };
        case PacketType.DRAW_REQUEST:
            if (state.DrawOfferedBy != 0) throw new InvalidOperationException("Đã có đề nghị hòa.");
            return next with { DrawOfferedBy = side };
        case PacketType.DRAW_RESPONSE:
            if (state.DrawOfferedBy == 0 || state.DrawOfferedBy == side || packet.Payload is not ("ACCEPT" or "DECLINE"))
                throw new InvalidOperationException("Không có đề nghị hòa hợp lệ.");
            return packet.Payload == "ACCEPT"
                ? next with { DrawOfferedBy = 0, Result = "DRAW", Reason = "Hai bên đồng ý hòa." }
                : next with { DrawOfferedBy = 0 };
        case PacketType.MOVE:
            if (side != state.Turn) throw new InvalidOperationException("Chưa đến lượt của bạn.");
            return Move(next, mode, side, packet.Payload);
        default:
            throw new InvalidOperationException("Lệnh không hợp lệ.");
    }
}
```
- **Điểm kỹ thuật đáng chú ý:** Kiểm tra đồng hồ (`first == 0 || second == 0`) luôn chạy **trước** khi xét `MOVE` hoặc `ExpectedRevision`, và nếu gói `CLOCK_EXPIRED` đến sớm khi chưa hết giờ thì trả lại nguyên `state` (revision không tăng) để không tạo bản ghi thừa vào DB.

---

## 7. `Server/MatchStore.cs`

### Ứng dụng trong hệ thống
- Giao tiếp duy nhất với bảng `OnlineMatches` và chốt điểm bảng `UserGameStats` trong MySQL thông qua giao diện `IMatchStore` (dễ mock trong unit test) và bản thực thi `MySqlMatchStore`.
- Giải quyết 3 bài toán kinh điển của hệ thống phân tán và cơ sở dữ liệu:
  1. **SQL Fencing (Compare-And-Swap):** Mọi cập nhật đều ràng buộc `WHERE room_id=@id AND generation=@old_generation AND revision=@old_revision AND result IS NULL`, ngăn chặn hoàn toàn worker cũ/trùng ghi đè dữ liệu mới.
  2. **Exactly-Once Atomic Elo Settlement:** Khi `next.Result` là `FIRST`/`SECOND`/`DRAW`, việc đọc Elo cũ, tính `EloPolicy.Delta`, cập nhật `UserGameStats` (`elo`, `wins`, `losses`, `draws`) và chốt `OnlineMatches` diễn ra trong **cùng một InnoDB Transaction** — không bao giờ xảy ra cộng điểm 2 lần hay thắng trận mà mất điểm.
  3. **Chống Deadlock tuyệt đối bằng Ordered Locking:** Hai `user_id` luôn được sắp xếp tăng dần (`.Order()`) trước khi chạy `SELECT ... FOR UPDATE` trên `UserGameStats`, loại trừ hoàn toàn điều kiện chờ vòng (circular wait) khi 2 trận đấu cập nhật chéo cùng lúc.

### Đoạn code kỹ thuật chính (`Server/MatchStore.cs:57-111, 143-160`)
```csharp
public async Task<bool> UpdateAsync(string roomId, MatchState previous, MatchState next, CancellationToken ct)
{
    await using var connection = new MySqlConnection(connectionString);
    await connection.OpenAsync(ct);
    await using var tx = await connection.BeginTransactionAsync(ct);
    // The stored row, not the worker/client snapshot, owns participants and pool.
    await using var read = new MySqlCommand(
        "SELECT first_user_id,second_user_id,game_type FROM OnlineMatches WHERE room_id=@id AND generation=@g AND revision=@r AND result IS NULL FOR UPDATE",
        connection, tx);
    // ... đọc first, second, mode; trả false nếu dòng không khớp ...
    next = next with { Rating = null };
    if (next.Result is "FIRST" or "SECOND" or "DRAW")
    {
        if (first == second || mode is not ("CHESS" or "CARO")) throw new InvalidDataException("Invalid rated participants/pool.");
        var ratings = new Dictionary<int, int>();
        foreach (int id in new[] { first, second }.Order())
        {
            await using var seed = new MySqlCommand(
                "INSERT INTO UserGameStats(user_id,game_type,elo,wins,losses,draws) VALUES(@u,@m,@defaultElo,0,0,0) ON DUPLICATE KEY UPDATE user_id=user_id",
                connection, tx);
            // ... seed nếu chưa có hàng ...
            await using var stat = new MySqlCommand(
                "SELECT COALESCE(elo,@defaultElo) FROM UserGameStats WHERE user_id=@u AND game_type=@m FOR UPDATE",
                connection, tx);
            ratings[id] = Convert.ToInt32(await stat.ExecuteScalarAsync(ct));
        }
        double score = next.Result == "FIRST" ? 1 : next.Result == "DRAW" ? 0.5 : 0;
        int delta = EloPolicy.Delta(ratings[first], ratings[second], score);
        next = next with { Rating = new(EloPolicy.Version, mode, first, second, ratings[first], ratings[second], delta) };
        foreach (int id in new[] { first, second }.Order())
        {
            double ownScore = id == first ? score : 1 - score;
            await using var stat = new MySqlCommand(
                "UPDATE UserGameStats SET elo=@elo,wins=COALESCE(wins,0)+@w,losses=COALESCE(losses,0)+@l,draws=COALESCE(draws,0)+@d WHERE user_id=@u AND game_type=@m",
                connection, tx);
            stat.Parameters.AddWithValue("@elo", checked(ratings[id] + (id == first ? delta : -delta)));
            // ... cập nhật wins/losses/draws ...
            await stat.ExecuteNonQueryAsync(ct);
        }
    }
    await using var command = new MySqlCommand("""
        UPDATE OnlineMatches SET generation=@generation, revision=@revision, snapshot=@snapshot, result=@result
        WHERE room_id=@id AND generation=@old_generation AND revision=@old_revision AND result IS NULL
        """, connection, tx);
    // ...
    if (await command.ExecuteNonQueryAsync(ct) != 1) return false;
    await tx.CommitAsync(ct);
    return true;
}
```
```csharp
public async Task<bool> TryReclaimAsync(string roomId, int expectedGeneration, MatchState nextState, CancellationToken ct)
{
    // A successful claim must consume the old generation fence, never leave it reusable.
    if (nextState.Generation <= expectedGeneration) return false;
    // ... UPDATE OnlineMatches ... WHERE room_id=@id AND generation=@old_generation AND revision=@old_revision AND result IS NULL
}
```

---

## 8. `Server/GameWorker.cs`

### Ứng dụng trong hệ thống
- Triển khai 3 thành phần chạy ở 2 đầu kết nối IPC nội bộ Gateway ↔ Worker:
  1. `WorkerMetrics`: đo % CPU của tiến trình, số request đang xử lý (`inFlight`) và thời gian xử lý nước đi trung bình trượt hàm mũ (**EMA**: `0.8 * old + 0.2 * elapsedMs`).
  2. `GameWorker.RunAsync` / `ServeAsync`: tiến trình con lắng nghe loopback (`9001` hoặc `9002`), nhận secret 256-bit qua `stdin` (khi tiến trình cha đóng `stdin` hoặc crash, luồng phụ đọc EOF lập tức hủy `stop` → tránh tiến trình con mồ côi/zombie!). Xác thực từng kết nối bằng `CryptographicOperations.FixedTimeEquals`, trả `WorkerHeartbeat` cho gói probe hoặc giữ kết nối dài hạn để gọi `MatchRules.Apply`.
  3. `WorkerRoom`: proxy phía Gateway giữ 1 kết nối TCP tới worker cho mỗi phòng, tuần tự hóa từng lệnh `RelayAsync` bằng `SemaphoreSlim(1, 1)` với deadline `3 giây`.

### Đoạn code kỹ thuật chính (`Server/GameWorker.cs:60-139, 151-163`)
```csharp
public static async Task RunAsync(int port, int capacity)
{
    string secret = await Console.In.ReadLineAsync() ?? throw new InvalidOperationException("Missing worker bootstrap.");
    using var stop = new CancellationTokenSource();
    _ = Task.Run(async () => { await Console.In.ReadLineAsync(); stop.Cancel(); }); // Tự tắt nếu tiến trình cha đóng stdin
    var listener = new TcpListener(IPAddress.Loopback, port);
    var slots = new SemaphoreSlim(capacity, capacity);
    var metrics = new WorkerMetrics();
    listener.Start();
    // ... AcceptTcpClientAsync -> ServeAsync ...
}

// Trong ServeAsync:
var request = await GameWire.ReadAsync<WorkerRequest>(stream, setup.Token);
if (request?.Secret is not { Length: 64 } || !CryptographicOperations.FixedTimeEquals(
    Encoding.ASCII.GetBytes(request.Secret), Encoding.ASCII.GetBytes(secret)))
    return;

if (request.Room is not { } room)
{
    int rooms = capacity - slots.CurrentCount;
    await GameWire.WriteAsync(stream, metrics.Snapshot(rooms, capacity), setup.Token);
    return;
}
if (!slots.Wait(0)) { await GameWire.WriteAsync(stream, false, setup.Token); return; }
try
{
    await GameWire.WriteAsync(stream, true, setup.Token);
    while (await GameWire.ReadAsync<GamePacket>(stream, ct) is { } packet)
    {
        if (packet.RoomId != room.RoomId || packet.GameMode != room.Mode ||
            (packet.Sender != room.First && packet.Sender != room.Second)) return;
        if (packet.State is not { } state) { await GameWire.WriteAsync(stream, packet, ct); continue; } // Chat relay
        // ... gọi MatchRules.Apply và ghi nhận WorkerMetrics ...
    }
}
finally { slots.Release(); }
```

---

## 9. `Server/GameWorkerPool.cs`

### Ứng dụng trong hệ thống
- Quản lý vòng đời toàn bộ cụm **2 tiến trình `GameWorker` độc lập** (`9001` và `9002`):
  - **Giám sát sức khỏe & tự hồi phục (`MonitorAsync`/`ProbeAsync`):** Probe heartbeat mỗi `1s` (timeout `800ms`, freshness `3s`). Nếu một worker sập hoặc treo, tự động đánh dấu `Offline` và khởi động lại sau `3s` mà không ảnh hưởng các phòng ở worker còn lại.
  - **Cổng sẵn sàng khởi động (`WaitUntilReadyAsync`):** Chờ cả 2 worker `Ready` (hoặc ít nhất 1 worker sau tối đa 5s) trước khi Gateway mở cổng `8888`.
  - **Kiểm soát tuyển sinh dự phòng N-1 (`admissionCapacity = capacity`):** Mặc dù tổng sức chứa vật lý 2 worker là `2 × capacity` (64 phòng), tổng nhu cầu logic (`admittedRooms ∪ openingRooms ∪ recoveryDemand`) chỉ nhận tối đa `capacity` (32 phòng) để **khi 1 worker sập hoàn toàn, worker còn lại luôn đủ 100% chỗ gánh toàn bộ trận đang chạy (failover không rớt phòng)**.
  - **Định tuyến đa tiêu chí (5 tầng):** Bỏ qua worker `Draining`/quá tải/không phản hồi, sau đó chọn theo: `Load` thấp nhất → `InFlightRequests` → `AvgApplyMs` → `CpuPercent` → `Latency` probe, với điểm xuất phát xoay vòng round-robin (`next++`).
  - **Cách ly đặc quyền (`Launch`):** Chủ động xóa `CHESS_DB_CONNECTION`, `CHESS_CERT_PASSWORD`, `CHESS_CERT_PATH` khỏi biến môi trường của tiến trình con trước khi `Process.Start`.

### Đoạn code kỹ thuật chính (`Server/GameWorkerPool.cs:226-255, 328-337`)
```csharp
lock (gate)
{
    if (workers.Length == 0) break;
    if (!isFailover)
    {
        foreach (var ended in admittedRooms.Where(entry => entry.Value.Closing ||
            entry.Value.State?.Result is not null).Select(entry => entry.Key).ToArray())
            admittedRooms.Remove(ended);
        if (!admittedRooms.ContainsKey(room.RoomId) && !opening)
        {
            int demand = admittedRooms.Keys.Concat(openingRooms).Concat(recoveryDemand).Distinct().Count();
            if (demand >= admissionCapacity || !openingRooms.Add(room.RoomId)) break;
            opening = true;
        }
    }
    int start = (int)(next++ % (uint)workers.Length);
    worker = workers.Skip(start).Concat(workers.Take(start))
        .Where(w => !tried.Contains(w) && !w.Draining &&
            w.Current is { } current && IsResponsive(current) && !AtCapacity(current))
        .OrderBy(w => Load(w.Current!))
        .ThenBy(w => w.Current!.Heartbeat?.InFlightRequests ?? 0)
        .ThenBy(w => w.Current!.Heartbeat?.AvgApplyMs ?? 0)
        .ThenBy(w => w.Current!.Heartbeat?.CpuPercent ?? 0)
        .ThenBy(w => w.Current!.Latency)
        .FirstOrDefault();
    if (worker is null) break;
    tried.Add(worker);
    instance = worker.Current!;
    instance.Reservations++;
}
```
```csharp
// Trong Launch(int port): xóa sạch bí mật trước khi tạo tiến trình con
foreach (string key in new[] { "CHESS_DB_CONNECTION", "CHESS_CERT_PASSWORD", "CHESS_CERT_PATH" })
    info.Environment.Remove(key);
string secret = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
var process = Process.Start(info) ?? throw new InvalidOperationException("Could not start game worker.");
process.StandardInput.WriteLine(secret);
```

---

## 10. `Server/RoomManager.cs`

### Ứng dụng trong hệ thống
File chứa 3 lớp trung tâm của trạng thái trong RAM Gateway:
1. **`ClientSession`:** Đại diện cho 1 kết nối Client đã xác thực. Tuần tự hóa mọi thao tác ghi trên `SslStream` bằng `_writeLock` (`SemaphoreSlim(1, 1)`) kèm deadline `3 giây`; nếu timeout giữa chừng (frame có thể mới ghi dở), đóng ngay `Tcp.Dispose()` để tránh lệch khung giao thức (frame desync).
2. **`GameRoom`:** Đại diện cho 1 phòng đấu với:
   - `MatchGate` (`SemaphoreSlim(1, 1)`) bảo vệ tuần tự mọi bước đi/failover của phòng.
   - `workerGate` (`object`) bảo vệ các trường trạng thái ngắn (`closed`, `worker`, `_spectators`, `Recovering`) theo quy tắc khóa **không bao giờ giữ khi `await` I/O**.
   - **Cô lập khán giả (Spectator Isolation):** Tối đa 20 khán giả/phòng; mỗi khán giả sở hữu một `Channel<GamePacket>` có giới hạn 16 gói (`FullMode = DropOldest`) và vòng bơm `PumpSpectatorAsync` riêng. Đẩy gói cho khán giả chỉ tốn `TryWrite` non-blocking → khán giả mạng chậm/treo TCP tuyệt đối không làm lag 2 đấu thủ.
   - `LogTerminal`: ghi log sự kiện `room.ended` đúng 1 lần nhờ `Interlocked.Exchange(ref terminalLogged, 1)`.
3. **`RoomManager`:**
   - Hàng đợi ghép trận FIFO (`EnqueueOrMatch`) hỗ trợ `distinctAccounts` (cấm 1 tài khoản tự ghép với chính mình), tự lọc bỏ các session đã ngắt kết nối.
   - `GetActiveRoomInfos`: thu thập phòng đang hoạt động (`!closed && !Closing && IsReady && Result is null`), sắp xếp ưu tiên phòng đang chơi trước phòng `IsRecovering` rồi giảm dần theo số khán giả, phân trang tối đa 50 phòng.

### Đoạn code kỹ thuật chính 1 — Ghi khung an toàn chống frame-desync (`Server/RoomManager.cs:33-55`)
```csharp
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
```

### Đoạn code kỹ thuật chính 2 — Cô lập khán giả bằng Bounded Channel (`Server/RoomManager.cs:258-293, 330-339`)
```csharp
var channel = Channel.CreateBounded<GamePacket>(new BoundedChannelOptions(SpectatorQueueCapacity)
{
    SingleReader = true,
    SingleWriter = false,
    FullMode = BoundedChannelFullMode.DropOldest
});
sub = new SpectatorSubscription(session, channel);
// ... tạo initialJoined (+ initialRecovering nếu phòng đang tạm dừng) dưới workerGate ...
session.CurrentRoomId = RoomId;
_spectators[session.SessionId] = sub;
// Ra khỏi lock mới khởi chạy task bơm mạng riêng:
_ = PumpSpectatorAsync(sub, initialJoined, initialRecovering);
```
```csharp
public void EnqueueSpectatorBroadcast(GamePacket packet)
{
    lock (workerGate) EnqueueSpectatorBroadcastLocked(packet);
}

private void EnqueueSpectatorBroadcastLocked(GamePacket packet)
{
    foreach (var sub in _spectators.Values)
        sub.Channel.Writer.TryWrite(packet); // O(K) non-blocking
}
```

---

## 11. `Server/DurableMatches.cs`

### Ứng dụng trong hệ thống
- Là **bộ não bền vững và chịu lỗi** điều phối toàn bộ vòng đời trận đấu có lưu MySQL:
  1. **Khởi động Gateway (`RecoverOnStartupAsync`):** Quét mọi trận `result IS NULL` trong MySQL — nếu chưa đánh nước nào (`Revision == 0`) thì hủy ngay (`startup_unstarted`); nếu đang đánh dở thì tăng `Generation + 1` qua `TryReclaimAsync`, giữ chỗ `ReserveRecoveryDemand` trên worker pool và mở cửa sổ 90 giây chờ 2 người chơi kết nối lại.
  2. **Ngắt kết nối & Kết nối lại 90 giây (`DisconnectAsync` / `TryResumePlayerAsync` / `AdvancePendingAsync`):** Đóng băng đồng hồ tại thời điểm phát hiện mất socket (`frozen`), tách worker cũ, gửi `RECOVERING` cho đối thủ và khán giả. Khi người chơi quay lại trong 90 giây, gửi `MATCH_FOUND|...|RESUME` kèm `State` mới nhất; khi đủ 2 người, mở lại worker mới, cập nhật `TurnStartedAt = Now`, gửi `STATE` tiếp tục trận. Nếu quá 90 giây hoặc chủ động bấm thoát, chốt `ABORTED` với `Reason` tách bạch (`explicit_leave` vs `reconnect_expired`).
  3. **Hot-path xử lý nước đi (`HandleAsync`):** Tuần tự hóa qua `room.MatchGate` → kiểm tra/khôi phục worker (`EnsureWorkerAsync`) → gửi sang `GameWorker` tính `MatchRules.Apply` → commit CAS qua `store.UpdateAsync`. **Tối ưu Phase 4.5:** Nước đi thường bỏ qua bước `store.ReadAsync` thừa (giảm 50% DB round-trip/nước); chỉ nước kết thúc mới đọc lại `Rating` để lấy `RatingSettlement`.
  4. **Failover Worker & Bù đồng hồ (`EnsureWorkerAsync`):** Khi worker đang phục vụ phòng bị chết hoặc không phản hồi, đọc lại snapshot từ DB, tính thời gian tạm dừng từ `_recoveryBaselines`, mở phòng trên worker sống còn lại, ghi tăng `Generation + 1` cùng `TurnStartedAt = baseline.TurnStartedAt + pausedMs` vào DB, rồi đẩy `STATE` cho cả 2 người chơi và khán giả.
  5. **Vòng quét định kỳ (`RunAsync` mỗi 500ms):** Tự động kiểm tra hết hạn cửa sổ 90s của các phòng `PendingRecovery`, kiểm tra hết giờ đồng hồ (`CLOCK_EXPIRED`) và phát hiện sớm worker chết để tự failover ngay cả khi người chơi chưa bấm nước đi.
  6. **Chuẩn hóa mã nguyên nhân kết thúc (`ResolveCauseCode` & `LogTerminal`):** Quy đổi lý do kết thúc sang tập mã máy đọc được cố định (`checkmate`, `surrender`, `clock_timeout`, `explicit_leave`, `reconnect_expired`...) kèm tập chống trùng FIFO 4096 khóa.

### Đoạn code kỹ thuật chính 1 — Hot-path xử lý nước đi & tối ưu DB (`Server/DurableMatches.cs:482-518`)
```csharp
var response = await worker.RelayAsync(packet with
{
    RoomId = room.RoomId, GameMode = room.GameMode, Sender = sender.SessionId,
    State = old with { ObservedAt = Now }
}, token);
if (response.Type == PacketType.ERROR)
{
    await sender.SendAsync(Snapshot(room, old, response.Payload), token);
    return;
}
if (response.State is not { } candidate || candidate.Generation != old.Generation)
    throw new InvalidDataException("Invalid worker match response.");
if (candidate.Revision == old.Revision) return;
if (candidate.Revision != old.Revision + 1)
    throw new InvalidDataException("Invalid worker revision.");

room.NeedsReload = true;
if (!await store.UpdateAsync(room.RoomId, old, candidate, token))
    throw new IOException("Match revision or generation changed.");
// Only terminal snapshots are enriched by the store (Elo rating settlement).
// Regular moves skip the redundant read-back to cut per-move DB round-trips in half.
if (candidate.Result is not null)
    candidate = await store.ReadAsync(room.RoomId, token) ?? throw new IOException("Committed snapshot unavailable.");
else
    candidate = candidate with { Rating = null };
var statePacket = Snapshot(room, candidate);
room.UpdateStateAndEnqueueSpectators(candidate, statePacket);
room.NeedsReload = false;
if (candidate.Result is not null)
{
    room.Log ??= log;
    room.LogTerminal(candidate, ResolveCauseCode(candidate));
    room.DetachWorker();
    rooms?.RemoveTerminalRoom(room, statePacket);
}
await PublishPlayersAsync(room, statePacket, ct);
```

### Đoạn code kỹ thuật chính 2 — Worker Failover tăng `Generation + 1` & Bù đồng hồ (`Server/DurableMatches.cs:574-615`)
```csharp
var baseline = _recoveryBaselines.GetOrAdd(room.RoomId, saved);
long pausedMs = room.RecoveryStartedAt is long pausedAt ? Math.Max(0, Now - pausedAt) : 0;
long compensatedStart = baseline.TurnStartedAt + pausedMs;
MatchState nextState = saved;
if (room.Worker is not { IsAvailable: true } surviving)
{
    room.DetachWorker();
    surviving = await workers.OpenRoomAsync(room, ct, isFailover: true);
    var fenced = saved with
    {
        Generation = saved.Generation + 1,
        TurnStartedAt = compensatedStart
    };
    try
    {
        room.NeedsReload = true;
        if (!await store.UpdateAsync(room.RoomId, saved, fenced, ct))
            throw new IOException("Could not transfer match ownership.");
        if (!room.AttachWorker(surviving)) { surviving.Dispose(); return null; }
    }
    catch { surviving.Dispose(); throw; }
    nextState = fenced;
}
else if (pausedMs > 0)
{
    var compensated = saved with { TurnStartedAt = compensatedStart };
    room.NeedsReload = true;
    if (!await store.UpdateAsync(room.RoomId, saved, compensated, ct))
        throw new IOException("Could not compensate match clock.");
    nextState = compensated;
}
var recoveredPacket = Snapshot(room, nextState, "Đã khôi phục game worker. Ván đấu tiếp tục!");
room.NeedsReload = false;
room.SetRecoverySnapshot(nextState, recovering: false, recoveryStartedAt: null, recoveryMessage: null, spectatorBroadcast: recoveredPacket);
_recoveryBaselines.TryRemove(room.RoomId, out _);
await PublishPlayersAsync(room, recoveredPacket, ct);
```

---

## 12. `Server/GameServer.cs`

### Ứng dụng trong hệ thống
- Là **cổng vào TLS công cộng duy nhất (`8888`)** của toàn hệ thống, kết nối tất cả các module (`GatewayCertificate`, `GameSessions`, `IAuthService`/`ILeaderboardReader`, `GameWorkerPool`, `RoomManager`, `DurableMatches`):
  - **Cổng khởi động nghiêm ngặt (`StartCoreAsync`):** Phải hoàn tất `durable.RecoverOnStartupAsync` (deadline 30s) **trước khi** mở `_listener.Start(128)`, chặn hoàn toàn race giữa request mới và dữ liệu khôi phục.
  - **Giới hạn kết nối đồng thời:** `SemaphoreSlim slots = new(256)` với kiểm tra non-blocking `slots.Wait(0)` trong `AcceptLoopAsync`, deadline bắt tay TLS 10 giây và giới hạn phiên sống tối đa 8 giờ.
  - **Đa hợp Gateway v3 (`HandleClientAsync`):** Trên cùng 1 kết nối TLS, phân nhánh `auth` (trả `SessionToken`), `ticket` (trả `GameTicket` 30s) hoặc `game` (tiêu thụ ticket 1 lần, làm mới Elo từ DB, gửi `AUTHENTICATED`, tự chạy `TryResumePlayerAsync` dưới khóa riêng từng `userId`).
  - **Khóa resume theo từng người dùng có đếm tham chiếu (`RunWithUserResumeLockAsync`):** Ngăn 2 kết nối reconnect đồng thời của cùng 1 tài khoản giẫm lên nhau mà vẫn tự `Dispose()` và xóa khỏi Dictionary khi `RefCount == 0` (không rò rỉ bộ nhớ).
  - **Chống race khi ghép cặp (`FIND_MATCH`):** Khi ghép được 2 người nhưng 1 bên kịp rớt mạng lúc đang mở worker/lưu DB, `AbortUnreadyRoomAsync` hủy phòng sạch sẽ, trả người còn lại về trạng thái tự do và gửi thông báo rõ ràng.
  - **Cô lập lỗi Leaderboard & Giới hạn khung Active Rooms:** `GET_LEADERBOARD` gắn `Sender: "LEADERBOARD"` khi lỗi (timeout 5s, không bao giờ ngắt socket game); `GET_ACTIVE_ROOMS` dùng **tìm kiếm nhị phân (`FitActiveRoomsToFrame`)** cắt bớt danh sách phòng sao cho JSON UTF-8 luôn `≤ 16 KiB` (`GameWire.MaxFrame`).

### Đoạn code kỹ thuật chính 1 — Đa hợp Gateway v3 & Khóa Resume theo User (`Server/GameServer.cs:149-196, 508-543`)
```csharp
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
    default: return;
}
// ... Consume ticket dùng 1 lần -> RefreshAsync lấy Elo mới nhất -> gửi AUTHENTICATED ...
if (durable is not null)
{
    await RunWithUserResumeLockAsync(player.UserId,
        () => durable.TryResumePlayerAsync(session, _roomManager, ct), ct);
}
```
```csharp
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
            if (entry.RefCount == 0) { _resumeGates.Remove(userId); shouldDispose = true; }
        }
        if (shouldDispose) entry.Gate.Dispose();
    }
}
```

### Đoạn code kỹ thuật chính 2 — Tìm kiếm nhị phân nén danh sách phòng trong khung 16 KiB (`Server/GameServer.cs:584-607`)
```csharp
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
        else hi = mid - 1;
    }
    return best == 0 ? Array.Empty<ActiveRoomInfo>() : rooms.Take(best).ToArray();
}
```
- **Điểm kỹ thuật đáng chú ý:** Tránh hoàn toàn nguy cơ gói `ACTIVE_ROOMS_DATA` vượt quá `16 KiB` khi có nhiều phòng với tên người chơi dài Unicode (mỗi ký tự tiếng Việt tốn 2–3 byte UTF-8), đảm bảo kết nối sảnh không bao giờ bị ngắt đột ngột vì lỗi `InvalidDataException` ở tầng `GameWire`.
