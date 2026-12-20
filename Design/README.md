# Giao diện Client WinForms (`Design/`) — OnlineChessGame (NT106)

Ứng dụng desktop Windows Forms (`.NET 8.0-windows`, C# 12) đóng vai trò Client cho hệ thống **Cờ Vua (8×8)** & **Cờ Caro (15×15)** trực tuyến.

---

## 1. Điểm nổi bật về Giao diện & Kỹ thuật UI

- **Phong cách Flat Modern & 2 Theme động chuẩn tương phản (WCAG AA/AAA):** Chuyển đổi 1 chạm giữa **Giao diện sáng** (`Light` — nền `#F3F6FB`, điểm nhấn Xanh dương & Ngọc lam trầm) và **Giao diện tối** (`DarkGreen` — nền Deep Slate `#0E1624`, điểm nhấn Ngọc lục bảo & Vàng ấm) trên mọi màn hình qua [ThemeColors.cs](ThemeColors.cs). Các thẻ có viền bo góc chống răng cưa (`PaintCardBorder`), ô nhập có vòng focus rõ (`PaintInputFrame`), nút bấm có phân cấp CTA/hover/disabled rõ ràng (`StyleButton`) và đồng hồ trận đấu dùng font tabular `Consolas` (`FontTimer`).
- **Tương thích Visual Studio Designer:** Tách bạch logic (`*Form.cs`) và giao diện (`*Form.Designer.cs`), có constructor không tham số chuẩn WinForms.
- **Đồ họa GDI+ tối ưu & sạch tài nguyên:** Bàn cờ vẽ bằng `DoubleBufferedPanel` chống nháy (`AntiAlias`, `ClearTypeGridFit`); sử dụng `static readonly Font` dùng chung trong `ThemeColors`, `using` cho toàn bộ `Pen`/`Brush`/`GraphicsPath`/`StringFormat`, và `UIHelper.ApplyRoundedRegion` tự động hủy `Region` cũ và `Region` cuối cùng khi `Control.Disposed`.
- **Tách biệt hoàn toàn khỏi Database:** Client chỉ giao tiếp với **TLS Gateway (`:8888`)** qua [GameClient.cs](GameClient.cs) và [AuthConnection.cs](AuthConnection.cs); không chứa mật khẩu hay driver MySQL.

---

## 2. Cấu trúc thư mục `Design/`

| File | Vai trò |
| --- | --- |
| `Program.cs` | Điểm khởi chạy và `ChessApplicationContext` quản lý chuyển đổi Form không thoát app sớm. |
| `ThemeColors.cs` | Bảng màu 2 Theme tương phản cao, tập `Font` dùng chung (`FontTimer` tabular), `UIHelper` (`ApplyRoundedRegion`, `PaintCardBorder`, `PaintInputFrame`, `StyleButton`) và `DoubleBufferedPanel`. |
| `AuthConnection.cs` | Đọc cấu hình `client-config.json` / `CHESS_AUTH_ENDPOINT`, nạp chứng chỉ CA/LAN tin cậy, giữ `SessionToken` & `PlayerProfile` trong RAM. |
| `GameClient.cs` | Client TCP/TLS bất đồng bộ (Gateway v3): kết nối bằng vé 1 lần, `ListenLoopAsync`, tự kết nối lại tối đa 90s, TCP KeepAlive (`15s/5s/3`), `SendTimeout` 5s, phân phối sự kiện gameplay/spectator/leaderboard. |
| `LoginForm.*` | Đăng nhập qua TLS, cấu hình endpoint thu gọn, **không lưu mật khẩu** ra đĩa; khi nhận `display_name_duplicate` mở `DisplayNameChangeDialog` yêu cầu đổi tên hiển thị mới. |
| `DisplayNameChangeDialog.cs` | Hộp thoại đổi tên hiển thị khi đăng nhập phát hiện tên bị trùng: kiểm tra nhanh tại chỗ, giữ lại nội dung khi trùng tên mới (`display_name_taken`), gửi `signin` kèm `DisplayName` mới qua TLS. |
| `RegisterForm.*` | Đăng ký tài khoản (username 1–50 ký tự, display name tùy chọn, mật khẩu 8–128 ký tự). |
| `DashboardForm.*` | Sảnh chính: chọn Solo/Online (Chess & Caro), hàng chờ có `QueueAttemptId`, bảng **Phòng đang đấu** (làm mới 4s, giữ `CurrentCell`, xem trực tiếp hoặc vào lại phòng của mình) và bảng **Top 5 Elo** (3 bộ lọc `Cờ vua`/`Caro`/`Tất cả`). |
| `ChessBoardForm.*` | Bàn cờ Vua 8×8: hỗ trợ **lật bàn cờ** cho quân Đen, kéo/click nước hợp lệ, phong cấp (`PromotionDialog`), Solo Stockfish 19 + C# fallback (`ChessDifficultyDialog`), chế độ Spectator, chat và hiển thị trạng thái phục hồi/đóng băng đồng hồ. |
| `CaroBoardForm.*` | Bàn cờ Caro 15×15: lưới + 5 điểm Hoshi, hỗ trợ chuột & bàn phím, Solo `CaroEngine` tất định, chế độ Online/Spectator, chat và trạng thái phục hồi. |

---

## 3. Luồng tương tác mạng phía Client

1. **Đăng nhập (`LoginForm`)**: Gửi `AuthRequest("signin", ...)` qua TLS tới Gateway. Nếu tên hiển thị bị trùng với người chơi khác (`display_name_duplicate`), hộp thoại `DisplayNameChangeDialog` yêu cầu nhập tên hiển thị mới không trùng và gửi lại `AuthRequest("signin", ..., newDisplayName)` để cập nhật DB; khi hợp lệ mới nhận `SessionToken` và `PlayerProfile` (Elo khởi điểm `600` cho cả `CHESS` và `CARO`).
2. **Vào sảnh (`DashboardForm`)**: Tự động mở kết nối game bằng vé dùng 1 lần (`RequestTicketAsync`), tải danh sách **Phòng đang đấu** (`GET_ACTIVE_ROOMS`) và **Top 5 Elo** (`GET_LEADERBOARD`). Nếu tài khoản đang có ván dở chưa quá 90s, server tự trả `MATCH_FOUND|RESUME` để mở lại bàn cờ.
3. **Trong ván (`ChessBoardForm` / `CaroBoardForm`)**: Mọi nước đi gửi kèm `ExpectedRevision`; bàn cờ chỉ cập nhật chính thức từ gói `STATE` đã được server xác nhận & lưu MySQL. Khi nhận `RECOVERING` hoặc mất mạng, đồng hồ tạm đóng băng và giao diện hiển thị nút **Kết nối lại** trong cửa sổ 90 giây. Gói `ERROR` trong trận hiển thị trực tiếp lên khung chat hệ thống mà không đóng socket.

---

## 4. Yêu cầu & Chạy thử

- **Hệ điều hành:** Windows 10 / 11 (64-bit), `.NET 8.0 SDK` (hoặc chạy trực tiếp bản publish self-contained `OnlineChessGame.exe`).
- **Biên dịch & Smoke test WinForms:**
  ```powershell
  dotnet build .\Design\OnlineChessGame.csproj -c Release
  dotnet run --project .\Tests\ClientRecoverySmoke\ClientRecoverySmoke.csproj -c Release
  ```
