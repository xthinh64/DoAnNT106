# Kế Hoạch & Hướng Dẫn Deploy Lên Internet (VPS Giá Rẻ & Self-Host Trên Máy Cá Nhân)

> **Áp dụng cho:** Đồ án NT106.R13 — Cờ Vua & Cờ Caro Trực Tuyến (`DoAnNT106`, `.NET 8` Gateway v3)  
> **Tài liệu liên quan:** [PHAT_HANH_VPS.md](./PHAT_HANH_VPS.md) · [HUONG_DAN_CHAY_LAN.md](./HUONG_DAN_CHAY_LAN.md) · [server.env.example](./server.env.example) · [.github/workflows/build-release.yml](../.github/workflows/build-release.yml)

---

## 1. Yêu Cầu Kỹ Thuật Của Kiến Trúc `DoAnNT106` Khi Đưa Lên Internet

Trước khi chọn VPS hoặc tự host trên máy cá nhân, cần nắm đúng 4 ràng buộc kỹ thuật của mã nguồn hiện tại:

1. **Giao thức Raw TCP + TLS 1.2/1.3 trên duy nhất 1 cổng (`8888`):**
   - Toàn bộ xác thực, ghép trận, gameplay, chat, spectator và bảng xếp hạng đi qua 1 cổng TCP/TLS (`4-byte big-endian length + UTF-8 JSON ≤ 16 KiB`).
   - **Không phải HTTP/WebSocket**, nên các dịch vụ proxy HTTP như **Cloudflare Tunnel miễn phí không chạy trực tiếp được cho người chơi thông thường** (vì client phải cài thêm `cloudflared access tcp`).
2. **Biên giới mạng nghiêm ngặt:**
   - **Chỉ mở cổng TCP `8888`** (và `22` SSH, `80` tạm cho Certbot) ra Internet.
   - **Tuyệt đối không mở** 2 Game Worker (`127.0.0.1:9001`, `127.0.0.1:9002`) và **MySQL (`127.0.0.1:3306`)** ra Internet.
3. **Xác thực chứng chỉ TLS ở Client ([`Design/AuthConnection.cs`](../Design/AuthConnection.cs)):**
   - Client đọc `client-config.json` cạnh `OnlineChessGame.exe`:
     - **Có tên miền + Let's Encrypt CA công cộng:** chỉ cần `"endpoint": "chess.yourdomain.com:8888"` (bỏ `trustedRootCertificate` → Windows tự tin cậy CA gốc Let's Encrypt).
     - **Chứng chỉ tự ký (IP/DuckDNS/Tunnel):** bắt buộc tạo PFX có **SAN khớp đúng tên miền hoặc IP** (không kèm `:port`) rồi phân phối file `.cer` công khai kèm `"trustedRootCertificate": "chess-public.cer"`.
4. **Cấu hình phần cứng tối thiểu cho Server (`linux-x64` self-contained + MySQL 8+):**
   - Tối thiểu demo nhỏ: **1 vCPU / 1 GB RAM + 2 GB Swap / 20 GB SSD**.
   - Khuyến nghị chạy ổn định: **2 vCPU / 2 GB RAM / 25–40 GB SSD**.

---

## 2. So Sánh Nguồn VPS Tốt, Rẻ (Và Miễn Phí Cho Sinh Viên)

### 2.1. Phương án miễn phí (`0đ`)
| Nhà cung cấp | Gói & Tài nguyên | Region tối ưu cho VN | Ghi chú triển khai |
|---|---|---|---|
| **Microsoft Azure for Students** *(GitHub Student Pack / email `.edu.vn`)* | **$100 credit** + 12 tháng free tier, **không cần thẻ Visa** | **Southeast Asia (Singapore)** (ping ~35–50ms) | **Khuyên dùng nhất cho sinh viên.** Tạo VM Ubuntu 24.04 x64 (`B1s` / `B2s`), chạy thoải mái nhiều tháng. *(Lưu ý: DigitalOcean đã ngừng gói trong GitHub Student Pack từ 07/2026.)* |
| **Oracle Cloud Always Free** | ARM **4 OCPU / 24 GB RAM** hoặc AMD 1 GB RAM | **Singapore** (ping ~35–50ms) | Miễn phí vĩnh viễn nhưng cần thẻ Visa/Mastercard xác minh. Nếu chọn VM ARM cần tự publish server với `-r linux-arm64` (CI mặc định build `linux-x64`). |

