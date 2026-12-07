using OnlineChessGame.Chess;
using OnlineChessGame.Network;

namespace OnlineChessGame
{
    public partial class DashboardForm : Form
    {
        private string playerName = "Kỳ thủ VN";
        private int elo = 1200;
        private int caroElo = 1200;
        private string? queuedMode;
        private long queueEpoch;
        private string? queueAttemptId;
        private readonly CancellationTokenSource lifetime = new();
        private bool openingBoard;
        private bool detached;
        private readonly System.Windows.Forms.Timer queueTimer = new() { Interval = 1000 };
        private readonly System.Windows.Forms.Timer roomsRefreshTimer = new() { Interval = 4000 };
        private DateTime queueStarted;
        private bool spectateRequested;
        // === EVENT: Network Hooks sẵn sàng nối Socket TCP ===
        public event Action<string>? OnRankedQueueRequested;
        public event Action? OnCancelQueueRequested;
        public event Action? OnLogoutRequested;

        /// <summary>
        /// Constructor không tham số bắt buộc cho Visual Studio Designer
        /// </summary>
        public DashboardForm()
        {
            InitializeComponent();
            ConfigureActiveRoomsGrid();
            Activated += (_, _) => UpdatePlayerInfo();
            lblGuideBody.Text = "Elo nội bộ riêng cho Cờ vua / Caro (K=32). Mất kết nối giữa trận sẽ tạm dừng đồng hồ và giữ phòng tối đa 90 giây để người chơi trở lại.";
            queueTimer.Tick += (_, _) => lblQueueTimer.Text = $"Thời gian chờ: {(DateTime.UtcNow - queueStarted):mm\\:ss}";
            roomsRefreshTimer.Tick += async (_, _) =>
            {
                if (GameClient.Instance.IsConnected && queuedMode is null && !openingBoard)
                    await RefreshActiveRoomsAsync();
            };
            GameClient.Instance.OnMatchFound += MatchFound;
            GameClient.Instance.OnDisconnected += GameDisconnected;
            GameClient.Instance.OnReconnected += GameReconnected;
            GameClient.Instance.OnMatchUnavailable += MatchUnavailable;
            GameClient.Instance.OnRecoveryFailed += RecoveryFailed;
            GameClient.Instance.OnActiveRoomsReceived += ActiveRoomsReceived;
            GameClient.Instance.OnSpectateJoined += SpectateJoined;
            Shown += async (_, _) => await ResumeSessionAsync();
            Disposed += (_, _) => DetachNetwork();
            ApplyCurrentTheme();
        }

        public DashboardForm(string playerName, int elo) : this()
        {
            this.playerName = playerName;
            this.elo = AuthConnection.Player?.ChessElo ?? elo;
            this.caroElo = AuthConnection.Player?.CaroElo ?? elo;
            UpdatePlayerInfo();
        }

        private void DashboardForm_Load(object? sender, EventArgs e)
        {
            UpdatePlayerInfo();
            ApplyCardRegions();
            queuePanel.Visible = false; // Ẩn bảng chờ lúc đầu
        }

        private void UpdatePlayerInfo()
        {
            elo = AuthConnection.Player?.ChessElo ?? elo;
            caroElo = AuthConnection.Player?.CaroElo ?? caroElo;
            string initial = string.IsNullOrEmpty(playerName) ? "P" : playerName[..1].ToUpper();
            lblAvatar.Text = initial;
            lblName.Text = playerName;
            lblElo.Text = $"Elo · Cờ vua {elo} / Caro {caroElo}";
        }

