using OnlineChessGame.Network;

namespace OnlineChessGame
{
    public partial class LoginForm : Form
    {
        private readonly CancellationTokenSource lifetime = new();
#pragma warning disable CS0067
        public event Action<string, string, string>? OnLoginRequested;
#pragma warning restore CS0067

        public LoginForm()
        {
            InitializeComponent();
            WireVisualPolish();
            ApplyCurrentTheme();
            Disposed += (_, _) => { lifetime.Cancel(); lifetime.Dispose(); };
            txtServer.Text = AuthConnection.Endpoint;
        }

        public LoginForm(string username, string status) : this()
        {
            txtUser.Text = username;
            lblError.Text = status;
            lblError.ForeColor = status.Contains("thành công", StringComparison.OrdinalIgnoreCase)
                ? ThemeColors.SuccessText
                : ThemeColors.DangerText;
            ActiveControl = txtPass;
        }

        private void WireVisualPolish()
        {
            card.Paint += (_, e) =>
            {
                UIHelper.PaintCardBorder(e.Graphics, card.Size, 16, topAccent: ThemeColors.Primary);
                UIHelper.PaintInputFrame(e.Graphics, txtUser, 8);
                UIHelper.PaintInputFrame(e.Graphics, txtPass, 8);
            };
            pnlConnection.Paint += (_, e) => UIHelper.PaintInputFrame(e.Graphics, txtServer, 8);

            foreach (var box in new[] { txtUser, txtPass })
            {
                box.Enter += (_, _) => card.Invalidate();
                box.Leave += (_, _) => card.Invalidate();
            }
            txtServer.Enter += (_, _) => pnlConnection.Invalidate();
            txtServer.Leave += (_, _) => pnlConnection.Invalidate();
        }

        private void LoginForm_Load(object? sender, EventArgs e)
        {
            CenterCard();
            ActiveControl = txtUser.Text.Length == 0 ? txtUser : txtPass;
        }

        private void CenterCard()
        {
            card.Location = new Point(Math.Max(16, (ClientSize.Width - card.Width) / 2), Math.Max(16, (ClientSize.Height - card.Height) / 2));
            UIHelper.ApplyRoundedRegion(card, 16);
            UIHelper.ApplyRoundedRegion(btnLogin, 10);
            UIHelper.ApplyRoundedRegion(btnConnection, 8);
            UIHelper.ApplyRoundedRegion(btnThemeToggle, 8);
            card.Invalidate();
        }

        private void LoginForm_Resize(object? sender, EventArgs e)
        {
            CenterCard();
        }

        private void ChkShowPassword_CheckedChanged(object? sender, EventArgs e)
        {
            txtPass.UseSystemPasswordChar = !chkShowPassword.Checked;
        }

        private void SetBusy(bool busy)
        {
            txtUser.Enabled = txtPass.Enabled = chkShowPassword.Enabled = !busy;
            btnLogin.Enabled = btnRegister.Enabled = !busy;
            btnConnection.Enabled = txtServer.Enabled = !busy;
            btnLogin.Text = busy ? "Đang đăng nhập…" : "Đăng nhập";
            UseWaitCursor = busy;
        }

        private void ApplyCurrentTheme()
        {
            BackColor = ThemeColors.Background;
            card.BackColor = ThemeColors.Surface;
            pnlConnection.BackColor = ThemeColors.Surface;

            lblTitle.ForeColor = ThemeColors.TextPrimary;
            lblSub.ForeColor = ThemeColors.TextSecondary;

            lblUser.ForeColor = ThemeColors.TextPrimary;
            txtUser.BackColor = ThemeColors.InputBg;
            txtUser.ForeColor = ThemeColors.InputFg;

            lblPass.ForeColor = ThemeColors.TextPrimary;
            txtPass.BackColor = ThemeColors.InputBg;
            txtPass.ForeColor = ThemeColors.InputFg;

            lblServer.ForeColor = ThemeColors.TextPrimary;
            txtServer.BackColor = ThemeColors.InputBg;
            txtServer.ForeColor = ThemeColors.InputFg;

            chkShowPassword.ForeColor = ThemeColors.TextSecondary;
            lblError.ForeColor = lblError.Text.Contains("thành công", StringComparison.OrdinalIgnoreCase)
                ? ThemeColors.SuccessText
                : ThemeColors.DangerText;

            UIHelper.StyleButton(btnLogin, ThemeColors.Primary, ThemeColors.TextOnPrimary);
            UIHelper.StyleButton(btnRegister, ThemeColors.Surface, ThemeColors.TextOnPrimaryLight);
            UIHelper.StyleButton(btnConnection, ThemeColors.SurfaceAlt, ThemeColors.TextSecondary, ThemeColors.Border);

            btnThemeToggle.Text = ThemeColors.CurrentTheme == AppTheme.Light ? "Giao diện sáng" : "Giao diện tối";
            UIHelper.StyleButton(btnThemeToggle, ThemeColors.PrimaryLight, ThemeColors.TextOnPrimaryLight);

            card.Invalidate();
            pnlConnection.Invalidate();
        }

