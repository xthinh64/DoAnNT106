# Kế hoạch giai đoạn 4 — Tối ưu hóa, gia cố độ tin cậy và hoàn thiện phát hành

> **Mốc đối chiếu:** `HEAD 8313017` trên `main` / `feat/server-chessgame` (sau PR #12 Elo settlement, PR #13 Leaderboard/Spectator/Elo 600, PR #14 Flip board/Reconnect notifications/Active rooms) + working tree hiện tại (`OperationalLog`).
> **Tài liệu liên quan:** [Mục tiêu bốn giai đoạn](../PLAN_UDP_WORKFLOW.md) · [Kế hoạch giai đoạn 3](PLAN_GIAI_DOAN_3.md) · [Bằng chứng giai đoạn 3](PHASE3_VERIFICATION.md) · [Đánh giá giai đoạn 2](DANH_GIAI_DOAN_2.MD)

---

## 1. Đối chiếu hiện trạng từ Giai đoạn 3

Trước khi triển khai tối ưu sau cùng, toàn bộ framework đã được rà soát chéo trên 4 trục (Server/Recovery, Client/UI/Protocol, Auth/Data/Ops, Test/Performance):

| Hạng mục từ Giai đoạn 3 | Thực trạng tại `8313017` | Ghi nhận kiểm chứng |
|---|---|---|
| Điều phối hai worker, startup recovery gate, SQL fencing | **Đã có trong mã nguồn**, nhưng bằng chứng TRX/benchmark ở [PHASE3_VERIFICATION.md](PHASE3_VERIFICATION.md#L56-L69) gắn hash cũ `e1bc53a` (trước PR #12/#13/#14). | Cần chạy lại toàn bộ gate trên commit chốt cuối của Giai đoạn 4. |
| Ngữ nghĩa đóng ứng dụng (`X`/Dispose) vs Rời ván chủ động | **Chưa sửa** (vẫn nằm trên giấy ở [PLAN_GIAI_DOAN_3.md](PLAN_GIAI_DOAN_3.md#L40-L68)). `CaroBoardForm` và `ChessBoardForm` vẫn gọi `LeaveOnlineGameAsync()` → gửi `LEAVE_ROOM` khi đóng form. | Xem [CaroBoardForm.cs](../Design/CaroBoardForm.cs#L57-L62), [ChessBoardForm.cs](../Design/ChessBoardForm.cs#L76-L81). |
| Cổng kiểm tra CI trước phát hành | [build-release.yml](../.github/workflows/build-release.yml#L3-L14) chỉ kích hoạt thủ công (`workflow_dispatch`), dẫn tới **2 test MySQL đang fail sẵn trên `main`** sau PR #13. | Xem [MySqlIntegrationTests.cs](../Tests/AuthTests/MySqlIntegrationTests.cs#L141), [MySqlMatchStoreTests.cs](../Tests/TransportTests/MySqlMatchStoreTests.cs#L29). |
| Phân tích số liệu Benchmark Giai đoạn 3 | Phân tích raw `samples.csv` cho thấy: **p95 gấp 8–10x p50 (`25–46ms` vs `2.5–5.5ms`)** là do trộn nước cold-JIT trên W2 sau failover vào bucket 11–33 mẫu; **`recovery_ms = 513ms`** là do chờ pha `PeriodicTimer(500ms)`, **không phải** do `history=60` nặng. | Xem [Phase3BenchmarkTests.cs](../Tests/TransportTests/Phase3BenchmarkTests.cs#L95-L163), [DurableMatches.cs](../Server/DurableMatches.cs#L369). |
| Nghiệm thu vật lý 2 máy LAN/Wi-Fi | **Chưa thực hiện.** | Cần chốt 1 biên bản thực nghiệm 2 máy WinForms + 1 máy Server/MySQL. |

---

## 2. Nguyên tắc khóa phạm vi Giai đoạn 4

Để tránh *over-engineering* và tối ưu sớm (*premature optimization*) ở giai đoạn cuối:
- **Tập trung xử lý triệt để** các lỗi đúng đắn (correctness), race condition, lệch dữ liệu/giao thức, điểm nghẽn khóa thực sự và làm mới bằng chứng kiểm thử/CI.
- **Không đưa vào phạm vi Giai đoạn 4 (chuyển Backlog):**
  - Cache bàn cờ `ChessGameState` trên Worker hoặc tối ưu framing 1-write `GameWire` (chỉ mở lại nếu benchmark CHESS 60+ nước chứng minh CPU/framing là nút thắt).
  - Per-IP rate-limit và account lockout (dễ chặn nhầm môi trường LAN/NAT dùng chung IP; `AuthAdmissionService` đã có concurrency cap và token bucket).
  - Rolling file log, periodic DB health probe trên `ServerManagerForm`, migration thêm index `UserGameStats`, `RevokeSession` API, active-active multi-Gateway, hay P2P UDP xuyên NAT.

---

## 3. Kế hoạch thực thi theo mức ưu tiên

### 3.1. Nhóm P0 — Bắt buộc sửa trước khi chốt phát hành

| STT | Hạng mục | Phạm vi mã nguồn | Điều kiện nghiệm thu (Acceptance Criteria) |
|---|---|---|---|
| **4.1** | **Đồng bộ Elo khởi điểm `600`, sửa `AuthMonitor` và hardening `GET_LEADERBOARD`** | [EloPolicy.cs](../Server/EloPolicy.cs), [MatchStore.cs](../Server/MatchStore.cs#L78-L81), [DatabaseReadiness.cs](../Server/DatabaseReadiness.cs#L48-L49), [AuthMonitor.cs](../ServerManager/AuthMonitor.cs#L6), [GameServer.cs](../Server/GameServer.cs#L392-L404), [MySqlAuthService.cs](../Auth/MySqlAuthService.cs#L22), đồng bộ các test: [MySqlIntegrationTests.cs](../Tests/AuthTests/MySqlIntegrationTests.cs#L37), [MySqlMatchStoreTests.cs](../Tests/TransportTests/MySqlMatchStoreTests.cs#L29), [DatabaseReadinessTests.cs](../Tests/TransportTests/DatabaseReadinessTests.cs#L35), [MatchRecoveryTests.cs](../Tests/TransportTests/MatchRecoveryTests.cs#L579). | - Dùng hằng số dùng chung `EloPolicy.DefaultRating = 600` thay toàn bộ số `1200` còn sót trong `MatchStore` và `DatabaseReadiness`. User mới chưa có dòng `UserGameStats` chốt trận đầu tính từ `600` (`616`/`584`).<br>- `AuthMonitor` cài đặt và forward `ILeaderboardReader`; chạy qua `ServerManager` trả đúng Top 5.<br>- Whitelist `GameMode` (`CHESS`/`CARO`/`ALL`) và bọc `try/catch` lỗi DB trên `GET_LEADERBOARD` để trả `PacketType.ERROR` thay vì làm ngắt kết nối TCP của client. |
| **4.2** | **Chốt ngữ nghĩa đóng app (`X`/Dispose), Discovery tương thích ngược và loại bỏ race `_pendingResumeProbeRoomId`** | [CaroBoardForm.cs](../Design/CaroBoardForm.cs#L57-L62), [ChessBoardForm.cs](../Design/ChessBoardForm.cs#L76-L81), [GameClient.cs](../Design/GameClient.cs#L144-L154), [DashboardForm.cs](../Design/DashboardForm.cs#L312-L345), [GatewayProtocol.cs](../Network/GatewayProtocol.cs#L40), [DurableMatches.cs](../Server/DurableMatches.cs#L191-L285). | - Đóng `X`/Dispose chỉ detach sự kiện và đóng transport (`Disconnect()`), **không gửi `LEAVE_ROOM`**. Chỉ nút **Rời phòng** đã xác nhận mới gửi `LEAVE_ROOM`.<br>- Tách nhánh `LeaveAsync` không gọi `DisconnectAsync` và không phát gói/chat `RECOVERING` giả.<br>- Kiểm tra `LeaveRequested \|\| monotonicElapsed >= window` dưới `pending.Gate` **trước** khi phát `MATCH_FOUND\|RESUME` (dùng `Stopwatch.GetTimestamp()` cho episode trong tiến trình).<br>- Gắn `PendingMatchInfo?` vào `AUTHENTICATED` + cờ optional `DeferResume` (mặc định `false` để giữ xanh 100% `MatchRecoveryTests`); xóa hoàn toàn hack `_pendingResumeProbeRoomId` ở `GameClient`; `DashboardForm` sau restart hiển thị banner **"Có ván … đang chờ — Vào lại"** với đếm ngược từ deadline server. |
| **4.3** | **Cô lập `BroadcastToSpectatorsAsync` khỏi `MatchGate`/`pending.Gate` và đồng bộ trạng thái khán giả** | [RoomManager.cs](../Server/RoomManager.cs#L169-L175), [DurableMatches.cs](../Server/DurableMatches.cs#L541-L542), [GameServer.cs](../Server/GameServer.cs#L418-L451). | - Gửi gói tin tới khán giả chạy song song/bất đồng bộ **ngoài** `room.MatchGate` và `pending.Gate`, kèm giới hạn số khán giả tối đa mỗi phòng.<br>- Mô phỏng 10 khán giả treo TCP không làm tăng độ trễ `MOVE→STATE` của 2 đấu thủ quá 50ms.<br>- Khán giả vào phòng đang `Recovering` nhận đúng trạng thái đóng băng đồng hồ.<br>- Chế độ non-durable khi phòng đóng vẫn broadcast `OPPONENT_LEFT` cho khán giả. |
| **4.4** | **Dọn sạch repo hygiene và bật CI tự động cho PR/Push** | [.gitignore](../.gitignore), `Design/bin/`, `Design/obj/`, thêm `.github/workflows/ci.yml`. | - `git rm -r --cached Design/bin Design/obj` và bổ sung `artifacts/`, `.vscode/` vào `.gitignore` (`git ls-files` còn 0 file `bin/`/`obj/`).<br>- Workflow `ci.yml` tự chạy trên `pull_request` và `push` vào `main`: build toàn bộ [OnlineChessGame.slnx](../OnlineChessGame.slnx) (bao gồm `ServerManager`) và chạy đủ `TransportTests` (có MySQL), `AuthTests`, `ServerManagerTests`, `ChessTests`, `CaroTests`. |

---

### 3.2. Nhóm P1 — Tối ưu hiệu năng thực chất, ổn định UI/Protocol và làm mới bằng chứng

| STT | Hạng mục | Phạm vi mã nguồn | Điều kiện nghiệm thu (Acceptance Criteria) |
|---|---|---|---|
| **4.5** | **Tối ưu đường nóng Server và sửa race `FIND_MATCH`** | [DurableMatches.cs](../Server/DurableMatches.cs#L34), [DurableMatches.cs](../Server/DurableMatches.cs#L422), [GameServer.cs](../Server/GameServer.cs#L33), [GameServer.cs](../Server/GameServer.cs#L246-L275), [RoomManager.cs](../Server/RoomManager.cs#L283-L297). | - Bỏ `store.ReadAsync` thừa sau `UpdateAsync` khi `candidate.Result is null` (giảm 50% DB round-trip trên mọi nước đi thường).<br>- Đổi `resumeGate` toàn cục sang per-user lock để tránh head-of-line blocking khi một tài khoản đang resume.<br>- Giới hạn/phân trang `GetActiveRoomInfos()` (vd tối đa 50 phòng) để không bao giờ vượt `MaxFrame = 16 KiB`.<br>- Nếu Player1 ngắt kết nối trong lúc `OpenRoomAsync`, thông báo rõ hoặc đưa Player2 về hàng chờ thay vì để treo màn hình tìm trận.<br>- Giới hạn kích thước / dọn `_terminalEvents` và gỡ phòng terminal khỏi `_rooms` sạch sẽ. |
| **4.6** | **Sửa lỗi UX và gia cố Transport phía Client WinForms** | [GameClient.cs](../Design/GameClient.cs#L201-L207), [GameClient.cs](../Design/GameClient.cs#L411-L437), [DashboardForm.cs](../Design/DashboardForm.cs#L451-L526), [CaroBoardForm.cs](../Design/CaroBoardForm.cs#L778), [ChessBoardForm.cs](../Design/ChessBoardForm.cs#L769-L777). | - Nhận `PacketType.ERROR` khi đang ở trong phòng chỉ hiển thị/log lỗi, không thoát `ListenLoopAsync` đóng socket.<br>- `dgvActiveRooms` giữ đúng `CurrentCell` qua mỗi chu kỳ refresh 4 giây; bấm xem chính phòng của mình kích hoạt vào lại thay vì treo trạng thái.<br>- `OnlineSurrenderReceived` hiển thị đúng tên `sender`; `ChessBoardForm.BtnLeave_Click` chống double-click.<br>- Bổ sung timeout cho `GameClient.SendAsync` và TCP KeepAlive để phát hiện silent drop kịp trong cửa sổ 90 giây. |
| **4.7** | **Làm mới bộ kiểm thử hồi quy, Benchmark chuẩn và Nghiệm thu 2 máy LAN** | [Phase3BenchmarkTests.cs](../Tests/TransportTests/Phase3BenchmarkTests.cs), `Tests/TransportTests/`, `docs/PHASE4_VERIFICATION.md`. | - Bổ sung test hồi quy cho: Leaderboard qua `AuthMonitor`, Spectator + Recovery, `X`/Dispose vs Explicit Leave, clock jump cơ bản, race `_pendingResumeProbeRoomId`.<br>- Sửa benchmark tách riêng `steady_move_ms` và `post_failover_move_ms`, tăng số mẫu (≥50 mẫu/kịch bản) và bổ sung kịch bản **CHESS history 60**.<br>- Chạy lại toàn bộ gate trên commit chốt cuối + ít nhất 1 lần chạy [build-release.yml](../.github/workflows/build-release.yml) xanh trên GitHub Actions + 1 biên bản nghiệm thu thực tế trên 2 máy LAN thật (Chess/Caro, đóng `X` & mất Wi-Fi reconnect, Spectator, Leaderboard). |

---

### 3.3. Nhóm P2 — Dọn dẹp và hoàn thiện tùy chọn (Không chặn phát hành)

- Xóa dead code merge thừa tại [RoomManager.cs](../Server/RoomManager.cs#L247-L255) và dead code `GatewayMessageTypes` / `MatchResumePayload` tại [GatewayProtocol.cs](../Network/GatewayProtocol.cs#L9-L38).
- Ghi đầy đủ `cause_code` (`explicit_leave`, `reconnect_expired`, `surrender`, `clock_timeout`, `startup_unstarted`), `result`, `generation`, `revision` vào `LogTerminal` và DB `Reason` (thay chuỗi gộp `"Reconnect expired or player left."`).
- Gắn UI Bảng xếp hạng Top 5 lên `DashboardForm` (tận dụng `RequestLeaderboardAsync` / `OnLeaderboardReceived` đã có sẵn) và dọn GDI handle leak (`StringFormat`, `Font`, `Region`) trên các Form WinForms.
- Cập nhật đồng bộ các tài liệu đã lệch: [ELO_POLICY_AND_VERIFICATION.md](ELO_POLICY_AND_VERIFICATION.md), [Auth/README.md](../Auth/README.md), [PHAT_HANH_VPS.md](PHAT_HANH_VPS.md).
- *(Chỉ thực hiện nếu giảng viên môn NT106 yêu cầu bắt buộc có thành phần UDP)*: Bổ sung UDP RTT probe tối giản client–Gateway và đính kèm kết quả đo vào biên bản nghiệm thu.

---

## 4. Tiêu chí đóng Giai đoạn 4

Giai đoạn 4 chỉ được coi là hoàn tất khi đủ 4 điều kiện:
1. Toàn bộ hạng mục **P0 (4.1–4.4)** và **P1 (4.5–4.7)** đã được merge vào `main`.
2. CI `ci.yml` và `build-release.yml` chạy xanh **0 failed, 0 unexpected skipped** trên commit phát hành cuối cùng, với artifact đối chiếu gắn đúng full commit hash mới (thay thế mốc `e1bc53a`).
3. Báo cáo benchmark mới tách rõ steady-state vs cold-start failover, có đủ cả **CARO** và **CHESS** (history 60), xác nhận giảm round-trip DB và không nghẽn spectator.
4. Có biên bản nghiệm thu 2 máy LAN thật lưu kèm build hash, log và trạng thái DB đã che thông tin nhạy cảm.
