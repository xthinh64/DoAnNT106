namespace OnlineChessGame
{
    partial class DashboardForm
    {
        private System.ComponentModel.IContainer components = null;

        protected override void Dispose(bool disposing)
        {
            if (disposing && (components != null))
            {
                components.Dispose();
            }
            base.Dispose(disposing);
        }

        #region Windows Form Designer generated code

        private void InitializeComponent()
        {
            this.header = new System.Windows.Forms.Panel();
            this.lblAvatar = new System.Windows.Forms.Label();
            this.lblName = new System.Windows.Forms.Label();
            this.pnlElo = new System.Windows.Forms.Panel();
            this.lblElo = new System.Windows.Forms.Label();
            this.btnThemeToggle = new System.Windows.Forms.Button();
            this.btnLogout = new System.Windows.Forms.Button();
            this.lblModeHeader = new System.Windows.Forms.Label();
            this.cardChess = new System.Windows.Forms.Panel();
            this.pnlTagChess = new System.Windows.Forms.Panel();
            this.lblTagChess = new System.Windows.Forms.Label();
            this.lblTitleChess = new System.Windows.Forms.Label();
            this.lblDescChess = new System.Windows.Forms.Label();
            this.btnSoloChess = new System.Windows.Forms.Button();
            this.btnRankedChess = new System.Windows.Forms.Button();
            this.cardCaro = new System.Windows.Forms.Panel();
            this.pnlTagCaro = new System.Windows.Forms.Panel();
            this.lblTagCaro = new System.Windows.Forms.Label();
            this.lblTitleCaro = new System.Windows.Forms.Label();
            this.lblDescCaro = new System.Windows.Forms.Label();
            this.btnSoloCaro = new System.Windows.Forms.Button();
            this.btnRankedCaro = new System.Windows.Forms.Button();
            this.queuePanel = new System.Windows.Forms.Panel();
            this.lblQueueStatus = new System.Windows.Forms.Label();
            this.lblQueueTimer = new System.Windows.Forms.Label();
            this.pbQueue = new System.Windows.Forms.ProgressBar();
            this.btnCancelQueue = new System.Windows.Forms.Button();
            this.lblRoomsHeader = new System.Windows.Forms.Label();
            this.lblRoomsStatus = new System.Windows.Forms.Label();
            this.btnReconnectLobby = new System.Windows.Forms.Button();
            this.btnRefreshRooms = new System.Windows.Forms.Button();
            this.btnSpectateRoom = new System.Windows.Forms.Button();
            this.cardRooms = new System.Windows.Forms.Panel();
            this.dgvActiveRooms = new System.Windows.Forms.DataGridView();
            this.lblRoomsEmpty = new System.Windows.Forms.Label();
            this.lblLeaderboardHeader = new System.Windows.Forms.Label();
            this.btnLbChess = new System.Windows.Forms.Button();
            this.btnLbCaro = new System.Windows.Forms.Button();
            this.btnLbAll = new System.Windows.Forms.Button();
            this.cardLeaderboard = new System.Windows.Forms.Panel();
            this.dgvLeaderboard = new System.Windows.Forms.DataGridView();
            this.lblLeaderboardEmpty = new System.Windows.Forms.Label();
            this.lblGuideHeader = new System.Windows.Forms.Label();
            this.cardGuide = new System.Windows.Forms.Panel();
            this.lblGuideTitle = new System.Windows.Forms.Label();
            this.lblGuideBody = new System.Windows.Forms.Label();
            this.header.SuspendLayout();
            this.pnlElo.SuspendLayout();
            this.cardChess.SuspendLayout();
            this.pnlTagChess.SuspendLayout();
            this.cardCaro.SuspendLayout();
            this.pnlTagCaro.SuspendLayout();
            this.queuePanel.SuspendLayout();
            this.cardRooms.SuspendLayout();
            ((System.ComponentModel.ISupportInitialize)(this.dgvActiveRooms)).BeginInit();
            this.cardLeaderboard.SuspendLayout();
            ((System.ComponentModel.ISupportInitialize)(this.dgvLeaderboard)).BeginInit();
            this.SuspendLayout();
            //
            // header
            //
            this.header.BackColor = System.Drawing.Color.FromArgb(37, 99, 235);
            this.header.Controls.Add(this.btnLogout);
            this.header.Controls.Add(this.btnThemeToggle);
            this.header.Controls.Add(this.pnlElo);
            this.header.Controls.Add(this.lblName);
            this.header.Controls.Add(this.lblAvatar);
            this.header.Dock = System.Windows.Forms.DockStyle.Top;
            this.header.Location = new System.Drawing.Point(0, 0);
            this.header.Name = "header";
            this.header.Size = new System.Drawing.Size(1120, 88);
            this.header.TabIndex = 0;
            //
            // lblAvatar
            //
            this.lblAvatar.BackColor = System.Drawing.Color.White;
            this.lblAvatar.Font = new System.Drawing.Font("Segoe UI", 16F, System.Drawing.FontStyle.Bold);
            this.lblAvatar.ForeColor = System.Drawing.Color.FromArgb(37, 99, 235);
            this.lblAvatar.Location = new System.Drawing.Point(28, 15);
            this.lblAvatar.Name = "lblAvatar";
            this.lblAvatar.Size = new System.Drawing.Size(46, 46);
            this.lblAvatar.TabIndex = 0;
            this.lblAvatar.Text = "P";
            this.lblAvatar.TextAlign = System.Drawing.ContentAlignment.MiddleCenter;
            //
            // lblName
            //
            this.lblName.AutoSize = false;
            this.lblName.Font = new System.Drawing.Font("Segoe UI Semibold", 13F, System.Drawing.FontStyle.Bold);
            this.lblName.ForeColor = System.Drawing.Color.White;
            this.lblName.Location = new System.Drawing.Point(86, 17);
            this.lblName.Name = "lblName";
            this.lblName.AutoEllipsis = true;
            this.lblName.Size = new System.Drawing.Size(650, 25);
            this.lblName.TabIndex = 1;
            this.lblName.Text = "Kỳ thủ VN";
            //
            // pnlElo
            //
            this.pnlElo.BackColor = System.Drawing.Color.FromArgb(241, 245, 249);
            this.pnlElo.Controls.Add(this.lblElo);
            this.pnlElo.Location = new System.Drawing.Point(86, 46);
            this.pnlElo.Name = "pnlElo";
            this.pnlElo.Size = new System.Drawing.Size(340, 26);
            this.pnlElo.TabIndex = 2;
            //
            // lblElo
            //
            this.lblElo.Dock = System.Windows.Forms.DockStyle.Fill;
            this.lblElo.Font = new System.Drawing.Font("Segoe UI", 9F);
            this.lblElo.ForeColor = System.Drawing.Color.FromArgb(71, 85, 105);
            this.lblElo.Location = new System.Drawing.Point(0, 0);
            this.lblElo.Name = "lblElo";
            this.lblElo.Padding = new System.Windows.Forms.Padding(10, 0, 10, 0);
            this.lblElo.Size = new System.Drawing.Size(340, 26);
            this.lblElo.TabIndex = 0;
            this.lblElo.Text = "Elo: 1200";
            this.lblElo.TextAlign = System.Drawing.ContentAlignment.MiddleLeft;
            //
            // btnThemeToggle
            //
            this.btnThemeToggle.BackColor = System.Drawing.Color.FromArgb(232, 241, 255);
            this.btnThemeToggle.Cursor = System.Windows.Forms.Cursors.Hand;
            this.btnThemeToggle.FlatAppearance.BorderSize = 0;
            this.btnThemeToggle.FlatStyle = System.Windows.Forms.FlatStyle.Flat;
            this.btnThemeToggle.Font = new System.Drawing.Font("Segoe UI Semibold", 9F, System.Drawing.FontStyle.Bold);
            this.btnThemeToggle.ForeColor = System.Drawing.Color.FromArgb(29, 78, 216);
            this.btnThemeToggle.Location = new System.Drawing.Point(798, 26);
            this.btnThemeToggle.Name = "btnThemeToggle";
            this.btnThemeToggle.Size = new System.Drawing.Size(156, 36);
            this.btnThemeToggle.TabIndex = 3;
            this.btnThemeToggle.Text = "Giao diện sáng";
            this.btnThemeToggle.UseVisualStyleBackColor = false;
            this.btnThemeToggle.Click += new System.EventHandler(this.BtnThemeToggle_Click);
            //
            // btnLogout
            //
            this.btnLogout.BackColor = System.Drawing.Color.FromArgb(241, 245, 249);
            this.btnLogout.Cursor = System.Windows.Forms.Cursors.Hand;
            this.btnLogout.FlatAppearance.BorderSize = 0;
            this.btnLogout.FlatStyle = System.Windows.Forms.FlatStyle.Flat;
            this.btnLogout.Font = new System.Drawing.Font("Segoe UI Semibold", 10F, System.Drawing.FontStyle.Bold);
            this.btnLogout.ForeColor = System.Drawing.Color.FromArgb(15, 23, 42);
            this.btnLogout.Location = new System.Drawing.Point(968, 26);
            this.btnLogout.Name = "btnLogout";
            this.btnLogout.Size = new System.Drawing.Size(124, 36);
            this.btnLogout.TabIndex = 4;
            this.btnLogout.Text = "Đăng xuất";
            this.btnLogout.UseVisualStyleBackColor = false;
            this.btnLogout.Click += new System.EventHandler(this.BtnLogout_Click);
            //
            // lblModeHeader
            //
            this.lblModeHeader.AutoSize = true;
            this.lblModeHeader.Font = new System.Drawing.Font("Segoe UI Semibold", 11F, System.Drawing.FontStyle.Bold);
            this.lblModeHeader.ForeColor = System.Drawing.Color.FromArgb(100, 116, 139);
            this.lblModeHeader.Location = new System.Drawing.Point(28, 104);
            this.lblModeHeader.Name = "lblModeHeader";
            this.lblModeHeader.Size = new System.Drawing.Size(189, 20);
            this.lblModeHeader.TabIndex = 1;
            this.lblModeHeader.Text = "CHỌN TRÒ CHƠI";
            //
            // cardChess
            //
            this.cardChess.BackColor = System.Drawing.Color.White;
            this.cardChess.Controls.Add(this.btnRankedChess);
            this.cardChess.Controls.Add(this.btnSoloChess);
            this.cardChess.Controls.Add(this.lblDescChess);
            this.cardChess.Controls.Add(this.lblTitleChess);
            this.cardChess.Controls.Add(this.pnlTagChess);
            this.cardChess.Location = new System.Drawing.Point(28, 134);
            this.cardChess.Name = "cardChess";
            this.cardChess.Size = new System.Drawing.Size(516, 244);
            this.cardChess.TabIndex = 2;
            //
            // pnlTagChess
            //
            this.pnlTagChess.BackColor = System.Drawing.Color.FromArgb(37, 99, 235);
            this.pnlTagChess.Controls.Add(this.lblTagChess);
            this.pnlTagChess.Location = new System.Drawing.Point(24, 24);
            this.pnlTagChess.Name = "pnlTagChess";
            this.pnlTagChess.Size = new System.Drawing.Size(180, 26);
            this.pnlTagChess.TabIndex = 0;
            //
            // lblTagChess
            //
            this.lblTagChess.Dock = System.Windows.Forms.DockStyle.Fill;
            this.lblTagChess.Font = new System.Drawing.Font("Segoe UI Semibold", 8.5F, System.Drawing.FontStyle.Bold);
            this.lblTagChess.ForeColor = System.Drawing.Color.FromArgb(29, 78, 216);
            this.lblTagChess.Location = new System.Drawing.Point(0, 0);
            this.lblTagChess.Name = "lblTagChess";
            this.lblTagChess.Size = new System.Drawing.Size(180, 26);
            this.lblTagChess.TabIndex = 0;
            this.lblTagChess.Text = "8 × 8  ·  STOCKFISH";
            this.lblTagChess.TextAlign = System.Drawing.ContentAlignment.MiddleCenter;
            //
            // lblTitleChess
            //
            this.lblTitleChess.AutoSize = true;
            this.lblTitleChess.Font = new System.Drawing.Font("Segoe UI", 18F, System.Drawing.FontStyle.Bold);
            this.lblTitleChess.ForeColor = System.Drawing.Color.FromArgb(15, 23, 42);
            this.lblTitleChess.Location = new System.Drawing.Point(24, 64);
            this.lblTitleChess.Name = "lblTitleChess";
            this.lblTitleChess.Size = new System.Drawing.Size(256, 32);
            this.lblTitleChess.TabIndex = 1;
            this.lblTitleChess.Text = "Cờ vua";
            //
            // lblDescChess
            //
            this.lblDescChess.Font = new System.Drawing.Font("Segoe UI", 10F);
            this.lblDescChess.ForeColor = System.Drawing.Color.FromArgb(100, 116, 139);
            this.lblDescChess.Location = new System.Drawing.Point(24, 110);
            this.lblDescChess.Name = "lblDescChess";
            this.lblDescChess.Size = new System.Drawing.Size(468, 58);
            this.lblDescChess.TabIndex = 2;
            this.lblDescChess.Text = "Luyện chiến thuật với Stockfish hoặc tìm đối thủ trực tuyến. Chọn độ khó trước khi vào ván.";
            //
            // btnSoloChess
            //
            this.btnSoloChess.BackColor = System.Drawing.Color.FromArgb(37, 99, 235);
            this.btnSoloChess.Cursor = System.Windows.Forms.Cursors.Hand;
            this.btnSoloChess.FlatAppearance.BorderSize = 0;
            this.btnSoloChess.FlatStyle = System.Windows.Forms.FlatStyle.Flat;
            this.btnSoloChess.Font = new System.Drawing.Font("Segoe UI Semibold", 11F, System.Drawing.FontStyle.Bold);
            this.btnSoloChess.ForeColor = System.Drawing.Color.White;
            this.btnSoloChess.Location = new System.Drawing.Point(24, 174);
            this.btnSoloChess.Name = "btnSoloChess";
            this.btnSoloChess.Size = new System.Drawing.Size(224, 48);
            this.btnSoloChess.TabIndex = 3;
            this.btnSoloChess.Text = "Chơi với máy";
            this.btnSoloChess.UseVisualStyleBackColor = false;
            this.btnSoloChess.Click += new System.EventHandler(this.BtnSoloChess_Click);
            //
            // btnRankedChess
            //
            this.btnRankedChess.BackColor = System.Drawing.Color.FromArgb(37, 99, 235);
            this.btnRankedChess.Cursor = System.Windows.Forms.Cursors.Hand;
            this.btnRankedChess.FlatAppearance.BorderSize = 0;
            this.btnRankedChess.FlatStyle = System.Windows.Forms.FlatStyle.Flat;
            this.btnRankedChess.Font = new System.Drawing.Font("Segoe UI Semibold", 11F, System.Drawing.FontStyle.Bold);
            this.btnRankedChess.ForeColor = System.Drawing.Color.White;
            this.btnRankedChess.Location = new System.Drawing.Point(260, 174);
            this.btnRankedChess.Name = "btnRankedChess";
            this.btnRankedChess.Size = new System.Drawing.Size(232, 48);
            this.btnRankedChess.TabIndex = 4;
            this.btnRankedChess.Text = "Tìm đối thủ online";
            this.btnRankedChess.UseVisualStyleBackColor = false;
            this.btnRankedChess.Click += new System.EventHandler(this.BtnRankedChess_Click);
            //
            // cardCaro
            //
            this.cardCaro.BackColor = System.Drawing.Color.White;
            this.cardCaro.Controls.Add(this.btnRankedCaro);
            this.cardCaro.Controls.Add(this.btnSoloCaro);
            this.cardCaro.Controls.Add(this.lblDescCaro);
            this.cardCaro.Controls.Add(this.lblTitleCaro);
            this.cardCaro.Controls.Add(this.pnlTagCaro);
            this.cardCaro.Location = new System.Drawing.Point(568, 134);
            this.cardCaro.Name = "cardCaro";
            this.cardCaro.Size = new System.Drawing.Size(524, 244);
            this.cardCaro.TabIndex = 3;
            //
            // pnlTagCaro
            //
            this.pnlTagCaro.BackColor = System.Drawing.Color.FromArgb(2, 132, 199);
            this.pnlTagCaro.Controls.Add(this.lblTagCaro);
            this.pnlTagCaro.Location = new System.Drawing.Point(24, 24);
            this.pnlTagCaro.Name = "pnlTagCaro";
            this.pnlTagCaro.Size = new System.Drawing.Size(180, 26);
            this.pnlTagCaro.TabIndex = 0;
            //
            // lblTagCaro
            //
            this.lblTagCaro.Dock = System.Windows.Forms.DockStyle.Fill;
            this.lblTagCaro.Font = new System.Drawing.Font("Segoe UI Semibold", 8.5F, System.Drawing.FontStyle.Bold);
            this.lblTagCaro.ForeColor = System.Drawing.Color.FromArgb(15, 118, 110);
            this.lblTagCaro.Location = new System.Drawing.Point(0, 0);
            this.lblTagCaro.Name = "lblTagCaro";
            this.lblTagCaro.Size = new System.Drawing.Size(180, 26);
            this.lblTagCaro.TabIndex = 0;
            this.lblTagCaro.Text = "15 × 15  ·  CARO ENGINE";
            this.lblTagCaro.TextAlign = System.Drawing.ContentAlignment.MiddleCenter;
            //
            // lblTitleCaro
            //
            this.lblTitleCaro.AutoSize = true;
            this.lblTitleCaro.Font = new System.Drawing.Font("Segoe UI", 18F, System.Drawing.FontStyle.Bold);
            this.lblTitleCaro.ForeColor = System.Drawing.Color.FromArgb(15, 23, 42);
            this.lblTitleCaro.Location = new System.Drawing.Point(24, 64);
            this.lblTitleCaro.Name = "lblTitleCaro";
            this.lblTitleCaro.Size = new System.Drawing.Size(325, 32);
            this.lblTitleCaro.TabIndex = 1;
            this.lblTitleCaro.Text = "Cờ Caro";
            //
            // lblDescCaro
            //
            this.lblDescCaro.Font = new System.Drawing.Font("Segoe UI", 10F);
            this.lblDescCaro.ForeColor = System.Drawing.Color.FromArgb(100, 116, 139);
            this.lblDescCaro.Location = new System.Drawing.Point(24, 110);
            this.lblDescCaro.Name = "lblDescCaro";
            this.lblDescCaro.Size = new System.Drawing.Size(468, 58);
            this.lblDescCaro.TabIndex = 2;
            this.lblDescCaro.Text = "Nối 5 quân để chiến thắng. Máy biết tấn công, chặn nước thắng và xây dựng thế cờ.";
            //
            // btnSoloCaro
            //
            this.btnSoloCaro.BackColor = System.Drawing.Color.FromArgb(37, 99, 235);
            this.btnSoloCaro.Cursor = System.Windows.Forms.Cursors.Hand;
            this.btnSoloCaro.FlatAppearance.BorderSize = 0;
            this.btnSoloCaro.FlatStyle = System.Windows.Forms.FlatStyle.Flat;
            this.btnSoloCaro.Font = new System.Drawing.Font("Segoe UI Semibold", 11F, System.Drawing.FontStyle.Bold);
            this.btnSoloCaro.ForeColor = System.Drawing.Color.White;
            this.btnSoloCaro.Location = new System.Drawing.Point(24, 174);
            this.btnSoloCaro.Name = "btnSoloCaro";
            this.btnSoloCaro.Size = new System.Drawing.Size(224, 48);
            this.btnSoloCaro.TabIndex = 3;
            this.btnSoloCaro.Text = "Chơi với máy";
            this.btnSoloCaro.UseVisualStyleBackColor = false;
            this.btnSoloCaro.Click += new System.EventHandler(this.BtnSoloCaro_Click);
            //
            // btnRankedCaro
            //
            this.btnRankedCaro.BackColor = System.Drawing.Color.FromArgb(2, 132, 199);
            this.btnRankedCaro.Cursor = System.Windows.Forms.Cursors.Hand;
            this.btnRankedCaro.FlatAppearance.BorderSize = 0;
            this.btnRankedCaro.FlatStyle = System.Windows.Forms.FlatStyle.Flat;
            this.btnRankedCaro.Font = new System.Drawing.Font("Segoe UI Semibold", 11F, System.Drawing.FontStyle.Bold);
            this.btnRankedCaro.ForeColor = System.Drawing.Color.White;
            this.btnRankedCaro.Location = new System.Drawing.Point(260, 174);
            this.btnRankedCaro.Name = "btnRankedCaro";
            this.btnRankedCaro.Size = new System.Drawing.Size(232, 48);
            this.btnRankedCaro.TabIndex = 4;
            this.btnRankedCaro.Text = "Tìm đối thủ online";
            this.btnRankedCaro.UseVisualStyleBackColor = false;
            this.btnRankedCaro.Click += new System.EventHandler(this.BtnRankedCaro_Click);
            //
            // queuePanel
            //
            this.queuePanel.BackColor = System.Drawing.Color.White;
            this.queuePanel.Controls.Add(this.btnCancelQueue);
            this.queuePanel.Controls.Add(this.pbQueue);
            this.queuePanel.Controls.Add(this.lblQueueTimer);
            this.queuePanel.Controls.Add(this.lblQueueStatus);
            this.queuePanel.Location = new System.Drawing.Point(28, 428);
            this.queuePanel.Name = "queuePanel";
            this.queuePanel.Size = new System.Drawing.Size(1064, 196);
            this.queuePanel.TabIndex = 4;
            this.queuePanel.Visible = false;
            //
            // lblQueueStatus
            //
            this.lblQueueStatus.Font = new System.Drawing.Font("Segoe UI Semibold", 13F, System.Drawing.FontStyle.Bold);
            this.lblQueueStatus.ForeColor = System.Drawing.Color.FromArgb(15, 23, 42);
            this.lblQueueStatus.Location = new System.Drawing.Point(0, 16);
            this.lblQueueStatus.Name = "lblQueueStatus";
            this.lblQueueStatus.Size = new System.Drawing.Size(1064, 26);
            this.lblQueueStatus.TabIndex = 0;
            this.lblQueueStatus.Text = "Đang tìm đối thủ...";
            this.lblQueueStatus.TextAlign = System.Drawing.ContentAlignment.MiddleCenter;
            //
            // lblQueueTimer
            //
            this.lblQueueTimer.Font = new System.Drawing.Font("Segoe UI", 10F);
            this.lblQueueTimer.ForeColor = System.Drawing.Color.FromArgb(100, 116, 139);
            this.lblQueueTimer.Location = new System.Drawing.Point(0, 44);
            this.lblQueueTimer.Name = "lblQueueTimer";
            this.lblQueueTimer.Size = new System.Drawing.Size(1064, 22);
            this.lblQueueTimer.TabIndex = 1;
            this.lblQueueTimer.Text = "Thời gian chờ: 00:00";
            this.lblQueueTimer.TextAlign = System.Drawing.ContentAlignment.MiddleCenter;
            //
            // pbQueue
            //
            this.pbQueue.Location = new System.Drawing.Point(36, 74);
            this.pbQueue.MarqueeAnimationSpeed = 25;
            this.pbQueue.Name = "pbQueue";
            this.pbQueue.Size = new System.Drawing.Size(992, 12);
            this.pbQueue.Style = System.Windows.Forms.ProgressBarStyle.Marquee;
            this.pbQueue.TabIndex = 2;
            //
            // btnCancelQueue
            //
            this.btnCancelQueue.BackColor = System.Drawing.Color.FromArgb(220, 38, 38);
            this.btnCancelQueue.Cursor = System.Windows.Forms.Cursors.Hand;
            this.btnCancelQueue.FlatAppearance.BorderSize = 0;
            this.btnCancelQueue.FlatStyle = System.Windows.Forms.FlatStyle.Flat;
            this.btnCancelQueue.Font = new System.Drawing.Font("Segoe UI Semibold", 11F, System.Drawing.FontStyle.Bold);
            this.btnCancelQueue.ForeColor = System.Drawing.Color.White;
            this.btnCancelQueue.Location = new System.Drawing.Point(432, 100);
            this.btnCancelQueue.Name = "btnCancelQueue";
            this.btnCancelQueue.Size = new System.Drawing.Size(200, 40);
            this.btnCancelQueue.TabIndex = 3;
            this.btnCancelQueue.Text = "Hủy tìm trận";
            this.btnCancelQueue.UseVisualStyleBackColor = false;
            this.btnCancelQueue.Click += new System.EventHandler(this.BtnCancelQueue_Click);
            //
            // lblRoomsHeader
            //
            this.lblRoomsHeader.AutoSize = true;
            this.lblRoomsHeader.Font = new System.Drawing.Font("Segoe UI Semibold", 11F, System.Drawing.FontStyle.Bold);
            this.lblRoomsHeader.ForeColor = System.Drawing.Color.FromArgb(100, 116, 139);
            this.lblRoomsHeader.Location = new System.Drawing.Point(28, 398);
            this.lblRoomsHeader.Name = "lblRoomsHeader";
            this.lblRoomsHeader.Size = new System.Drawing.Size(170, 20);
            this.lblRoomsHeader.TabIndex = 7;
            this.lblRoomsHeader.Text = "PHÒNG ĐANG ĐẤU";
            //
            // lblRoomsStatus
            //
            this.lblRoomsStatus.AutoSize = false;
            this.lblRoomsStatus.AutoEllipsis = true;
            this.lblRoomsStatus.Font = new System.Drawing.Font("Segoe UI", 9.5F);
            this.lblRoomsStatus.ForeColor = System.Drawing.Color.FromArgb(100, 116, 139);
            this.lblRoomsStatus.Location = new System.Drawing.Point(202, 398);
            this.lblRoomsStatus.Name = "lblRoomsStatus";
            this.lblRoomsStatus.Size = new System.Drawing.Size(258, 22);
            this.lblRoomsStatus.TabIndex = 8;
            this.lblRoomsStatus.Text = "Chưa kết nối máy chủ";
            this.lblRoomsStatus.TextAlign = System.Drawing.ContentAlignment.MiddleLeft;
            //
            // btnReconnectLobby
            //
            this.btnReconnectLobby.BackColor = System.Drawing.Color.FromArgb(217, 119, 6);
            this.btnReconnectLobby.Cursor = System.Windows.Forms.Cursors.Hand;
            this.btnReconnectLobby.FlatAppearance.BorderSize = 0;
            this.btnReconnectLobby.FlatStyle = System.Windows.Forms.FlatStyle.Flat;
            this.btnReconnectLobby.Font = new System.Drawing.Font("Segoe UI Semibold", 9.5F, System.Drawing.FontStyle.Bold);
            this.btnReconnectLobby.ForeColor = System.Drawing.Color.White;
            this.btnReconnectLobby.Location = new System.Drawing.Point(364, 392);
            this.btnReconnectLobby.Name = "btnReconnectLobby";
            this.btnReconnectLobby.Size = new System.Drawing.Size(96, 30);
            this.btnReconnectLobby.TabIndex = 9;
            this.btnReconnectLobby.Text = "Kết nối lại";
            this.btnReconnectLobby.UseVisualStyleBackColor = false;
            this.btnReconnectLobby.Visible = false;
            this.btnReconnectLobby.Click += new System.EventHandler(this.BtnReconnectLobby_Click);
            //
            // btnRefreshRooms
            //
            this.btnRefreshRooms.BackColor = System.Drawing.Color.FromArgb(224, 238, 255);
            this.btnRefreshRooms.Cursor = System.Windows.Forms.Cursors.Hand;
            this.btnRefreshRooms.FlatAppearance.BorderSize = 0;
            this.btnRefreshRooms.FlatStyle = System.Windows.Forms.FlatStyle.Flat;
            this.btnRefreshRooms.Font = new System.Drawing.Font("Segoe UI Semibold", 9.5F, System.Drawing.FontStyle.Bold);
            this.btnRefreshRooms.ForeColor = System.Drawing.Color.FromArgb(37, 99, 235);
            this.btnRefreshRooms.Location = new System.Drawing.Point(466, 392);
            this.btnRefreshRooms.Name = "btnRefreshRooms";
            this.btnRefreshRooms.Size = new System.Drawing.Size(96, 30);
            this.btnRefreshRooms.TabIndex = 10;
            this.btnRefreshRooms.Text = "Làm mới";
            this.btnRefreshRooms.UseVisualStyleBackColor = false;
            this.btnRefreshRooms.Click += new System.EventHandler(this.BtnRefreshRooms_Click);
            //
            // btnSpectateRoom
            //
            this.btnSpectateRoom.BackColor = System.Drawing.Color.FromArgb(37, 99, 235);
            this.btnSpectateRoom.Cursor = System.Windows.Forms.Cursors.Hand;
            this.btnSpectateRoom.Enabled = false;
            this.btnSpectateRoom.FlatAppearance.BorderSize = 0;
            this.btnSpectateRoom.FlatStyle = System.Windows.Forms.FlatStyle.Flat;
            this.btnSpectateRoom.Font = new System.Drawing.Font("Segoe UI Semibold", 9.5F, System.Drawing.FontStyle.Bold);
            this.btnSpectateRoom.ForeColor = System.Drawing.Color.White;
            this.btnSpectateRoom.Location = new System.Drawing.Point(568, 392);
            this.btnSpectateRoom.Name = "btnSpectateRoom";
            this.btnSpectateRoom.Size = new System.Drawing.Size(132, 30);
            this.btnSpectateRoom.TabIndex = 11;
            this.btnSpectateRoom.Text = "Vào xem phòng";
            this.btnSpectateRoom.UseVisualStyleBackColor = false;
            this.btnSpectateRoom.Click += new System.EventHandler(this.BtnSpectateRoom_Click);
            //
            // cardRooms
            //
            this.cardRooms.BackColor = System.Drawing.Color.White;
            this.cardRooms.Controls.Add(this.lblRoomsEmpty);
            this.cardRooms.Controls.Add(this.dgvActiveRooms);
            this.cardRooms.Location = new System.Drawing.Point(28, 428);
            this.cardRooms.Name = "cardRooms";
            this.cardRooms.Size = new System.Drawing.Size(672, 196);
            this.cardRooms.TabIndex = 12;
            //
            // dgvActiveRooms
            //
            this.dgvActiveRooms.AllowUserToAddRows = false;
            this.dgvActiveRooms.AllowUserToDeleteRows = false;
            this.dgvActiveRooms.AllowUserToResizeRows = false;
            this.dgvActiveRooms.AutoSizeColumnsMode = System.Windows.Forms.DataGridViewAutoSizeColumnsMode.Fill;
            this.dgvActiveRooms.BackgroundColor = System.Drawing.Color.White;
            this.dgvActiveRooms.BorderStyle = System.Windows.Forms.BorderStyle.None;
            this.dgvActiveRooms.CellBorderStyle = System.Windows.Forms.DataGridViewCellBorderStyle.SingleHorizontal;
            this.dgvActiveRooms.ColumnHeadersHeight = 34;
            this.dgvActiveRooms.ColumnHeadersHeightSizeMode = System.Windows.Forms.DataGridViewColumnHeadersHeightSizeMode.DisableResizing;
            this.dgvActiveRooms.EnableHeadersVisualStyles = false;
            this.dgvActiveRooms.Location = new System.Drawing.Point(12, 10);
            this.dgvActiveRooms.MultiSelect = false;
            this.dgvActiveRooms.Name = "dgvActiveRooms";
            this.dgvActiveRooms.ReadOnly = true;
            this.dgvActiveRooms.RowHeadersVisible = false;
            this.dgvActiveRooms.RowTemplate.Height = 32;
            this.dgvActiveRooms.SelectionMode = System.Windows.Forms.DataGridViewSelectionMode.FullRowSelect;
            this.dgvActiveRooms.Size = new System.Drawing.Size(648, 176);
            this.dgvActiveRooms.TabIndex = 0;
            this.dgvActiveRooms.SelectionChanged += new System.EventHandler(this.DgvActiveRooms_SelectionChanged);
            this.dgvActiveRooms.CellDoubleClick += new System.Windows.Forms.DataGridViewCellEventHandler(this.DgvActiveRooms_CellDoubleClick);
            //
            // lblRoomsEmpty
            //
            this.lblRoomsEmpty.BackColor = System.Drawing.Color.White;
            this.lblRoomsEmpty.Font = new System.Drawing.Font("Segoe UI", 10F);
            this.lblRoomsEmpty.ForeColor = System.Drawing.Color.FromArgb(100, 116, 139);
            this.lblRoomsEmpty.Location = new System.Drawing.Point(12, 46);
            this.lblRoomsEmpty.Name = "lblRoomsEmpty";
            this.lblRoomsEmpty.Size = new System.Drawing.Size(648, 136);
            this.lblRoomsEmpty.TabIndex = 1;
            this.lblRoomsEmpty.Text = "Hiện chưa có phòng chơi nào đang hoạt động.";
            this.lblRoomsEmpty.TextAlign = System.Drawing.ContentAlignment.MiddleCenter;
            //
            // lblLeaderboardHeader
            //
            this.lblLeaderboardHeader.AutoSize = true;
            this.lblLeaderboardHeader.Font = new System.Drawing.Font("Segoe UI Semibold", 11F, System.Drawing.FontStyle.Bold);
            this.lblLeaderboardHeader.ForeColor = System.Drawing.Color.FromArgb(100, 116, 139);
            this.lblLeaderboardHeader.Location = new System.Drawing.Point(720, 398);
            this.lblLeaderboardHeader.Name = "lblLeaderboardHeader";
            this.lblLeaderboardHeader.Size = new System.Drawing.Size(96, 20);
            this.lblLeaderboardHeader.TabIndex = 13;
            this.lblLeaderboardHeader.Text = "TOP 5 ELO";
            //
            // btnLbChess
            //
            this.btnLbChess.BackColor = System.Drawing.Color.FromArgb(37, 99, 235);
            this.btnLbChess.Cursor = System.Windows.Forms.Cursors.Hand;
            this.btnLbChess.FlatAppearance.BorderSize = 0;
            this.btnLbChess.FlatStyle = System.Windows.Forms.FlatStyle.Flat;
            this.btnLbChess.Font = new System.Drawing.Font("Segoe UI Semibold", 9F, System.Drawing.FontStyle.Bold);
            this.btnLbChess.ForeColor = System.Drawing.Color.White;
            this.btnLbChess.Location = new System.Drawing.Point(896, 392);
            this.btnLbChess.Name = "btnLbChess";
            this.btnLbChess.Size = new System.Drawing.Size(66, 30);
            this.btnLbChess.TabIndex = 14;
            this.btnLbChess.Text = "Cờ vua";
            this.btnLbChess.UseVisualStyleBackColor = false;
            this.btnLbChess.Click += new System.EventHandler(this.BtnLbChess_Click);
            //
            // btnLbCaro
            //
            this.btnLbCaro.BackColor = System.Drawing.Color.FromArgb(224, 238, 255);
            this.btnLbCaro.Cursor = System.Windows.Forms.Cursors.Hand;
            this.btnLbCaro.FlatAppearance.BorderSize = 0;
            this.btnLbCaro.FlatStyle = System.Windows.Forms.FlatStyle.Flat;
            this.btnLbCaro.Font = new System.Drawing.Font("Segoe UI Semibold", 9F, System.Drawing.FontStyle.Bold);
            this.btnLbCaro.ForeColor = System.Drawing.Color.FromArgb(37, 99, 235);
            this.btnLbCaro.Location = new System.Drawing.Point(966, 392);
            this.btnLbCaro.Name = "btnLbCaro";
            this.btnLbCaro.Size = new System.Drawing.Size(56, 30);
            this.btnLbCaro.TabIndex = 15;
            this.btnLbCaro.Text = "Caro";
            this.btnLbCaro.UseVisualStyleBackColor = false;
            this.btnLbCaro.Click += new System.EventHandler(this.BtnLbCaro_Click);
            //
            // btnLbAll
            //
            this.btnLbAll.BackColor = System.Drawing.Color.FromArgb(224, 238, 255);
            this.btnLbAll.Cursor = System.Windows.Forms.Cursors.Hand;
            this.btnLbAll.FlatAppearance.BorderSize = 0;
            this.btnLbAll.FlatStyle = System.Windows.Forms.FlatStyle.Flat;
            this.btnLbAll.Font = new System.Drawing.Font("Segoe UI Semibold", 9F, System.Drawing.FontStyle.Bold);
            this.btnLbAll.ForeColor = System.Drawing.Color.FromArgb(37, 99, 235);
            this.btnLbAll.Location = new System.Drawing.Point(1026, 392);
            this.btnLbAll.Name = "btnLbAll";
            this.btnLbAll.Size = new System.Drawing.Size(66, 30);
            this.btnLbAll.TabIndex = 16;
            this.btnLbAll.Text = "Tất cả";
            this.btnLbAll.UseVisualStyleBackColor = false;
            this.btnLbAll.Click += new System.EventHandler(this.BtnLbAll_Click);
            //
            // cardLeaderboard
            //
            this.cardLeaderboard.BackColor = System.Drawing.Color.White;
            this.cardLeaderboard.Controls.Add(this.lblLeaderboardEmpty);
            this.cardLeaderboard.Controls.Add(this.dgvLeaderboard);
            this.cardLeaderboard.Location = new System.Drawing.Point(720, 428);
            this.cardLeaderboard.Name = "cardLeaderboard";
            this.cardLeaderboard.Size = new System.Drawing.Size(372, 196);
            this.cardLeaderboard.TabIndex = 17;
            //
            // dgvLeaderboard
            //
            this.dgvLeaderboard.AllowUserToAddRows = false;
            this.dgvLeaderboard.AllowUserToDeleteRows = false;
            this.dgvLeaderboard.AllowUserToResizeRows = false;
            this.dgvLeaderboard.AutoSizeColumnsMode = System.Windows.Forms.DataGridViewAutoSizeColumnsMode.Fill;
            this.dgvLeaderboard.BackgroundColor = System.Drawing.Color.White;
            this.dgvLeaderboard.BorderStyle = System.Windows.Forms.BorderStyle.None;
            this.dgvLeaderboard.CellBorderStyle = System.Windows.Forms.DataGridViewCellBorderStyle.SingleHorizontal;
            this.dgvLeaderboard.ColumnHeadersHeight = 32;
            this.dgvLeaderboard.ColumnHeadersHeightSizeMode = System.Windows.Forms.DataGridViewColumnHeadersHeightSizeMode.DisableResizing;
            this.dgvLeaderboard.EnableHeadersVisualStyles = false;
            this.dgvLeaderboard.Location = new System.Drawing.Point(12, 10);
            this.dgvLeaderboard.MultiSelect = false;
            this.dgvLeaderboard.Name = "dgvLeaderboard";
            this.dgvLeaderboard.ReadOnly = true;
            this.dgvLeaderboard.RowHeadersVisible = false;
            this.dgvLeaderboard.RowTemplate.Height = 28;
            this.dgvLeaderboard.SelectionMode = System.Windows.Forms.DataGridViewSelectionMode.FullRowSelect;
            this.dgvLeaderboard.Size = new System.Drawing.Size(348, 176);
            this.dgvLeaderboard.TabIndex = 0;
            //
            // lblLeaderboardEmpty
            //
            this.lblLeaderboardEmpty.BackColor = System.Drawing.Color.White;
            this.lblLeaderboardEmpty.Font = new System.Drawing.Font("Segoe UI", 9.5F);
            this.lblLeaderboardEmpty.ForeColor = System.Drawing.Color.FromArgb(100, 116, 139);
            this.lblLeaderboardEmpty.Location = new System.Drawing.Point(12, 44);
            this.lblLeaderboardEmpty.Name = "lblLeaderboardEmpty";
            this.lblLeaderboardEmpty.Size = new System.Drawing.Size(348, 138);
            this.lblLeaderboardEmpty.TabIndex = 1;
            this.lblLeaderboardEmpty.Text = "Chưa có dữ liệu bảng xếp hạng.";
            this.lblLeaderboardEmpty.TextAlign = System.Drawing.ContentAlignment.MiddleCenter;
            //
            // lblGuideHeader
            //
            this.lblGuideHeader.AutoSize = true;
            this.lblGuideHeader.Font = new System.Drawing.Font("Segoe UI Semibold", 11F, System.Drawing.FontStyle.Bold);
            this.lblGuideHeader.ForeColor = System.Drawing.Color.FromArgb(100, 116, 139);
            this.lblGuideHeader.Location = new System.Drawing.Point(28, 636);
            this.lblGuideHeader.Name = "lblGuideHeader";
            this.lblGuideHeader.Size = new System.Drawing.Size(206, 20);
            this.lblGuideHeader.TabIndex = 5;
            this.lblGuideHeader.Text = "TRƯỚC KHI VÀO VÁN";
            //
            // cardGuide
            //
            this.cardGuide.BackColor = System.Drawing.Color.White;
            this.cardGuide.Location = new System.Drawing.Point(28, 662);
            this.cardGuide.Name = "cardGuide";
            this.cardGuide.Size = new System.Drawing.Size(1064, 82);
            this.cardGuide.TabIndex = 6;
            //
            // Guide
            this.cardGuide.Controls.Add(this.lblGuideTitle);
            this.cardGuide.Controls.Add(this.lblGuideBody);
            this.lblGuideTitle.Location = new System.Drawing.Point(24, 10);
            this.lblGuideTitle.Size = new System.Drawing.Size(1016, 24);
            this.lblGuideTitle.Font = new System.Drawing.Font("Segoe UI", 11F, System.Drawing.FontStyle.Bold);
            this.lblGuideTitle.Text = "Luyện tập hoặc thách đấu — chọn nhịp chơi của bạn";
            this.lblGuideBody.Location = new System.Drawing.Point(24, 36);
            this.lblGuideBody.Size = new System.Drawing.Size(1016, 38);
            this.lblGuideBody.Font = new System.Drawing.Font("Segoe UI", 9.5F);
            this.lblGuideBody.Text = "Chơi với máy: engine chạy trên máy của bạn. Online: cần kết nối game server.";
            // DashboardForm
            //
            this.AutoScaleDimensions = new System.Drawing.SizeF(7F, 15F);
            this.AutoScaleMode = System.Windows.Forms.AutoScaleMode.Font;
            this.BackColor = System.Drawing.Color.FromArgb(243, 245, 249);
            this.ClientSize = new System.Drawing.Size(1120, 760);
            this.Controls.Add(this.queuePanel);
            this.Controls.Add(this.cardLeaderboard);
            this.Controls.Add(this.btnLbAll);
            this.Controls.Add(this.btnLbCaro);
            this.Controls.Add(this.btnLbChess);
            this.Controls.Add(this.lblLeaderboardHeader);
            this.Controls.Add(this.cardRooms);
            this.Controls.Add(this.btnSpectateRoom);
            this.Controls.Add(this.btnRefreshRooms);
            this.Controls.Add(this.btnReconnectLobby);
            this.Controls.Add(this.lblRoomsStatus);
            this.Controls.Add(this.lblRoomsHeader);
            this.Controls.Add(this.cardGuide);
            this.Controls.Add(this.lblGuideHeader);
            this.Controls.Add(this.cardCaro);
            this.Controls.Add(this.cardChess);
            this.Controls.Add(this.lblModeHeader);
            this.Controls.Add(this.header);
            this.FormBorderStyle = System.Windows.Forms.FormBorderStyle.FixedSingle;
            this.MaximizeBox = false;
            this.Name = "DashboardForm";
            this.StartPosition = System.Windows.Forms.FormStartPosition.CenterScreen;
            this.Text = "Chess & Caro Online — Sảnh trò chơi";
            this.Load += new System.EventHandler(this.DashboardForm_Load);
            this.header.ResumeLayout(false);
            this.header.PerformLayout();
            this.pnlElo.ResumeLayout(false);
            this.cardChess.ResumeLayout(false);
            this.cardChess.PerformLayout();
            this.pnlTagChess.ResumeLayout(false);
            this.cardCaro.ResumeLayout(false);
            this.cardCaro.PerformLayout();
            this.pnlTagCaro.ResumeLayout(false);
            this.queuePanel.ResumeLayout(false);
            this.cardRooms.ResumeLayout(false);
            ((System.ComponentModel.ISupportInitialize)(this.dgvActiveRooms)).EndInit();
            this.cardLeaderboard.ResumeLayout(false);
            ((System.ComponentModel.ISupportInitialize)(this.dgvLeaderboard)).EndInit();
            this.ResumeLayout(false);
            this.PerformLayout();
        }

        #endregion

        private System.Windows.Forms.Panel header;
        private System.Windows.Forms.Label lblAvatar;
        private System.Windows.Forms.Label lblName;
        private System.Windows.Forms.Panel pnlElo;
        private System.Windows.Forms.Label lblElo;
        private System.Windows.Forms.Button btnThemeToggle;
        private System.Windows.Forms.Button btnLogout;
        private System.Windows.Forms.Label lblModeHeader;
        private System.Windows.Forms.Panel cardChess;
        private System.Windows.Forms.Panel pnlTagChess;
        private System.Windows.Forms.Label lblTagChess;
        private System.Windows.Forms.Label lblTitleChess;
        private System.Windows.Forms.Label lblDescChess;
        private System.Windows.Forms.Button btnSoloChess;
        private System.Windows.Forms.Button btnRankedChess;
        private System.Windows.Forms.Panel cardCaro;
        private System.Windows.Forms.Panel pnlTagCaro;
        private System.Windows.Forms.Label lblTagCaro;
        private System.Windows.Forms.Label lblTitleCaro;
        private System.Windows.Forms.Label lblDescCaro;
        private System.Windows.Forms.Button btnSoloCaro;
        private System.Windows.Forms.Button btnRankedCaro;
        private System.Windows.Forms.Panel queuePanel;
        private System.Windows.Forms.Label lblQueueStatus;
        private System.Windows.Forms.Label lblQueueTimer;
        private System.Windows.Forms.ProgressBar pbQueue;
        private System.Windows.Forms.Button btnCancelQueue;
        private System.Windows.Forms.Label lblRoomsHeader;
        private System.Windows.Forms.Label lblRoomsStatus;
        private System.Windows.Forms.Button btnReconnectLobby;
        private System.Windows.Forms.Button btnRefreshRooms;
        private System.Windows.Forms.Button btnSpectateRoom;
        private System.Windows.Forms.Panel cardRooms;
        private System.Windows.Forms.DataGridView dgvActiveRooms;
        private System.Windows.Forms.Label lblRoomsEmpty;
        private System.Windows.Forms.Label lblLeaderboardHeader;
        private System.Windows.Forms.Button btnLbChess;
        private System.Windows.Forms.Button btnLbCaro;
        private System.Windows.Forms.Button btnLbAll;
        private System.Windows.Forms.Panel cardLeaderboard;
        private System.Windows.Forms.DataGridView dgvLeaderboard;
        private System.Windows.Forms.Label lblLeaderboardEmpty;
        private System.Windows.Forms.Label lblGuideHeader;
        private System.Windows.Forms.Panel cardGuide;
        private System.Windows.Forms.Label lblGuideTitle;
        private System.Windows.Forms.Label lblGuideBody;
    }
}
