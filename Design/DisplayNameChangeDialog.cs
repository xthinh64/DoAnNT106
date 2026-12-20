using OnlineChessGame.Network;

namespace OnlineChessGame;

/// <summary>
/// Hộp thoại yêu cầu người dùng đổi tên hiển thị khi đăng nhập phát hiện tên hiển thị đang bị trùng.
/// </summary>
internal sealed class DisplayNameChangeDialog : Form
{
    private readonly string _currentDisplayName;
    private readonly Func<string, CancellationToken, Task<AuthResponse>> _submitRenameAsync;
    private readonly CancellationTokenSource _lifetime = new();
    private bool _lifetimeDisposed;

    private readonly Panel _card;
    private readonly Panel _noticeBanner;
    private readonly Label _lblBadge;
    private readonly Label _lblTitle;
    private readonly Label _lblDescription;
    private readonly Label _lblNewDisplay;
    private readonly TextBox _txtNewDisplay;
    private readonly Label _lblHint;
    private readonly Label _lblStatus;
    private readonly Button _btnSubmit;
    private readonly Button _btnCancel;

    public AuthResponse? CompletedResponse { get; private set; }

    public DisplayNameChangeDialog(
        string currentDisplayName,
        Func<string, CancellationToken, Task<AuthResponse>> submitRenameAsync)
    {
        _currentDisplayName = currentDisplayName;
        _submitRenameAsync = submitRenameAsync;

        Text = "Đổi tên hiển thị";
        StartPosition = FormStartPosition.CenterParent;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        ClientSize = new Size(520, 396);
        BackColor = ThemeColors.Background;

        _card = new DoubleBufferedPanel
        {
            Location = new Point(20, 20),
            Size = new Size(480, 356),
            BackColor = ThemeColors.Surface
        };

        _noticeBanner = new Panel
        {
            Location = new Point(24, 22),
            Size = new Size(432, 92),
            BackColor = ThemeColors.WarningLight
        };
        _noticeBanner.Paint += (_, e) =>
            UIHelper.PaintCardBorder(e.Graphics, _noticeBanner.Size, 10, borderColor: ThemeColors.Warning, leftAccent: ThemeColors.Warning);

        _lblBadge = new Label
        {
            Text = "TÊN HIỂN THỊ BỊ TRÙNG",
            Font = ThemeColors.FontSmallBold,
            ForeColor = ThemeColors.WarningText,
            AutoSize = true,
            Location = new Point(16, 12),
            UseMnemonic = false
        };

        _lblDescription = new Label
        {
            Text = $"Tên hiển thị \"{_currentDisplayName}\" đã được người chơi khác sử dụng. Hãy chọn tên hiển thị mới để hoàn tất đăng nhập.",
            Font = ThemeColors.FontSmall,
            ForeColor = ThemeColors.TextPrimary,
            Location = new Point(16, 34),
            Size = new Size(402, 48),
            UseMnemonic = false
        };
        _noticeBanner.Controls.Add(_lblBadge);
        _noticeBanner.Controls.Add(_lblDescription);

        _lblTitle = new Label
        {
            Text = "Đổi tên hiển thị mới",
            Font = ThemeColors.FontHeading,
            ForeColor = ThemeColors.TextPrimary,
            AutoSize = true,
            Location = new Point(24, 128),
            UseMnemonic = false
        };

        _lblNewDisplay = new Label
        {
            Text = "Tên hiển thị mới",
            Font = ThemeColors.FontSubheading,
            ForeColor = ThemeColors.TextPrimary,
            AutoSize = true,
            Location = new Point(24, 162),
            UseMnemonic = false
        };

        _txtNewDisplay = new TextBox
        {
            Name = "txtNewDisplay",
            AccessibleName = "Tên hiển thị mới",
            BorderStyle = BorderStyle.FixedSingle,
            Font = ThemeColors.FontBody,
            Location = new Point(24, 188),
            Size = new Size(432, 34),
            AutoSize = false,
            MaxLength = 100,
            PlaceholderText = "Nhập tên hiển thị mới (1–100 ký tự)",
            BackColor = ThemeColors.InputBg,
            ForeColor = ThemeColors.InputFg,
            TabIndex = 0
        };
        _txtNewDisplay.Enter += (_, _) => _card.Invalidate();
        _txtNewDisplay.Leave += (_, _) => _card.Invalidate();

        _lblHint = new Label
        {
            Text = "Tên hiển thị này sẽ xuất hiện ở sảnh, bảng xếp hạng và trong trận đấu.",
            Font = ThemeColors.FontSmall,
            ForeColor = ThemeColors.TextSecondary,
            Location = new Point(24, 226),
            Size = new Size(432, 20),
            UseMnemonic = false
        };

        _lblStatus = new Label
        {
            Name = "lblStatus",
            AccessibleName = "Trạng thái đổi tên hiển thị",
            Font = ThemeColors.FontSmall,
            ForeColor = ThemeColors.DangerText,
            Location = new Point(24, 248),
            Size = new Size(432, 36),
            TextAlign = ContentAlignment.MiddleLeft,
            UseMnemonic = false
        };

        _card.Paint += (_, e) =>
        {
            UIHelper.PaintCardBorder(e.Graphics, _card.Size, 14, topAccent: ThemeColors.Warning);
            UIHelper.PaintInputFrame(e.Graphics, _txtNewDisplay, 8, isError: _lblStatus.ForeColor == ThemeColors.DangerText && !string.IsNullOrEmpty(_lblStatus.Text));
        };
        _txtNewDisplay.TextChanged += (_, _) =>
        {
            if (_lblStatus.ForeColor == ThemeColors.DangerText && !string.IsNullOrEmpty(_lblStatus.Text))
            {
                _lblStatus.Text = "";
                _card.Invalidate();
            }
        };

        _btnCancel = new Button
        {
            Name = "btnCancelRename",
            Text = "Hủy",
            Font = ThemeColors.FontButton,
            Location = new Point(24, 294),
            Size = new Size(132, 42),
            Cursor = Cursors.Hand,
            TabIndex = 2,
            DialogResult = DialogResult.Cancel
        };
        UIHelper.StyleButton(_btnCancel, ThemeColors.SurfaceAlt, ThemeColors.TextPrimary, ThemeColors.Border);

        _btnSubmit = new Button
        {
            Name = "btnConfirmRename",
            Text = "Đổi tên & Đăng nhập",
            UseMnemonic = false,
            Font = ThemeColors.FontButton,
            Location = new Point(168, 294),
            Size = new Size(288, 42),
            Cursor = Cursors.Hand,
            TabIndex = 1
        };
        UIHelper.StyleButton(_btnSubmit, ThemeColors.Primary, ThemeColors.TextOnPrimary);
        _btnSubmit.Click += BtnSubmit_Click;

        _card.Controls.Add(_noticeBanner);
        _card.Controls.Add(_lblTitle);
        _card.Controls.Add(_lblNewDisplay);
        _card.Controls.Add(_txtNewDisplay);
        _card.Controls.Add(_lblHint);
        _card.Controls.Add(_lblStatus);
        _card.Controls.Add(_btnCancel);
        _card.Controls.Add(_btnSubmit);

        Controls.Add(_card);
        AcceptButton = _btnSubmit;
        CancelButton = _btnCancel;
        ActiveControl = _txtNewDisplay;

        Load += (_, _) =>
        {
            UIHelper.ApplyRoundedRegion(_card, 14);
            UIHelper.ApplyRoundedRegion(_noticeBanner, 10);
            UIHelper.ApplyRoundedRegion(_btnSubmit, 10);
            UIHelper.ApplyRoundedRegion(_btnCancel, 10);
            _txtNewDisplay.Focus();
        };

        Disposed += (_, _) =>
        {
            if (_lifetimeDisposed) return;
            _lifetimeDisposed = true;
            _lifetime.Cancel();
            _lifetime.Dispose();
        };
    }

