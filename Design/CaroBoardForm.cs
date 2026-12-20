using OnlineChessGame.Caro;
using OnlineChessGame.Network;

namespace OnlineChessGame
{
    public partial class CaroBoardForm : Form
    {
        // === Hằng số kích thước bàn cờ ===
        private const int BOARD_SIZE = 15;
        private const int CELL = 40;
        private const int MARGIN = 32;
        private const int BOARD_PX = (BOARD_SIZE - 1) * CELL + MARGIN * 2; // 560 + 64 = 624 px

        // === Trạng thái ván cờ ===
        // 0=trống, 1=Player 1 (X), 2=Player 2 (O)
        private int[,] board = new int[BOARD_SIZE, BOARD_SIZE];
        private (int r, int c)? lastMove = null;
        private bool isPlayerTurn = true;
        private bool gameOver = false;
        private bool isSolo = true;
        private bool isFirstPlayer = true;
        private bool isSpectating = false;
        private bool localDisconnected = false;
        private string lastRecoveryNotice = string.Empty;
        private bool onlineDetached;
        private bool leaving;
        private MatchState? onlineState;
        private long clockSampleAt;

        // Thông tin người chơi
        private string p1Name = "Kỳ thủ VN";
        private string p2Name = "Caro Engine";
        private int p1Elo = 1200;
        private int p2Elo = 1200;

        // Đồng hồ đếm ngược
        private int p1Time = 600;
        private int p2Time = 600;
        private long? recoveryFrozenAt;
        private System.Windows.Forms.Timer? gameTimer;
        private System.Windows.Forms.Timer? botDelay;
        private string? outcome;
        private (int Row, int Column) selectedCell = (7, 7);

        // === EVENT: Network Hooks sẵn sàng nối Socket TCP ===
        public event Action<int, int>? OnCaroMoveMade;
        public event Action<string>? OnChatSent;
        public event Action? OnSurrender;
        public event Action? OnDrawRequest;

        /// <summary>
        /// Constructor không tham số bắt buộc cho Visual Studio Designer
        /// </summary>
        public CaroBoardForm()
        {
            InitializeComponent();
            EnableDoubleBuffering(boardPanel);
            WireVisualPolish();
            ApplyCurrentTheme();
            Disposed += (_, _) =>
            {
                _ = LeaveOnlineGameAsync();
                gameTimer?.Dispose();
                botDelay?.Dispose();
            };
        }

        public CaroBoardForm(string p1, int elo1, string p2, int elo2, bool isSolo, bool isFirstPlayer = true, bool isSpectating = false) : this()
        {
            this.p1Name = p1;
            this.p1Elo = elo1;
            this.p2Name = p2;
            this.p2Elo = elo2;
            this.isSolo = isSolo;
            this.isSpectating = !isSolo && isSpectating;
            this.isFirstPlayer = this.isSpectating || isFirstPlayer;
            isPlayerTurn = this.isFirstPlayer;

            UpdatePlayerHeaders();
            UpdateOnlineActionControls();
            if (isSolo)
            {
                StartGameTimer();
                if (!isFirstPlayer) ScheduleBotMove();
            }
            else
            {
                lblTimerPlayer.Text = lblTimerOpp.Text = "--:--";
                AttachOnlineGame();
            }
        }

        private void CaroBoardForm_Load(object? sender, EventArgs e)
        {
            UpdatePlayerHeaders();
            ApplyCardRegions();
            btnDraw.Text = isSolo ? "Ván mới" : "Cầu hòa";
            lblChatTitle.Text = isSolo ? "Nhật ký ván cờ" : "Trò chuyện";
            UpdateOnlineActionControls();
            UpdateActionButtonStyles();
            if (isSpectating)
                AddChatMessage("Hệ thống", $"Đang xem trực tiếp ván Caro: {p1Name} (X) vs {p2Name} (O).");
            else if (!isSolo && GameClient.Instance.IsResumedMatch)
                AddChatMessage("Hệ thống", "Đã khôi phục kết nối — bạn đã trở lại phòng chơi! Thế cờ và đồng hồ được giữ nguyên.");
            else
                AddChatMessage("Hệ thống", "Nối từ 5 quân ngang, dọc hoặc chéo để thắng.");
            if (!isSolo)
            {
                if (GameClient.Instance.CurrentMatchState is { } state) ApplyOnlineState(state, "");
                if (GameClient.Instance.IsRecovering) ShowRecoveringStatus(GameClient.Instance.RecoveryStatusMessage);
            }
            if (isSolo) AddChatMessage("Hệ thống", "Engine chạy cục bộ: ưu tiên thắng, chặn và tạo thế cờ.");
        }

