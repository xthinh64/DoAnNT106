using OnlineChessGame.Network;

namespace OnlineChessGame
{
    public partial class RegisterForm : Form
    {
        private readonly CancellationTokenSource lifetime = new();
#pragma warning disable CS0067
        public event Action<string, string, string>? OnRegisterRequested;
#pragma warning restore CS0067

        public RegisterForm()
        {
            InitializeComponent();
            WireVisualPolish();
            ApplyCurrentTheme();
            Disposed += (_, _) => { lifetime.Cancel(); lifetime.Dispose(); };
        }

        private void WireVisualPolish()
        {
            card.Paint += (_, e) =>
            {
                UIHelper.PaintCardBorder(e.Graphics, card.Size, 16, topAccent: ThemeColors.Primary);
                UIHelper.PaintInputFrame(e.Graphics, txtUser, 8);
                UIHelper.PaintInputFrame(e.Graphics, txtPass, 8);
                UIHelper.PaintInputFrame(e.Graphics, txtConfirm, 8);
                UIHelper.PaintInputFrame(e.Graphics, txtDisplay, 8);
            };
            foreach (var box in new[] { txtUser, txtPass, txtConfirm, txtDisplay })
            {
                box.Enter += (_, _) => card.Invalidate();
                box.Leave += (_, _) => card.Invalidate();
            }
        }

        private void RegisterForm_Load(object? sender, EventArgs e)
        {
            CenterCard();
            ActiveControl = txtUser;
        }

        private void CenterCard()
        {
            card.Location = new Point(Math.Max(16, (ClientSize.Width - card.Width) / 2), Math.Max(16, (ClientSize.Height - card.Height) / 2));
            UIHelper.ApplyRoundedRegion(card, 16);
            UIHelper.ApplyRoundedRegion(btnRegister, 10);
            UIHelper.ApplyRoundedRegion(btnThemeToggle, 8);
            card.Invalidate();
        }

        private void RegisterForm_Resize(object? sender, EventArgs e)
        {
            CenterCard();
        }

        private void ChkShowPassword_CheckedChanged(object? sender, EventArgs e)
        {
            txtPass.UseSystemPasswordChar = !chkShowPassword.Checked;
            txtConfirm.UseSystemPasswordChar = !chkShowPassword.Checked;
        }

        private void SetBusy(bool busy)
        {
            txtUser.Enabled = txtPass.Enabled = chkShowPassword.Enabled = !busy;
            txtConfirm.Enabled = txtDisplay.Enabled = !busy;
            btnRegister.Enabled = btnBack.Enabled = !busy;
            btnRegister.Text = busy ? "Đang tạo tài khoản…" : "Tạo tài khoản";
            UseWaitCursor = busy;
        }

        private void ApplyCurrentTheme()
        {
            BackColor = ThemeColors.Background;
            card.BackColor = ThemeColors.Surface;
            lblTitle.ForeColor = ThemeColors.TextPrimary;
            lblSub.ForeColor = ThemeColors.TextSecondary;

            lblUser.ForeColor = ThemeColors.TextPrimary;
            txtUser.BackColor = ThemeColors.InputBg;
            txtUser.ForeColor = ThemeColors.InputFg;

            lblDisplay.ForeColor = ThemeColors.TextPrimary;
            txtDisplay.BackColor = ThemeColors.InputBg;
            txtDisplay.ForeColor = ThemeColors.InputFg;

            lblPass.ForeColor = ThemeColors.TextPrimary;
            txtPass.BackColor = ThemeColors.InputBg;
            txtPass.ForeColor = ThemeColors.InputFg;

            lblConfirm.ForeColor = ThemeColors.TextPrimary;
            txtConfirm.BackColor = ThemeColors.InputBg;
            txtConfirm.ForeColor = ThemeColors.InputFg;

            chkShowPassword.ForeColor = ThemeColors.TextSecondary;
            lblError.ForeColor = ThemeColors.DangerText;

            UIHelper.StyleButton(btnRegister, ThemeColors.Primary, ThemeColors.TextOnPrimary);
            UIHelper.StyleButton(btnBack, ThemeColors.Surface, ThemeColors.TextOnPrimaryLight);

            btnThemeToggle.Text = ThemeColors.CurrentTheme == AppTheme.Light ? "Giao diện sáng" : "Giao diện tối";
            UIHelper.StyleButton(btnThemeToggle, ThemeColors.PrimaryLight, ThemeColors.TextOnPrimaryLight);

            card.Invalidate();
        }

        private void BtnThemeToggle_Click(object? sender, EventArgs e)
        {
            ThemeColors.ToggleTheme();
            ApplyCurrentTheme();
        }

        private async void BtnRegister_Click(object? sender, EventArgs e)
        {
            string user = txtUser.Text.Trim();
            string display = txtDisplay.Text.Trim();
            if (string.IsNullOrWhiteSpace(display)) display = user;
            string pass = txtPass.Text;
            if (string.IsNullOrWhiteSpace(user) || user.Length > 50 || display.Length > 100)
            {
                lblError.ForeColor = ThemeColors.DangerText;
                lblError.Text = "Nhập tên đăng nhập (tối đa 50 ký tự); tên hiển thị tối đa 100 ký tự.";
                (string.IsNullOrWhiteSpace(user) || user.Length > 50 ? txtUser : txtDisplay).Focus();
                return;
            }
            if (pass.Length < 8 || pass.Length > 128)
            {
                lblError.ForeColor = ThemeColors.DangerText;
                lblError.Text = "Mật khẩu phải có từ 8 đến 128 ký tự.";
                txtPass.Focus();
                return;
            }
            if (pass != txtConfirm.Text)
            {
                lblError.ForeColor = ThemeColors.DangerText;
                lblError.Text = "Mật khẩu xác nhận không trùng khớp.";
                txtConfirm.Focus();
                return;
            }
            SetBusy(true);
            lblError.ForeColor = ThemeColors.TextSecondary;
            lblError.Text = "Đang tạo tài khoản qua kết nối bảo mật…";
            try
            {
                var result = await AuthConnection.CreateClient().SendAsync(
                    new AuthRequest("signup", user, pass, display), lifetime.Token);
                if (IsDisposed) return;
                txtPass.Clear();
                txtConfirm.Clear();
                if (result.Success)
                {
                    Program.Context.SwitchTo(new LoginForm(user, "Tạo tài khoản thành công. Nhập mật khẩu để đăng nhập."));
                    return;
                }
                lblError.ForeColor = ThemeColors.DangerText;
                lblError.Text = result.Code switch
                {
                    "username_taken" => "Tên đăng nhập đã được sử dụng. Vui lòng chọn tên khác.",
                    "invalid_request" => "Thông tin đăng ký không hợp lệ. Kiểm tra các trường bên trên.",
                    "service_busy" => "Máy chủ xác thực đang bận. Vui lòng thử lại sau giây lát.",
                    "service_unavailable" => "Dịch vụ đăng ký tạm thời không khả dụng. Vui lòng thử lại.",
                    _ => "Không thể tạo tài khoản. Vui lòng thử lại."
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

        private void BtnBack_Click(object? sender, EventArgs e)
        {
            Program.Context.SwitchTo(new LoginForm());
        }
    }
}