### 2.2. VPS Việt Nam giá rẻ (Ping 5–15ms, thanh toán QR ngân hàng/Momo, không cần Visa)
| Nhà cung cấp | Mức giá tham khảo | Điểm mạnh |
|---|---|---|
| **CloudFly (`cloudfly.vn`)** | **~121–137đ/giờ** (~90k–160k VNĐ/tháng cho 1–2 GB RAM) | Tính tiền theo giờ: chỉ bật lúc demo/bảo vệ đồ án tốn vài nghìn đồng; datacenter HN/ĐN/HCM. |
| **VietVPS (`vietvps.vn`)** | Từ **~79k VNĐ/tháng** (1C-1G); chọn gói 2 GB RAM cho MySQL 8 | Giá rẻ nhất tại VN, quản trị cấu hình linh hoạt. |
| **Vietnix (`vietnix.vn`)** | Từ **~119k–184k VNĐ/tháng** | Ổn định, hỗ trợ tốt chống DDoS cho cổng TCP game. |

### 2.3. VPS Quốc tế tại Singapore (Ping 30–50ms, tính theo giờ, rất ổn định)
| Nhà cung cấp | Mức giá tham khảo | Ghi chú |
|---|---|---|
| **Vultr / DigitalOcean (Singapore)** | **$5–$6/tháng** (1 GB RAM) · **$10–$12/tháng** (2 GB RAM) | Routing về VN rất mượt, tính theo giờ, tạo/xóa nhanh. |
| **GreenCloud VPS (Singapore)** | Promo NVMe/Ryzen **~$3.5–$6/tháng** (~$30–$42/năm) | Giá/hiệu năng cao ở APAC, canh đợt sale rẻ. |

> *Không khuyến nghị:* RackNerd gói $15–20/năm (chủ yếu đặt tại Mỹ → ping từ VN 180–250ms) và Hetzner Singapore (giá khu vực APAC hiện cao ~€15.99/tháng).

---

## 3. Phương Án 1: Self-Host Trên Chính 1 Máy Tính Cá Nhân (`0đ`, Không Thuê VPS)

Chọn 1 trong 3 cách dưới đây tùy hạ tầng mạng của máy bạn:

### Cách 1A — Router Port Forwarding + DDNS Miễn Phí (DuckDNS) *(Khuyên dùng nếu có IPv4 Public)*
1. **Kiểm tra CGNAT:**
   - Mở trang quản trị router (`192.168.1.1`) xem **WAN IPv4**.
   - Chạy `curl ifconfig.me` trong PowerShell/Terminal.
   - Nếu **2 IP trùng nhau** → mạng có IPv4 public thật, tiếp tục bước 2. Nếu **khác nhau** (WAN dạng `100.64.x.x` / `10.x.x.x`) → đang bị nhà mạng CGNAT (có thể gọi tổng đài VNPT/Viettel/FPT xin mở IP public, hoặc dùng **Cách 1B**).