        private static void EnableDoubleBuffering(Control c)
        {
            typeof(Control).GetMethod("SetStyle", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!
                .Invoke(c, new object[] { ControlStyles.Selectable, true });
            typeof(Control).InvokeMember("DoubleBuffered",
                System.Reflection.BindingFlags.SetProperty | System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic,
                null, c, new object[] { true });
        }

        private void UpdatePlayerHeaders()
        {
            string init1 = string.IsNullOrEmpty(p1Name) ? "P" : p1Name[..1].ToUpper();
            string init2 = string.IsNullOrEmpty(p2Name) ? "C" : p2Name[..1].ToUpper();

            lblAvatarPlayer.Text = init1;
            lblNamePlayer.Text = $"{p1Name} · {(isFirstPlayer ? "X" : "O")}";
            lblEloPlayer.Text = $"Elo: {p1Elo}";

            lblAvatarOpp.Text = init2;
            lblNameOpp.Text = $"{p2Name} · {(isFirstPlayer ? "O" : "X")}";
            lblEloOpp.Text = isSolo ? "Engine cục bộ" : $"Elo: {p2Elo}";

            UpdateTurnBanner();
        }

        private void WireVisualPolish()
        {
            cardOpp.Paint += (_, e) => UIHelper.PaintCardBorder(e.Graphics, cardOpp.Size, 10);
            cardPlayer.Paint += (_, e) => UIHelper.PaintCardBorder(e.Graphics, cardPlayer.Size, 10);
            pnlTimerOpp.Paint += (_, e) => UIHelper.PaintCardBorder(e.Graphics, pnlTimerOpp.Size, 6);
            pnlTimerPlayer.Paint += (_, e) => UIHelper.PaintCardBorder(e.Graphics, pnlTimerPlayer.Size, 6);
            lblTimerOpp.Font = ThemeColors.FontTimer;
            lblTimerPlayer.Font = ThemeColors.FontTimer;
            btnSend.EnabledChanged += (_, _) => UpdateActionButtonStyles();
            btnSurr.EnabledChanged += (_, _) => UpdateActionButtonStyles();
            btnDraw.EnabledChanged += (_, _) => UpdateActionButtonStyles();
        }

        private void ApplyCardRegions()
        {
            UIHelper.ApplyRoundedRegion(boardPanel, 12);
            UIHelper.ApplyRoundedRegion(cardOpp, 10);
            UIHelper.ApplyRoundedRegion(cardPlayer, 10);
            UIHelper.ApplyRoundedRegion(lblTurn, 8);

            UIHelper.ApplyRoundedRegion(lblAvatarOpp, 22);
            UIHelper.ApplyRoundedRegion(lblAvatarPlayer, 22);

            UIHelper.ApplyRoundedRegion(pnlTimerOpp, 6);
            UIHelper.ApplyRoundedRegion(pnlTimerPlayer, 6);

            UIHelper.ApplyRoundedRegion(btnDraw, 8);
            UIHelper.ApplyRoundedRegion(btnSurr, 8);
            UIHelper.ApplyRoundedRegion(btnReconnect, 8);
            UIHelper.ApplyRoundedRegion(btnLeave, 8);
            UIHelper.ApplyRoundedRegion(btnThemeToggle, 8);
            UIHelper.ApplyRoundedRegion(btnSend, 6);
        }

        private void UpdateActionButtonStyles()
        {
            if (btnDraw.Enabled)
            {
                if (isSolo)
                    UIHelper.StyleButton(btnDraw, ThemeColors.PrimaryLight, ThemeColors.TextOnPrimaryLight, ThemeColors.Primary);
                else
                    UIHelper.StyleButton(btnDraw, ThemeColors.WarningLight, ThemeColors.WarningText, ThemeColors.Warning);
            }
            else
            {
                UIHelper.StyleButton(btnDraw, ThemeColors.SurfaceAlt, ThemeColors.TextSecondary, ThemeColors.Border);
            }

            if (btnSurr.Enabled)
                UIHelper.StyleButton(btnSurr, ThemeColors.DangerLight, ThemeColors.DangerText, ThemeColors.Danger);
            else
                UIHelper.StyleButton(btnSurr, ThemeColors.SurfaceAlt, ThemeColors.TextSecondary, ThemeColors.Border);

            UIHelper.StyleButton(btnReconnect, ThemeColors.WarningLight, ThemeColors.WarningText, ThemeColors.Warning);
            UIHelper.StyleButton(btnLeave, ThemeColors.SurfaceAlt, ThemeColors.TextPrimary, ThemeColors.Border);

            if (btnSend.Enabled)
                UIHelper.StyleButton(btnSend, ThemeColors.Primary, ThemeColors.TextOnPrimary);
            else
                UIHelper.StyleButton(btnSend, ThemeColors.SurfaceAlt, ThemeColors.TextSecondary, ThemeColors.Border);
        }

        private void ApplyCurrentTheme()
        {
            BackColor = ThemeColors.Background;
            boardPanel.BackColor = ThemeColors.CaroBoardBg;

            cardOpp.BackColor = ThemeColors.Surface;
            lblNameOpp.ForeColor = ThemeColors.TextPrimary;
            lblEloOpp.ForeColor = ThemeColors.TextSecondary;
            lblAvatarOpp.BackColor = ThemeColors.SurfaceAlt;
            lblAvatarOpp.ForeColor = ThemeColors.TextSecondary;
            pnlTimerOpp.BackColor = ThemeColors.SurfaceAlt;
            lblTimerOpp.ForeColor = ThemeColors.TextPrimary;

            cardPlayer.BackColor = ThemeColors.Surface;
            lblNamePlayer.ForeColor = ThemeColors.TextPrimary;
            lblEloPlayer.ForeColor = ThemeColors.TextSecondary;
            pnlTimerPlayer.BackColor = ThemeColors.SurfaceAlt;
            lblTimerPlayer.ForeColor = ThemeColors.TextPrimary;

            lblAvatarPlayer.BackColor = ThemeColors.PrimaryLight;
            lblAvatarPlayer.ForeColor = ThemeColors.TextOnPrimaryLight;

            lblChatTitle.ForeColor = ThemeColors.TextPrimary;
            rtbChat.BackColor = ThemeColors.SurfaceAlt;
            rtbChat.ForeColor = ThemeColors.TextPrimary;

            txtChat.BackColor = ThemeColors.InputBg;
            txtChat.ForeColor = ThemeColors.InputFg;

            UpdateActionButtonStyles();

            btnThemeToggle.Text = ThemeColors.CurrentTheme == AppTheme.Light ? "Giao diện sáng" : "Giao diện tối";
            UIHelper.StyleButton(btnThemeToggle, ThemeColors.PrimaryLight, ThemeColors.TextOnPrimaryLight);

            UpdateTurnBanner();
            Invalidate(true);
            boardPanel.Invalidate();
        }

        private void StartGameTimer()
        {
            gameTimer = new System.Windows.Forms.Timer { Interval = 1000 };
            gameTimer.Tick += (s, e) =>
            {
                if (gameOver) return;

                if (isPlayerTurn)
                {
                    if (p1Time > 0) p1Time--;
                    lblTimerPlayer.Text = $"{p1Time / 60:D2}:{p1Time % 60:D2}";
                    if (p1Time <= 0) EndGame("Hết giờ! Bạn đã thua cuộc.");
                }
                else
                {
                    if (p2Time > 0) p2Time--;
                    lblTimerOpp.Text = $"{p2Time / 60:D2}:{p2Time % 60:D2}";
                    if (p2Time <= 0) EndGame("Đối thủ hết giờ! Bạn thắng cuộc.");
                }
            };
            gameTimer.Start();
        }

        private void BoardPanel_Paint(object? sender, PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;

            using var borderPen = new Pen(ThemeColors.Border, 1.5f);
            using var borderPath = UIHelper.RoundedRect(new Rectangle(0, 0, BOARD_PX - 1, BOARD_PX - 1), 12);
            g.DrawPath(borderPen, borderPath);

            // Tọa độ Cột A..O và Dòng 1..15
            using var coordBrush = new SolidBrush(ThemeColors.CaroCoordText);
            for (int i = 0; i < BOARD_SIZE; i++)
            {
                char colChar = (char)('A' + i);
                int cx = MARGIN + i * CELL;
                var sizeC = g.MeasureString(colChar.ToString(), ThemeColors.FontBoardCoord);
                g.DrawString(colChar.ToString(), ThemeColors.FontBoardCoord, coordBrush, cx - sizeC.Width / 2, 10);
                g.DrawString(colChar.ToString(), ThemeColors.FontBoardCoord, coordBrush, cx - sizeC.Width / 2, BOARD_PX - 22);

                string rowStr = (i + 1).ToString();
                int cy = MARGIN + i * CELL;
                var sizeR = g.MeasureString(rowStr, ThemeColors.FontBoardCoord);
                g.DrawString(rowStr, ThemeColors.FontBoardCoord, coordBrush, 12 - sizeR.Width / 2, cy - sizeR.Height / 2);
                g.DrawString(rowStr, ThemeColors.FontBoardCoord, coordBrush, BOARD_PX - 20, cy - sizeR.Height / 2);
            }

            // Lưới bàn cờ 15x15
            using var gridPen = new Pen(ThemeColors.CaroGrid, 1f);
            for (int i = 0; i < BOARD_SIZE; i++)
            {
                int pos = MARGIN + i * CELL;
                g.DrawLine(gridPen, pos, MARGIN, pos, MARGIN + (BOARD_SIZE - 1) * CELL);
                g.DrawLine(gridPen, MARGIN, pos, MARGIN + (BOARD_SIZE - 1) * CELL, pos);
            }

            // 5 Điểm sao (Hoshi)
            int[] hoshiCoords = { 3, 7, 11 };
            using var hoshiBrush = new SolidBrush(ThemeColors.CaroHoshi);
            foreach (int hr in hoshiCoords)
                foreach (int hc in hoshiCoords)
                {
                    int hx = MARGIN + hc * CELL;
                    int hy = MARGIN + hr * CELL;
                    g.FillEllipse(hoshiBrush, hx - 4, hy - 4, 8, 8);
                }

            if (boardPanel.Focused)
            {
                using var focusPen = new Pen(ThemeColors.Primary, 1f) { DashStyle = System.Drawing.Drawing2D.DashStyle.Dash };
                g.DrawRectangle(focusPen, MARGIN + selectedCell.Column * CELL - 18, MARGIN + selectedCell.Row * CELL - 18, 36, 36);
            }

            // Vẽ các quân cờ đã đánh
            int radius = CELL / 2 - 4;
            using var penX = new Pen(ThemeColors.CaroPieceX, 3.5f);
            using var penO = new Pen(ThemeColors.CaroPieceO, 3.5f);
            using var ringPen = new Pen(ThemeColors.TextSecondary, 1f);
            for (int r = 0; r < BOARD_SIZE; r++)
            {
                for (int c = 0; c < BOARD_SIZE; c++)
                {
                    int piece = board[r, c];
                    if (piece == 0) continue;

                    int px = MARGIN + c * CELL;
                    int py = MARGIN + r * CELL;

                    Pen piecePen = piece == 1 ? penX : penO;
                    if (piece == 1)
                    {
                        g.DrawLine(piecePen, px - radius + 3, py - radius + 3, px + radius - 3, py + radius - 3);
                        g.DrawLine(piecePen, px - radius + 3, py + radius - 3, px + radius - 3, py - radius + 3);
                    }
                    else g.DrawEllipse(piecePen, px - radius + 2, py - radius + 2, radius * 2 - 4, radius * 2 - 4);

                    if (lastMove.HasValue && lastMove.Value.r == r && lastMove.Value.c == c)
                    {
                        g.DrawEllipse(ringPen, px - radius - 2, py - radius - 2, (radius + 2) * 2, (radius + 2) * 2);
                    }
                }
            }
        }

        private void BoardPanel_Click(object? sender, MouseEventArgs e)
        {
            boardPanel.Focus();
            if (leaving || onlineDetached || isSpectating || gameOver || !isPlayerTurn || !isSolo && (localDisconnected || onlineState is null || GameClient.Instance.IsRecovering)) return;

            int col = (int)Math.Round((double)(e.X - MARGIN) / CELL);
            int row = (int)Math.Round((double)(e.Y - MARGIN) / CELL);

            if (row < 0 || row >= BOARD_SIZE || col < 0 || col >= BOARD_SIZE) return;
            if (board[row, col] != 0) return;

            selectedCell = (row, col);
            if (!isSolo)
            {
                _ = SendOnlineAsync(PacketType.MOVE, FormattableString.Invariant($"{row},{col}"));
                return;
            }
            int myPiece = isFirstPlayer ? 1 : 2;
            PlaceMove(row, col, myPiece);
            OnCaroMoveMade?.Invoke(row, col);

            if (CheckWin(row, col, myPiece))
            {
                EndGame($"{p1Name} thắng — 5 quân liên tiếp!");
                return;
            }

            if (FinishDraw()) return;
            isPlayerTurn = false;
            UpdateTurnBanner();
            if (isSolo) ScheduleBotMove();
        }

        private void ScheduleBotMove()
        {
            botDelay?.Dispose();
            botDelay = new System.Windows.Forms.Timer { Interval = 300 };
            botDelay.Tick += (_, _) =>
            {
                botDelay.Stop();
                if (!IsDisposed && !gameOver) BotCaroMove();
            };
            botDelay.Start();
        }

        private void BotCaroMove()
        {
            int piece = isFirstPlayer ? 2 : 1;
            var move = CaroEngine.FindBestMove(board, piece);
            if (move is null)
            {
                EndGame("Hòa — bàn cờ đã kín.");
                return;
            }
            var (row, col) = move.Value;
            PlaceMove(row, col, piece);
            if (CheckWin(row, col, piece))
            {
                EndGame($"{p2Name} thắng!");
                return;
            }
            if (FinishDraw()) return;
            isPlayerTurn = true;
            UpdateTurnBanner();
        }

        private bool FinishDraw()
        {
            foreach (int piece in board)
                if (piece == 0) return false;
            EndGame("Hòa — bàn cờ đã kín.");
            return true;
        }

        private void BoardPanel_KeyDown(object? sender, KeyEventArgs e)
        {
            var (row, col) = selectedCell;
            switch (e.KeyCode)
            {
                case Keys.Left: col = Math.Max(0, col - 1); break;
                case Keys.Right: col = Math.Min(BOARD_SIZE - 1, col + 1); break;
                case Keys.Up: row = Math.Max(0, row - 1); break;
                case Keys.Down: row = Math.Min(BOARD_SIZE - 1, row + 1); break;
                case Keys.Enter:
                case Keys.Space:
                    BoardPanel_Click(sender, new MouseEventArgs(MouseButtons.Left, 1, MARGIN + col * CELL, MARGIN + row * CELL, 0));
                    break;
                default: return;
            }
            selectedCell = (row, col);
            boardPanel.Invalidate();
            e.SuppressKeyPress = true;
        }

        private void BoardPanel_PreviewKeyDown(object? sender, PreviewKeyDownEventArgs e)
        {
            if (e.KeyCode is Keys.Left or Keys.Right or Keys.Up or Keys.Down) e.IsInputKey = true;
        }

        private void PlaceMove(int r, int c, int p)
        {
            board[r, c] = p;
            lastMove = (r, c);
            boardPanel.Invalidate();
        }

        private bool CheckWin(int r, int c, int p) => CaroEngine.HasFive(board, r, c, p);

        private void UpdateTurnBanner()
        {
            if (gameOver)
            {
                lblTurn.Text = outcome;
                lblTurn.BackColor = ThemeColors.SuccessLight;
                lblTurn.ForeColor = ThemeColors.SuccessText;
                return;
            }
            if (!isSolo && localDisconnected)
            {
                int rem = GameClient.Instance.ReconnectRemainingSeconds;
                lblTurn.Text = rem > 0
                    ? $"Mất kết nối · Tự nối lại phòng ({rem}s)…"
                    : "Mất kết nối · Đang nối lại (90 giây)…";
                lblTurn.BackColor = ThemeColors.WarningLight;
                lblTurn.ForeColor = ThemeColors.WarningText;
                return;
            }
            if (!isSolo && GameClient.Instance.IsRecovering)
            {
                ShowRecoveringBannerOnly(GameClient.Instance.RecoveryStatusMessage);
                return;
            }
            if (isSpectating)
            {
                lblTurn.Text = isPlayerTurn ? $"Lượt của {p1Name} · X" : $"Lượt của {p2Name} · O";
                lblTurn.BackColor = isPlayerTurn ? ThemeColors.PrimaryLight : ThemeColors.SurfaceAlt;
                lblTurn.ForeColor = isPlayerTurn ? ThemeColors.TextOnPrimaryLight : ThemeColors.TextSecondary;
                return;
            }
            if (isPlayerTurn)
            {
                lblTurn.Text = $"Lượt của bạn · {(isFirstPlayer ? "X" : "O")}";
                lblTurn.BackColor = ThemeColors.PrimaryLight;
                lblTurn.ForeColor = ThemeColors.TextOnPrimaryLight;
            }
            else
            {
                lblTurn.Text = isSolo ? "Máy đang suy nghĩ…" : $"Đợi đối thủ · {(isFirstPlayer ? "O" : "X")}";
                lblTurn.BackColor = ThemeColors.SurfaceAlt;
                lblTurn.ForeColor = ThemeColors.TextSecondary;
            }
        }

        private void EndGame(string message)
        {
            if (gameOver) return;
            gameOver = true;
            localDisconnected = false;
            outcome = message;
            gameTimer?.Stop();
            botDelay?.Stop();
            btnSurr.Enabled = false;
            UpdateOnlineActionControls();
            UpdateTurnBanner();
            AddChatMessage("Hệ thống", message);
        }

        private void SendChat()
        {
            if (leaving || onlineDetached) return;
            string msg = txtChat.Text.Trim();
            if (string.IsNullOrEmpty(msg)) return;

            AddChatMessage(p1Name, msg);
            OnChatSent?.Invoke(msg);
            txtChat.Clear();
        }

        public void AddChatMessage(string sender, string message)
        {
            rtbChat.SelectionFont = ThemeColors.FontChatBold;
            rtbChat.SelectionColor = sender is "He thong" or "Hệ thống" ? ThemeColors.Accent : ThemeColors.Primary;
            rtbChat.AppendText($"{sender}: ");

            rtbChat.SelectionFont = ThemeColors.FontChat;
            rtbChat.SelectionColor = ThemeColors.TextPrimary;
            rtbChat.AppendText($"{message}\n");
            rtbChat.ScrollToCaret();
        }

        private void BtnThemeToggle_Click(object? sender, EventArgs e)
        {
            ThemeColors.ToggleTheme();
            ApplyCurrentTheme();
        }

        private void BtnDraw_Click(object? sender, EventArgs e)
        {
            if (isSolo)
            {
                botDelay?.Stop();
                board = new int[BOARD_SIZE, BOARD_SIZE];
                lastMove = null;
                gameOver = false;
                outcome = null;
                isPlayerTurn = isFirstPlayer;
                p1Time = p2Time = 600;
                lblTimerPlayer.Text = lblTimerOpp.Text = "10:00";
                btnSurr.Enabled = true;
                gameTimer?.Start();
                UpdateTurnBanner();
                boardPanel.Invalidate();
                if (!isFirstPlayer) ScheduleBotMove();
                return;
            }
            if (leaving || onlineDetached || isSpectating || gameOver || localDisconnected || GameClient.Instance.IsRecovering) return;
            OnDrawRequest?.Invoke();
            AddChatMessage("Hệ thống", "Bạn đã gửi lời đề nghị cầu hòa.");
        }

        private void BtnSurr_Click(object? sender, EventArgs e)
        {
            if (leaving || onlineDetached || isSpectating || gameOver || (!isSolo && (localDisconnected || GameClient.Instance.IsRecovering))) return;
            var confirm = MessageBox.Show("Ban co chac chan muon dau hang van co Caro nay?", "Xac nhan",
                MessageBoxButtons.YesNo, MessageBoxIcon.Question);
            if (confirm == DialogResult.Yes)
            {
                OnSurrender?.Invoke();
                if (isSolo) EndGame("Ban da dau hang! Doi thu chien thang.");
            }
        }

        private void BtnReconnect_Click(object? sender, EventArgs e)
        {
            if (leaving || onlineDetached || isSolo || gameOver) return;
            lblTurn.Text = "Đang thử kết nối lại phòng chơi…";
            AddChatMessage("Hệ thống", "Đang chủ động kết nối lại tới máy chủ…");
            GameClient.Instance.TriggerReconnectNow(p1Name);
        }

        private async void BtnLeave_Click(object? sender, EventArgs e)
        {
            if (leaving) return;
            leaving = true;
            btnLeave.Enabled = false;
            btnDraw.Enabled = false;
            btnSurr.Enabled = false;
            btnReconnect.Enabled = false;
            txtChat.Enabled = false;
            btnSend.Enabled = false;
            botDelay?.Stop();
            gameTimer?.Stop();
            await LeaveOnlineGameAsync();
            if (IsDisposed) return;
            string lobbyUser = AuthConnection.Player?.Username ?? p1Name;
            int lobbyElo = AuthConnection.Player?.ChessElo ?? p1Elo;
            Program.Context.SwitchTo(new DashboardForm(lobbyUser, lobbyElo));
        }

        private void BtnSend_Click(object? sender, EventArgs e)
        {
            SendChat();
        }

        private void TxtChat_KeyDown(object? sender, KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Enter)
            {
                SendChat();
                e.SuppressKeyPress = true;
            }
        }

