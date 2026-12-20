using OnlineChessGame.Chess;
using OnlineChessGame.Network;

namespace OnlineChessGame
{
    public partial class DashboardForm : Form
    {
        private string playerName = "Kỳ thủ VN";
        private int elo = PlayerProfile.DefaultElo;
        private int caroElo = PlayerProfile.DefaultElo;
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
        private string leaderboardMode = "CHESS";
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
            ConfigureLeaderboardGrid();
            WireVisualPolish();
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
            GameClient.Instance.OnLeaderboardReceived += LeaderboardReceived;
            GameClient.Instance.OnLeaderboardError += LeaderboardError;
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
            string displayName = string.IsNullOrWhiteSpace(AuthConnection.Player?.DisplayName)
                ? playerName
                : AuthConnection.Player!.DisplayName;
            string initial = string.IsNullOrEmpty(displayName) ? "P" : displayName[..1].ToUpperInvariant();
            lblAvatar.Text = initial;
            lblName.Text = displayName;
            string usernameTag = AuthConnection.Player is { } profile &&
                !string.Equals(profile.DisplayName, profile.Username, StringComparison.OrdinalIgnoreCase)
                ? $"@{profile.Username}  ·  "
                : "";
            lblElo.Text = $"{usernameTag}Elo · Cờ vua {elo}  /  Caro {caroElo}";
        }

        private void WireVisualPolish()
        {
            header.Paint += (_, e) => UIHelper.PaintBottomDivider(e.Graphics, header.Size);
            pnlElo.Paint += (_, e) => UIHelper.PaintCardBorder(e.Graphics, pnlElo.Size, 8);
            cardChess.Paint += (_, e) => UIHelper.PaintCardBorder(e.Graphics, cardChess.Size, 12, topAccent: ThemeColors.Primary);
            cardCaro.Paint += (_, e) => UIHelper.PaintCardBorder(e.Graphics, cardCaro.Size, 12, topAccent: ThemeColors.Accent);
            cardRooms.Paint += (_, e) => UIHelper.PaintCardBorder(e.Graphics, cardRooms.Size, 12);
            cardLeaderboard.Paint += (_, e) => UIHelper.PaintCardBorder(e.Graphics, cardLeaderboard.Size, 12);
            cardGuide.Paint += (_, e) => UIHelper.PaintCardBorder(e.Graphics, cardGuide.Size, 12, leftAccent: ThemeColors.Primary);
            queuePanel.Paint += (_, e) => UIHelper.PaintCardBorder(e.Graphics, queuePanel.Size, 12, topAccent: ThemeColors.Primary);
        }

        private void ApplyCardRegions()
        {
            UIHelper.ApplyRoundedRegion(lblAvatar, 23);
            UIHelper.ApplyRoundedRegion(pnlElo, 8);
            UIHelper.ApplyRoundedRegion(cardChess, 12);
            UIHelper.ApplyRoundedRegion(pnlTagChess, 8);
            UIHelper.ApplyRoundedRegion(cardCaro, 12);
            UIHelper.ApplyRoundedRegion(pnlTagCaro, 8);
            UIHelper.ApplyRoundedRegion(queuePanel, 12);
            UIHelper.ApplyRoundedRegion(cardRooms, 12);
            UIHelper.ApplyRoundedRegion(cardLeaderboard, 12);
            UIHelper.ApplyRoundedRegion(cardGuide, 12);

            UIHelper.ApplyRoundedRegion(btnSoloChess, 8);
            UIHelper.ApplyRoundedRegion(btnRankedChess, 8);
            UIHelper.ApplyRoundedRegion(btnSoloCaro, 8);
            UIHelper.ApplyRoundedRegion(btnRankedCaro, 8);
            UIHelper.ApplyRoundedRegion(btnCancelQueue, 8);
            UIHelper.ApplyRoundedRegion(btnReconnectLobby, 8);
            UIHelper.ApplyRoundedRegion(btnRefreshRooms, 8);
            UIHelper.ApplyRoundedRegion(btnSpectateRoom, 8);
            UIHelper.ApplyRoundedRegion(btnLbChess, 6);
            UIHelper.ApplyRoundedRegion(btnLbCaro, 6);
            UIHelper.ApplyRoundedRegion(btnLbAll, 6);
            UIHelper.ApplyRoundedRegion(btnLogout, 8);
            UIHelper.ApplyRoundedRegion(btnThemeToggle, 8);
        }