        private void ApplyCardRegions()
        {
            lblAvatar.Region = new Region(UIHelper.RoundedRect(new Rectangle(0, 0, lblAvatar.Width, lblAvatar.Height), 23));
            pnlElo.Region = new Region(UIHelper.RoundedRect(new Rectangle(0, 0, pnlElo.Width, pnlElo.Height), 6));
            cardChess.Region = new Region(UIHelper.RoundedRect(new Rectangle(0, 0, cardChess.Width, cardChess.Height), 12));
            pnlTagChess.Region = new Region(UIHelper.RoundedRect(new Rectangle(0, 0, pnlTagChess.Width, pnlTagChess.Height), 6));
            cardCaro.Region = new Region(UIHelper.RoundedRect(new Rectangle(0, 0, cardCaro.Width, cardCaro.Height), 12));
            pnlTagCaro.Region = new Region(UIHelper.RoundedRect(new Rectangle(0, 0, pnlTagCaro.Width, pnlTagCaro.Height), 6));
            queuePanel.Region = new Region(UIHelper.RoundedRect(new Rectangle(0, 0, queuePanel.Width, queuePanel.Height), 12));
            cardRooms.Region = new Region(UIHelper.RoundedRect(new Rectangle(0, 0, cardRooms.Width, cardRooms.Height), 12));
            cardGuide.Region = new Region(UIHelper.RoundedRect(new Rectangle(0, 0, cardGuide.Width, cardGuide.Height), 12));

            btnSoloChess.Region = new Region(UIHelper.RoundedRect(new Rectangle(0, 0, btnSoloChess.Width, btnSoloChess.Height), 8));
            btnRankedChess.Region = new Region(UIHelper.RoundedRect(new Rectangle(0, 0, btnRankedChess.Width, btnRankedChess.Height), 8));
            btnSoloCaro.Region = new Region(UIHelper.RoundedRect(new Rectangle(0, 0, btnSoloCaro.Width, btnSoloCaro.Height), 8));
            btnRankedCaro.Region = new Region(UIHelper.RoundedRect(new Rectangle(0, 0, btnRankedCaro.Width, btnRankedCaro.Height), 8));
            btnCancelQueue.Region = new Region(UIHelper.RoundedRect(new Rectangle(0, 0, btnCancelQueue.Width, btnCancelQueue.Height), 6));
            btnReconnectLobby.Region = new Region(UIHelper.RoundedRect(new Rectangle(0, 0, btnReconnectLobby.Width, btnReconnectLobby.Height), 6));
            btnRefreshRooms.Region = new Region(UIHelper.RoundedRect(new Rectangle(0, 0, btnRefreshRooms.Width, btnRefreshRooms.Height), 6));
            btnSpectateRoom.Region = new Region(UIHelper.RoundedRect(new Rectangle(0, 0, btnSpectateRoom.Width, btnSpectateRoom.Height), 6));
            btnLogout.Region = new Region(UIHelper.RoundedRect(new Rectangle(0, 0, btnLogout.Width, btnLogout.Height), 8));
            btnThemeToggle.Region = new Region(UIHelper.RoundedRect(new Rectangle(0, 0, btnThemeToggle.Width, btnThemeToggle.Height), 8));
        }