        public void ReceiveOpponentMove(int r, int c)
        {
            if (gameOver || isPlayerTurn || IsDisposed) return;
            if (r < 0 || r >= BOARD_SIZE || c < 0 || c >= BOARD_SIZE || board[r, c] != 0) return;

            int opponentPiece = isFirstPlayer ? 2 : 1;
            PlaceMove(r, c, opponentPiece);
            if (CheckWin(r, c, opponentPiece))
            {
                EndGame($"{p2Name} da chien thang!");
                return;
            }

            if (FinishDraw()) return;
            isPlayerTurn = true;
            UpdateTurnBanner();
        }

        private void AttachOnlineGame()
        {
            OnCaroMoveMade += (row, col) => _ = SendOnlineAsync(PacketType.MOVE, $"{row},{col}");
            OnChatSent += message => _ = SendOnlineAsync(PacketType.CHAT, message);
            OnSurrender += () => _ = SendOnlineAsync(PacketType.SURRENDER);
            OnDrawRequest += () => _ = SendOnlineAsync(PacketType.DRAW_REQUEST);
            GameClient.Instance.OnMatchFound += OnlineMatchResumed;
            GameClient.Instance.OnMoveReceived += OnlineMoveReceived;
            GameClient.Instance.OnChatReceived += OnlineChatReceived;
            GameClient.Instance.OnSurrenderReceived += OnlineSurrenderReceived;
            GameClient.Instance.OnDrawRequestReceived += OnlineDrawRequestReceived;
            GameClient.Instance.OnDrawResponseReceived += OnlineDrawResponseReceived;
            GameClient.Instance.OnOpponentLeft += OnlineOpponentLeft;
            GameClient.Instance.OnDisconnected += OnlineDisconnected;
            GameClient.Instance.OnRecoveryFailed += RecoveryFailed;
            GameClient.Instance.OnMatchState += OnlineStateReceived;
            GameClient.Instance.OnRecovering += OnlineRecovering;
            GameClient.Instance.OnErrorReceived += OnlineErrorReceived;
            GameClient.Instance.OnSpectateLeft += OnlineSpectateLeft;
            gameTimer = new System.Windows.Forms.Timer { Interval = 250 };
            gameTimer.Tick += (_, _) => UpdateOnlineClocks();
            gameTimer.Start();
        }

