# Cờ Vua & Cờ Caro Trực Tuyến — Đồ án NT106.R13

> **Môn học:** Lập trình mạng căn bản (`NT106.R13`) — **Nhóm 7**  
> **Nền tảng:** `.NET 8` (C# 12) · WinForms Client (`net8.0-windows`) · Gateway & Multi-Worker Server (`net8.0`, hỗ trợ Windows & Linux) · MySQL 8+ (InnoDB)

Ứng dụng thi đấu **Cờ Vua (8×8)** và **Cờ Caro (15×15)** trực tuyến theo mô hình **Client – TLS Gateway – Multi-Process Game Workers – MySQL**, tập trung vào bảo mật đường truyền, xác thực an toàn, kiểm luật tập trung phía server, cân bằng tải tiến trình, chống xung đột dữ liệu bằng CAS fencing và phục hồi sự cố trong trận.

---

## 1. Kiến trúc tổng thể

```mermaid
flowchart LR
    subgraph Clients["WinForms Clients (Windows)"]
        C1["Client 1 (Player / Spectator)"]
        C2["Client 2 (Player)"]
        SOLO["Solo Local Engine\n(Stockfish 19 / CaroEngine)"]
    end

    subgraph Host["Server Host (Windows ServerManager hoặc Linux Console)"]
        GW["TLS Gateway (:8888)\nGameServer · AuthAdmission · RoomManager · DurableMatches"]
        W1["Game Worker 1\n(127.0.0.1:9001)"]
        W2["Game Worker 2\n(127.0.0.1:9002)"]
        DB[("MySQL 8+ (InnoDB)\nUsers · UserGameStats · OnlineMatches")]
    end

    C1 <-->|"TCP + TLS 1.2/1.3\n4B BE length + UTF-8 JSON (≤16 KiB)"| GW
    C2 <-->|"TCP + TLS 1.2/1.3\nKeepAlive 15s/5s/3 · SendTimeout 5s"| GW
    C1 -.->|"Chế độ chơi với máy\n(cục bộ sau đăng nhập)"| SOLO

    GW <-->|"Loopback TCP + Shared Secret\nHeartbeat & MatchRules RPC"| W1
    GW <-->|"Cân bằng N-1 & Failover Gen+1"| W2
    GW <-->|"SQL CAS Fencing & Transaction\n(Chỉ Gateway truy cập DB)"| DB
```

**Nguyên tắc biên giới tiến trình:**

- **Client WinForms** không chứa chuỗi kết nối hay mật khẩu DB và **không bao giờ kết nối trực tiếp MySQL**; mọi thao tác xác thực, tìm trận, đi cờ, chat, xem trực tiếp và bảng xếp hạng đều đi qua **một cổng TCP/TLS `8888`** của Gateway (giao thức **Gateway v3**).
- **Hai Game Worker** chạy ở hai tiến trình hệ điều hành riêng biệt trên loopback (`127.0.0.1:9001`, `127.0.0.1:9002`), đảm nhận kiểm luật cờ và tính đồng hồ thuần túy, không giữ kết nối DB.
- **Gateway** là điểm duy nhất ghi/đọc **MySQL**, đảm bảo tính nhất quán dữ liệu bằng **Compare-And-Swap (CAS)** theo `(generation, revision, result IS NULL)`.

---

## 2. Tính năng đã hoàn thiện

| Nhóm chức năng                                | Mô tả kỹ thuật chi tiết                                                                                                                                                                                                                                                                                                                                                                                                                                                                      |
| --------------------------------------------- | -------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| **Xác thực & Bảo mật**                        | Đăng ký/đăng nhập qua **TLS 1.2/1.3** (xác thực CA/chứng chỉ LAN `trustedRootCertificate` hoặc SHA-256 pin). Mật khẩu băm **PBKDF2-SHA256** (`600.000` vòng, salt ngẫu nhiên 16 byte, so sánh fixed-time + dummy verify chống timing/user-enumeration). Gateway có lớp `AuthAdmissionService` (token bucket + giới hạn đồng thời) và lớp lọc **`DisplayNameFilterService`** phát hiện tên hiển thị bị trùng khi đăng nhập, yêu cầu đổi tên mới qua `DisplayNameChangeDialog` trước khi cấp `SessionToken` trong RAM và phát **vé game dùng một lần** (hạn 30 giây). |
| **Cờ Vua & Caro Solo**                        | **Cờ Vua Solo**: tích hợp **Stockfish 19** (4 mức khó) kèm engine C# dự phòng 3 mức khi thiếu binary Stockfish. **Cờ Caro Solo**: engine C# tất định (`CaroEngine`) trên bàn 15×15, hỗ trợ cả chuột lẫn bàn phím.                                                                                                                                                                                                                                                                            |
| **Thi đấu trực tuyến**                        | Ghép trận FIFO 2 tài khoản khác nhau theo chế độ (`CHESS` / `CARO`) có định danh `QueueAttemptId` chống race hủy/ghép lại. `GameWorker` kiểm luật đầy đủ, tính đồng hồ, cầu hòa (`DRAW_REQUEST`/`DRAW_RESPONSE`), đầu hàng (`SURRENDER`), chat trong trận và tự động **lật bàn cờ** khi người chơi cầm quân Đen.                                                                                                                                                                             |
| **Bảng xếp hạng Top 5 & Xem trực tiếp**       | Sảnh `DashboardForm` hiển thị song song **Phòng đang đấu** (làm mới 4s, giữ nguyên dòng/ô đang chọn, bấm vào phòng của mình để kích hoạt resume) và **Top 5 Elo** theo 3 bộ lọc `Cờ vua` / `Caro` / `Tất cả`. Chế độ **Spectator** gửi snapshot trạng thái hiện tại, phát sóng qua `Channel<GamePacket>` bounded riêng từng khán giả (tối đa 20 khán giả/phòng, hoàn toàn không làm chậm 2 đấu thủ). Danh sách phòng giới hạn 50 phòng/trang kết hợp binary-search ép khung JSON `≤ 16 KiB`. |
| **Elo nội bộ & Toàn vẹn MySQL**               | Hệ thống Elo nội bộ cố định **`K = 32`**, khởi điểm **`600`** (`PlayerProfile.DefaultElo`), tách riêng 2 pool `CHESS` và `CARO`. Kết quả và Elo được chốt **đúng 1 lần** trong cùng 1 transaction InnoDB khóa dòng theo thứ tự `user_id` tăng dần (chống deadlock). Nước đi thường bỏ `ReadAsync` thừa sau `UpdateAsync` (giảm 50% DB round-trip/nước).                                                                                                                                      |
| **Phân tải Worker & Failover giữa trận**      | `GameWorkerPool` giám sát heartbeat định kỳ (`rooms`, `sessions`, `cpu`, `avg_apply_ms`, `in_flight`), hỗ trợ **ngừng nhận trận (draining)** trong `ServerManager`, giữ sức chứa `N-1` và tự khởi động lại worker dừng đột ngột. Khi 1 worker sập giữa ván, Gateway tạm dừng đồng hồ, chuyển phòng sang worker khỏe, tăng **`Generation + 1`** trên MySQL và bù thời gian tạm dừng trước khi phát lại `STATE`.                                                                               |
| **Phục hồi mất mạng (90s) & Restart Gateway** | Khi client rớt mạng giữa trận, Gateway đóng băng đồng hồ và giữ phòng tối đa **90 giây** (`PendingRecovery`). Client bật **TCP KeepAlive** (`15s` idle + `3×5s` ≈ `30s`) cùng `SendTimeout = 5s`, tự động xin vé mới và nối lại (`MATCH_FOUND\|RESUME`). Khi Gateway khởi động lại, **Startup Recovery Gate** chạy trước khi mở cổng TCP: hủy ngay các ván `Revision = 0` (`startup_unstarted`) và reclaim `Generation + 1` các ván đang dở để hai người chơi vào lại.                       |
| **Vận hành, Logging & UI WinForms**           | `ServerManager` WinForms cho phép kiểm tra sẵn sàng MySQL (chỉ đọc + `EXPLAIN`), sinh chứng chỉ LAN `.pfx`/`.cer`, theo dõi worker/log thời gian thực. `OperationalLog` lọc ký tự điều khiển/injection và ghi đầy đủ `cause_code`, `result`, `generation`, `revision` vào sự kiện `room.ended`. Giao diện WinForms hỗ trợ **2 Theme tương phản cao WCAG AA/AAA (Sáng / Xanh đêm – Ngọc lục bảo)**, viền thẻ/vòng focus chống răng cưa, phân cấp nút CTA rõ ràng, đồng hồ tabular `Consolas`, DoubleBuffered GDI+ và quản lý vòng đời GDI handle (`Region`, `GraphicsPath`, `Font`, `StringFormat`). |

---

## 3. Phạm vi và Giới hạn kỹ thuật

- **Giao thức vận chuyển:** Toàn bộ lưu lượng (xác thực, gameplay, chat, spectator, bảng xếp hạng) chạy qua **TCP + TLS 1.2/1.3** với framing `4-byte big-endian length + UTF-8 JSON` (tối đa `16 KiB`/frame).
- **Ghép trận:** Hiện ghép theo hàng chờ **FIFO** cho hai tài khoản khác nhau cùng chế độ (chưa phân nhóm theo biên độ Elo).
- **Kiến trúc Gateway:** Thiết kế theo mô hình **single-active-Gateway** với hai worker cục bộ; các tình huống active-active nhiều Gateway, lưu lịch sử trận đấu/chat trên sảnh và đổi mật khẩu qua email thuộc phạm vi mở rộng.
- **Giới hạn ván đấu:** Cờ vua online tự xử hòa khi chạm trần kỹ thuật `1.024` nước đơn để đảm bảo kích thước snapshot luôn nằm gọn trong khung `16 KiB`.

---

## 4. Cấu trúc Repository

| Thư mục / File       | Vai trò chính                                                                                                                                                                                                                    |
| -------------------- | -------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| `Design/`            | Ứng dụng Client WinForms (`LoginForm`, `RegisterForm`, `DisplayNameChangeDialog`, `DashboardForm`, `ChessBoardForm`, `CaroBoardForm`, `GameClient`, `ThemeColors`).                                                                           |
| `Chess/`, `Caro/`    | Luật cờ vua (`Gera.Chess` wrapper + `StockfishClient`) và luật/engine Caro 15×15 tất định (`CaroEngine`).                                                                                                                        |
| `Network/`           | Hợp đồng gói tin (`Contracts.cs`, `GameProtocol.cs`), framing `GameWire`, `GatewayClient`, `GameSessions`, `OperationalLog`.                                                                                                     |
| `Auth/`              | `MySqlAuthService` (PBKDF2, Profile, Leaderboard, `IDisplayNameStore`), `PasswordHasher`, `AuthAdmissionService` (rate-limit/concurrency), `DisplayNameFilterService` (lọc trùng tên hiển thị khi đăng nhập).                    |
| `Server/`            | `GameServer` (TLS Gateway), `RoomManager`, `DurableMatches`, `GameWorkerPool`, `GameWorker`, `MatchRules`, `MySqlMatchStore`, `EloPolicy`, `DatabaseReadiness`.                                                                  |
| `ServerManager/`     | Công cụ quản trị WinForms cấu hình server, kiểm tra DB, theo dõi worker, `AuthMonitor`, xuất chứng chỉ LAN `.cer`.                                                                                                               |
| `onlinedb/`          | Script khởi tạo & migration MySQL: `game_auth.sql`, `online_matches.sql`, `elo_v1.sql`.                                                                                                                                          |
| `Tests/`             | Bộ kiểm thử đơn vị, tích hợp TLS/Worker/MySQL (`TransportTests`, `AuthTests`, `CaroTests`, `ChessTests`, `ServerManagerTests`), WinForms runtime smoke (`ClientRecoverySmoke`, `UiSmoke`) và contract test Python (`test_*.py`). |
| `docs/`              | Hướng dẫn chạy LAN, phát hành VPS, chính sách Elo, kế hoạch & bằng chứng kiểm thử các giai đoạn 2–4.                                                                                                                             |
| `.github/workflows/` | `ci.yml` (CI tự động trên PR/push vào `main`) và `build-release.yml` (đóng gói Windows Client + Linux Server Release).                                                                                                           |

---

## 5. Cài đặt và Chạy nhanh

### 5.1. Chuẩn bị MySQL

Chạy lần lượt 3 script SQL trên máy chủ MySQL 8+ (InnoDB):

1. [onlinedb/game_auth.sql](onlinedb/game_auth.sql) — tạo bảng `Users` và `UserGameStats`.
2. [onlinedb/online_matches.sql](onlinedb/online_matches.sql) — tạo bảng `OnlineMatches` lưu snapshot + fencing.
3. [onlinedb/elo_v1.sql](onlinedb/elo_v1.sql) — đảm bảo InnoDB, counters thắng/thua/hòa và đồng bộ stats.

Cấp quyền tối thiểu cho tài khoản DB ứng dụng (`SELECT, INSERT, UPDATE(display_name)` trên `Users`; `SELECT, INSERT, UPDATE` trên `UserGameStats` và `OnlineMatches`). Chi tiết từng bước xem tại:

- [Hướng dẫn cài đặt MySQL, xuất chứng chỉ và chạy 2 máy qua LAN](docs/HUONG_DAN_CHAY_LAN.md)
- [Hướng dẫn đóng gói client Windows và triển khai server Linux trên VPS](docs/PHAT_HANH_VPS.md)

### 5.2. Chạy Server & Client trên Windows (PowerShell)

```powershell
# 1. Biên dịch toàn bộ solution
dotnet build .\OnlineChessGame.slnx -c Release

# 2. Chạy ServerManager (hoặc dùng Server console cho VPS Linux)
dotnet run --project .\ServerManager\OnlineChessGame.ServerManager.csproj -c Release

# 3. Chạy Client WinForms
dotnet run --project .\Design\OnlineChessGame.csproj -c Release
```

---

## 6. Kiểm thử & CI/CD

```powershell
# Bộ kiểm thử .NET (Server, Auth, Chess, Caro, ServerManager, Transport)
dotnet test .\OnlineChessGame.slnx -c Release

# Kiểm thử runtime WinForms Client (reconnect, queue correlation, error isolation, leaderboard, GDI fonts)
dotnet run --project .\Tests\ClientRecoverySmoke\ClientRecoverySmoke.csproj -c Release

# Kiểm thử contract UI & entrypoint bằng Python
python -m unittest discover -s Tests -p "test_*.py" -v
```

- **Kiểm thử MySQL thực tế:** Cấp chuỗi kết nối tới instance MySQL loopback tạm qua `AUTH_TEST_MYSQL` và `MATCH_TEST_MYSQL` (hoặc chạy `./scripts/phase3/with-temporary-mysql.ps1` trên Windows / `./scripts/phase3/verify.ps1`).
- **CI tự động ([.github/workflows/ci.yml](.github/workflows/ci.yml)):** Tự chạy trên mọi `pull_request` và `push` vào `main` với 2 môi trường song song: `ubuntu-latest` (+ MySQL 8.4 service) và `windows-latest` (+ Stockfish + `ClientRecoverySmoke`).

---

## 7. Mục lục tài liệu dự án

- [Hướng dẫn chạy LAN & kịch bản kiểm thử A/B/C](docs/HUONG_DAN_CHAY_LAN.md)
- [Hướng dẫn phát hành Client & triển khai VPS Linux](docs/PHAT_HANH_VPS.md)
- [Chính sách Elo v1 & Quy trình nâng cấp Database](docs/ELO_POLICY_AND_VERIFICATION.md)
- [Tài liệu module Xác thực MySQL (`Auth`)](Auth/README.md)
- [Tài liệu tầng Truyền tải & Giao thức (`Network`)](Network/README.md)
- [Tài liệu giao diện WinForms (`Design`)](Design/README.md)
- [Kế hoạch & tổng hợp các giai đoạn phát triển](PLAN_UDP_WORKFLOW.md) · [Giai đoạn 2](docs/DANH_GIAI_DOAN_2.MD) · [Giai đoạn 3](docs/PLAN_GIAI_DOAN_3.md) · [Bằng chứng GĐ 3](docs/PHASE3_VERIFICATION.md) · [Giai đoạn 4](docs/PLAN_GIAI_DOAN_4.md)

---

## 8. Thành viên thực hiện (Nhóm 7 — NT106.R13)

| Họ và tên           | MSSV     |
| ------------------- | -------- |
| Lê Vũ Khánh Minh    | 25521016 |
| Ngô Trọng Nhân      | 25521283 |
| Tống Mai Xuân Thịnh | 25521782 |
