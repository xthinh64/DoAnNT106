using Chess;
using OnlineChessGame.Chess;
using OnlineChessGame.Network;

namespace OnlineChessGame
{
    public partial class ChessBoardForm : Form
    {
        // === Hằng số kích thước bàn cờ ===
        private const int BOARD_SIZE = 8;
        private const int CELL = 68;
        private const int MARGIN = 36;
        private const int BOARD_PX = BOARD_SIZE * CELL + MARGIN * 2; // 616 px

        // === Trạng thái ván cờ ===
        // 0: trống
        // 1..6: Trắng (1=Tốt, 2=Mã, 3=Tượng, 4=Xe, 5=Hậu, 6=Vua)
        // -1..-6: Đen (-1=Tốt, -2=Mã, -3=Tượng, -4=Xe, -5=Hậu, -6=Vua)
        private int[,] board = new int[BOARD_SIZE, BOARD_SIZE];
        private (int r, int c)? selectedSquare = null;
        private List<(int r, int c)> validMoves = new();
        private (int r, int c)? lastMoveFrom = null;
        private (int r, int c)? lastMoveTo = null;

        private bool isWhiteTurn = true; // Trắng đi trước
        private bool gameOver = false;
        private bool isSolo = true;
        private bool isFirstPlayer = true;
        private bool isSpectating = false;
        private bool localDisconnected = false;
        private string lastRecoveryNotice = string.Empty;
        private bool onlineDetached;
        private bool leaving;
        private bool botThinking;

        private bool IsBoardFlipped => !isFirstPlayer && !isSpectating;
        private bool engineWarningShown;
        private ChessGameState chessState = new();
        private MatchState? onlineState;
        private long clockSampleAt;
        private ChessDifficulty difficulty = ChessDifficulty.Medium;
        private StockfishClient? stockfish;
        private bool useLocalEngine;
        private readonly CancellationTokenSource lifetimeCancellation = new();
        private bool engineResourcesDisposed;
        private IReadOnlyList<string> selectedLegalMoves = Array.Empty<string>();

        // Thông tin người chơi
        private string p1Name = "Kỳ thủ VN";
        private string p2Name = "Computer Chess";
        private int p1Elo = 1200;
        private int p2Elo = 1250;
        private List<int> p1Captured = new();
        private List<int> p2Captured = new();

        // Đồng hồ đếm ngược
        private int p1Time = 600;
        private int p2Time = 600;
        private long? recoveryFrozenAt;
        private System.Windows.Forms.Timer? gameTimer;

        // === EVENT: Network Hooks sẵn sàng nối Socket TCP ===
        public event Action<int, int, int, int>? OnChessMoveMade;
        public event Action<string>? OnChessUciMoveMade;
        public event Action<string>? OnChatSent;
        public event Action? OnSurrender;
        public event Action? OnDrawRequest;

        /// <summary>
        /// Constructor không tham số bắt buộc cho Visual Studio Designer
        /// </summary>
        public ChessBoardForm()
        {
            InitializeComponent();
            EnableDoubleBuffering(boardPanel);
            WireVisualPolish();
            SetupInitialBoard();
            ApplyCurrentTheme();
            Disposed += (_, _) =>
            {
                _ = LeaveOnlineGameAsync();
                gameTimer?.Dispose();
                DisposeEngineResources();
            };
        }

        public ChessBoardForm(
            string p1,
            int elo1,
            string p2,
            int elo2,
            bool isSolo,
            ChessDifficulty? difficulty = null,
            bool isFirstPlayer = true,
            bool isSpectating = false) : this()
        {
            this.p1Name = p1;
            this.p1Elo = elo1;
            this.p2Name = p2;
            this.p2Elo = elo2;
            this.isSolo = isSolo;
            this.isSpectating = !isSolo && isSpectating;
            this.isFirstPlayer = this.isSpectating || isFirstPlayer;
            this.difficulty = difficulty ?? ChessDifficulty.Medium;

            UpdatePlayerHeaders();
            UpdateOnlineActionControls();
            if (isSolo) StartGameTimer();
            else
            {
                lblTimerPlayer.Text = lblTimerOpp.Text = "--:--";
                AttachOnlineGame();
            }
        }