        private async Task SendOnlineAsync(PacketType type, string payload = "")
        {
            try { await GameClient.Instance.SendAsync(new GamePacket(type, GameMode: "CARO", Payload: payload,
                ExpectedRevision: onlineState?.Revision)); }
            catch (IOException) { RunOnUi(() => AddChatMessage("He thong", "Mất kết nối game server.")); }
        }

        private void RunOnUi(Action action)
        {
            if (IsDisposed || !IsHandleCreated) return;
            long connectionVersion = GameClient.Instance.ConnectionVersion;
            BeginInvoke(() => { if (!IsDisposed && !onlineDetached &&
                connectionVersion == GameClient.Instance.ConnectionVersion) action(); });
        }

        private void OnlineMoveReceived(string move) => RunOnUi(() =>
        {
            var parts = move.Split(',');
            if (parts.Length == 2 && int.TryParse(parts[0], out int row) && int.TryParse(parts[1], out int col))
                ReceiveOpponentMove(row, col);
        });
        private void OnlineChatReceived(string sender, string message) => RunOnUi(() => AddChatMessage(sender, message));
        private void OnlineStateReceived(MatchState state, string message) => RunOnUi(() => ApplyOnlineState(state, message));
        private void OnlineRecovering() => RunOnUi(() => ShowRecoveringStatus(GameClient.Instance.RecoveryStatusMessage));
        private void OnlineErrorReceived(string message) => RunOnUi(() =>
        {
            if (!string.IsNullOrWhiteSpace(message))
                AddChatMessage("Hệ thống", $"Lỗi: {message}");
        });