2. **Tạo tên miền DDNS miễn phí:** Đăng ký `mychess.duckdns.org` tại `duckdns.org` và cài DuckDNS updater trên máy server để tự đồng bộ IP.
3. **Cấu hình Router & Firewall Windows:**
   - Gán **IP LAN tĩnh** cho máy server (ví dụ `192.168.1.10`).
   - Trên Router → **NAT / Port Forwarding**: chuyển tiếp **duy nhất TCP `8888` → `192.168.1.10:8888`**.
   - Mở **PowerShell (Administrator)** trên máy server để cho phép kết nối Internet vào cổng `8888`:
     ```powershell
     New-NetFirewallRule -DisplayName 'OnlineChess Gateway TCP 8888 Public' `
       -Direction Inbound -Action Allow -Protocol TCP -LocalPort 8888
     ```
4. **Tạo chứng chỉ & khởi chạy bằng `ServerManager`:**
   - Khởi chạy MySQL và `ServerManager` theo [HUONG_DAN_CHAY_LAN.md](./HUONG_DAN_CHAY_LAN.md#3-máy-a-chạy-servermanager-và-xuất-chứng-chỉ-lan).
   - Đặt `IP gateway = 0.0.0.0`, đặt **`Tên/IP chứng chỉ = mychess.duckdns.org`**.
   - Bấm **Tạo PFX mới…** → **Kiểm tra MySQL** → **Khởi động** → **Xuất `.cer` LAN…** (ví dụ `chess-public.cer`).
5. **Đóng gói Client gửi người chơi:**
   - Publish Windows Client:
     ```powershell
     dotnet publish .\Design\OnlineChessGame.csproj -c Release -r win-x64 --self-contained true -o .\publish\Client-Internet
     ```
   - Đặt `chess-public.cer` và `client-config.json` cạnh `OnlineChessGame.exe`:
     ```json
     {
       "endpoint": "mychess.duckdns.org:8888",
       "trustedRootCertificate": "chess-public.cer"
     }
     ```
   - Nén thư mục `publish\Client-Internet` gửi cho người chơi.

### Cách 1B — Raw TCP Tunnel Xuyên CGNAT (`ngrok` / `Pinggy`) *(Không cần đụng Router, xong trong 2 phút)*
Dùng khi ở KTX / trọ / mạng nhà bị CGNAT:
1. Chạy MySQL và Gateway trên máy bạn lắng nghe `0.0.0.0:8888`.
2. Mở đường hầm **Raw TCP** (truyền nguyên vẹn luồng TLS của Gateway):
   - **Dùng `ngrok`:**
     ```bash
     ngrok tcp 8888 --region ap
     ```
     Nhận địa chỉ dạng `0.tcp.ap.ngrok.io:15432`.
   - **Hoặc dùng `Pinggy` (không cần cài app, dùng sẵn SSH):**
     ```bash
     ssh -p 443 -R0:127.0.0.1:8888 tcp@ap.a.pinggy.io
     ```
     Nhận địa chỉ dạng `abcde.a.free.pinggy.link:38412`.
3. **Đồng bộ SAN chứng chỉ TLS:**
   - Lấy riêng phần **hostname** (ví dụ `0.tcp.ap.ngrok.io`, **không kèm `:port`**), nhập vào **`Tên/IP chứng chỉ`** trong `ServerManager` (hoặc `CHESS_CERT_HOSTS`) → tạo PFX → khởi động lại Gateway → xuất file `.cer`.
   - Sửa `client-config.json` cạnh `OnlineChessGame.exe`:
     ```json
     {
       "endpoint": "0.tcp.ap.ngrok.io:15432",
       "trustedRootCertificate": "chess-tunnel.cer"
     }
     ```
> *Hạn chế:* Bản free của ngrok/Pinggy đổi port/hostname sau mỗi lần khởi động lại tunnel, thích hợp cho demo nhanh; để phát hành ổn định 24/7 nên dùng **Phương án 2 (VPS)**.

### Cách 1C — Demo Nhóm / Chấm Đồ Án Nội Bộ Bằng Tailscale (`0đ`, Xuyên Mọi CGNAT)
1. Cài **Tailscale** trên máy server và các máy client (chung tailnet hoặc chia sẻ node).
2. Lấy IP Tailscale cố định (`100.x.y.z`) của máy server, điền vào **`Tên/IP chứng chỉ`** → tạo PFX → xuất `.cer`.
3. Đặt `"endpoint": "100.x.y.z:8888"` và `"trustedRootCertificate": "chess-tailscale.cer"` trong `client-config.json`.

---

## 4. Phương Án 2: Deploy Production Lên VPS Linux Ubuntu 24.04 & Phát Hành GitHub Release

Đây là quy trình chuẩn để phát hành công khai cho người chơi tải về chạy trực tiếp mà **không cần cấu hình tay hay cài file `.cer`**.

### Bước 1: Chuẩn bị VPS, Swap & Firewall
SSH vào VPS Ubuntu 24.04 x64:
```bash
# 1. Cài đặt gói hệ thống
sudo apt update && sudo apt upgrade -y
sudo apt install -y mysql-server ufw certbot openssl curl tar