    private void SetBusy(bool busy)
    {
        _txtNewDisplay.Enabled = !busy;
        _btnSubmit.Enabled = !busy;
        _btnCancel.Enabled = !busy;
        _btnSubmit.Text = busy ? "Đang cập nhật tên…" : "Đổi tên & Đăng nhập";
        UseWaitCursor = busy;
    }

    private void ShowStatus(string message, Color color)
    {
        _lblStatus.ForeColor = color;
        _lblStatus.Text = message;
        _card.Invalidate();
    }

    private async void BtnSubmit_Click(object? sender, EventArgs e)
    {
        string candidate = _txtNewDisplay.Text.Trim();
        if (candidate.Length == 0 || candidate.Length > 100)
        {
            ShowStatus("Vui lòng nhập tên hiển thị mới (từ 1 đến 100 ký tự).", ThemeColors.DangerText);
            _txtNewDisplay.Focus();
            return;
        }
        if (candidate.Any(char.IsControl))
        {
            ShowStatus("Tên hiển thị không được chứa ký tự điều khiển.", ThemeColors.DangerText);
            _txtNewDisplay.Focus();
            return;
        }
        if (string.Equals(candidate, _currentDisplayName.Trim(), StringComparison.OrdinalIgnoreCase))
        {
            ShowStatus("Tên hiển thị mới phải khác tên hiện tại đang bị trùng.", ThemeColors.DangerText);
            _txtNewDisplay.Focus();
            _txtNewDisplay.SelectAll();
            return;
        }

        SetBusy(true);
        ShowStatus("Đang kiểm tra và lưu tên hiển thị mới…", ThemeColors.TextSecondary);
        try
        {
            var result = await _submitRenameAsync(candidate, _lifetime.Token);
            if (IsDisposed) return;

            if (result.Success && result.Player is not null)
            {
                CompletedResponse = result;
                DialogResult = DialogResult.OK;
                Close();
                return;
            }

            string message = result.Code switch
            {
                "display_name_taken" => "Tên hiển thị này cũng đã được sử dụng. Vui lòng chọn tên khác.",
                "invalid_display_name" => "Tên hiển thị mới không hợp lệ (1–100 ký tự, không ký tự điều khiển).",
                "display_name_update_denied" => "Máy chủ chưa được cấp quyền cập nhật tên hiển thị (UPDATE display_name).",
                "invalid_credentials" => "Phiên xác thực không còn hợp lệ. Vui lòng đăng nhập lại.",
                "service_busy" => "Máy chủ đang bận. Vui lòng thử lại sau giây lát.",
                "service_unavailable" => "Không thể cập nhật tên hiển thị lúc này. Vui lòng thử lại.",
                _ => "Không thể đổi tên hiển thị. Vui lòng thử lại."
            };
            ShowStatus(message, ThemeColors.DangerText);
            _txtNewDisplay.Focus();
            _txtNewDisplay.SelectAll();
        }
        catch (OperationCanceledException)
        {
            if (!IsDisposed) ShowStatus("Yêu cầu đã bị hủy hoặc hết thời gian chờ.", ThemeColors.DangerText);
        }
        catch (Exception ex) when (ex is IOException or System.Net.Sockets.SocketException or System.Security.Authentication.AuthenticationException or ArgumentException or InvalidOperationException)
        {
            if (!IsDisposed) ShowStatus("Mất kết nối tới máy chủ xác thực. Vui lòng thử lại.", ThemeColors.DangerText);
        }
        finally
        {
            if (!IsDisposed) SetBusy(false);
        }
    }
}