        private void OnlineMatchResumed(string roomId, string opponent, int oppElo, bool isFirst, string gameMode) => RunOnUi(() =>
        {
            if (gameOver || isSpectating || roomId != GameClient.Instance.CurrentRoomId) return;
            if (!string.IsNullOrWhiteSpace(opponent) && opponent != "Opponent")
            {
                p2Name = opponent;
                p2Elo = oppElo;
                UpdatePlayerHeaders();
            }
            if (localDisconnected)
            {
                localDisconnected = false;
                lastRecoveryNotice = string.Empty;
                UpdateOnlineActionControls();
                AddChatMessage("Hệ thống", "Đã kết nối lại phòng chơi thành công! Đang đồng bộ ván đấu…");
            }
        });

        private void OnlineSpectateLeft() => RunOnUi(() =>
        {
            if (!isSpectating || onlineDetached) return;
            onlineDetached = true;
            DetachOnlineEvents();
            gameTimer?.Stop();
            string lobbyUser = AuthConnection.Player?.Username ?? p1Name;
            int lobbyElo = AuthConnection.Player?.ChessElo ?? p1Elo;
            Program.Context.SwitchTo(new DashboardForm(lobbyUser, lobbyElo));
        });

        private void ShowRecoveringBannerOnly(string statusMessage)
        {
            lblTurn.Text = statusMessage.Contains("mất kết nối", StringComparison.OrdinalIgnoreCase)
                ? "Đối thủ mất kết nối · Chờ trở lại (90s)…"
                : statusMessage.Contains("chờ đối thủ", StringComparison.OrdinalIgnoreCase)
                    ? "Đã vào lại phòng · Chờ đối thủ kết nối…"
                    : "Đang chuyển worker · Đồng hồ tạm dừng…";
            lblTurn.BackColor = ThemeColors.Warning;
            lblTurn.ForeColor = Color.White;
        }