# 2. Tạo Swap 2 GB (khuyến nghị bắt buộc nếu VPS chỉ có 1 GB RAM)
sudo fallocate -l 2G /swapfile && sudo chmod 600 /swapfile
sudo mkswap /swapfile && sudo swapon /swapfile
echo '/swapfile none swap sw 0 0' | sudo tee -a /etc/fstab

# 3. Bật tường lửa UFW (CHỈ mở 22 SSH, 80 Certbot, 8888 Gateway)
sudo ufw allow 22/tcp
sudo ufw allow 80/tcp
sudo ufw allow 8888/tcp
sudo ufw --force enable
```
*(Nếu dùng Azure / Vultr / DigitalOcean / AWS, nhớ mở thêm Inbound TCP `8888` và `80` trên Cloud Firewall / Network Security Group.)*

### Bước 2: Khởi tạo MySQL 8+ & Tài Khoản Quyền Tối Thiểu
Chép thư mục `onlinedb/` từ repo lên VPS (`/tmp/onlinedb/`), sau đó chạy đúng thứ tự 3 script schema & migration:
```bash
sudo mysql < /tmp/onlinedb/game_auth.sql
sudo mysql < /tmp/onlinedb/online_matches.sql
sudo mysql < /tmp/onlinedb/elo_v1.sql