        private void ApplyCurrentTheme()
        {
            BackColor = ThemeColors.Background;
            header.BackColor = ThemeColors.HeaderBg;
            lblName.ForeColor = ThemeColors.TextPrimary;
            lblElo.ForeColor = ThemeColors.TextSecondary;
            lblAvatar.BackColor = ThemeColors.PrimaryLight;
            lblAvatar.ForeColor = ThemeColors.TextOnPrimaryLight;
            pnlElo.BackColor = ThemeColors.SurfaceAlt;
            lblGuideTitle.ForeColor = ThemeColors.TextPrimary;
            lblGuideBody.ForeColor = ThemeColors.TextSecondary;

            lblModeHeader.ForeColor = ThemeColors.TextSecondary;
            lblRoomsHeader.ForeColor = ThemeColors.TextSecondary;
            lblRoomsStatus.ForeColor = ThemeColors.TextSecondary;
            lblLeaderboardHeader.ForeColor = ThemeColors.TextSecondary;
            lblGuideHeader.ForeColor = ThemeColors.TextSecondary;

            cardChess.BackColor = ThemeColors.Surface;
            lblTitleChess.ForeColor = ThemeColors.TextPrimary;
            lblDescChess.ForeColor = ThemeColors.TextSecondary;
            pnlTagChess.BackColor = ThemeColors.PrimaryLight;
            lblTagChess.ForeColor = ThemeColors.TextOnPrimaryLight;
            UIHelper.StyleButton(btnSoloChess, ThemeColors.SurfaceAlt, ThemeColors.TextPrimary, ThemeColors.Border);
            UIHelper.StyleButton(btnRankedChess, ThemeColors.Primary, ThemeColors.TextOnPrimary);

            cardCaro.BackColor = ThemeColors.Surface;
            lblTitleCaro.ForeColor = ThemeColors.TextPrimary;
            lblDescCaro.ForeColor = ThemeColors.TextSecondary;
            pnlTagCaro.BackColor = ThemeColors.AccentLight;
            lblTagCaro.ForeColor = ThemeColors.AccentText;
            UIHelper.StyleButton(btnSoloCaro, ThemeColors.SurfaceAlt, ThemeColors.TextPrimary, ThemeColors.Border);
            UIHelper.StyleButton(btnRankedCaro, ThemeColors.Primary, ThemeColors.TextOnPrimary);

            queuePanel.BackColor = ThemeColors.Surface;
            lblQueueStatus.ForeColor = ThemeColors.TextPrimary;
            lblQueueTimer.ForeColor = ThemeColors.TextSecondary;
            UIHelper.StyleButton(btnCancelQueue, ThemeColors.DangerLight, ThemeColors.DangerText, ThemeColors.Danger);
            UIHelper.StyleButton(btnLogout, ThemeColors.SurfaceAlt, ThemeColors.TextPrimary, ThemeColors.Border);

            cardGuide.BackColor = ThemeColors.Surface;
            cardRooms.BackColor = ThemeColors.Surface;
            lblRoomsEmpty.BackColor = ThemeColors.Surface;
            lblRoomsEmpty.ForeColor = ThemeColors.TextSecondary;
            cardLeaderboard.BackColor = ThemeColors.Surface;
            lblLeaderboardEmpty.BackColor = ThemeColors.Surface;
            lblLeaderboardEmpty.ForeColor = ThemeColors.TextSecondary;

            UIHelper.StyleButton(btnReconnectLobby, ThemeColors.WarningLight, ThemeColors.WarningText, ThemeColors.Warning);
            UIHelper.StyleButton(btnRefreshRooms, ThemeColors.SurfaceAlt, ThemeColors.TextPrimary, ThemeColors.Border);
            UpdateSpectateButtonStyle();
            UpdateLeaderboardFilterButtons();

            Color altRow = UIHelper.Blend(ThemeColors.Surface, ThemeColors.SurfaceAlt, 0.55f);

            dgvActiveRooms.BackgroundColor = ThemeColors.Surface;
            dgvActiveRooms.GridColor = ThemeColors.BorderSubtle;
            dgvActiveRooms.ColumnHeadersBorderStyle = DataGridViewHeaderBorderStyle.None;
            dgvActiveRooms.ColumnHeadersDefaultCellStyle.BackColor = ThemeColors.SurfaceAlt;
            dgvActiveRooms.ColumnHeadersDefaultCellStyle.ForeColor = ThemeColors.TextSecondary;
            dgvActiveRooms.ColumnHeadersDefaultCellStyle.SelectionBackColor = ThemeColors.SurfaceAlt;
            dgvActiveRooms.ColumnHeadersDefaultCellStyle.SelectionForeColor = ThemeColors.TextSecondary;
            dgvActiveRooms.ColumnHeadersDefaultCellStyle.Font = ThemeColors.FontGridHeader;
            dgvActiveRooms.ColumnHeadersDefaultCellStyle.Padding = new Padding(8, 0, 8, 0);
            dgvActiveRooms.DefaultCellStyle.BackColor = ThemeColors.Surface;
            dgvActiveRooms.DefaultCellStyle.ForeColor = ThemeColors.TextPrimary;
            dgvActiveRooms.DefaultCellStyle.SelectionBackColor = ThemeColors.PrimaryLight;
            dgvActiveRooms.DefaultCellStyle.SelectionForeColor = ThemeColors.TextOnPrimaryLight;
            dgvActiveRooms.DefaultCellStyle.Font = ThemeColors.FontGridCell;
            dgvActiveRooms.DefaultCellStyle.Padding = new Padding(8, 0, 8, 0);
            dgvActiveRooms.AlternatingRowsDefaultCellStyle.BackColor = altRow;

            dgvLeaderboard.BackgroundColor = ThemeColors.Surface;
            dgvLeaderboard.GridColor = ThemeColors.BorderSubtle;
            dgvLeaderboard.ColumnHeadersBorderStyle = DataGridViewHeaderBorderStyle.None;
            dgvLeaderboard.ColumnHeadersDefaultCellStyle.BackColor = ThemeColors.SurfaceAlt;
            dgvLeaderboard.ColumnHeadersDefaultCellStyle.ForeColor = ThemeColors.TextSecondary;
            dgvLeaderboard.ColumnHeadersDefaultCellStyle.SelectionBackColor = ThemeColors.SurfaceAlt;
            dgvLeaderboard.ColumnHeadersDefaultCellStyle.SelectionForeColor = ThemeColors.TextSecondary;
            dgvLeaderboard.ColumnHeadersDefaultCellStyle.Font = ThemeColors.FontGridHeader;
            dgvLeaderboard.ColumnHeadersDefaultCellStyle.Padding = new Padding(8, 0, 8, 0);
            dgvLeaderboard.DefaultCellStyle.BackColor = ThemeColors.Surface;
            dgvLeaderboard.DefaultCellStyle.ForeColor = ThemeColors.TextPrimary;
            dgvLeaderboard.DefaultCellStyle.SelectionBackColor = ThemeColors.Surface;
            dgvLeaderboard.DefaultCellStyle.SelectionForeColor = ThemeColors.TextPrimary;
            dgvLeaderboard.DefaultCellStyle.Font = ThemeColors.FontGridCell;
            dgvLeaderboard.DefaultCellStyle.Padding = new Padding(8, 0, 8, 0);
            dgvLeaderboard.AlternatingRowsDefaultCellStyle.BackColor = altRow;

            btnThemeToggle.Text = ThemeColors.CurrentTheme == AppTheme.Light ? "Giao diện sáng" : "Giao diện tối";
            UIHelper.StyleButton(btnThemeToggle, ThemeColors.PrimaryLight, ThemeColors.TextOnPrimaryLight);

            lblRoomsEmpty.BringToFront();
            lblLeaderboardEmpty.BringToFront();
            Invalidate(true);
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
            cardLeaderboard.Visible = false;
            btnReconnectLobby.Enabled = false;
            btnRefreshRooms.Enabled = false;
            btnSpectateRoom.Enabled = false;
            btnLbChess.Enabled = btnLbCaro.Enabled = btnLbAll.Enabled = false;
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
            spectateRequested = false;
            queueTimer.Stop();
            queuePanel.Visible = false;
            cardRooms.Visible = true;
            cardLeaderboard.Visible = true;
            cardGuide.Visible = true;
            btnReconnectLobby.Enabled = true;
            btnRefreshRooms.Enabled = true;
            btnLbChess.Enabled = btnLbCaro.Enabled = btnLbAll.Enabled = true;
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
                SetReconnectLobbyVisible(false);
                roomsRefreshTimer.Start();
                await RefreshActiveRoomsAsync();
                await RefreshLeaderboardAsync();
            }
            catch (OperationCanceledException) { }
            catch (InvalidOperationException) { RecoveryFailed("Phiên đã hết hạn. Vui lòng đăng nhập lại."); }
            catch (Exception ex) when (ex is IOException or System.Net.Sockets.SocketException or TimeoutException)
            {
                if (!IsDisposed)
                {
                    SetReconnectLobbyVisible(true);
                    lblRoomsStatus.Text = "Mất kết nối — đang tự thử lại…";
                    lblGuideBody.Text = "Chưa kết nối được máy chủ. Hệ thống đang tự kết nối lại để khôi phục phòng chơi (nếu có), hoặc bấm 'Kết nối lại'.";
                    ShowLeaderboardStatus("Mất kết nối máy chủ.");
                    GameClient.Instance.TriggerReconnectNow(AuthConnection.Player?.Username ?? playerName);
                }
            }
            catch (Exception ex) when (ex is ArgumentException or System.Security.Authentication.AuthenticationException)
            {
                if (!IsDisposed)
                {
                    SetReconnectLobbyVisible(true);
                    lblRoomsStatus.Text = "Chưa kết nối máy chủ";
                    lblGuideBody.Text = "Chưa kết nối được máy chủ. Kiểm tra cấu hình hoặc chọn tìm trận để thử lại.";
                    ShowLeaderboardStatus("Chưa kết nối máy chủ.");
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
                spectateRequested = false;
                SetReconnectLobbyVisible(true);
                btnSpectateRoom.Enabled = false;
                lblRoomsStatus.Text = "Mất kết nối — đang thử lại…";
                lblGuideBody.Text = "Mất kết nối. Đang kết nối lại và khôi phục ván (tối đa 90 giây)…";
                ShowLeaderboardStatus("Mất kết nối máy chủ.");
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
                        UpdateSpectateButtonState();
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
                spectateRequested = false;
                SetReconnectLobbyVisible(false);
                roomsRefreshTimer.Start();
                lblGuideBody.Text = "Đã kết nối lại máy chủ thành công. Nếu có phòng đang đấu dở, hệ thống sẽ tự mở lại bàn cờ.";
                await RefreshActiveRoomsAsync();
                await RefreshLeaderboardAsync();
            });
        }

        private void ConfigureActiveRoomsGrid()
        {
            dgvActiveRooms.Columns.Clear();
            dgvActiveRooms.Columns.Add(new DataGridViewTextBoxColumn { Name = "RoomId", HeaderText = "Phòng", FillWeight = 13 });
            dgvActiveRooms.Columns.Add(new DataGridViewTextBoxColumn { Name = "GameMode", HeaderText = "Chế độ", FillWeight = 13 });
            dgvActiveRooms.Columns.Add(new DataGridViewTextBoxColumn { Name = "Player1", HeaderText = "Kỳ thủ 1", FillWeight = 24 });
            dgvActiveRooms.Columns.Add(new DataGridViewTextBoxColumn { Name = "Player2", HeaderText = "Kỳ thủ 2", FillWeight = 24 });
            dgvActiveRooms.Columns.Add(new DataGridViewTextBoxColumn { Name = "Spectators", HeaderText = "Xem", FillWeight = 9 });
            dgvActiveRooms.Columns.Add(new DataGridViewTextBoxColumn { Name = "Status", HeaderText = "Trạng thái", FillWeight = 17 });
        }

        private void SetReconnectLobbyVisible(bool visible)
        {
            btnReconnectLobby.Visible = visible;
            lblRoomsStatus.Width = visible ? 158 : 258;
        }

        private void ShowLeaderboardStatus(string message)
        {
            dgvLeaderboard.Rows.Clear();
            dgvLeaderboard.ClearSelection();
            dgvLeaderboard.CurrentCell = null;
            lblLeaderboardEmpty.Text = message;
            lblLeaderboardEmpty.Visible = true;
        }

        private void ConfigureLeaderboardGrid()
        {
            dgvLeaderboard.Columns.Clear();
            dgvLeaderboard.Columns.Add(new DataGridViewTextBoxColumn { Name = "Rank", HeaderText = "#", FillWeight = 16, SortMode = DataGridViewColumnSortMode.NotSortable });
            dgvLeaderboard.Columns.Add(new DataGridViewTextBoxColumn { Name = "Player", HeaderText = "Kỳ thủ", FillWeight = 58, SortMode = DataGridViewColumnSortMode.NotSortable });
            dgvLeaderboard.Columns.Add(new DataGridViewTextBoxColumn { Name = "Elo", HeaderText = "Elo", FillWeight = 26, SortMode = DataGridViewColumnSortMode.NotSortable });
        }

        private void UpdateLeaderboardFilterButtons()
        {
            ApplyFilterButtonStyle(btnLbChess, leaderboardMode == "CHESS");
            ApplyFilterButtonStyle(btnLbCaro, leaderboardMode == "CARO");
            ApplyFilterButtonStyle(btnLbAll, leaderboardMode == "ALL");
        }

        private static void ApplyFilterButtonStyle(Button button, bool active)
        {
            if (active)
                UIHelper.StyleButton(button, ThemeColors.Primary, ThemeColors.TextOnPrimary);
            else
                UIHelper.StyleButton(button, ThemeColors.PrimaryLight, ThemeColors.TextOnPrimaryLight);
        }

        private void UpdateSpectateButtonStyle()
        {
            if (btnSpectateRoom.Enabled)
                UIHelper.StyleButton(btnSpectateRoom, ThemeColors.Primary, ThemeColors.TextOnPrimary);
            else
                UIHelper.StyleButton(btnSpectateRoom, ThemeColors.SurfaceAlt, ThemeColors.TextSecondary, ThemeColors.Border);
        }

        private void SelectLeaderboardMode(string mode)
        {
            if (queuedMode is not null || openingBoard) return;
            leaderboardMode = mode;
            UpdateLeaderboardFilterButtons();
            if (!GameClient.Instance.IsConnected)
            {
                ShowLeaderboardStatus("Chưa kết nối máy chủ.");
                return;
            }
            _ = RefreshLeaderboardAsync();
        }

        private void BtnLbChess_Click(object? sender, EventArgs e) => SelectLeaderboardMode("CHESS");
        private void BtnLbCaro_Click(object? sender, EventArgs e) => SelectLeaderboardMode("CARO");
        private void BtnLbAll_Click(object? sender, EventArgs e) => SelectLeaderboardMode("ALL");

        private async Task RefreshLeaderboardAsync()
        {
            if (IsDisposed || lifetime.IsCancellationRequested) return;
            if (!GameClient.Instance.IsConnected)
            {
                ShowLeaderboardStatus("Chưa kết nối máy chủ.");
                return;
            }
            try
            {
                await GameClient.Instance.RequestLeaderboardAsync(leaderboardMode);
            }
            catch (IOException)
            {
                if (!IsDisposed) ShowLeaderboardStatus("Mất kết nối máy chủ.");
            }
        }

        private void LeaderboardReceived(string gameMode, IReadOnlyList<LeaderboardEntry> entries)
        {
            if (!IsHandleCreated || IsDisposed) return;
            long connectionVersion = GameClient.Instance.ConnectionVersion;
            BeginInvoke(() =>
            {
                if (IsDisposed || lifetime.IsCancellationRequested || openingBoard ||
                    connectionVersion != GameClient.Instance.ConnectionVersion) return;
                if (!string.IsNullOrWhiteSpace(gameMode) &&
                    !string.Equals(gameMode, leaderboardMode, StringComparison.OrdinalIgnoreCase))
                    return;

                dgvLeaderboard.Rows.Clear();
                foreach (var entry in entries.Take(5))
                {
                    string display = string.IsNullOrWhiteSpace(entry.DisplayName) ? entry.Username : entry.DisplayName;
                    dgvLeaderboard.Rows.Add($"#{entry.Rank}", display, entry.Elo.ToString());
                }
                dgvLeaderboard.ClearSelection();
                dgvLeaderboard.CurrentCell = null;
                lblLeaderboardEmpty.Text = "Chưa có dữ liệu bảng xếp hạng.";
                lblLeaderboardEmpty.Visible = entries.Count == 0;
            });
        }

        private void LeaderboardError(string message)
        {
            if (!IsHandleCreated || IsDisposed) return;
            long connectionVersion = GameClient.Instance.ConnectionVersion;
            BeginInvoke(() =>
            {
                if (IsDisposed || lifetime.IsCancellationRequested || openingBoard ||
                    connectionVersion != GameClient.Instance.ConnectionVersion) return;
                ShowLeaderboardStatus(string.IsNullOrWhiteSpace(message) ? "Không thể tải bảng xếp hạng." : message);
            });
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
                int selectedCol = dgvActiveRooms.CurrentCell?.ColumnIndex ?? 0;
                int firstDisplayed = dgvActiveRooms.FirstDisplayedScrollingRowIndex;
                int restoreRowIndex = -1;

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
                        restoreRowIndex = rowIndex;
                }

                if (restoreRowIndex >= 0 && restoreRowIndex < dgvActiveRooms.Rows.Count && dgvActiveRooms.ColumnCount > 0)
                {
                    dgvActiveRooms.ClearSelection();
                    int col = Math.Clamp(selectedCol, 0, dgvActiveRooms.ColumnCount - 1);
                    if (!dgvActiveRooms.Columns[col].Visible)
                        col = dgvActiveRooms.Columns.Cast<DataGridViewColumn>().FirstOrDefault(c => c.Visible)?.Index ?? 0;
                    if (dgvActiveRooms.Columns[col].Visible)
                        dgvActiveRooms.CurrentCell = dgvActiveRooms.Rows[restoreRowIndex].Cells[col];
                    dgvActiveRooms.Rows[restoreRowIndex].Selected = true;
                }
                else if (selectedRoomId is not null && dgvActiveRooms.Rows.Count > 0)
                {
                    // Phòng đang chọn đã kết thúc/biến mất: bỏ chọn thay vì tự nhảy sang dòng 0
                    dgvActiveRooms.ClearSelection();
                    dgvActiveRooms.CurrentCell = null;
                }

                if (cardRooms.Visible && dgvActiveRooms.Visible &&
                    firstDisplayed >= 0 && firstDisplayed < dgvActiveRooms.Rows.Count &&
                    (restoreRowIndex < 0 || restoreRowIndex >= firstDisplayed))
                {
                    try { dgvActiveRooms.FirstDisplayedScrollingRowIndex = firstDisplayed; }
                    catch (Exception ex) when (ex is ArgumentOutOfRangeException or InvalidOperationException) { }
                }

                lblRoomsEmpty.Visible = rooms.Count == 0;
                if (!spectateRequested)
                {
                    lblRoomsStatus.Text = rooms.Count == 0
                        ? "Chưa có phòng"
                        : $"{rooms.Count} phòng đang đấu";
                }
                UpdateSpectateButtonState();
            });
        }

        private void UpdateSpectateButtonState()
        {
            btnSpectateRoom.Enabled = queuedMode is null && !openingBoard && !spectateRequested &&
                GameClient.Instance.IsConnected && dgvActiveRooms.CurrentRow?.Tag is ActiveRoomInfo;
            UpdateSpectateButtonStyle();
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
            _ = RefreshLeaderboardAsync();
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
            if (queuedMode is not null || openingBoard || spectateRequested || dgvActiveRooms.CurrentRow?.Tag is not ActiveRoomInfo selected) return;
            string myUsername = AuthConnection.Player?.Username ?? playerName;
            bool isOwnRoom = string.Equals(selected.Player1, myUsername, StringComparison.OrdinalIgnoreCase) ||
                string.Equals(selected.Player2, myUsername, StringComparison.OrdinalIgnoreCase);

            spectateRequested = true;
            UpdateSpectateButtonState();

            if (isOwnRoom)
            {
                lblRoomsStatus.Text = "Đang khôi phục tư cách người chơi trong phòng của bạn…";
                try
                {
                    // Buộc mở kết nối xác thực mới để server chạy TryResumePlayerAsync và gửi MATCH_FOUND|RESUME.
                    await GameClient.Instance.ConnectAsync(myUsername, lifetime.Token, forceReconnect: true);
                }
                catch (OperationCanceledException)
                {
                    spectateRequested = false;
                }
                catch (InvalidOperationException)
                {
                    spectateRequested = false;
                    RecoveryFailed("Phiên đã hết hạn. Vui lòng đăng nhập lại.");
                }
                catch (Exception ex) when (ex is IOException or System.Net.Sockets.SocketException or TimeoutException)
                {
                    spectateRequested = false;
                    if (!IsDisposed)
                    {
                        SetReconnectLobbyVisible(true);
                        lblRoomsStatus.Text = $"Không thể vào lại: {ex.Message}";
                        lblGuideBody.Text = "Mất kết nối khi khôi phục phòng. Hệ thống đang tự thử kết nối lại (tối đa 90 giây)…";
                        ShowLeaderboardStatus("Mất kết nối máy chủ.");
                        GameClient.Instance.TriggerReconnectNow(myUsername);
                    }
                }
                catch (Exception ex) when (ex is ArgumentException or System.Security.Authentication.AuthenticationException)
                {
                    spectateRequested = false;
                    if (!IsDisposed)
                    {
                        SetReconnectLobbyVisible(true);
                        lblRoomsStatus.Text = $"Không thể vào lại: {ex.Message}";
                    }
                }
                finally
                {
                    if (!IsDisposed && !openingBoard)
                        UpdateSpectateButtonState();
                }
                return;
            }

            try
            {
                await GameClient.Instance.ConnectAsync(myUsername, lifetime.Token);
                if (IsDisposed || lifetime.IsCancellationRequested || openingBoard || queuedMode is not null || !string.IsNullOrEmpty(GameClient.Instance.CurrentRoomId))
                {
                    spectateRequested = false;
                    if (!IsDisposed && !openingBoard) UpdateSpectateButtonState();
                    return;
                }
                lblRoomsStatus.Text = $"Đang vào xem phòng #{(selected.RoomId.Length > 8 ? selected.RoomId[..8] : selected.RoomId)}…";
                await GameClient.Instance.JoinSpectateAsync(selected.RoomId);
            }
            catch (OperationCanceledException)
            {
                spectateRequested = false;
                if (!IsDisposed && !openingBoard) UpdateSpectateButtonState();
            }
            catch (InvalidOperationException)
            {
                spectateRequested = false;
                RecoveryFailed("Phiên đã hết hạn. Vui lòng đăng nhập lại.");
            }
            catch (Exception ex) when (ex is IOException or System.Net.Sockets.SocketException or TimeoutException or ArgumentException or System.Security.Authentication.AuthenticationException)
            {
                spectateRequested = false;
                if (!IsDisposed)
                {
                    lblRoomsStatus.Text = $"Không thể vào xem phòng: {ex.Message}";
                    UpdateSpectateButtonState();
                }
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
            GameClient.Instance.OnLeaderboardReceived -= LeaderboardReceived;
            GameClient.Instance.OnLeaderboardError -= LeaderboardError;
            GameClient.Instance.OnSpectateJoined -= SpectateJoined;
            queueTimer.Dispose();
            roomsRefreshTimer.Dispose();
            lifetime.Dispose();
        }
    }
}