        private void ShowRecoveringStatus(string statusMessage)
        {
            if (gameOver) return;
            string notice = string.IsNullOrWhiteSpace(statusMessage)
                ? "Đang khôi phục phòng chơi, đồng hồ tạm dừng…"
                : statusMessage;
            ShowRecoveringBannerOnly(notice);
            UpdateOnlineActionControls();
            if (notice != lastRecoveryNotice)
            {
                lastRecoveryNotice = notice;
                AddChatMessage("Hệ thống", notice);
            }
        }

        private void UpdateOnlineActionControls()
        {
            if (isSolo)
            {
                btnReconnect.Visible = false;
                txtChat.Enabled = false;
                btnSend.Enabled = false;
                return;
            }
            if (isSpectating)
            {
                btnDraw.Visible = false;
                btnSurr.Visible = false;
                btnReconnect.Visible = false;
                txtChat.Enabled = false;
                btnSend.Enabled = false;
                txtChat.PlaceholderText = "Chế độ xem trực tiếp (chỉ xem)";
                return;
            }
            bool showReconnect = localDisconnected && !gameOver;
            btnReconnect.Visible = showReconnect;
            btnDraw.Visible = !showReconnect;
            btnSurr.Visible = !showReconnect;
            bool canAct = !gameOver && !localDisconnected && !GameClient.Instance.IsRecovering;
            btnDraw.Enabled = canAct;
            btnSurr.Enabled = canAct;
            txtChat.Enabled = !localDisconnected;
            btnSend.Enabled = !localDisconnected;
        }