        private void ApplyCurrentTheme()
        {
            BackColor = ThemeColors.Background;
            header.BackColor = ThemeColors.Surface;
            lblName.ForeColor = ThemeColors.TextPrimary;
            lblElo.ForeColor = ThemeColors.TextSecondary;
            lblAvatar.BackColor = ThemeColors.PrimaryLight;
            pnlElo.BackColor = ThemeColors.SurfaceAlt;
            lblGuideTitle.ForeColor = ThemeColors.TextPrimary;
            lblGuideBody.ForeColor = ThemeColors.TextSecondary;
            lblAvatar.ForeColor = ThemeColors.Primary;

            lblModeHeader.ForeColor = ThemeColors.TextSecondary;
            lblRoomsHeader.ForeColor = ThemeColors.TextSecondary;
            lblRoomsStatus.ForeColor = ThemeColors.TextSecondary;
            lblGuideHeader.ForeColor = ThemeColors.TextSecondary;

            cardChess.BackColor = ThemeColors.Surface;
            lblTitleChess.ForeColor = ThemeColors.TextPrimary;
            lblDescChess.ForeColor = ThemeColors.TextSecondary;
            pnlTagChess.BackColor = ThemeColors.Primary;
            btnSoloChess.BackColor = ThemeColors.Primary;
            btnSoloChess.ForeColor = ThemeColors.TextOnPrimary;
            btnRankedChess.BackColor = ThemeColors.PrimaryLight;
            btnRankedChess.ForeColor = ThemeColors.Primary;
            lblTagChess.ForeColor = ThemeColors.TextOnPrimary;

            cardCaro.BackColor = ThemeColors.Surface;
            lblTitleCaro.ForeColor = ThemeColors.TextPrimary;
            lblDescCaro.ForeColor = ThemeColors.TextSecondary;
            pnlTagCaro.BackColor = ThemeColors.Accent;
            btnSoloCaro.BackColor = ThemeColors.Primary;
            btnSoloCaro.ForeColor = ThemeColors.TextOnPrimary;
            btnRankedCaro.BackColor = ThemeColors.PrimaryLight;
            btnRankedCaro.ForeColor = ThemeColors.Primary;
            lblTagCaro.ForeColor = ThemeColors.TextOnPrimary;

            queuePanel.BackColor = ThemeColors.Surface;
            lblQueueStatus.ForeColor = ThemeColors.TextPrimary;
            lblQueueTimer.ForeColor = ThemeColors.TextSecondary;
            btnCancelQueue.BackColor = ThemeColors.Danger;
            btnLogout.BackColor = ThemeColors.SurfaceAlt;
            btnLogout.ForeColor = ThemeColors.TextPrimary;

            cardGuide.BackColor = ThemeColors.Surface;
            cardRooms.BackColor = ThemeColors.Surface;
            lblRoomsEmpty.BackColor = ThemeColors.Surface;
            lblRoomsEmpty.ForeColor = ThemeColors.TextSecondary;

            btnReconnectLobby.BackColor = ThemeColors.Warning;
            btnReconnectLobby.ForeColor = Color.White;
            btnRefreshRooms.BackColor = ThemeColors.PrimaryLight;
            btnRefreshRooms.ForeColor = ThemeColors.Primary;
            btnSpectateRoom.BackColor = ThemeColors.Primary;
            btnSpectateRoom.ForeColor = ThemeColors.TextOnPrimary;

            dgvActiveRooms.BackgroundColor = ThemeColors.Surface;
            dgvActiveRooms.GridColor = ThemeColors.Border;
            dgvActiveRooms.ColumnHeadersDefaultCellStyle.BackColor = ThemeColors.SurfaceAlt;
            dgvActiveRooms.ColumnHeadersDefaultCellStyle.ForeColor = ThemeColors.TextSecondary;
            dgvActiveRooms.ColumnHeadersDefaultCellStyle.SelectionBackColor = ThemeColors.SurfaceAlt;
            dgvActiveRooms.ColumnHeadersDefaultCellStyle.SelectionForeColor = ThemeColors.TextSecondary;
            dgvActiveRooms.ColumnHeadersDefaultCellStyle.Font = new Font("Segoe UI Semibold", 9.5F, FontStyle.Bold);
            dgvActiveRooms.DefaultCellStyle.BackColor = ThemeColors.Surface;
            dgvActiveRooms.DefaultCellStyle.ForeColor = ThemeColors.TextPrimary;
            dgvActiveRooms.DefaultCellStyle.SelectionBackColor = ThemeColors.PrimaryLight;
            dgvActiveRooms.DefaultCellStyle.SelectionForeColor = ThemeColors.Primary;
            dgvActiveRooms.DefaultCellStyle.Font = new Font("Segoe UI", 9.5F);

            btnThemeToggle.Text = ThemeColors.CurrentTheme == AppTheme.Light ? "Giao diện sáng" : "Giao diện tối";
            btnThemeToggle.BackColor = ThemeColors.CurrentTheme == AppTheme.Light ? Color.FromArgb(224, 238, 255) : Color.FromArgb(6, 78, 59);
            btnThemeToggle.ForeColor = ThemeColors.CurrentTheme == AppTheme.Light ? Color.FromArgb(37, 99, 235) : Color.FromArgb(52, 211, 153);
        }