        private async void ChessBoardForm_Load(object? sender, EventArgs e)
        {
            UpdatePlayerHeaders();
            ApplyCardRegions();
            UpdateOnlineActionControls();
            UpdateActionButtonStyles();
            if (isSpectating)
                AddChatMessage("Hệ thống", $"Đang xem trực tiếp ván Cờ vua: {p1Name} (Trắng) vs {p2Name} (Đen).");
            else if (!isSolo && GameClient.Instance.IsResumedMatch)
                AddChatMessage("Hệ thống", "Đã khôi phục kết nối — bạn đã trở lại phòng chơi! Thế cờ và đồng hồ được giữ nguyên.");
            else
                AddChatMessage("Hệ thống", $"Trận đấu Cờ vua đã bắt đầu. Bạn cầm {(isFirstPlayer ? "Quân Trắng (đi trước)" : "Quân Đen — bàn cờ đã xoay theo hướng Quân Đen")}.");

            if (isSolo)
                await EnsureStockfishReadyAsync(showError: true);
            else
            {
                if (GameClient.Instance.CurrentMatchState is { } state)
                    ApplyOnlineState(state, "");
                if (GameClient.Instance.IsRecovering)
                    ShowRecoveringStatus(GameClient.Instance.RecoveryStatusMessage);
            }
        }

        private static void EnableDoubleBuffering(Control c)
        {
            typeof(Control).InvokeMember("DoubleBuffered",
                System.Reflection.BindingFlags.SetProperty | System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic,
                null, c, new object[] { true });
        }

        private void SetupInitialBoard()
        {
            SyncBoardFromFen();
            gameOver = false;
        }