        private void ApplyOnlineState(MatchState state, string message)
        {
            if (onlineState is { } old && (state.Generation < old.Generation || state.Revision < old.Revision)) return;
            if (onlineState?.Moves != state.Moves)
            {
                Array.Clear(board);
                lastMove = null;
                int side = 1;
                foreach (string move in state.Moves.Split(' ', StringSplitOptions.RemoveEmptyEntries))
                {
                    string[] xy = move.Split(',');
                    if (xy.Length != 2 || !int.TryParse(xy[0], out int row) || !int.TryParse(xy[1], out int col) ||
                        row is < 0 or >= BOARD_SIZE || col is < 0 or >= BOARD_SIZE)
                    {
                        EndGame("Không thể đồng bộ bàn cờ.");
                        return;
                    }
                    board[row, col] = side;
                    lastMove = (row, col);
                    side = 3 - side;
                }
                boardPanel.Invalidate();
            }
            bool wasDisconnected = localDisconnected;
            localDisconnected = false;
            if (!GameClient.Instance.IsRecovering) lastRecoveryNotice = string.Empty;
            onlineState = state;
            isPlayerTurn = state.Turn == (isFirstPlayer ? 1 : 2);
            clockSampleAt = System.Diagnostics.Stopwatch.GetTimestamp();
            recoveryFrozenAt = GameClient.Instance.IsRecovering ? state.ObservedAt : null;
            UpdateOnlineActionControls();
            UpdateOnlineClocks();
            if (wasDisconnected && message.Length == 0)
                AddChatMessage("Hệ thống", "Đã kết nối lại phòng chơi. Ván đấu tiếp tục!");
            if (message.Length > 0) AddChatMessage("Hệ thống", message);
            if (state.Result is { } result)
            {
                string prefix = isSpectating
                    ? (result == "DRAW" ? "Hòa" : result == "ABORTED" ? "Trận đã hủy" : result == "FIRST" ? $"{p1Name} thắng" : $"{p2Name} thắng")
                    : (result == "DRAW" ? "Hòa" : result == "ABORTED" ? "Trận đã hủy" : result == (isFirstPlayer ? "FIRST" : "SECOND") ? "Bạn thắng" : "Bạn thua");
                EndGame($"{prefix} · {state.Reason}");
            }
            else if (GameClient.Instance.IsRecovering) ShowRecoveringBannerOnly(GameClient.Instance.RecoveryStatusMessage);
            else UpdateTurnBanner();
        }