sudo mysql -e "
CREATE USER IF NOT EXISTS 'chess_auth'@'127.0.0.1' IDENTIFIED BY 'THAY_BANG_MAT_KHAU_DB_MANH';
GRANT SELECT, INSERT ON onlinechessdb.Users TO 'chess_auth'@'127.0.0.1';
GRANT SELECT, INSERT, UPDATE ON onlinechessdb.UserGameStats TO 'chess_auth'@'127.0.0.1';
GRANT SELECT, INSERT, UPDATE ON onlinechessdb.OnlineMatches TO 'chess_auth'@'127.0.0.1';
FLUSH PRIVILEGES;
"
```

### Bước 3: Trỏ Tên Miền & Cấp Chứng Chỉ TLS Let's Encrypt (`.pfx`)
1. Tạo bản ghi DNS **A Record**: `chess.yourdomain.com` → `<IP_PUBLIC_VPS>` *(dùng tên miền riêng, DuckDNS, hoặc tên miền miễn phí từ GitHub Student Pack)*.
2. Cấp chứng chỉ CA công cộng miễn phí và đóng gói `.pfx`:
   ```bash
   sudo mkdir -p /opt/onlinechess/certs

   sudo certbot certonly --standalone -d chess.yourdomain.com \
     --agree-tos -m your-email@example.com --non-interactive

   sudo openssl pkcs12 -export \
     -out /opt/onlinechess/certs/auth.pfx \
     -inkey /etc/letsencrypt/live/chess.yourdomain.com/privkey.pem \
     -in /etc/letsencrypt/live/chess.yourdomain.com/fullchain.pem \
     -passout pass:THAY_BANG_MAT_KHAU_PFX_MANH

   sudo chmod 600 /opt/onlinechess/certs/auth.pfx
   ```
3. **Tự động gia hạn & cập nhật `.pfx` mỗi 60 ngày:**
   ```bash
   cat <<'EOF' | sudo tee /etc/letsencrypt/renewal-hooks/deploy/onlinechess-pfx.sh
   #!/usr/bin/env bash
   set -euo pipefail
   openssl pkcs12 -export \
     -out /opt/onlinechess/certs/auth.pfx \
     -inkey /etc/letsencrypt/live/chess.yourdomain.com/privkey.pem \
     -in /etc/letsencrypt/live/chess.yourdomain.com/fullchain.pem \
     -passout pass:THAY_BANG_MAT_KHAU_PFX_MANH
   chmod 600 /opt/onlinechess/certs/auth.pfx
   systemctl restart onlinechess
   EOF
   sudo chmod 700 /etc/letsencrypt/renewal-hooks/deploy/onlinechess-pfx.sh
   ```
> *Trường hợp VPS không có tên miền (chỉ có IP public):* Bỏ qua Certbot, thêm `CHESS_CERT_HOSTS=<IP_PUBLIC_VPS>` vào `/opt/onlinechess/.env` ở Bước 4, chạy 1 lần `/opt/onlinechess/OnlineChessGame.Server --create-cert`, trích xuất chứng chỉ công khai `.cer` (`openssl pkcs12 -in auth.pfx -clcerts -nokeys -out chess-public.cer`) và phân phối kèm `client-config.json`.

### Bước 4: Cài Đặt Server Linux & Cấu Hình `systemd` Chạy Nền 24/7
1. **Build và tải gói Server Linux lên VPS** (hoặc tải `OnlineChessGame-Server-Linux-x64.tar.gz` từ GitHub Release ở Bước 5 rồi giải nén vào `/opt/onlinechess`):
   ```powershell
   # Trên máy dev
   dotnet publish Server/OnlineChessGame.Server.csproj -c Release -r linux-x64 --self-contained true -o release/server
   scp -r release/server/* root@<IP_PUBLIC_VPS>:/opt/onlinechess/
   ```
2. **Tạo `/opt/onlinechess/.env`** (theo mẫu [docs/server.env.example](./server.env.example)):
   ```bash
   cat <<'EOF' | sudo tee /opt/onlinechess/.env
   CHESS_BIND_ADDRESS=0.0.0.0
   CHESS_WORKER_MAX_ROOMS=32
   CHESS_DB_CONNECTION="Server=127.0.0.1;Port=3306;Database=onlinechessdb;User ID=chess_auth;Password=THAY_BANG_MAT_KHAU_DB_MANH;SslMode=None;"
   CHESS_CERT_PATH=/opt/onlinechess/certs/auth.pfx
   CHESS_CERT_PASSWORD=THAY_BANG_MAT_KHAU_PFX_MANH
   AUTH_ALLOW_LEGACY_MIGRATION=false
   EOF
   sudo chmod 600 /opt/onlinechess/.env
   sudo chmod +x /opt/onlinechess/OnlineChessGame.Server
   ```
3. **Tạo và bật `systemd` service:**
   ```bash
   cat <<'EOF' | sudo tee /etc/systemd/system/onlinechess.service
   [Unit]
   Description=OnlineChessGame TLS Gateway & Multi-Worker Server
   After=network-online.target mysql.service
   Requires=mysql.service

   [Service]
   Type=simple
   WorkingDirectory=/opt/onlinechess
   ExecStart=/opt/onlinechess/OnlineChessGame.Server
   Restart=always
   RestartSec=5
   LimitNOFILE=65536

   [Install]
   WantedBy=multi-user.target
   EOF

   sudo systemctl daemon-reload
   sudo systemctl enable --now onlinechess
   sudo journalctl -u onlinechess -n 50 --no-pager
   ```
   Xác nhận log hiện **`Gateway ready`** và 2 worker `127.0.0.1:9001`, `127.0.0.1:9002` đều hoạt động bình thường.

### Bước 5: Đóng Gói & Phát Hành Bản Client Windows Qua GitHub Actions
Sử dụng workflow có sẵn tại [`.github/workflows/build-release.yml`](../.github/workflows/build-release.yml):
1. Kiểm tra repo GitHub bật quyền: **Settings → Actions → General → Workflow permissions → Read and write permissions**.
2. Vào tab **Actions → Build downloadable client and Linux server → Run workflow**, điền:
   - `release_tag`: `v1.0.0` *(mỗi đợt phát hành tăng tag mới)*
   - `server_endpoint`: `chess.yourdomain.com:8888`
3. Khi workflow chạy qua đủ gate kiểm thử (`phase3-gate`, `client`, `server`), GitHub tự tạo **Release `v1.0.0`** kèm 2 tệp:
   - **`OnlineChessGame-Windows-x64.zip`**: tự chứa `.NET 8` runtime, `OnlineChessGame.exe`, Stockfish 19 (+ giấy phép GPLv3) và `client-config.json` trỏ sẵn về `chess.yourdomain.com:8888`. Người chơi chỉ cần tải về giải nén và mở `.exe`.
   - **`OnlineChessGame-Server-Linux-x64.tar.gz`**: gói server Linux đồng bộ phiên bản để giải nén lên `/opt/onlinechess`.

---

## 5. Checklist Kiểm Thử End-To-End & Xử Lý Sự Cố

### 5.1. Checklist xác minh sau khi deploy
- [ ] **Kiểm tra cổng mở đúng phạm vi** từ một máy dùng mạng khác (4G/Wi-Fi ngoài):
  ```powershell
  Test-NetConnection chess.yourdomain.com -Port 8888   # Phải là TcpTestSucceeded : True
  Test-NetConnection chess.yourdomain.com -Port 3306   # Phải là False (MySQL bị chặn ngoài)
  Test-NetConnection chess.yourdomain.com -Port 9001   # Phải là False (Worker bị chặn ngoài)
  ```
- [ ] **Kiểm tra TLS handshake & chứng chỉ:**
  ```bash
  openssl s_client -connect chess.yourdomain.com:8888 -servername chess.yourdomain.com </dev/null
  ```
  Xác nhận `Verify return code: 0 (ok)` (nếu dùng Let's Encrypt).
- [ ] **Kiểm thử luồng nghiệp vụ đầy đủ trên 2 máy Windows ngoài Internet:**
  1. Đăng ký 2 tài khoản mới khác nhau, đăng nhập thành công.
  2. Tìm trận **Cờ Vua** & **Cờ Caro**, xác nhận quân Đen tự lật bàn cờ, nước đi + đồng hồ + chat đồng bộ hai chiều.
  3. Mở máy thứ 3 bấm vào phòng đang đấu trên `DashboardForm` để kiểm tra **Spectator**.
  4. Thử tắt mạng 1 máy trong ~15 giây rồi bật lại để xác minh phục hồi **90s (`MATCH_FOUND|RESUME`)**.
  5. Kết thúc ván (chiếu hết / thắng 5 / đầu hàng / hòa) và kiểm tra cập nhật **Top 5 Elo** (`K = 32`, khởi điểm `600`).

### 5.2. Bảng xử lý lỗi thường gặp
| Triệu chứng | Nguyên nhân phổ biến | Cách khắc phục |
|---|---|---|
| `Test-NetConnection` trả về `False` trên cổng `8888` | Chưa mở Cloud Firewall / Security Group, chưa bật `ufw allow 8888/tcp`, hoặc nhà mạng CGNAT | Kiểm tra cả firewall HĐH và bảng điều khiển nhà cung cấp VPS; chạy `ss -tulpn \| grep 8888` trên server xác nhận đang listen `0.0.0.0:8888`. |
| Lỗi TLS / `RemoteCertificateNameMismatch` | SAN của `.pfx` không khớp tên miền/IP mà client gõ trong `endpoint` | Kiểm tra SAN bằng `openssl x509 -in chess-public.cer -noout -text \| grep -A1 "Subject Alternative Name"`; cấp lại Let's Encrypt hoặc chạy lại `--create-cert` đúng `CHESS_CERT_HOSTS`. |
| Lỗi `RemoteCertificateChainErrors` trên chứng chỉ tự ký | Thiếu file `.cer` hoặc `trustedRootCertificate` sai tên trong `client-config.json` | Đặt đúng file `.cer` cạnh `OnlineChessGame.exe` và đối chiếu khóa `trustedRootCertificate` trong `client-config.json`. |
| Server báo lỗi MySQL khi khởi động | Chưa chạy đủ 3 script `onlinedb/*.sql` hoặc thiếu quyền `UPDATE` trên `UserGameStats` / `OnlineMatches` | Chạy lại Bước 2 và xem log chi tiết bằng `sudo journalctl -u onlinechess -n 100`. |
| MySQL tự chết giữa chừng trên VPS 1 GB RAM | Thiếu bộ nhớ (OOM Killer) | Tạo Swap 2 GB như Bước 1 hoặc nâng VPS lên gói 2 GB RAM. |
