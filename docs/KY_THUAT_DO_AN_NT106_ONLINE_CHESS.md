# Phân Tích Chuyên Sâu Kiến Trúc & Kỹ Thuật — Đồ Án NT106: OnlineChessGame (Chess & Caro Online)

> **Tài liệu kỹ thuật phục vụ báo cáo & vấn đáp đồ án môn Lập trình mạng căn bản (`NT106.R13`) — Nhóm 7**  
> **Cơ sở mã nguồn:** `.NET 8` (C# 12) · WinForms Client (`Design/`) · Network Protocol (`Network/`) · Auth (`Auth/`) · Gateway & Multi-Worker Server (`Server/`) · ServerManager (`ServerManager/`) · MySQL 8+ (InnoDB)

---

## Mục lục
1. [Tổng quan kiến trúc & Biên giới tin cậy (Trust & Process Boundaries)](#1-tổng-quan-kiến-trúc--biên-giới-tin-cậy)
2. [Kỹ thuật Tầng mạng & Giao thức (Gateway v3, Framing, TLS, KeepAlive)](#2-kỹ-thuật-tầng-mạng--giao-thức)
3. [Bảo mật Xác thực, Token 2 lớp & Least-Privilege Database](#3-bảo-mật-xác-thực-token-2-lớp--least-privilege-database)
4. [Thiết kế Đồng thời, Lock Ordering & Cô lập Khán giả](#4-thiết-kế-đồng-thời-lock-ordering--cô-lập-khán-giả)
5. [Tính nhất quán dữ liệu, SQL CAS Fencing & Hệ thống Elo nguyên tử](#5-tính-nhất-quán-dữ-liệu-sql-cas-fencing--hệ-thống-elo-nguyên-tử)
6. [Cân bằng tải N-1, Worker Failover & Phục hồi mất mạng 90 giây](#6-cân-bằng-tải-n-1-worker-failover--phục-hồi-mất-mạng-90-giây)
7. [Thuật toán Trò chơi & Kỹ thuật Client WinForms / GDI+](#7-thuật-toán-trò-chơi--kỹ-thuật-client-winforms--gdi)
8. [Logging Vận hành, Bảo mật Log & Kiến trúc Kiểm thử / CI-CD](#8-logging-vận-hành-bảo-mật-log--kiến-trúc-kiểm-thử--ci-cd)
9. [Bộ câu hỏi vấn đáp kỹ thuật (Q&A) tham khảo khi bảo vệ](#9-bộ-câu-hỏi-vấn-đáp-kỹ-thuật-qa-tham-khảo-khi-bảo-vệ)
10. [Giải thích chi tiết từng File Mã nguồn (`Network/` & `Server/`)](#10-giải-thích-chi-tiết-từng-file-mã-nguồn-network--server)
    - Tài liệu mã nguồn chi tiết tầng `Network/` (8 file + trích đoạn code): [KY_THUAT_DO_AN_NT106_CHI_TIET_NETWORK.md](./KY_THUAT_DO_AN_NT106_CHI_TIET_NETWORK.md)
    - Tài liệu mã nguồn chi tiết tầng `Server/` (12 file + trích đoạn code): [KY_THUAT_DO_AN_NT106_CHI_TIET_SERVER.md](./KY_THUAT_DO_AN_NT106_CHI_TIET_SERVER.md)

---

## 1. Tổng quan kiến trúc & Biên giới tin cậy

Thay vì viết một server đơn khối (monolith) hoặc để Client kết nối trực tiếp vào MySQL (mô hình dễ lộ mật khẩu DB và dễ gian lận nước đi), đồ án tách hệ thống thành **4 tiến trình độc lập** với biên giới trách nhiệm và tin cậy rõ ràng:

```mermaid
flowchart LR
    subgraph ClientPC["Máy Client (Windows)"]
        UI["WinForms UI\nLogin / Dashboard / Boards"]
        GC["GameClient\nTLS · ListenLoop · Auto-Reconnect"]
        ENG["Solo Local Engine\nStockfish 19 / CaroEngine"]
    end

    subgraph ServerHost["Máy Server (Windows ServerManager / Linux Console)"]
        GW["TLS Gateway (:8888)\nGameServer · AuthAdmission · RoomManager · DurableMatches"]
        W1["GameWorker #1\n127.0.0.1:9001"]
        W2["GameWorker #2\n127.0.0.1:9002"]
        DB[("MySQL 8+ InnoDB\nUsers · UserGameStats · OnlineMatches")]
    end

    UI --> GC
    UI -.-> ENG
    GC <-->|"TCP + TLS 1.2/1.3 (Port 8888)"| GW
    GW <-->|"Loopback TCP + Shared Secret"| W1
    GW <-->|"Loopback TCP + Shared Secret"| W2
    GW <-->|"MySqlConnector (127.0.0.1:3306)"| DB
```

### Tại sao tách Gateway và Game Workers thành các tiến trình riêng?
1. **Cô lập lỗi (Fault Isolation):** Nếu một tiến trình `GameWorker` gặp sự cố hoặc bị dừng đột ngột (mô phỏng bằng `Process.Kill` / Task Manager), kết nối TLS của người chơi tại Gateway **không bị đứt**. Gateway tự chuyển phòng sang worker khỏe còn lại mà người chơi chỉ thấy tạm dừng ngắn.
2. **Tách biệt I/O mạng và CPU nghiệp vụ:** Gateway quản lý kết nối TLS, hàng chờ, trạng thái phiên và MySQL; các Worker chuyên xử lý kiểm luật cờ (`MatchRules.Apply`) và tính đồng hồ trên tiến trình riêng.
3. **Bảo trì linh hoạt (Draining):** Quản trị viên có thể bật chế độ *Ngừng nhận trận (Draining)* cho 1 worker trong `ServerManager` mà không cắt các ván đang diễn ra trên worker đó; các trận mới tự động điều hướng sang worker còn lại.
4. **Thu hẹp bề mặt tấn công DB:** Chỉ duy nhất tiến trình Gateway nắm giữ chuỗi kết nối MySQL; cả Client lẫn Worker đều không có thông tin đăng nhập DB.

---

## 2. Kỹ thuật Tầng mạng & Giao thức

### 2.1. Length-Prefixed Framing (`Network/GameProtocol.cs` — `GameWire`)
TCP là giao thức hướng luồng byte (byte-stream), không bảo toàn ranh giới gói tin (dễ xảy ra dính gói *sticky packets* hoặc cắt mảnh *fragmentation*). Hệ thống dùng định dạng khung nhị phân chuẩn:

```text
+-------------------------------+----------------------------------------+
|  Length: 4 bytes Big-Endian   |   Payload: UTF-8 JSON (1 .. 16,384 B)  |
+-------------------------------+----------------------------------------+
```

- **Đọc chắc chắn (`ReadExactlyAsync`):** Đọc đúng 4 byte độ dài qua `BinaryPrimitives.ReadInt32BigEndian`, sau đó đọc chính xác `size` byte payload rồi giải mã bằng `System.Text.Json`.
- **Chống OOM & Frame Poisoning:** Kiểm tra cứng `size <= 0 || size > MaxFrame` (`MaxFrame = 16 * 1024 = 16 KiB`). Bất kỳ khung rỗng, âm, hoặc vượt 16 KiB đều ném `InvalidDataException` và đóng ngay kết nối độc hại thay vì cấp phát bộ nhớ lớn.
- **Chống tràn khung cho `ACTIVE_ROOMS_DATA`:** `RoomManager.GetActiveRoomInfos()` giới hạn tối đa `50` phòng/trang có sắp xếp ổn định; trước khi gửi, `GameServer.FitActiveRoomsToFrame()` dùng **tìm kiếm nhị phân (binary search)** tính chính xác tiền tố tối đa có dung lượng UTF-8 JSON `<= 16 KiB` (kể cả khi tên người chơi có nhiều ký tự Unicode tiếng Việt bị escape `\uXXXX`).

### 2.2. Multiplexing một cổng TCP/TLS duy nhất (Gateway v3)
Trên cổng `8888`, sau bước bắt tay TLS, Client gửi `GatewayRequest(Version = 3, Operation, ...)` để phân nhánh:
- `"auth"`: Xử lý `signin` / `signup` (1 request – 1 response rồi đóng kết nối ngắn).
- `"ticket"`: Đổi `SessionToken` lấy vé game dùng một lần (`GameTicket`).
- `"game"`: Nâng cấp thành phiên kết nối dài hạn phục vụ tìm trận, đi cờ, chat, xem trực tiếp và bảng xếp hạng.

Cách thiết kế này giúp triển khai qua LAN/NAT/VPS cực kỳ gọn: chỉ cần mở duy nhất **TCP 8888** trên firewall/router; hai worker (`9001`, `9002`) và MySQL (`3306`) bị khóa chặt trên `127.0.0.1`.

### 2.3. Bảo mật TLS 1.2/1.3 & Tin cậy chứng chỉ
- **Chặn giao thức lỗi thời:** Cả phía server (`SslServerAuthenticationOptions`) và client (`SslClientAuthenticationOptions`) đều ép `EnabledSslProtocols = SslProtocols.Tls12 | SslProtocols.Tls13`.
- **Không tắt kiểm tra chứng chỉ:** Client tuyệt đối không chấp nhận mọi chứng chỉ (không có bypass `(_,_,_,_) => true` trong production). Hệ thống hỗ trợ:
  - **CA công cộng (VPS/Internet):** Dùng kho chứng chỉ hệ điều hành mặc định.
  - **Chứng chỉ tự ký LAN (`.cer`):** `GatewayClient` cấu hình `X509ChainTrustMode.CustomRootTrust` chỉ tin cậy đúng chứng chỉ gốc `.cer` xuất từ `ServerManager` và kiểm tra khớp SAN (`Subject Alternative Name`) với IP/hostname kết nối.
  - **Certificate Pinning (`AuthClient`):** So khớp hàm băm **SHA-256 toàn bộ chứng chỉ DER** bằng `CryptographicOperations.FixedTimeEquals` (fail-closed nếu thiếu hoặc sai pin).
- **Quản lý khóa riêng an toàn:** Trên Windows, `GatewayCertificate` nạp file `.pfx` với cờ key storage phù hợp cho Schannel và chỉ phân phối file công khai `.cer` sang máy client.

### 2.4. Phát hiện Silent Drop & Chống treo Socket
Trong mạng Wi-Fi/NAT thực tế, khi mất mạng đột ngột (rút cáp, tắt Wi-Fi, mất điện router), phía còn lại có thể không nhận được TCP FIN/RST (*half-open connection*). Đồ án xử lý đồng bộ bằng 3 lớp:
1. **TCP KeepAlive (`Design/GameClient.cs` — `ConfigureKeepAlive`):**
   - `KeepAlive = true`, `TcpKeepAliveTime = 15s`, `TcpKeepAliveInterval = 5s`, `TcpKeepAliveRetryCount = 3`.
   - Thời gian phát hiện silent drop tối đa: `15 + 3 × 5 = 30 giây` — nằm rất sâu bên trong cửa sổ phục hồi **90 giây**, còn dư ~60 giây để client tự nối lại.
   - Bật thêm `tcp.NoDelay = true` (tắt thuật toán Nagle) để các gói nước đi nhỏ được gửi ngay không trễ.
2. **Send Timeout & Chống hỏng biên khung TLS (`GameClient.SendAsync` & `ClientSession.SendAsync`):**
   - Phía Client: `SendTimeout = 5s` dưới `_sendLock`. Nếu `GameWire.WriteAsync` bị timeout hoặc cancel giữa chừng (khi mới ghi dở header/payload), socket bị `Dispose()` ngay lập tức để **không bao giờ đẩy khung TLS hỏng** cho gói sau, đồng thời giữ nguyên `_tcp` để `ListenLoopAsync` tự kích hoạt `OnDisconnected` và `StartReconnect()`.
   - Phía Server: `ClientSession.SendAsync` áp giới hạn `3s` dưới `_writeLock`, hủy socket ngay nếu ghi quá hạn để 1 client đứng hình không làm nghẽn tiến trình server.
3. **Giới hạn kết nối & thời lượng:** `GameServer` giới hạn `SemaphoreSlim slots = new(256)` kết nối đồng thời, handshake timeout `10s`, connection lifetime tối đa `8 giờ`.

---

## 3. Bảo mật Xác thực, Token 2 lớp & Least-Privilege Database

### 3.1. Băm mật khẩu chuẩn hiện đại (`Auth/PasswordHasher.cs`, `Auth/MySqlAuthService.cs`)
- Thuật toán: **`PBKDF2-HMAC-SHA256`**, `600.000` vòng lặp (theo khuyến nghị OWASP), salt ngẫu nhiên 16 byte từ `RandomNumberGenerator`, khóa dẫn xuất 32 byte, định dạng lưu `pbkdf2-sha256$v1$600000$<salt_b64>$<key_b64>`.
- **Chống Timing Attack & User Enumeration:**
  - Dùng `CryptographicOperations.FixedTimeEquals` khi so sánh hash.
  - Khi `username` không tồn tại trong DB, server vẫn thực hiện **dummy PBKDF2 verification** để thời gian phản hồi tương đương tài khoản thật, và trả chung mã lỗi `invalid_credentials`.
- **Không trim mật khẩu & Không lưu mật khẩu phía Client:** Mật khẩu giữ nguyên mọi khoảng trắng (độ dài đăng ký 8–128 ký tự), không bao giờ ghi ra file/registry trên máy người chơi, và xóa ngay khỏi ô nhập sau khi đăng nhập.
- **Di trú mật khẩu cũ có kiểm soát:** Tài khoản plaintext cũ mặc định bị từ chối với mã `reset_required`; chỉ cho phép tự nâng cấp sang PBKDF2 khi quản trị viên chủ động bật cờ `AUTH_ALLOW_LEGACY_MIGRATION=true`.

### 3.2. Kiểm soát tải lớp Auth & Lọc trùng tên hiển thị (`Auth/AuthAdmissionService.cs`, `Auth/DisplayNameFilterService.cs`)
- `AuthAdmissionService` áp đặt đồng thời **Concurrency Cap** (`maxConcurrency = 4`) và **Token Bucket Rate Limiter** ngay trước `MySqlAuthService` nhằm ngăn bão request làm cạn pool kết nối MySQL.
- **Thiết kế tránh tự tạo lỗ hổng DoS:** Không khóa cứng tài khoản theo số lần sai (kẻ xấu có thể gửi sai mật khẩu để khóa tài khoản người khác) và không chặn cứng theo IP (tránh chặn nhầm nhiều sinh viên dùng chung Wi-Fi/NAT).
- **`DisplayNameFilterService`** bọc ngoài `AuthAdmissionService`: chỉ chạy sau khi xác thực mật khẩu thành công trên `signin`. Nếu tên hiển thị hiệu lực (`LOWER(TRIM(COALESCE(NULLIF(display_name,''), username)))`) trùng với tài khoản đăng ký trước (`user_id < @id`) hoặc người dùng khác đang hoạt động, server từ chối cấp `SessionToken` với mã `display_name_duplicate` và yêu cầu Client mở `DisplayNameChangeDialog` đổi sang tên mới duy nhất (`user_id <> @id`) trước khi lưu xuống MySQL và cấp phiên.

### 3.3. Mô hình Token 2 lớp (`Network/GameSessions.cs`)
1. `signin` thành công → Gateway sinh `SessionToken` ngẫu nhiên (lưu trong RAM của Gateway, gắn `PlayerProfile`).
2. Trước khi mở kết nối game, Client gọi `RequestTicketAsync(SessionToken)` → nhận **`GameTicket` dùng một lần**, hết hạn sau **30 giây**.
3. Khi kết nối game gửi ticket, `sessions.Consume(ticket)` vừa xác thực vừa xóa ngay ticket (chống replay attack) và nạp lại `PlayerProfile` mới nhất từ MySQL.

### 3.4. Quyền DB tối thiểu & Kiểm tra sẵn sàng khi khởi động (`Server/DatabaseReadiness.cs`)
- Tài khoản DB ứng dụng chỉ được cấp quyền ở mức bảng/cột tối thiểu:
  - `Users`: `SELECT, INSERT, UPDATE(display_name)`
  - `UserGameStats`, `OnlineMatches`: `SELECT, INSERT, UPDATE`
  - **Không** có `DELETE`, `DROP`, `ALTER`, `GRANT OPTION` hay quyền admin.
- Trước khi mở cổng TCP, cả `Server` console lẫn `ServerManager` đều chạy `DatabaseReadiness.CheckAsync`: kiểm tra engine `InnoDB`, khóa duy nhất `(user_id, game_type)`, đầy đủ cột counters, và dùng `SELECT ... LIMIT 0` kết hợp **`EXPLAIN INSERT / EXPLAIN UPDATE`** để xác minh quyền ghi thực tế **mà không tạo bất kỳ bản ghi rác nào trong DB**.

---

## 4. Thiết kế Đồng thời, Lock Ordering & Cô lập Khán giả

### 4.1. Thứ tự khóa nghiêm ngặt (Lock-Ordering DAG — Chống Deadlock)
Một trong những rủi ro lớn nhất của game server đa luồng là deadlock khi nhiều sự kiện (nước đi, rớt mạng, reconnect, timer 500ms, khán giả) xảy ra đồng thời. Hệ thống duy trì đồ thị thứ tự khóa có hướng không chu trình (DAG):

```text
userResumeLock.Gate  ──▶  pending.Gate  ──▶  room.MatchGate  ──▶  _queueLock  ──▶  workerGate  ──▶  GameWorkerPool.gate
```
- Các khóa lá (leaf locks — không bao giờ gọi sang khóa khác): `_resumeGatesLock`, `_terminalEventsLock`, `ClientSession._writeLock`, `WorkerRoom.gate`.
- Khi `DurableMatches.DisconnectAsync` phát hiện phòng đã chuyển sang `_pendingRooms` lúc chờ `room.MatchGate`, nó **giải phóng `room.MatchGate` trước** rồi mới đệ quy sang `pending.Gate` — tuyệt đối không đảo chiều khóa.

### 4.2. Per-User Ref-Counted Resume Lock (`Server/GameServer.cs`)
- Phiên bản đầu dùng 1 `SemaphoreSlim resumeGate` toàn cục cho mọi user, gây hiện tượng **head-of-line blocking** (User A đang chờ DB/worker failover làm chặn toàn bộ User B, C đăng nhập).
- Phase 4.5 chuyển sang bảng khóa theo `UserId` (`Dictionary<int, UserResumeLock>`) có bộ đếm tham chiếu `RefCount` dưới `_resumeGatesLock`: chỉ tuần tự hóa các kết nối đồng thời của **cùng một tài khoản**, cho phép tài khoản khác chạy song song hoàn toàn và tự xóa + `Dispose()` `SemaphoreSlim` ngay khi `RefCount == 0` (0 rò rỉ bộ nhớ).

### 4.3. Cô lập Khán giả bằng Bounded Channel (`Server/RoomManager.cs`)
- Nếu gửi gói tin cho khán giả trực tiếp trong `MatchGate` bằng `await spectator.SendAsync(...)`, chỉ cần 1 khán giả bị mạng chậm/treo TCP là cả 2 đấu thủ bị nghẽn nước đi.
- Giải pháp (Phase 4.3):
  - Mỗi khán giả khi `TryJoinSpectator` được cấp riêng một **`Channel<GamePacket>` có giới hạn** (`Capacity = 16`, `FullMode = DropOldest`, `SingleReader = true`) và một task `PumpSpectatorAsync` độc lập.
  - Mọi cập nhật (`STATE`, `CHAT`, `RECOVERING`, `OPPONENT_LEFT`) chỉ đẩy vào channel qua `TryWrite` (non-blocking `O(K)`), hoàn toàn **nằm ngoài `MatchGate` và `pending.Gate`**.
  - Giới hạn tối đa **`20` khán giả/phòng** (`MaxSpectatorsPerRoom`).
  - Khi phòng kết thúc hoặc bị hủy, `GameRoom.Close` ghi `volatile TerminalNotice` trước khi đóng channel; `PumpSpectatorAsync` kiểm tra cờ `sentTerminalState` để đảm bảo khán giả nhận gói kết thúc **đúng 1 lần** (không mất, không trùng).
  - Khán giả vào phòng đang `Recovering` nhận snapshot đồng hồ đã đóng băng (`BuildSpectatorSnapshot`) + gói `RECOVERING` ngay lập tức.

### 4.4. Xử lý Race Condition trong Hàng chờ & Tạo phòng
- **`QueueAttemptId` (Tương quan hàng chờ):** Ngăn lỗi người chơi hủy tìm trận A rồi bấm tìm trận B (cùng chế độ), gói `MATCH_FOUND` muộn của A mở nhầm bàn cờ; Client đối chiếu `QueueAttemptId` và tự động gửi `LEAVE_ROOM` nếu lệch.
- **Chống treo khi đối thủ rớt mạng lúc `OpenRoomAsync`:** Sử dụng `TryMarkReady()` (kiểm tra đồng bộ `closed`, `Closing`, `Disconnecting`, `Tcp.Connected` dưới `workerGate`) và `TryMarkStartupAborted()` (`Interlocked.Exchange` đảm bảo gửi đúng 1 `PacketType.ERROR` cho người còn lại nếu tạo phòng bị hủy).
- **Bảo toàn thứ tự `MATCH_FOUND` → `RECOVERING`:** Ở chế độ durable, `MATCH_FOUND` được gửi cho hai người chơi bên trong `room.MatchGate` ngay sau `StartAsync`, đảm bảo nếu 1 bên rớt mạng đúng lúc tạo DB thì bên còn lại luôn mở bàn cờ trước khi nhận `RECOVERING`.

---

## 5. Tính nhất quán dữ liệu, SQL CAS Fencing & Hệ thống Elo nguyên tử

### 5.1. Authoritative Server & Commit-Before-Publish
- Client **không bao giờ tự quyết định** kết quả hay trạng thái hợp lệ của ván online. Client gửi `MOVE` kèm `ExpectedRevision`; `GameWorker` kiểm luật (`MatchRules.Apply`) và trả `candidate` (`Revision + 1`).
- Gateway áp dụng quy tắc **Commit-Before-Publish**: chỉ phát gói `STATE` cho 2 đấu thủ và khán giả **sau khi MySQL đã commit thành công**. Nếu DB lỗi hoặc phản hồi commit bị mất, Gateway giữ cờ `NeedsReload = true` để lần phục hồi kế tiếp đọc lại bản đã commit từ DB, tránh trạng thái "ma" (ghost move) chỉ tồn tại trên màn hình 1 máy.

### 5.2. SQL Optimistic Concurrency & Generation Fencing (`Server/MatchStore.cs`)
Bảng `OnlineMatches` lưu cặp khóa logic `(generation, revision)` cùng cột `result`:
```sql
SELECT first_user_id, second_user_id, game_type
FROM OnlineMatches
WHERE room_id = @id AND generation = @g AND revision = @r AND result IS NULL
FOR UPDATE;
```
- **`revision`** chống ghi đè nước đi trùng hoặc nước đi gửi từ trạng thái cũ.
- **`generation`** là hàng rào chống *split-brain*: mỗi khi failover sang worker mới hoặc Gateway khởi động lại, `generation` tăng `+1`. Bất kỳ tiến trình/worker cũ nào còn sống sót gửi cập nhật với `generation` cũ đều cập nhật `0` dòng và bị từ chối tuyệt đối.
- **`result IS NULL`** đảm bảo một trận đấu chỉ có thể chốt kết quả và cộng/trừ Elo **duy nhất 1 lần** trong suốt vòng đời.

### 5.3. Tối ưu đường nóng DB (Hot-Path Read-Back Elimination)
- Trên nước đi thường (`candidate.Result is null`), `MySqlMatchStore.UpdateAsync` chỉ lưu nguyên trạng `candidate` (với `Rating = null`), không tính thêm trường dẫn xuất nào.
- Do đó, `DurableMatches.HandleAsync` (Phase 4.5) **bỏ qua lời gọi `store.ReadAsync` thừa** sau `UpdateAsync` cho mọi nước đi thường — **giảm 50% số DB round-trip trên mỗi nước đi**.
- Riêng nước kết thúc (`candidate.Result is not null`), Gateway vẫn gọi `store.ReadAsync` để lấy bản ghi có kèm `RatingSettlement` đã chốt từ DB trước khi phát cho client/khán giả, rồi gỡ sạch phòng khỏi `RoomManager._rooms` (`RemoveTerminalRoom`).

### 5.4. Hệ thống Elo nội bộ K=32 & Chống Deadlock SQL (`Server/EloPolicy.cs`, `Server/MatchStore.cs`)
- **Chính sách:** Khởi điểm **`600`** (`PlayerProfile.DefaultElo` / `EloPolicy.DefaultRating`), hệ số cố định **`K = 32`**, tách riêng 2 bể điểm `CHESS` và `CARO`, không tính Elo cho trận `ABORTED` hoặc Solo.
- **Bảo toàn điểm:** Tính một giá trị `delta = Round(32 * (scoreA - expectedA), AwayFromZero)`; người thứ nhất cộng `+delta`, người thứ hai trừ `-delta` (ví dụ 2 người cùng 600: thắng `+16` / thua `-16`, hòa `0`).
- **Chống deadlock khi chốt Elo đồng thời:** Trong cùng transaction với `UPDATE OnlineMatches`, `MySqlMatchStore` luôn duyệt và khóa `SELECT ... FOR UPDATE` trên bảng `UserGameStats` theo **thứ tự `user_id` tăng dần** (`new[] { first, second }.Order()`). Nếu trận A có user `(1, 2)` và trận B có user `(2, 1)` kết thúc cùng lúc, cả hai đều xin khóa `user_id = 1` trước rồi mới tới `user_id = 2` → **triệt tiêu 100% khả năng deadlock InnoDB**.

---

## 6. Cân bằng tải N-1, Worker Failover & Phục hồi mất mạng 90 giây

### 6.1. Cân bằng tải & Chiến lược sức chứa N-1 (`Server/GameWorkerPool.cs`)
- **Công suất nhận trận (Admission Capacity `N-1`):** Nếu có 2 worker, mỗi worker chịu tải tối đa `C` phòng (mặc định 32), Gateway giới hạn tổng cầu (`admittedRooms + openingRooms + recoveryDemand`) ở ngưỡng đủ để khi **1 worker chết**, worker còn lại vẫn còn dung lượng trống đón toàn bộ phòng failover.
- **Chấm điểm chọn worker:** Lọc các worker khỏe (`Responsive`, không `Draining`, chưa `AtCapacity`), xoay vòng điểm xuất phát rồi sắp xếp ưu tiên theo thứ tự:
  `Load (Rooms + Reservations) → InFlightRequests → AvgApplyMs → CpuPercent → Heartbeat Latency`.
- **Giám sát & Tự hồi sinh:** Vòng lặp `MonitorAsync` định kỳ gửi probe kèm shared secret nhận `WorkerHeartbeat`; nếu tiến trình worker thoát đột ngột, pool tự khởi chạy lại tiến trình mới sau khoảng trễ và chỉ đưa vào phục vụ khi nhận được heartbeat hợp lệ.

### 6.2. Worker Failover & Đóng băng đồng hồ (`Server/DurableMatches.cs`)
Khi `worker.RelayAsync` lỗi hoặc worker mất heartbeat:
1. `NotifyRecoveryAsync` ghi mốc `RecoveryStartedAt = Now`, giữ `baseline` snapshot đầu tiên của đợt sự cố (chống cộng dồn thời gian bù nhiều lần) và phát `RECOVERING` cho 2 đấu thủ + khán giả.
2. `EnsureWorkerAsync` đọc lại snapshot bền vững từ MySQL, mở phòng trên worker sống qua `OpenRoomAsync(..., isFailover: true)`.
3. Tính thời gian tạm dừng `pausedMs = Now - RecoveryStartedAt`, dịch `TurnStartedAt = baseline.TurnStartedAt + pausedMs`, tăng `Generation = saved.Generation + 1` và ghi CAS lên MySQL.
4. Gắn worker mới, gỡ trạng thái `Recovering` và phát `STATE` cho tất cả để tiếp tục ván đấu mà không mất một giây đồng hồ nào của người chơi.

### 6.3. Phục hồi mất mạng Client (90s) & Startup Recovery Gate
- **Mất kết nối Client (`DisconnectAsync` → `PendingRecovery`):**
  - Đóng băng số dư đồng hồ của cả hai bên tại thời điểm phát hiện mất socket (`Remaining(1/2, freezeAt)`), đặt hạn `DeadlineUtc = UtcNow + 90s`, tách worker để tiết kiệm tài nguyên.
  - Người còn lại nhận `RECOVERING` kèm thông báo chờ 90s; đồng hồ trên UI cũng đóng băng tại `recoveryFrozenAt`.
  - Khi người rớt mạng kết nối lại trong hạn, `TryResumePlayerAsync` phát `MATCH_FOUND|...|RESUME`; khi đủ 2 người, `AdvancePendingAsync` mở lại worker và nối tiếp ván đấu.
  - Quá 90s hoặc có bên chủ động rời phòng → chốt `ABORTED` (không đổi Elo) với lý do tách bạch trong DB (`Người chơi đã rời phòng.` vs `Hết thời gian chờ kết nối lại (90 giây).`).
- **Gateway Restart (`RecoverOnStartupAsync`):**
  - Chạy **trước** `_listener.Start()` trong `StartCoreAsync` (có timeout 30s) nên không có yêu cầu mới nào đua với quá trình quét DB.
  - Chính sách 2 nhánh rõ ràng:
    - Ván `Revision == 0` (chưa đi nước nào) → hủy ngay (`ABORTED`, `cause_code=startup_unstarted`).
    - Ván `Revision > 0` (đang thi đấu) → reclaim `Generation + 1`, giữ chỗ `ReserveRecoveryDemand` trên worker pool và tạo `PendingRecovery` 90s để 2 người chơi tự vào lại khi mở app.

---

## 7. Thuật toán Trò chơi & Kỹ thuật Client WinForms / GDI+

### 7.1. Cờ Vua & Tích hợp Stockfish 19 (`Chess/`)
- `ChessGameState` bọc thư viện `Gera.Chess` chuẩn hóa nước đi theo tọa độ **UCI** (ví dụ `e2e4`, `e7e8q`), hỗ trợ đầy đủ luật FIDE cơ bản (nhập thành, bắt tốt qua đường, phong cấp, kiểm tra chiếu bí, stalemate, hòa thiếu quân, luật 50 nước, lặp 3 lần).
- `StockfishClient` điều khiển tiến trình ngoài `stockfish.exe` qua đường ống chuẩn (`StandardInput`/`StandardOutput`) với giao thức **UCI** (`uci`, `isready`, `position startpos moves ...`, `go movetime ...`). Khi không có file thực thi Stockfish, hệ thống tự fallback sang engine C# tích hợp 3 mức độ mà không crash.
- **Lật bàn cờ cho quân Đen (`ChessBoardForm`):** Ánh xạ 2 chiều `BoardToDisplay` / `DisplayToBoard` tách biệt hoàn toàn tọa độ hiển thị và tọa độ logic bàn cờ (quân Đen nằm phía dưới, nhãn hàng `8..1` và cột `h..a` tự đảo tương ứng).

### 7.2. Cờ Caro 15×15 Tất định (`Caro/CaroEngine.cs`)
- Engine thuần C# **tất định** (không dùng `new Random()`, đảm bảo kết quả kiểm thử lặp lại 100%).
- Đánh giá điểm thế cờ (heuristic) cho cả 2 chiều tấn công và phòng thủ (chặn 3 mở, chặn 4, ưu tiên tạo nước thắng 5) trên lưới 15×15.

### 7.3. Kỹ thuật WinForms Thread-Safety, UX & Quản lý GDI+ (`Design/`)
- **Đồng bộ luồng UI an toàn (`RunOnUi` & `ConnectionVersion`):** Mọi callback từ `ListenLoopAsync` (chạy trên thread pool) đều đi qua `BeginInvoke`, kiểm tra đồng thời `IsDisposed`, `!onlineDetached` và **`connectionVersion == GameClient.Instance.ConnectionVersion`** để triệt tiêu hoàn toàn callback cũ từ kết nối trước đó sau khi đăng xuất hoặc rời phòng.
- **Cô lập lỗi và chống race trên `DashboardForm`:**
  - Lỗi `GET_LEADERBOARD` được gắn nhãn `Sender: "LEADERBOARD"` → định tuyến riêng qua `OnLeaderboardError`, không bao giờ va chạm vào `OnMatchUnavailable` làm hủy nhầm hàng chờ tìm trận.
  - `OnLeaderboardReceived` truyền kèm `gameMode` để loại bỏ gói phản hồi cũ khi người dùng bấm chuyển nhanh giữa 3 tab `Cờ vua` / `Caro` / `Tất cả`.
  - Bảng `dgvActiveRooms` lưu/khôi phục `CurrentCell`, `Selected` và vị trí cuộn qua mỗi chu kỳ làm mới 4 giây (tự xóa chọn sạch nếu phòng biến mất, tránh nhảy nhầm về dòng 0).
  - Bấm vào chính phòng mình đang tham gia kích hoạt `ConnectAsync(..., forceReconnect: true)` để server chủ động chạy `TryResumePlayerAsync`.
- **Quản lý GDI+ Handle chuẩn (Zero Handle Leak):**
  - Toàn bộ bàn cờ dùng `DoubleBufferedPanel` chống nhấp nháy.
  - Các `Font` lặp lại (`FontChatBold`, `FontGridHeader`, `FontGridCell`, `FontBodyBold`, `FontPromotionPiece`) được dùng chung dưới dạng `static readonly` trong `ThemeColors` thay vì cấp phát mới theo từng tin nhắn chat hay lần đổi theme.
  - Mọi `Pen`, `SolidBrush`, `GraphicsPath`, `StringFormat` trong các hàm `Paint` đều bọc `using` (và hoist `Pen` ra ngoài vòng lặp 15×15 trên bàn Caro).
  - `UIHelper.ApplyRoundedRegion` clamp bán kính an toàn, bọc `using GraphicsPath`, hủy ngay `oldRegion?.Dispose()` khi cập nhật và gắn handler `Control.Disposed` idempotent để giải phóng `Region` cuối cùng khi Form đóng (vì WinForms `Control.Dispose` không tự dispose `Region`).

---

## 8. Logging Vận hành, Bảo mật Log & Kiến trúc Kiểm thử / CI-CD

### 8.1. Operational Logging & Chống Log Injection (`Network/OperationalLog.cs`)
- Mọi chuỗi động từ người dùng/phòng đi qua `OperationalLog.Safe(value, limit)`: thay thế ký tự điều khiển (`\r`, `\n`, `\t`, ANSI escape `\x1b`), ký tự định dạng Unicode Bidi (`\u202e`), Unicode line/paragraph separator (`\u2028`, `\u2029`) và ký tự phá định dạng trường (`=`, `[`, `]`, `|`, `"`, `\`) bằng `_`, đồng thời cắt trần `1024` ký tự/dòng.
- `AuthMonitor` giữ hàng đợi xoay vòng tối đa **500 sự kiện** trong RAM (chống tràn bộ nhớ khi chạy dài ngày) và tuyệt đối không ghi mật khẩu, token hay chuỗi kết nối DB.
- Sự kiện kết thúc trận `room.ended` ghi đầy đủ cấu trúc máy đọc được:
  ```text
  room.ended room=<id> game=<mode> ... cause_code=<startup_unstarted|explicit_leave|reconnect_expired|surrender|clock_timeout|draw_agreed|checkmate|stalemate|draw_rule|five_in_a_row|board_full|max_moves> result=<FIRST|SECOND|DRAW|ABORTED> generation=<g> revision=<r>
  ```
  kèm cơ chế chống ghi trùng (`Interlocked.Exchange` trên `GameRoom` + tập dedup FIFO giới hạn `4096` khóa trên `DurableMatches`).

### 8.2. Chiến lược Kiểm thử Đa tầng & CI/CD
| Tầng kiểm thử | Dự án / File | Phạm vi kiểm chứng |
| --- | --- | --- |
| **Unit Tests Logic** | `CaroTests`, `ChessTests`, `AuthTests`, `ServerManagerTests` | Luật Caro/Chess, Stockfish UCI, PBKDF2/timing/admission, `AuthMonitor` & `ILeaderboardReader`. |
| **Integration TLS & Worker** | `TransportTests` (`GameServerTests`, `GatewayTests`, `MatchRecoveryTests`, `Phase4ServerHotPathTests`, `LoggingRegressionTests`, `LifecycleLogTests`, `RecoveryOverlapTests`, `StartupTests`) | TLS thật loopback, pin/CA rejection, cân bằng tải 2 tiến trình worker thật, kill worker giữa trận + failover `Gen+1`, mất phản hồi DB commit, bỏ `ReadAsync` thừa trên nước thường, per-user resume lock, spectator treo TCP, ngắt kết nối lúc `OpenRoomAsync`, giới hạn 16 KiB frame, cấu trúc `cause_code`. |
| **Real MySQL Gate** | `MySqlIntegrationTests`, `MySqlMatchStoreTests`, `DatabaseReadinessTests` | Chạy trên MySQL 8.4 thực tế (CI) hoặc instance loopback tạm: CAS fencing, deadlock-free Elo transaction, rollback khi lỗi trigger, kiểm tra quyền tối thiểu không ghi rác. |
| **WinForms Runtime Smoke** | `Tests/ClientRecoverySmoke` | Khởi tạo Form thật + loopback TLS thật: xác minh `QueueAttemptId`, `ERROR` trong phòng giữ sống socket, `KeepAlive 15/5/3`, `SendTimeout → IOException`, chống double-click `BtnLeave_Click`, giữ `CurrentCell`, Top 5 Leaderboard lọc/cô lập lỗi, dùng lại `ThemeColors.Font*`. |
| **Static Contract Guards** | `Tests/test_*.py` (`unittest`) | Bảo vệ kiến trúc lâu dài: Client không chứa MySQL/mật khẩu, không lưu password, không có dữ liệu giả, không có mẫu rò rỉ GDI+ (`Region`/`GraphicsPath`/`Font`/`StringFormat`). |
| **CI/CD Tự động** | `.github/workflows/ci.yml`, `.github/workflows/build-release.yml` | Tự kiểm tra trên cả `ubuntu-latest` (+ MySQL 8.4) và `windows-latest` (+ Stockfish + `ClientRecoverySmoke`) trên mọi PR/push vào `main`; tự đóng gói bản phát hành Windows Client & Linux Server. |

---

## 9. Bộ câu hỏi vấn đáp kỹ thuật (Q&A) tham khảo khi bảo vệ

1. **Hỏi: Tại sao không dùng JSON thô qua `StreamReader.ReadLine` mà phải dùng 4-byte Big-Endian length prefix?**  
   *Trả lời:* Length-prefixed binary framing (`GameWire`) cho phép kiểm tra giới hạn kích thước khung (`16 KiB`) **trước** khi cấp phát bộ nhớ đọc payload, chống tấn công gửi chuỗi vô hạn không có `\n` gây tràn RAM (OOM), và xử lý chính xác mọi chuỗi chứa ký tự xuống dòng hoặc Unicode mà không cần escape delimiter.

2. **Hỏi: Điều gì ngăn cản 2 người chơi cùng lúc hoặc 1 worker cũ bị treo gửi nước đi làm sai lệch DB?**  
   *Trả lời:* Hai lớp bảo vệ: (1) Trong RAM Gateway, mọi thao tác trên cùng phòng đều đi qua `room.MatchGate` (tuần tự hóa từng nước); (2) Tại MySQL, mọi `UPDATE OnlineMatches` đi kèm điều kiện CAS `WHERE room_id=@id AND generation=@old_gen AND revision=@old_rev AND result IS NULL` dưới `SELECT ... FOR UPDATE`. Worker cũ mang `generation` cũ hoặc gói tin lặp `revision` cũ sẽ bị DB từ chối tuyệt đối.

3. **Hỏi: Nếu 2 trận đấu có chung tài khoản (hoặc cập nhật đồng thời) chốt Elo cùng lúc trong MySQL thì có bị deadlock không?**  
   *Trả lời:* Không. `MySqlMatchStore.UpdateAsync` luôn sắp xếp hai `user_id` theo thứ tự tăng dần (`Order()`) trước khi khóa dòng `UserGameStats ... FOR UPDATE` trong cùng transaction với `OnlineMatches`. Khóa tài nguyên theo thứ tự toàn phần loại trừ điều kiện chờ vòng (circular wait) của deadlock.

4. **Hỏi: Nếu có 10 khán giả mạng rất yếu (treo TCP) vào xem 1 phòng, 2 đấu thủ có bị lag không?**  
   *Trả lời:* Không. Mỗi khán giả có một bounded `Channel<GamePacket>` (16 gói, `DropOldest`) và vòng `PumpSpectatorAsync` riêng; luồng chính của trận chỉ gọi `TryWrite` non-blocking ngoài `MatchGate`. Khán giả chậm chỉ tự rơi gói cũ của riêng mình hoặc bị đóng kết nối sau timeout gửi `3s`, không ảnh hưởng 2 đấu thủ.

5. **Hỏi: Client phát hiện mất Wi-Fi âm thầm (silent drop) bằng cách nào trong giới hạn 90 giây?**  
   *Trả lời:* `GameClient` bật TCP KeepAlive ở tầng socket (`15s` idle + `3` lần probe cách nhau `5s` ≈ tối đa `30s`) kết hợp `SendTimeout = 5s` khi người chơi thao tác. Ngay khi phát hiện đứt, `ListenLoopAsync` tự kích hoạt `ReconnectAsync` trong vòng 90 giây để xin vé mới và nhận `MATCH_FOUND|RESUME`, trong khi phía server đóng băng đồng hồ suốt thời gian chờ.

6. **Hỏi: Tại sao chỉ dùng TCP/TLS mà không dùng UDP cho chat hoặc nước đi?**  
   *Trả lời:* Cờ vua và Cờ caro là trò chơi theo lượt đòi hỏi **độ tin cậy tuyệt đối và đúng thứ tự** (mất hoặc đảo thứ tự 1 nước đi sẽ làm sai toàn bộ trạng thái bàn cờ). Dùng 1 cổng TCP/TLS `8888` vừa bảo đảm toàn vẹn thứ tự/mã hóa đầu cuối, vừa dễ triển khai qua LAN/NAT/VPS mà không phải xây lại tầng bảo mật (DTLS) và truyền lại gói trên UDP.

---

## 10. Giải thích chi tiết từng File Mã nguồn (`Network/` & `Server/`)

Để giữ tài liệu chính gọn gàng khi đọc báo cáo và trình bày slide, phần phân tích chi tiết **từng file `.cs`** kèm ứng dụng thực tế và **trích đoạn code kỹ thuật cốt lõi** (trích nguyên văn từ mã nguồn) được tách thành 2 tài liệu bổ trợ nằm cùng thư mục `/home/krinoa/Documents/`:

### 10.1. Tầng `Network/` (8 file — 648 dòng)
> **Đọc đầy đủ kèm trích đoạn code kỹ thuật tại:** [KY_THUAT_DO_AN_NT106_CHI_TIET_NETWORK.md](./KY_THUAT_DO_AN_NT106_CHI_TIET_NETWORK.md)

| File | Ứng dụng chính trong đồ án | Kỹ thuật nổi bật trong code |
| --- | --- | --- |
| `Network/Contracts.cs` | Hợp đồng DTO & interface giữa Client, Auth, Server, ServerManager | `sealed record` bất biến, `DefaultElo = 600`, Dependency Inversion (`IAuthService`, `IPlayerProfileReader`, `ILeaderboardReader`) |
| `Network/GameProtocol.cs` | 23 `PacketType`, `MatchState`, `RatingSettlement`, khung nhị phân `GameWire` | Framing 4-byte Big-Endian + trần `16 KiB` chống OOM, `ExpectedRevision`, `QueueAttemptId`, `Remaining()` |
| `Network/GatewayProtocol.cs` | Giao thức Gateway v3 (`auth`/`ticket`/`game`) & `GatewayClient` | TLS 1.2/1.3, `CustomRootTrust` cho LAN CA, deadline 10s, kiểm duyệt `Uri.TryCreate` |
| `Network/GameSessions.cs` | Phiên 2 tầng `SessionToken` (8h) → `GameToken` dùng 1 lần (30s) | Lưu mã băm SHA-256 trong `ConcurrentDictionary`, CSPRNG 256-bit, `TryRemove` nguyên tử, `RefreshAsync` |
| `Network/Transport.cs` | Framing `Wire` nội bộ & `AuthClient` kênh Auth | Certificate pinning SHA-256 trên DER bằng `CryptographicOperations.FixedTimeEquals` |
| `Network/AuthCluster.cs` | TCP pass-through Gateway + 2 TLS worker loopback | 3 `SemaphoreSlim(128)` độc lập, round-robin + fallback trước khi đọc byte, tắt sạch `StopAsync` |
| `Network/OperationalLog.cs` | Chuẩn hóa ghi log vận hành cho Console & `AuthMonitor` | `OperationalLog.Safe` lọc control/Bidi/delimiter chống Log Injection, fail-safe `try/catch` |
| `Network/EnvironmentFile.cs` | Nạp cấu hình `.env` cục bộ khi khởi động Server | Tìm `.env` theo 3 bậc (cạnh exe → gốc solution → cwd), không ghi đè biến OS |

### 10.2. Tầng `Server/` (12 file — 2.975 dòng)
> **Đọc đầy đủ kèm trích đoạn code kỹ thuật tại:** [KY_THUAT_DO_AN_NT106_CHI_TIET_SERVER.md](./KY_THUAT_DO_AN_NT106_CHI_TIET_SERVER.md)

| File | Ứng dụng chính trong đồ án | Kỹ thuật nổi bật trong code |
| --- | --- | --- |
| `Server/Program.cs` | Binary đa chế độ (Gateway / `--game-worker` / `--create-cert`) | Khởi động tuần tự fail-closed, ẩn secret/connection string khỏi stderr khi crash |
| `Server/ServerNetworkOptions.cs` | Phân giải `CHESS_BIND_ADDRESS` và SAN `CHESS_CERT_HOSTS` | Chặn wildcard IP (`0.0.0.0`/`::`), IPv6 scope ID và kiểm duyệt DNS label theo RFC |
| `Server/GatewayCertificate.cs` | Nạp PFX đa nền tảng & xuất `.cer` LAN | Kết hợp `EphemeralKeySet` + `UserKeySet` tương thích Windows Schannel, kiểm tra SAN OID `2.5.29.17` |
| `Server/DatabaseReadiness.cs` | Preflight chỉ đọc trước khi mở cổng `8888` | `LIMIT 0` + `information_schema` InnoDB/UNIQUE + `EXPLAIN INSERT/UPDATE` kiểm tra quyền không ghi rác |
| `Server/EloPolicy.cs` | Công thức Elo nội bộ `K=32`, mốc `600` (`internal-elo-k32-v1`) | Zero-sum `MidpointRounding.AwayFromZero` + `checked` chống tràn số |
| `Server/MatchRules.cs` | Trọng tài luật Cờ vua / Caro thuần hàm trong worker | Server-authoritative stateless `Apply`, ưu tiên kiểm tra đồng hồ trước nước đi, `MaxMoves = 1024` |
| `Server/MatchStore.cs` | Lưu `OnlineMatches` & chốt Elo `UserGameStats` trên MySQL | SQL CAS `(generation, revision, result IS NULL)` + InnoDB Transaction + khóa `user_id.Order()` chống deadlock |
| `Server/GameWorker.cs` | Tiến trình con loopback `9001/9002` & proxy `WorkerRoom` | Secret 256-bit qua `stdin` (tự hủy khi cha đóng pipe), `WorkerMetrics` EMA, `RelayAsync` deadline 3s |
| `Server/GameWorkerPool.cs` | Điều phối cụm 2 worker độc lập | Heartbeat 1s / restart 3s, tuyển sinh dự phòng N-1, định tuyến 5 tầng, xóa secret môi trường của worker |
| `Server/RoomManager.cs` | `ClientSession`, `GameRoom` & `RoomManager` trong RAM | `_writeLock` deadline 3s, cô lập khán giả bằng bounded `Channel(16, DropOldest)`, ghép cặp FIFO |
| `Server/DurableMatches.cs` | Lõi bền vững: startup recovery, reconnect 90s, failover worker | Bỏ `ReadAsync` thừa trên nước thường, bù đồng hồ từ `_recoveryBaselines`, tăng `Generation + 1`, `cause_code` |
| `Server/GameServer.cs` | TLS Gateway v3 cổng `8888` & định tuyến 23 `PacketType` | Startup gate trước `_listener.Start`, `RunWithUserResumeLockAsync` đếm tham chiếu, tìm kiếm nhị phân `FitActiveRoomsToFrame` `≤ 16 KiB` |