        private void UpdatePlayerHeaders()
        {
            string init1 = string.IsNullOrEmpty(p1Name) ? "P" : p1Name[..1].ToUpper();
            string init2 = string.IsNullOrEmpty(p2Name) ? "C" : p2Name[..1].ToUpper();

            lblAvatarPlayer.Text = init1;
            lblNamePlayer.Text = $"{p1Name} · {(isFirstPlayer ? "Quân Trắng" : "Quân Đen")}";
            lblEloPlayer.Text = $"Elo: {p1Elo}";

            lblAvatarOpp.Text = init2;
            lblNameOpp.Text = $"{p2Name} · {(isFirstPlayer ? "Quân Đen" : "Quân Trắng")}";
            lblEloOpp.Text = $"Elo: {p2Elo}";

            UpdateCapturedDisplays();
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

            UIHelper.ApplyRoundedRegion(lblAvatarOpp, 23);
            UIHelper.ApplyRoundedRegion(lblAvatarPlayer, 23);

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
                UIHelper.StyleButton(btnDraw, ThemeColors.WarningLight, ThemeColors.WarningText, ThemeColors.Warning);
            else
                UIHelper.StyleButton(btnDraw, ThemeColors.SurfaceAlt, ThemeColors.TextSecondary, ThemeColors.Border);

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
            boardPanel.BackColor = ThemeColors.Surface;

            cardOpp.BackColor = ThemeColors.Surface;
            lblNameOpp.ForeColor = ThemeColors.TextPrimary;
            lblEloOpp.ForeColor = ThemeColors.TextSecondary;
            lblCapturedOpp.ForeColor = ThemeColors.TextSecondary;
            lblAvatarOpp.BackColor = ThemeColors.SurfaceAlt;
            lblAvatarOpp.ForeColor = ThemeColors.TextSecondary;
            pnlTimerOpp.BackColor = ThemeColors.SurfaceAlt;
            lblTimerOpp.ForeColor = ThemeColors.TextPrimary;

            cardPlayer.BackColor = ThemeColors.Surface;
            lblNamePlayer.ForeColor = ThemeColors.TextPrimary;
            lblEloPlayer.ForeColor = ThemeColors.TextSecondary;
            lblCapturedPlayer.ForeColor = ThemeColors.TextSecondary;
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

                if (isWhiteTurn)
                {
                    if (p1Time > 0) p1Time--;
                    lblTimerPlayer.Text = $"{p1Time / 60:D2}:{p1Time % 60:D2}";
                    if (p1Time <= 0) EndGame("Hết giờ! Quân Đen đã thắng.");
                }
                else
                {
                    if (p2Time > 0) p2Time--;
                    lblTimerOpp.Text = $"{p2Time / 60:D2}:{p2Time % 60:D2}";
                    if (p2Time <= 0) EndGame("Hết giờ! Quân Trắng đã thắng.");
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

            // Tọa độ File a..h và Rank 1..8 (tự động lật 180 độ khi người chơi cầm Quân Đen)
            bool flipped = IsBoardFlipped;
            using var coordBrush = new SolidBrush(ThemeColors.ChessCoordText);
            for (int i = 0; i < BOARD_SIZE; i++)
            {
                var (rankRow, fileCol) = ChessGameState.DisplayToBoard(i, i, flipped);
                char fileChar = (char)('a' + fileCol);
                int cx = MARGIN + i * CELL + CELL / 2;
                var sizeF = g.MeasureString(fileChar.ToString(), ThemeColors.FontBoardCoord);
                g.DrawString(fileChar.ToString(), ThemeColors.FontBoardCoord, coordBrush, cx - sizeF.Width / 2, 10);
                g.DrawString(fileChar.ToString(), ThemeColors.FontBoardCoord, coordBrush, cx - sizeF.Width / 2, BOARD_PX - 24);

                string rankStr = (8 - rankRow).ToString();
                int cy = MARGIN + i * CELL + CELL / 2;
                var sizeR = g.MeasureString(rankStr, ThemeColors.FontBoardCoord);
                g.DrawString(rankStr, ThemeColors.FontBoardCoord, coordBrush, 12 - sizeR.Width / 2, cy - sizeR.Height / 2);
                g.DrawString(rankStr, ThemeColors.FontBoardCoord, coordBrush, BOARD_PX - 22, cy - sizeR.Height / 2);
            }

            // Vẽ các ô cờ so le 8x8
            using var brushLight = new SolidBrush(ThemeColors.ChessSquareLight);
            using var brushDark = new SolidBrush(ThemeColors.ChessSquareDark);
            using var brushHighlight = new SolidBrush(Color.FromArgb(160, ThemeColors.ChessHighlight));
            using var brushLastMove = new SolidBrush(Color.FromArgb(90, ThemeColors.Accent));

            for (int r = 0; r < BOARD_SIZE; r++)
            {
                for (int c = 0; c < BOARD_SIZE; c++)
                {
                    var (dr, dc) = ChessGameState.BoardToDisplay(r, c, flipped);
                    int x = MARGIN + dc * CELL;
                    int y = MARGIN + dr * CELL;
                    var squareRect = new Rectangle(x, y, CELL, CELL);

                    bool isLight = (r + c) % 2 == 0;
                    g.FillRectangle(isLight ? brushLight : brushDark, squareRect);

                    if ((lastMoveFrom.HasValue && lastMoveFrom.Value.r == r && lastMoveFrom.Value.c == c) ||
                        (lastMoveTo.HasValue && lastMoveTo.Value.r == r && lastMoveTo.Value.c == c))
                    {
                        g.FillRectangle(brushLastMove, squareRect);
                    }

                    if (selectedSquare.HasValue && selectedSquare.Value.r == r && selectedSquare.Value.c == c)
                    {
                        g.FillRectangle(brushHighlight, squareRect);
                        using var penSel = new Pen(ThemeColors.ChessHighlight, 3f);
                        g.DrawRectangle(penSel, x + 1, y + 1, CELL - 2, CELL - 2);
                    }

                    if (validMoves.Contains((r, c)))
                    {
                        int dotSize = board[r, c] != 0 ? CELL - 12 : 20;
                        int dx = x + (CELL - dotSize) / 2;
                        int dy = y + (CELL - dotSize) / 2;

                        if (board[r, c] != 0)
                        {
                            using var penTarget = new Pen(ThemeColors.ChessTargetDot, 3.5f);
                            g.DrawEllipse(penTarget, dx, dy, dotSize, dotSize);
                        }
                        else
                        {
                            using var brushTarget = new SolidBrush(ThemeColors.ChessTargetDot);
                            g.FillEllipse(brushTarget, dx, dy, dotSize, dotSize);
                        }
                    }

                    int piece = board[r, c];
                    if (piece != 0)
                    {
                        DrawChessPiece(g, piece, squareRect);
                    }
                }
            }
        }

        private void DrawChessPiece(Graphics g, int piece, Rectangle squareRect)
        {
            string symbol = GetPieceSymbol(piece);
            bool isWhite = piece > 0;

            using var sf = new StringFormat
            {
                Alignment = StringAlignment.Center,
                LineAlignment = StringAlignment.Center
            };

            using var shadowBrush = new SolidBrush(Color.FromArgb(70, 0, 0, 0));
            var shadowRect = new Rectangle(squareRect.X + 2, squareRect.Y + 3, squareRect.Width, squareRect.Height);
            g.DrawString(symbol, ThemeColors.FontChessPiece, shadowBrush, shadowRect, sf);

            Color pieceColor = isWhite ? ThemeColors.ChessPieceWhiteFill : ThemeColors.ChessPieceBlackFill;
            using var pieceBrush = new SolidBrush(pieceColor);
            g.DrawString(symbol, ThemeColors.FontChessPiece, pieceBrush, squareRect, sf);

            Color outlineColor = isWhite ? ThemeColors.ChessPieceWhiteStroke : ThemeColors.ChessPieceBlackStroke;
            using var outlinePen = new Pen(outlineColor, 1.2f);
            using var path = new System.Drawing.Drawing2D.GraphicsPath();
            path.AddString(symbol, ThemeColors.FontChessPiece.FontFamily, (int)FontStyle.Bold, 38F, squareRect, sf);
            g.DrawPath(outlinePen, path);
        }

        private string GetPieceSymbol(int piece)
        {
            return Math.Abs(piece) switch
            {
                6 => "♚",
                5 => "♛",
                4 => "♜",
                3 => "♝",
                2 => "♞",
                1 => "♟",
                _ => ""
            };
        }

        private void BoardPanel_Click(object? sender, MouseEventArgs e)
        {
            if (leaving || onlineDetached || isSpectating || gameOver || botThinking || !isSolo && (localDisconnected || onlineState is null || GameClient.Instance.IsRecovering)) return;
            if (isSolo ? !isWhiteTurn : isWhiteTurn != isFirstPlayer) return;
            if (e.X < MARGIN || e.Y < MARGIN) return;

            int displayCol = (e.X - MARGIN) / CELL;
            int displayRow = (e.Y - MARGIN) / CELL;

            if (displayRow < 0 || displayRow >= BOARD_SIZE || displayCol < 0 || displayCol >= BOARD_SIZE) return;
            var (row, col) = ChessGameState.DisplayToBoard(displayRow, displayCol, IsBoardFlipped);

            if (selectedSquare.HasValue && validMoves.Contains((row, col)))
            {
                ExecuteMove(selectedSquare.Value.r, selectedSquare.Value.c, row, col);
                return;
            }

            int piece = board[row, col];
            bool isMyPiece = isWhiteTurn ? (piece > 0) : (piece < 0);

            if (isMyPiece)
            {
                selectedSquare = (row, col);
                selectedLegalMoves = chessState.GetLegalMovesFrom(row, col);
                validMoves = selectedLegalMoves
                    .Select(move => ChessGameState.SquareToCoordinates(move.AsSpan(2, 2)))
                    .Select(position => (position.Row, position.Column))
                    .Distinct()
                    .ToList();
                boardPanel.Invalidate();
            }
            else
            {
                selectedSquare = null;
                selectedLegalMoves = Array.Empty<string>();
                validMoves.Clear();
                boardPanel.Invalidate();
            }
        }

        private void ExecuteMove(int fr, int fc, int tr, int tc)
        {
            string destination = ChessGameState.CoordinatesToSquare(tr, tc);
            var candidates = selectedLegalMoves
                .Where(move => move.AsSpan(2, 2).SequenceEqual(destination))
                .ToArray();

            if (candidates.Length == 0)
                candidates = chessState.GetLegalMovesFrom(fr, fc)
                    .Where(move => move.AsSpan(2, 2).SequenceEqual(destination))
                    .ToArray();

            string? uciMove = candidates.FirstOrDefault();
            if (candidates.Length > 1 && candidates.Any(move => move.Length == 5))
            {
                using var dialog = new PromotionDialog();
                if (dialog.ShowDialog(this) != DialogResult.OK || dialog.SelectedPiece is null)
                    return;
                uciMove = candidates.FirstOrDefault(move => move.Length == 5 && move[4] == dialog.SelectedPiece);
            }

            if (uciMove is null) return;
            if (isSolo) ApplyUciMove(uciMove, notifyNetwork: true);
            else _ = SendOnlineAsync(PacketType.MOVE, uciMove);
        }

        private async Task BotChessMoveAsync()
        {
            if (gameOver || isWhiteTurn || botThinking)
                return;

            botThinking = true;
            UpdateTurnBanner();
            try
            {
                if (!await EnsureStockfishReadyAsync(showError: true))
                    return;

                using var timeout = CancellationTokenSource.CreateLinkedTokenSource(lifetimeCancellation.Token);
                timeout.CancelAfter(TimeSpan.FromSeconds(15));
                string fen = chessState.Fen;
                string bestMove = useLocalEngine
                    ? await Task.Run(() => LocalChessEngine.ChooseMove(fen, difficulty, timeout.Token), timeout.Token)
                    : await stockfish!.GetBestMoveAsync(fen, timeout.Token);
                if (gameOver || lifetimeCancellation.IsCancellationRequested) return;
                ApplyUciMove(bestMove, notifyNetwork: false);
            }
            catch (OperationCanceledException) when (lifetimeCancellation.IsCancellationRequested)
            {
                // Form đang đóng hoặc người dùng đã rời ván.
            }
            catch (OperationCanceledException)
            {
                ShowEngineError("Stockfish đã suy nghĩ quá thời gian cho phép.");
            }
            catch (Exception exception)
            {
                ShowEngineError($"Stockfish không thể tính nước đi: {exception.Message}");
            }
            finally
            {
                botThinking = false;
                if (!gameOver && !IsDisposed && !Disposing)
                    UpdateTurnBanner();
            }
        }

        private void ApplyUciMove(string uciMove, bool notifyNetwork)
        {
            if (!chessState.TryApplyMove(uciMove, out string error))
            {
                MessageBox.Show(error, "Nước đi không hợp lệ", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            var from = ChessGameState.SquareToCoordinates(uciMove.AsSpan(0, 2));
            var to = ChessGameState.SquareToCoordinates(uciMove.AsSpan(2, 2));
            lastMoveFrom = (from.Row, from.Column);
            lastMoveTo = (to.Row, to.Column);
            selectedSquare = null;
            selectedLegalMoves = Array.Empty<string>();
            validMoves.Clear();

            SyncBoardFromFen();
            boardPanel.Invalidate();

            if (notifyNetwork)
            {
                OnChessMoveMade?.Invoke(from.Row, from.Column, to.Row, to.Column);
                OnChessUciMoveMade?.Invoke(uciMove);
            }

            if (HandleChessEndGame())
                return;

            UpdateTurnBanner();
            if (isSolo && !isWhiteTurn)
                _ = BotChessMoveAsync();
        }

        private void SyncBoardFromFen()
        {
            Array.Clear(board);
            string[] fields = chessState.Fen.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            string[] ranks = fields[0].Split('/');

            for (int row = 0; row < BOARD_SIZE; row++)
            {
                int column = 0;
                foreach (char symbol in ranks[row])
                {
                    if (char.IsDigit(symbol))
                    {
                        column += symbol - '0';
                        continue;
                    }

                    int piece = char.ToLowerInvariant(symbol) switch
                    {
                        'p' => 1,
                        'n' => 2,
                        'b' => 3,
                        'r' => 4,
                        'q' => 5,
                        'k' => 6,
                        _ => 0
                    };
                    board[row, column++] = char.IsUpper(symbol) ? piece : -piece;
                }
            }

            isWhiteTurn = chessState.WhiteToMove;
            RebuildCapturedPieces();
        }

        private void RebuildCapturedPieces()
        {
            p1Captured.Clear();
            p2Captured.Clear();
            p1Captured.AddRange(chessState.CapturedBlackPieces.Select(piece => -FenPieceToValue(piece)));
            p2Captured.AddRange(chessState.CapturedWhitePieces.Select(FenPieceToValue));
            UpdateCapturedDisplays();
        }

        private static int FenPieceToValue(char piece) => char.ToLowerInvariant(piece) switch
        {
            'p' => 1,
            'n' => 2,
            'b' => 3,
            'r' => 4,
            'q' => 5,
            'k' => 6,
            _ => 0
        };

        private bool HandleChessEndGame()
        {
            if (!chessState.IsEndGame || chessState.EndgameType is null)
                return false;

            string message = chessState.EndgameType.Value switch
            {
                EndgameType.Checkmate => chessState.WhiteWon == isFirstPlayer
                    ? $"Chiếu bí! {p1Name} chiến thắng."
                    : $"Chiếu bí! {p2Name} chiến thắng.",
                EndgameType.Stalemate => "Hòa cờ do bên đến lượt không còn nước đi hợp lệ.",
                EndgameType.InsufficientMaterial => "Hòa cờ do không đủ lực lượng để chiếu bí.",
                EndgameType.FiftyMoveRule => "Hòa cờ theo luật 50 nước.",
                EndgameType.Repetition => "Hòa cờ do thế cờ lặp lại ba lần.",
                EndgameType.DrawDeclared => "Hai bên đã đồng ý hòa.",
                _ => "Ván cờ đã kết thúc."
            };
            EndGame(message);
            return true;
        }

        private async Task<bool> EnsureStockfishReadyAsync(bool showError)
        {
            if (!isSolo)
                return false;

            if (useLocalEngine || stockfish is not null)
                return true;

            string? executable = StockfishClient.FindExecutable();
            if (executable is null)
            {
                useLocalEngine = true;
                AddChatMessage("Hệ thống", $"Máy chơi cục bộ ở mức {difficulty.DisplayName}.");
                return true;
            }

            try
            {
                stockfish = new StockfishClient(executable, difficulty);
                await stockfish.InitializeAsync(lifetimeCancellation.Token);
                AddChatMessage("Hệ thống", $"Stockfish đã sẵn sàng ở mức {difficulty.DisplayName}.");
                return true;
            }
            catch (OperationCanceledException) when (lifetimeCancellation.IsCancellationRequested)
            {
                stockfish?.Dispose();
                stockfish = null;
                return false;
            }
            catch (Exception exception)
            {
                stockfish?.Dispose();
                stockfish = null;
                if (showError)
                    ShowEngineError($"Không thể khởi động Stockfish: {exception.Message}");
                return false;
            }
        }

        private void ShowEngineError(string message)
        {
            if (engineWarningShown)
                return;
            engineWarningShown = true;
            AddChatMessage("Hệ thống", message);
            MessageBox.Show(message, "Lỗi Stockfish", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }

        private void UpdateTurnBanner()
        {
            if (gameOver) return;
            if (!isSolo && localDisconnected)
            {
                int rem = GameClient.Instance.ReconnectRemainingSeconds;
                lblTurn.Text = rem > 0
                    ? $"Mất kết nối · Tự nối lại phòng ({rem}s)…"
                    : "Mất kết nối · Đang nối lại (90 giây)…";
                lblTurn.BackColor = ThemeColors.Warning;
                lblTurn.ForeColor = Color.White;
                return;
            }
            if (!isSolo && GameClient.Instance.IsRecovering)
            {
                ShowRecoveringBannerOnly(GameClient.Instance.RecoveryStatusMessage);
                return;
            }
            if (botThinking)
            {
                lblTurn.Text = $"STOCKFISH ({difficulty.DisplayName.ToUpperInvariant()}) ĐANG SUY NGHĨ...";
                lblTurn.BackColor = ThemeColors.SurfaceAlt;
                lblTurn.ForeColor = ThemeColors.Accent;
                return;
            }

            string whiteActor = isSpectating ? p1Name.ToUpperInvariant() : (isFirstPlayer ? "BẠN" : p2Name.ToUpperInvariant());
            string blackActor = isSpectating ? p2Name.ToUpperInvariant() : (isFirstPlayer ? p2Name.ToUpperInvariant() : "BẠN");
            if (isWhiteTurn)
            {
                lblTurn.Text = chessState.InCheck ? $"LƯỢT CỦA TRẮNG ({whiteActor}) — ĐANG BỊ CHIẾU" : $"LƯỢT CỦA TRẮNG ({whiteActor})";
                lblTurn.BackColor = chessState.InCheck ? ThemeColors.DangerLight : ThemeColors.PrimaryLight;
                lblTurn.ForeColor = chessState.InCheck ? ThemeColors.DangerText : ThemeColors.TextOnPrimaryLight;
            }
            else
            {
                lblTurn.Text = chessState.InCheck
                    ? $"LƯỢT CỦA ĐEN ({blackActor}) — ĐANG BỊ CHIẾU"
                    : $"LƯỢT CỦA ĐEN ({blackActor})";
                lblTurn.BackColor = chessState.InCheck ? ThemeColors.DangerLight : ThemeColors.SurfaceAlt;
                lblTurn.ForeColor = chessState.InCheck ? ThemeColors.DangerText : ThemeColors.TextSecondary;
            }
        }

        private void UpdateCapturedDisplays()
        {
            string p1Text = string.Join(" ", p1Captured.Select(GetPieceSymbol));
            string p2Text = string.Join(" ", p2Captured.Select(GetPieceSymbol));
            if (!isFirstPlayer) (p1Text, p2Text) = (p2Text, p1Text);
            lblCapturedPlayer.Text = "Quân bắt: " + (string.IsNullOrEmpty(p1Text) ? "chưa có" : p1Text);
            lblCapturedOpp.Text = "Quân bắt: " + (string.IsNullOrEmpty(p2Text) ? "chưa có" : p2Text);
        }

        private void EndGame(string message)
        {
            if (gameOver) return;
            gameOver = true;
            localDisconnected = false;
            gameTimer?.Stop();
            UpdateOnlineActionControls();

            lblTurn.Text = message;
            lblTurn.BackColor = ThemeColors.SuccessLight;
            lblTurn.ForeColor = ThemeColors.SuccessText;

            AddChatMessage("Hệ thống", message);
            if (!isSpectating)
                MessageBox.Show(message, "Kết thúc ván Cờ vua", MessageBoxButtons.OK, MessageBoxIcon.Information);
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
            if (leaving || onlineDetached || isSolo || isSpectating || gameOver || localDisconnected || GameClient.Instance.IsRecovering) return;
            OnDrawRequest?.Invoke();
            AddChatMessage("Hệ thống", "Bạn đã gửi lời đề nghị cầu hòa.");
        }

        private void BtnSurr_Click(object? sender, EventArgs e)
        {
            if (leaving || onlineDetached || isSpectating || gameOver || (!isSolo && (localDisconnected || GameClient.Instance.IsRecovering))) return;
            var confirm = MessageBox.Show("Ban co chac chan muon dau hang van dau nay?", "Xac nhan",
                MessageBoxButtons.YesNo, MessageBoxIcon.Question);
            if (confirm == DialogResult.Yes)
            {
                OnSurrender?.Invoke();
                if (isSolo) EndGame("Bạn đã đầu hàng! Đối thủ chiến thắng.");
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
            gameTimer?.Stop();
            DisposeEngineResources();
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

        public void ReceiveOpponentMove(int fr, int fc, int tr, int tc)
        {
            if (gameOver || (isSolo ? isWhiteTurn : isWhiteTurn == isFirstPlayer)) return;
            string destination = ChessGameState.CoordinatesToSquare(tr, tc);
            string? uciMove = chessState.GetLegalMovesFrom(fr, fc)
                .Where(move => move.AsSpan(2, 2).SequenceEqual(destination))
                .OrderByDescending(move => move.EndsWith('q'))
                .FirstOrDefault();
            if (uciMove is not null)
                ApplyUciMove(uciMove, notifyNetwork: false);
        }

        public void ReceiveOpponentMove(string uciMove)
        {
            if (gameOver || (isSolo ? isWhiteTurn : isWhiteTurn == isFirstPlayer)) return;
            ApplyUciMove(uciMove, notifyNetwork: false);
        }

        private void AttachOnlineGame()
        {
            OnChessUciMoveMade += move => _ = SendOnlineAsync(PacketType.MOVE, move);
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
            try { await GameClient.Instance.SendAsync(new GamePacket(type, GameMode: "CHESS", Payload: payload,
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

        private void OnlineMoveReceived(string move) => RunOnUi(() => ReceiveOpponentMove(move));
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
            DisposeEngineResources();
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
                var restored = new ChessGameState();
                foreach (var move in state.Moves.Split(' ', StringSplitOptions.RemoveEmptyEntries))
                {
                    if (!restored.TryApplyMove(move, out _)) { EndGame("Không thể đồng bộ bàn cờ."); return; }
                    lastMoveFrom = ChessGameState.SquareToCoordinates(move.AsSpan(0, 2));
                    lastMoveTo = ChessGameState.SquareToCoordinates(move.AsSpan(2, 2));
                }
                chessState = restored;
                selectedSquare = null;
                selectedLegalMoves = Array.Empty<string>();
                validMoves.Clear();
                SyncBoardFromFen();
                boardPanel.Invalidate();
            }
            bool wasDisconnected = localDisconnected;
            localDisconnected = false;
            if (!GameClient.Instance.IsRecovering) lastRecoveryNotice = string.Empty;
            onlineState = state;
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
        private void OnlineChatReceived(string sender, string message) => RunOnUi(() => AddChatMessage(sender, message));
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
            DisposeEngineResources();
            base.OnFormClosed(e);
        }

        private void DisposeEngineResources()
        {
            if (engineResourcesDisposed)
                return;
            engineResourcesDisposed = true;
            lifetimeCancellation.Cancel();
            stockfish?.Dispose();
            lifetimeCancellation.Dispose();
        }
    }
}