        private void BtnThemeToggle_Click(object? sender, EventArgs e)
        {
            ThemeColors.ToggleTheme();
            ApplyCurrentTheme();
        }

        private void BtnConnection_Click(object? sender, EventArgs e)
        {
            pnlConnection.Visible = !pnlConnection.Visible;
            btnConnection.Text = pnlConnection.Visible ? "Ẩn cấu hình kết nối" : "Cấu hình kết nối";
            card.Height = pnlConnection.Visible ? pnlConnection.Bottom + 24 : btnConnection.Bottom + 28;
            CenterCard();
            if (pnlConnection.Visible) txtServer.Focus();
        }

        private void CompleteSignIn(PlayerProfile player, string? sessionToken)
        {
            GameClient.Instance.Disconnect();
            AuthConnection.Player = player;
            AuthConnection.SessionToken = sessionToken;
            string displayName = string.IsNullOrWhiteSpace(player.DisplayName) ? player.Username : player.DisplayName;
            Program.Context.SwitchTo(new DashboardForm(displayName, player.ChessElo));
        }

        private async void BtnLogin_Click(object? sender, EventArgs e)
        {
            string user = txtUser.Text.Trim();
            string pass = txtPass.Text;
            if (string.IsNullOrWhiteSpace(user) || string.IsNullOrEmpty(pass))
            {
                lblError.ForeColor = ThemeColors.DangerText;
                lblError.Text = "Vui lòng nhập tên đăng nhập và mật khẩu.";
                (string.IsNullOrWhiteSpace(user) ? txtUser : txtPass).Focus();
                return;
            }
            SetBusy(true);
            lblError.ForeColor = ThemeColors.TextSecondary;
            lblError.Text = "Đang xác thực qua kết nối bảo mật…";
            try
            {
                AuthConnection.Endpoint = txtServer.Text.Trim();
                var client = AuthConnection.CreateClient();
                var result = await client.SendAsync(
                    new AuthRequest("signin", user, pass), lifetime.Token);
                if (IsDisposed) return;

                if (result.Success && result.Player is { } player)
                {
                    txtPass.Clear();
                    CompleteSignIn(player, result.SessionToken);
                    return;
                }

                if (result.Code == "display_name_duplicate")
                {
                    string duplicateName = result.Player?.DisplayName ?? user;
                    lblError.ForeColor = ThemeColors.WarningText;
                    lblError.Text = $"Tên hiển thị \"{duplicateName}\" đang bị trùng. Vui lòng đổi tên mới để tiếp tục.";
                    SetBusy(false);

                    using var renameDialog = new DisplayNameChangeDialog(
                        duplicateName,
                        (newDisplayName, ct) => client.SendAsync(new AuthRequest("signin", user, pass, newDisplayName), ct));

                    var dialogResult = renameDialog.ShowDialog(this);
                    if (IsDisposed) return;
                    txtPass.Clear();

                    if (dialogResult == DialogResult.OK &&
                        renameDialog.CompletedResponse is { Success: true, Player: { } updatedPlayer } completed)
                    {
                        CompleteSignIn(updatedPlayer, completed.SessionToken);
                        return;
                    }

                    lblError.ForeColor = ThemeColors.WarningText;
                    lblError.Text = "Bạn cần đổi tên hiển thị không bị trùng để hoàn tất đăng nhập.";
                    txtPass.Focus();
                    return;
                }

                txtPass.Clear();
                lblError.ForeColor = ThemeColors.DangerText;
                lblError.Text = result.Code switch
                {
                    "invalid_credentials" => "Tên đăng nhập hoặc mật khẩu không đúng.",
                    "invalid_request" => "Thông tin đăng nhập không hợp lệ.",
                    "reset_required" => "Tài khoản cần đặt lại mật khẩu. Vui lòng liên hệ quản trị viên.",
                    "service_busy" => "Máy chủ xác thực đang bận. Vui lòng thử lại sau giây lát.",
                    "service_unavailable" => "Dịch vụ đăng nhập tạm thời không khả dụng. Vui lòng thử lại.",
                    _ => "Không thể đăng nhập. Vui lòng thử lại."
                };
            }
            catch (OperationCanceledException)
            {
                if (!IsDisposed)
                {
                    lblError.ForeColor = ThemeColors.DangerText;
                    lblError.Text = "Kết nối đã hủy hoặc hết thời gian chờ.";
                }
            }
            catch (Exception ex) when (ex is IOException or System.Net.Sockets.SocketException or System.Security.Authentication.AuthenticationException or ArgumentException or InvalidOperationException)
            {
                if (!IsDisposed)
                {
                    lblError.ForeColor = ThemeColors.DangerText;
                    lblError.Text = "Không thể xác thực chứng chỉ TLS. Kiểm tra địa chỉ máy chủ và CA tin cậy.";
                }
            }
            finally
            {
                if (!IsDisposed) SetBusy(false);
            }
        }

        private void BtnRegister_Click(object? sender, EventArgs e)
        {
            AuthConnection.Endpoint = txtServer.Text.Trim();
            Program.Context.SwitchTo(new RegisterForm());
        }
    }
}