        private void UpdateOnlineClocks()
        {
            if (!isSolo && !gameOver && localDisconnected)
            {
                UpdateTurnBanner();
                return;
            }
            if (onlineState is not { } state) return;
            long now;
            if (GameClient.Instance.IsRecovering)
            {
                now = recoveryFrozenAt ??= state.ObservedAt + (long)System.Diagnostics.Stopwatch.GetElapsedTime(clockSampleAt).TotalMilliseconds;
            }
            else
            {
                recoveryFrozenAt = null;
                now = state.ObservedAt + (long)System.Diagnostics.Stopwatch.GetElapsedTime(clockSampleAt).TotalMilliseconds;
            }
            lblTimerPlayer.Text = TimeSpan.FromSeconds((state.Remaining(isFirstPlayer ? 1 : 2, now) + 999) / 1000).ToString(@"mm\:ss");
            lblTimerOpp.Text = TimeSpan.FromSeconds((state.Remaining(isFirstPlayer ? 2 : 1, now) + 999) / 1000).ToString(@"mm\:ss");
        }
        private void OnlineSurrenderReceived(string sender) => RunOnUi(() =>
        {
            string who = string.IsNullOrWhiteSpace(sender) ? (isSpectating ? "Một kỳ thủ" : p2Name) : sender;
            EndGame(isSpectating ? $"{who} đã đầu hàng." : $"{who} đã đầu hàng. Bạn chiến thắng!");
        });
        private void OnlineDrawRequestReceived(string requester) => RunOnUi(() =>
        {
            if (isSpectating) return;
            bool accept = MessageBox.Show($"{p2Name} đề nghị hòa. Bạn đồng ý?", "Đề nghị hòa",
                MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes;
            _ = SendOnlineAsync(PacketType.DRAW_RESPONSE, accept ? "ACCEPT" : "DECLINE");
        });
        private void OnlineDrawResponseReceived(bool accept) => RunOnUi(() =>
        {
            if (accept) EndGame("Hai bên đã đồng ý hòa.");
            else AddChatMessage("Hệ thống", "Đối thủ từ chối hòa.");
        });
        private void OnlineOpponentLeft(string message) => RunOnUi(() =>
            EndGame(string.IsNullOrWhiteSpace(message) ? "Đối thủ đã rời phòng hoặc mất kết nối quá 90 giây." : message));
        private void OnlineDisconnected() => RunOnUi(() =>
        {
            if (gameOver) return;
            if (isSpectating)
            {
                EndGame("Mất kết nối tới máy chủ khi đang xem trận đấu.");
                return;
            }
            bool firstNotice = !localDisconnected;
            localDisconnected = true;
            UpdateOnlineActionControls();
            UpdateTurnBanner();
            if (firstNotice)
                AddChatMessage("Hệ thống", "Mất kết nối mạng! Đồng hồ đã tạm dừng, hệ thống đang tự động kết nối lại phòng chơi (tối đa 90 giây)…");
        });
        private void RecoveryFailed(string message)
        {
            if (IsDisposed || !IsHandleCreated) return;
            long connectionVersion = GameClient.Instance.ConnectionVersion;
            BeginInvoke(() =>
            {
                if (connectionVersion != GameClient.Instance.ConnectionVersion || IsDisposed || onlineDetached) return;
                onlineDetached = true;
                DetachOnlineEvents();
                GameClient.Instance.Disconnect();
                AuthConnection.SessionToken = null;
                AuthConnection.Player = null;
                Program.Context.SwitchTo(new LoginForm("", message));
            });
        }

        private async Task LeaveOnlineGameAsync()
        {
            if (isSolo || onlineDetached) return;
            onlineDetached = true;
            DetachOnlineEvents();
            if (isSpectating) await GameClient.Instance.LeaveSpectateAsync();
            else await GameClient.Instance.LeaveRoomAsync();
        }

        private void DetachOnlineEvents()
        {
            GameClient.Instance.OnMatchFound -= OnlineMatchResumed;
            GameClient.Instance.OnMoveReceived -= OnlineMoveReceived;
            GameClient.Instance.OnChatReceived -= OnlineChatReceived;
            GameClient.Instance.OnSurrenderReceived -= OnlineSurrenderReceived;
            GameClient.Instance.OnDrawRequestReceived -= OnlineDrawRequestReceived;
            GameClient.Instance.OnDrawResponseReceived -= OnlineDrawResponseReceived;
            GameClient.Instance.OnOpponentLeft -= OnlineOpponentLeft;
            GameClient.Instance.OnDisconnected -= OnlineDisconnected;
            GameClient.Instance.OnMatchState -= OnlineStateReceived;
            GameClient.Instance.OnRecovering -= OnlineRecovering;
            GameClient.Instance.OnRecoveryFailed -= RecoveryFailed;
            GameClient.Instance.OnErrorReceived -= OnlineErrorReceived;
            GameClient.Instance.OnSpectateLeft -= OnlineSpectateLeft;
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            _ = LeaveOnlineGameAsync();
            base.OnFormClosed(e);
        }
    }
}