        private void BtnThemeToggle_Click(object? sender, EventArgs e)
        {
            ThemeColors.ToggleTheme();
            ApplyCurrentTheme();
        }

        private void BtnLogout_Click(object? sender, EventArgs e)
        {
            lifetime.Cancel();
            GameClient.Instance.Disconnect();
            AuthConnection.SessionToken = null;
            AuthConnection.Player = null;
            OnLogoutRequested?.Invoke();
            Program.Context.SwitchTo(new LoginForm());
        }

        private void BtnSoloChess_Click(object? sender, EventArgs e)
        {
            using var dialog = new ChessDifficultyDialog();
            if (dialog.ShowDialog(this) != DialogResult.OK || dialog.SelectedDifficulty is null)
                return;

            ChessDifficulty difficulty = dialog.SelectedDifficulty;
            Program.Context.SwitchTo(new ChessBoardForm(
                playerName,
                elo,
                $"Máy - {difficulty.DisplayName}",
                difficulty.DisplayElo,
                isSolo: true,
                difficulty));
        }

        private void BtnRankedChess_Click(object? sender, EventArgs e)
        {
            _ = FindMatchAsync("CHESS");
        }

        private void BtnSoloCaro_Click(object? sender, EventArgs e)
        {
            Program.Context.SwitchTo(new CaroBoardForm(playerName, caroElo, "Caro Engine", 1200, isSolo: true));
        }

        private void BtnRankedCaro_Click(object? sender, EventArgs e)
        {
            _ = FindMatchAsync("CARO");
        }

        private async Task FindMatchAsync(string gameType)
        {
            if (queuedMode is not null) return;
            long attempt = ++queueEpoch;
            string requestId = Guid.NewGuid().ToString("N");
            queueAttemptId = requestId;
            queuedMode = gameType;
            spectateRequested = false;
            cardRooms.Visible = false;
            btnRefreshRooms.Enabled = false;
            btnSpectateRoom.Enabled = false;
            btnSoloChess.Enabled = btnSoloCaro.Enabled = false;
            btnRankedChess.Enabled = btnRankedCaro.Enabled = false;
            lblQueueStatus.Text = gameType == "CHESS" ? "Đang tìm đối thủ Cờ Vua..." : "Đang tìm đối thủ Cờ Caro...";
            lblQueueTimer.Text = "Thời gian chờ: 00:00";
            queueStarted = DateTime.UtcNow;
            queuePanel.Visible = true;
            queueTimer.Start();
            try
            {
                await GameClient.Instance.ConnectAsync(AuthConnection.Player?.Username ?? playerName, lifetime.Token);
                if (IsDisposed || lifetime.IsCancellationRequested || attempt != queueEpoch || queuedMode != gameType || !string.IsNullOrEmpty(GameClient.Instance.CurrentRoomId)) return;
                await GameClient.Instance.SendAsync(new GamePacket(PacketType.FIND_MATCH, GameMode: gameType,
                    Payload: (gameType == "CARO" ? caroElo : elo).ToString(System.Globalization.CultureInfo.InvariantCulture), QueueAttemptId: requestId));
                OnRankedQueueRequested?.Invoke(gameType);
            }
            catch (Exception ex) when (ex is IOException or System.Net.Sockets.SocketException or InvalidOperationException or ArgumentException or TimeoutException or System.Security.Authentication.AuthenticationException or OperationCanceledException)
            {
                if (IsDisposed || lifetime.IsCancellationRequested || attempt != queueEpoch) return;
                ResetQueue();
                MessageBox.Show($"Không kết nối được gateway {AuthConnection.Endpoint}: {ex.Message}",
                    "Lỗi tìm trận", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private async Task CancelMatchAsync()
        {
            if (queuedMode is null) return;
            ResetQueue();
            try { await GameClient.Instance.SendAsync(new GamePacket(PacketType.CANCEL_MATCH)); }
            catch (IOException) { GameClient.Instance.Disconnect(); }
            OnCancelQueueRequested?.Invoke();
        }

        private void BtnCancelQueue_Click(object? sender, EventArgs e) => _ = CancelMatchAsync();

        private void ResetQueue()
        {
            ++queueEpoch;
            queuedMode = null;
            queueAttemptId = null;
            queueTimer.Stop();
            queuePanel.Visible = false;
            cardRooms.Visible = true;
            cardGuide.Visible = true;
            btnRefreshRooms.Enabled = true;
            UpdateSpectateButtonState();
            btnSoloChess.Enabled = btnSoloCaro.Enabled = true;
            btnRankedChess.Enabled = btnRankedCaro.Enabled = true;
        }

        private void MatchFound(string roomId, string opponent, int opponentElo, bool isFirst, string gameMode)
        {
            if (!IsHandleCreated || IsDisposed) return;
            long connectionVersion = GameClient.Instance.ConnectionVersion;
            long attempt = queueEpoch;
            bool resumed = GameClient.Instance.IsResumedMatch;
            string? matchedAttemptId = GameClient.Instance.MatchQueueAttemptId;
            BeginInvoke(() =>
            {
                if (IsDisposed || lifetime.IsCancellationRequested || openingBoard ||
                    GameClient.Instance.CurrentRoomId != roomId || connectionVersion != GameClient.Instance.ConnectionVersion) return;
                if (gameMode is not ("CHESS" or "CARO")) return;
                if (!resumed && (queuedMode != gameMode || attempt != queueEpoch ||
                    queueAttemptId is null || matchedAttemptId != queueAttemptId))
                {
                    _ = GameClient.Instance.LeaveRoomAsync();
                    return;
                }
                openingBoard = true;
                ResetQueue();
                int myElo = gameMode == "CARO" ? caroElo : elo;
                Form board = gameMode == "CHESS"
                    ? new ChessBoardForm(playerName, myElo, opponent, opponentElo, isSolo: false, isFirstPlayer: isFirst)
                    : new CaroBoardForm(playerName, myElo, opponent, opponentElo, isSolo: false, isFirstPlayer: isFirst);
                Program.Context.SwitchTo(board);
            });
        }

        private async Task ResumeSessionAsync()
        {
            if (AuthConnection.SessionToken is null) return;
            try
            {
                lblRoomsStatus.Text = "Đang kết nối máy chủ…";
                await GameClient.Instance.ConnectAsync(AuthConnection.Player?.Username ?? playerName, lifetime.Token);
                if (IsDisposed || lifetime.IsCancellationRequested) return;
                btnReconnectLobby.Visible = false;
                roomsRefreshTimer.Start();
                await RefreshActiveRoomsAsync();
            }
            catch (OperationCanceledException) { }
            catch (InvalidOperationException) { RecoveryFailed("Phiên đã hết hạn. Vui lòng đăng nhập lại."); }
            catch (Exception ex) when (ex is IOException or System.Net.Sockets.SocketException or TimeoutException)
            {
                if (!IsDisposed)
                {
                    btnReconnectLobby.Visible = true;
                    lblRoomsStatus.Text = "Mất kết nối — đang tự thử lại (90 giây)…";
                    lblGuideBody.Text = "Chưa kết nối được máy chủ. Hệ thống đang tự kết nối lại để khôi phục phòng chơi (nếu có), hoặc bấm 'Kết nối lại'.";
                    GameClient.Instance.TriggerReconnectNow(AuthConnection.Player?.Username ?? playerName);
                }
            }
            catch (Exception ex) when (ex is ArgumentException or System.Security.Authentication.AuthenticationException)
            {
                if (!IsDisposed)
                {
                    btnReconnectLobby.Visible = true;
                    lblRoomsStatus.Text = "Chưa kết nối được máy chủ";
                    lblGuideBody.Text = "Chưa kết nối được máy chủ. Kiểm tra cấu hình hoặc chọn tìm trận để thử lại.";
                }
            }
        }

        private void RecoveryFailed(string message)
        {
            if (!IsHandleCreated || IsDisposed) return;
            long connectionVersion = GameClient.Instance.ConnectionVersion;
            BeginInvoke(() =>
            {
                if (connectionVersion != GameClient.Instance.ConnectionVersion || IsDisposed || lifetime.IsCancellationRequested) return;
                GameClient.Instance.Disconnect();
                AuthConnection.SessionToken = null;
                AuthConnection.Player = null;
                Program.Context.SwitchTo(new LoginForm("", message));
            });
        }

        private void GameDisconnected()
        {
            if (!IsHandleCreated || IsDisposed) return;
            long connectionVersion = GameClient.Instance.ConnectionVersion;
            long attempt = queueEpoch;
            BeginInvoke(() =>
            {
                if (IsDisposed || lifetime.IsCancellationRequested || openingBoard ||
                    connectionVersion != GameClient.Instance.ConnectionVersion || attempt != queueEpoch) return;
                ResetQueue();
                btnReconnectLobby.Visible = true;
                btnSpectateRoom.Enabled = false;
                lblRoomsStatus.Text = "Mất kết nối — đang tự kết nối lại (90 giây)…";
                lblGuideBody.Text = "Mất kết nối. Đang kết nối lại và khôi phục ván (tối đa 90 giây)…";
            });
        }

        private void MatchUnavailable(string message)
        {
            if (!IsHandleCreated || IsDisposed) return;
            long connectionVersion = GameClient.Instance.ConnectionVersion;
            long attempt = queueEpoch;
            BeginInvoke(() =>
            {
                if (IsDisposed || lifetime.IsCancellationRequested || openingBoard ||
                    connectionVersion != GameClient.Instance.ConnectionVersion || attempt != queueEpoch) return;
                if (queuedMode is null)
                {
                    if (spectateRequested)
                    {
                        spectateRequested = false;
                        lblRoomsStatus.Text = message;
                        _ = RefreshActiveRoomsAsync();
                    }
                    return;
                }
                ResetQueue();
                MessageBox.Show(message, "Chưa tìm được trận", MessageBoxButtons.OK, MessageBoxIcon.Information);
            });
        }

        private void GameReconnected()
        {
            if (!IsHandleCreated || IsDisposed) return;
            long connectionVersion = GameClient.Instance.ConnectionVersion;
            BeginInvoke(async () =>
            {
                if (IsDisposed || lifetime.IsCancellationRequested || openingBoard ||
                    connectionVersion != GameClient.Instance.ConnectionVersion) return;
                UpdatePlayerInfo();
                btnReconnectLobby.Visible = false;
                roomsRefreshTimer.Start();
                lblGuideBody.Text = "Đã kết nối lại máy chủ thành công. Nếu có phòng đang đấu dở, hệ thống sẽ tự mở lại bàn cờ.";
                await RefreshActiveRoomsAsync();
            });
        }

        private void ConfigureActiveRoomsGrid()
        {
            dgvActiveRooms.Columns.Clear();
            dgvActiveRooms.Columns.Add(new DataGridViewTextBoxColumn { Name = "RoomId", HeaderText = "Mã phòng", FillWeight = 13 });
            dgvActiveRooms.Columns.Add(new DataGridViewTextBoxColumn { Name = "GameMode", HeaderText = "Chế độ", FillWeight = 12 });
            dgvActiveRooms.Columns.Add(new DataGridViewTextBoxColumn { Name = "Player1", HeaderText = "Kỳ thủ 1 (Trắng / X)", FillWeight = 24 });
            dgvActiveRooms.Columns.Add(new DataGridViewTextBoxColumn { Name = "Player2", HeaderText = "Kỳ thủ 2 (Đen / O)", FillWeight = 24 });
            dgvActiveRooms.Columns.Add(new DataGridViewTextBoxColumn { Name = "Spectators", HeaderText = "Người xem", FillWeight = 10 });
            dgvActiveRooms.Columns.Add(new DataGridViewTextBoxColumn { Name = "Status", HeaderText = "Trạng thái", FillWeight = 17 });
        }

        private async Task RefreshActiveRoomsAsync()
        {
            if (IsDisposed || lifetime.IsCancellationRequested || !GameClient.Instance.IsConnected) return;
            try
            {
                await GameClient.Instance.RequestActiveRoomsAsync();
            }
            catch (IOException)
            {
                if (!IsDisposed) lblRoomsStatus.Text = "Mất kết nối máy chủ";
            }
        }

        private void ActiveRoomsReceived(IReadOnlyList<ActiveRoomInfo> rooms)
        {
            if (!IsHandleCreated || IsDisposed) return;
            long connectionVersion = GameClient.Instance.ConnectionVersion;
            BeginInvoke(() =>
            {
                if (IsDisposed || lifetime.IsCancellationRequested || openingBoard ||
                    connectionVersion != GameClient.Instance.ConnectionVersion) return;

                string? selectedRoomId = (dgvActiveRooms.CurrentRow?.Tag as ActiveRoomInfo)?.RoomId;
                dgvActiveRooms.Rows.Clear();
                foreach (var room in rooms)
                {
                    string shortCode = room.RoomId.Length > 8 ? $"#{room.RoomId[..8]}" : $"#{room.RoomId}";
                    string modeLabel = room.GameMode == "CARO" ? "Cờ Caro" : "Cờ vua";
                    string p1 = $"{room.Player1} ({room.Player1Elo})";
                    string p2 = $"{room.Player2} ({room.Player2Elo})";
                    string statusText = room.IsRecovering ? "Chờ kết nối lại" : "Đang thi đấu";
                    int rowIndex = dgvActiveRooms.Rows.Add(shortCode, modeLabel, p1, p2, room.SpectatorCount.ToString(), statusText);
                    dgvActiveRooms.Rows[rowIndex].Tag = room;
                    if (selectedRoomId is not null && room.RoomId == selectedRoomId)
                        dgvActiveRooms.Rows[rowIndex].Selected = true;
                }

                lblRoomsEmpty.Visible = rooms.Count == 0;
                if (!spectateRequested)
                {
                    lblRoomsStatus.Text = rooms.Count == 0
                        ? "Hiện chưa có phòng nào đang hoạt động"
                        : $"Đang có {rooms.Count} phòng hoạt động (chọn phòng để xem trực tiếp)";
                }
                UpdateSpectateButtonState();
            });
        }

        private void UpdateSpectateButtonState()
        {
            btnSpectateRoom.Enabled = queuedMode is null && !openingBoard &&
                GameClient.Instance.IsConnected && dgvActiveRooms.CurrentRow?.Tag is ActiveRoomInfo;
        }

        private void DgvActiveRooms_SelectionChanged(object? sender, EventArgs e) => UpdateSpectateButtonState();

        private void DgvActiveRooms_CellDoubleClick(object? sender, DataGridViewCellEventArgs e)
        {
            if (e.RowIndex >= 0)
                _ = SpectateSelectedRoomAsync();
        }

        private void BtnRefreshRooms_Click(object? sender, EventArgs e)
        {
            spectateRequested = false;
            if (!GameClient.Instance.IsConnected)
            {
                _ = ResumeSessionAsync();
                return;
            }
            _ = RefreshActiveRoomsAsync();
        }

        private void BtnReconnectLobby_Click(object? sender, EventArgs e)
        {
            lblRoomsStatus.Text = "Đang kết nối lại máy chủ…";
            lblGuideBody.Text = "Đang kết nối lại máy chủ và kiểm tra phòng chơi cần khôi phục…";
            GameClient.Instance.TriggerReconnectNow(AuthConnection.Player?.Username ?? playerName);
            _ = ResumeSessionAsync();
        }

        private void BtnSpectateRoom_Click(object? sender, EventArgs e) => _ = SpectateSelectedRoomAsync();

        private async Task SpectateSelectedRoomAsync()
        {
            if (queuedMode is not null || openingBoard || dgvActiveRooms.CurrentRow?.Tag is not ActiveRoomInfo selected) return;
            try
            {
                await GameClient.Instance.ConnectAsync(AuthConnection.Player?.Username ?? playerName, lifetime.Token);
                if (IsDisposed || lifetime.IsCancellationRequested || openingBoard || !string.IsNullOrEmpty(GameClient.Instance.CurrentRoomId)) return;
                string myUsername = AuthConnection.Player?.Username ?? playerName;
                if (string.Equals(selected.Player1, myUsername, StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(selected.Player2, myUsername, StringComparison.OrdinalIgnoreCase))
                {
                    // Nếu đây là phòng của chính người chơi (ví dụ socket cũ chưa kịp đóng), kết nối mới sẽ được server tự resume.
                    lblRoomsStatus.Text = "Đang khôi phục tư cách người chơi trong phòng của bạn…";
                    return;
                }
                spectateRequested = true;
                lblRoomsStatus.Text = $"Đang vào xem phòng #{(selected.RoomId.Length > 8 ? selected.RoomId[..8] : selected.RoomId)}…";
                await GameClient.Instance.JoinSpectateAsync(selected.RoomId);
            }
            catch (Exception ex) when (ex is IOException or System.Net.Sockets.SocketException or InvalidOperationException or TimeoutException)
            {
                spectateRequested = false;
                if (!IsDisposed) lblRoomsStatus.Text = $"Không thể vào xem phòng: {ex.Message}";
            }
        }

        private void SpectateJoined(string roomId, string p1, int p1Elo, string p2, int p2Elo, string gameMode, MatchState? state)
        {
            if (!IsHandleCreated || IsDisposed) return;
            long connectionVersion = GameClient.Instance.ConnectionVersion;
            BeginInvoke(() =>
            {
                if (IsDisposed || lifetime.IsCancellationRequested || openingBoard ||
                    GameClient.Instance.CurrentRoomId != roomId || connectionVersion != GameClient.Instance.ConnectionVersion) return;
                if (gameMode is not ("CHESS" or "CARO")) return;
                spectateRequested = false;
                openingBoard = true;
                ResetQueue();
                Form board = gameMode == "CHESS"
                    ? new ChessBoardForm(p1, p1Elo, p2, p2Elo, isSolo: false, isFirstPlayer: true, isSpectating: true)
                    : new CaroBoardForm(p1, p1Elo, p2, p2Elo, isSolo: false, isFirstPlayer: true, isSpectating: true);
                Program.Context.SwitchTo(board);
            });
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            DetachNetwork();
            base.OnFormClosed(e);
        }

        private void DetachNetwork()
        {
            if (detached) return;
            detached = true;
            lifetime.Cancel();
            GameClient.Instance.OnRecoveryFailed -= RecoveryFailed;
            GameClient.Instance.OnMatchFound -= MatchFound;
            GameClient.Instance.OnDisconnected -= GameDisconnected;
            GameClient.Instance.OnReconnected -= GameReconnected;
            GameClient.Instance.OnMatchUnavailable -= MatchUnavailable;
            GameClient.Instance.OnActiveRoomsReceived -= ActiveRoomsReceived;
            GameClient.Instance.OnSpectateJoined -= SpectateJoined;
            queueTimer.Dispose();
            roomsRefreshTimer.Dispose();
        }
    }
}
