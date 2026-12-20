using System.Drawing.Drawing2D;

namespace OnlineChessGame
{
    public enum AppTheme
    {
        Light,
        DarkGreen
    }

    /// <summary>
    /// Bảng màu và tài nguyên giao diện chung cho toàn bộ ứng dụng.
    /// Hỗ trợ 2 Theme chuẩn đạt độ tương phản cao (WCAG AA/AAA):
    /// - Light: Nền sáng dịu hiện đại, điểm nhấn Xanh dương hoàng gia & Ngọc lam trầm.
    /// - DarkGreen: Nền xanh đêm sâu (Deep Slate), điểm nhấn Xanh ngọc lục bảo & Vàng ấm.
    /// </summary>
    public static class ThemeColors
    {
        public static AppTheme CurrentTheme { get; private set; } = AppTheme.Light;
        public static event Action? ThemeChanged;

        // === Nền và Bề mặt ===
        public static Color Background { get; private set; }
        public static Color Surface { get; private set; }
        public static Color SurfaceAlt { get; private set; }
        public static Color HeaderBg { get; private set; }

        // === Màu chữ ===
        public static Color TextPrimary { get; private set; }
        public static Color TextSecondary { get; private set; }
        public static Color TextOnPrimary { get; private set; }
        public static Color TextOnPrimaryLight { get; private set; }

        // === Màu thương hiệu & Nút bấm ===
        public static Color Primary { get; private set; }
        public static Color PrimaryHover { get; private set; }
        public static Color PrimaryLight { get; private set; }
        public static Color Accent { get; private set; }
        public static Color AccentLight { get; private set; }
        public static Color AccentText { get; private set; }

        // === Trạng thái ===
        public static Color Success { get; private set; }
        public static Color SuccessLight { get; private set; }
        public static Color SuccessText { get; private set; }
        public static Color Warning { get; private set; }
        public static Color WarningLight { get; private set; }
        public static Color WarningText { get; private set; }
        public static Color Danger { get; private set; }
        public static Color DangerHover { get; private set; }
        public static Color DangerLight { get; private set; }
        public static Color DangerText { get; private set; }

        // === Viền & Nhập liệu ===
        public static Color Border { get; private set; }
        public static Color BorderSubtle { get; private set; }
        public static Color BorderFocus { get; private set; }
        public static Color InputBg { get; private set; }
        public static Color InputFg { get; private set; }

        // === Bàn Cờ Vua (8x8) ===
        public static Color ChessSquareLight { get; private set; }
        public static Color ChessSquareDark { get; private set; }
        public static Color ChessHighlight { get; private set; }
        public static Color ChessTargetDot { get; private set; }
        public static Color ChessCoordText { get; private set; }
        public static Color ChessPieceWhiteFill { get; private set; }
        public static Color ChessPieceWhiteStroke { get; private set; }
        public static Color ChessPieceBlackFill { get; private set; }
        public static Color ChessPieceBlackStroke { get; private set; }

        // === Bàn Cờ Caro (15x15) ===
        public static Color CaroBoardBg { get; private set; }
        public static Color CaroGrid { get; private set; }
        public static Color CaroHoshi { get; private set; }
        public static Color CaroCoordText { get; private set; }
        public static Color CaroPieceX { get; private set; }
        public static Color CaroPieceO { get; private set; }

        // === Font chữ chuẩn Segoe UI & Monospace cho đồng hồ ===
        public static readonly Font FontHero = new("Segoe UI", 22F, FontStyle.Bold);
        public static readonly Font FontTitle = new("Segoe UI", 18F, FontStyle.Bold);
        public static readonly Font FontSubtitle = new("Segoe UI", 11F, FontStyle.Regular);
        public static readonly Font FontHeading = new("Segoe UI Semibold", 13F, FontStyle.Bold);
        public static readonly Font FontSubheading = new("Segoe UI Semibold", 10.5F, FontStyle.Bold);
        public static readonly Font FontBody = new("Segoe UI", 10F, FontStyle.Regular);
        public static readonly Font FontBodyBold = new("Segoe UI Semibold", 10F, FontStyle.Bold);
        public static readonly Font FontSmall = new("Segoe UI", 9F, FontStyle.Regular);
        public static readonly Font FontSmallBold = new("Segoe UI Semibold", 9F, FontStyle.Bold);
        public static readonly Font FontButton = new("Segoe UI Semibold", 10.5F, FontStyle.Bold);
        public static readonly Font FontChat = new("Segoe UI", 9.5F, FontStyle.Regular);
        public static readonly Font FontChatBold = new("Segoe UI Semibold", 9.5F, FontStyle.Bold);
        public static readonly Font FontGridHeader = new("Segoe UI Semibold", 9.5F, FontStyle.Bold);
        public static readonly Font FontGridCell = new("Segoe UI", 9.5F, FontStyle.Regular);
        public static readonly Font FontBoardCoord = new("Segoe UI Semibold", 9F, FontStyle.Bold);
        public static readonly Font FontTimer = new("Consolas", 12F, FontStyle.Bold);
        public static readonly Font FontChessPiece = new("Segoe UI Symbol", 32F, FontStyle.Regular);
        public static readonly Font FontPromotionPiece = new("Segoe UI Symbol", 11F, FontStyle.Bold);

        static ThemeColors()
        {
            ApplyTheme(AppTheme.Light);
        }

        public static void ToggleTheme()
        {
            ApplyTheme(CurrentTheme == AppTheme.Light ? AppTheme.DarkGreen : AppTheme.Light);
        }

        public static void ApplyTheme(AppTheme theme)
        {
            CurrentTheme = theme;
            if (theme == AppTheme.Light)
            {
                // ============================================
                // THEME 1: Light (Sáng dịu, tinh tế & dễ nhìn)
                // ============================================
                Background            = Color.FromArgb(243, 246, 251);    // #F3F6FB
                Surface               = Color.White;
                SurfaceAlt            = Color.FromArgb(241, 245, 249);    // Slate 100
                HeaderBg              = Color.White;

                TextPrimary           = Color.FromArgb(15, 23, 42);       // Slate 900 (17.4:1)
                TextSecondary         = Color.FromArgb(71, 85, 105);      // Slate 600 (7.6:1)
                TextOnPrimary         = Color.White;
                TextOnPrimaryLight    = Color.FromArgb(29, 78, 216);      // Blue 700 (7.5:1 on PrimaryLight)

                Primary               = Color.FromArgb(37, 99, 235);      // Blue 600
                PrimaryHover          = Color.FromArgb(29, 78, 216);      // Blue 700
                PrimaryLight          = Color.FromArgb(232, 241, 255);    // Soft Blue tint
                Accent                = Color.FromArgb(15, 118, 110);     // Teal 700
                AccentLight           = Color.FromArgb(230, 247, 245);    // Soft Teal tint
                AccentText            = Color.FromArgb(15, 118, 110);     // Teal 700 (5.2:1)

                Success               = Color.FromArgb(21, 128, 61);      // Green 700
                SuccessLight          = Color.FromArgb(220, 252, 231);    // Green 100
                SuccessText           = Color.FromArgb(21, 128, 61);
                Warning               = Color.FromArgb(180, 83, 9);       // Amber 700
                WarningLight          = Color.FromArgb(254, 243, 199);    // Amber 100
                WarningText           = Color.FromArgb(180, 83, 9);
                Danger                = Color.FromArgb(220, 38, 38);      // Red 600
                DangerHover           = Color.FromArgb(185, 28, 28);
                DangerLight           = Color.FromArgb(254, 236, 236);    // Soft Rose tint
                DangerText            = Color.FromArgb(185, 28, 28);      // Red 700 (5.9:1)

                Border                = Color.FromArgb(214, 223, 236);    // Crisp subtle slate border
                BorderSubtle          = Color.FromArgb(232, 238, 246);    // Table gridlines & dividers
                BorderFocus           = Color.FromArgb(37, 99, 235);

                InputBg               = Color.White;
                InputFg               = Color.FromArgb(15, 23, 42);

                // Cờ Vua (Gỗ tự nhiên ấm mắt)
                ChessSquareLight      = Color.FromArgb(240, 217, 181);
                ChessSquareDark       = Color.FromArgb(181, 136, 99);
                ChessHighlight        = Color.FromArgb(246, 214, 118);
                ChessTargetDot        = Color.FromArgb(105, 37, 99, 235);
                ChessCoordText        = Color.FromArgb(71, 85, 105);
                ChessPieceWhiteFill   = Color.FromArgb(255, 255, 255);
                ChessPieceWhiteStroke = Color.FromArgb(30, 41, 59);
                ChessPieceBlackFill   = Color.FromArgb(30, 41, 59);
                ChessPieceBlackStroke = Color.FromArgb(241, 245, 249);

                // Cờ Caro (Giấy ngà ấm)
                CaroBoardBg           = Color.FromArgb(252, 250, 245);
                CaroGrid              = Color.FromArgb(203, 213, 225);
                CaroHoshi             = Color.FromArgb(71, 85, 105);
                CaroCoordText         = Color.FromArgb(100, 116, 139);
                CaroPieceX            = Color.FromArgb(37, 99, 235);
                CaroPieceO            = Color.FromArgb(220, 38, 38);
            }
            else
            {
                // ============================================
                // THEME 2: Dark & Felt Emerald (Xanh đêm & Ngọc lục bảo)
                // ============================================
                Background            = Color.FromArgb(14, 22, 36);       // #0E1624 Deep Slate
                Surface               = Color.FromArgb(22, 33, 51);       // #162133 Card Surface
                SurfaceAlt            = Color.FromArgb(30, 44, 68);       // #1E2C44 Elevated Pill/Header
                HeaderBg              = Color.FromArgb(22, 33, 51);

                TextPrimary           = Color.FromArgb(241, 245, 249);    // Slate 100 (14.3:1)
                TextSecondary         = Color.FromArgb(148, 163, 184);    // Slate 400 (6.3:1)
                TextOnPrimary         = Color.FromArgb(7, 26, 20);        // Deep forest ink (8.1:1)
                TextOnPrimaryLight    = Color.FromArgb(110, 231, 183);    // Emerald 300 (8.9:1 on PrimaryLight)

                Primary               = Color.FromArgb(16, 185, 129);     // Emerald 500
                PrimaryHover          = Color.FromArgb(52, 211, 153);     // Emerald 400
                PrimaryLight          = Color.FromArgb(17, 56, 46);       // Deep Emerald tint
                Accent                = Color.FromArgb(245, 158, 11);     // Warm Gold / Amber 500
                AccentLight           = Color.FromArgb(61, 46, 16);       // Deep Gold tint
                AccentText            = Color.FromArgb(252, 211, 77);     // Amber 300 (9.3:1)

                Success               = Color.FromArgb(16, 185, 129);
                SuccessLight          = Color.FromArgb(17, 56, 46);
                SuccessText           = Color.FromArgb(110, 231, 183);
                Warning               = Color.FromArgb(245, 158, 11);
                WarningLight          = Color.FromArgb(61, 43, 16);
                WarningText           = Color.FromArgb(252, 211, 77);
                Danger                = Color.FromArgb(239, 68, 68);
                DangerHover           = Color.FromArgb(220, 38, 38);
                DangerLight           = Color.FromArgb(63, 26, 36);
                DangerText            = Color.FromArgb(252, 165, 165);    // Red 300 (7.6:1)

                Border                = Color.FromArgb(44, 62, 92);       // Visible refined border
                BorderSubtle          = Color.FromArgb(34, 49, 74);       // Subtle gridlines
                BorderFocus           = Color.FromArgb(52, 211, 153);

                InputBg               = Color.FromArgb(16, 25, 41);
                InputFg               = Color.FromArgb(241, 245, 249);

                // Cờ Vua (Xanh nỉ rừng đêm thanh lịch)
                ChessSquareLight      = Color.FromArgb(50, 74, 60);
                ChessSquareDark       = Color.FromArgb(26, 41, 33);
                ChessHighlight        = Color.FromArgb(217, 155, 38);     // Gold highlight dịu mắt
                ChessTargetDot        = Color.FromArgb(135, 52, 211, 153);
                ChessCoordText        = Color.FromArgb(148, 163, 184);
                ChessPieceWhiteFill   = Color.FromArgb(240, 253, 244);
                ChessPieceWhiteStroke = Color.FromArgb(15, 23, 42);
                ChessPieceBlackFill   = Color.FromArgb(15, 23, 35);
                ChessPieceBlackStroke = Color.FromArgb(110, 231, 183);

                // Cờ Caro
                CaroBoardBg           = Color.FromArgb(16, 24, 38);
                CaroGrid              = Color.FromArgb(42, 58, 84);
                CaroHoshi             = Color.FromArgb(52, 211, 153);
                CaroCoordText         = Color.FromArgb(148, 163, 184);
                CaroPieceX            = Color.FromArgb(52, 211, 153);
                CaroPieceO            = Color.FromArgb(251, 113, 133);
            }

            ThemeChanged?.Invoke();
        }
    }

    /// <summary>
    /// Helper tiện ích vẽ giao diện WinForms hiện đại (không rò rỉ GDI handle).
    /// </summary>
    public static class UIHelper
    {
        public static GraphicsPath RoundedRect(Rectangle bounds, int radius)
        {
            var path = new GraphicsPath();
            if (bounds.Width <= 0 || bounds.Height <= 0)
                return path;

            int r = Math.Min(radius, Math.Min(bounds.Width, bounds.Height) / 2);
            if (r <= 0)
            {
                path.AddRectangle(bounds);
                return path;
            }

            int d = r * 2;
            path.AddArc(bounds.X, bounds.Y, d, d, 180, 90);
            path.AddArc(bounds.Right - d, bounds.Y, d, d, 270, 90);
            path.AddArc(bounds.Right - d, bounds.Bottom - d, d, d, 0, 90);
            path.AddArc(bounds.X, bounds.Bottom - d, d, d, 90, 90);
            path.CloseFigure();
            return path;
        }

        private static void DisposeControlRegion(object? sender, EventArgs e)
        {
            if (sender is Control control && control.Region is { } region)
            {
                control.Region = null;
                region.Dispose();
            }
        }

        public static void ApplyRoundedRegion(Control control, int radius)
        {
            if (control.Width <= 0 || control.Height <= 0) return;
            if (radius <= 0)
            {
                var existing = control.Region;
                control.Region = null;
                existing?.Dispose();
                return;
            }
            using var path = RoundedRect(new Rectangle(0, 0, control.Width, control.Height), radius);
            var oldRegion = control.Region;
            control.Region = new Region(path);
            oldRegion?.Dispose();
            control.Disposed -= DisposeControlRegion;
            control.Disposed += DisposeControlRegion;
        }

        /// <summary>Vẽ viền bo góc chống răng cưa cho thẻ/panel và tùy chọn thanh nhấn trên cùng hoặc bên trái.</summary>
        public static void PaintCardBorder(Graphics g, Size size, int radius, Color? borderColor = null, Color? topAccent = null, Color? leftAccent = null)
        {
            if (size.Width < 4 || size.Height < 4) return;
            g.SmoothingMode = SmoothingMode.AntiAlias;

            using var path = RoundedRect(new Rectangle(0, 0, size.Width - 1, size.Height - 1), radius);
            if (topAccent.HasValue || leftAccent.HasValue)
            {
                var state = g.Save();
                g.SetClip(path);
                if (topAccent is { } accentTop)
                {
                    using var accentBrush = new SolidBrush(accentTop);
                    g.FillRectangle(accentBrush, 0, 0, size.Width, 3);
                }
                if (leftAccent is { } accentLeft)
                {
                    using var accentBrush = new SolidBrush(accentLeft);
                    g.FillRectangle(accentBrush, 0, 0, 4, size.Height);
                }
                g.Restore(state);
            }

            using var pen = new Pen(borderColor ?? ThemeColors.Border, 1f);
            g.DrawPath(pen, path);
        }

        /// <summary>Vẽ đường phân cách ngang mảnh ở cạnh dưới header.</summary>
        public static void PaintBottomDivider(Graphics g, Size size, Color? color = null)
        {
            if (size.Width <= 0 || size.Height <= 0) return;
            using var pen = new Pen(color ?? ThemeColors.Border, 1f);
            g.DrawLine(pen, 0, size.Height - 1, size.Width, size.Height - 1);
        }

        /// <summary>Vẽ khung viền bo góc và vòng focus rõ ràng quanh TextBox.</summary>
        public static void PaintInputFrame(Graphics g, Control input, int radius = 8, bool isError = false)
        {
            if (!input.Visible || input.Width <= 0 || input.Height <= 0) return;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            bool focused = input.Focused;
            var rect = new Rectangle(input.Left - 1, input.Top - 1, input.Width + 1, input.Height + 1);
            Color stroke = isError
                ? ThemeColors.Danger
                : focused ? ThemeColors.BorderFocus : ThemeColors.Border;

            if (focused || isError)
            {
                var outer = new Rectangle(rect.X - 2, rect.Y - 2, rect.Width + 4, rect.Height + 4);
                Color halo = Color.FromArgb(ThemeColors.CurrentTheme == AppTheme.Light ? 45 : 70, stroke);
                using var haloPath = RoundedRect(outer, radius + 2);
                using var haloPen = new Pen(halo, 2.5f);
                g.DrawPath(haloPen, haloPath);
            }

            using var path = RoundedRect(rect, radius);
            using var pen = new Pen(stroke, focused ? 1.75f : 1f);
            g.DrawPath(pen, path);
        }

        /// <summary>Áp dụng style nút phẳng có hover/pressed hài hòa và tùy chọn viền.</summary>
        public static void StyleButton(Button btn, Color back, Color fore, Color? borderColor = null)
        {
            btn.FlatStyle = FlatStyle.Flat;
            btn.BackColor = back;
            btn.ForeColor = fore;
            btn.FlatAppearance.BorderSize = borderColor.HasValue ? 1 : 0;
            if (borderColor is { } border)
                btn.FlatAppearance.BorderColor = border;

            bool isDark = ThemeColors.CurrentTheme == AppTheme.DarkGreen;
            btn.FlatAppearance.MouseOverBackColor = Blend(back, isDark ? Color.White : Color.Black, isDark ? 0.12f : 0.08f);
            btn.FlatAppearance.MouseDownBackColor = Blend(back, isDark ? Color.White : Color.Black, isDark ? 0.20f : 0.16f);
        }

        public static Color Blend(Color baseColor, Color overlay, float amount)
        {
            float t = Math.Clamp(amount, 0f, 1f);
            int r = (int)Math.Round(baseColor.R + (overlay.R - baseColor.R) * t);
            int g = (int)Math.Round(baseColor.G + (overlay.G - baseColor.G) * t);
            int b = (int)Math.Round(baseColor.B + (overlay.B - baseColor.B) * t);
            return Color.FromArgb(baseColor.A, Math.Clamp(r, 0, 255), Math.Clamp(g, 0, 255), Math.Clamp(b, 0, 255));
        }

        public static Button CreateRoundedButton(string text, Color back, Color fore, int w, int h, int radius = 8)
        {
            var btn = new Button
            {
                Text = text,
                Size = new Size(w, h),
                FlatStyle = FlatStyle.Flat,
                Font = ThemeColors.FontButton,
                Cursor = Cursors.Hand,
                TextAlign = ContentAlignment.MiddleCenter
            };
            StyleButton(btn, back, fore);
            ApplyRoundedRegion(btn, radius);
            return btn;
        }

        public static Panel CreateStyledTextBox(out TextBox textBox, int width, int height = 46, bool isPassword = false, string placeholder = "")
        {
            var panel = new Panel
            {
                Size = new Size(width, height),
                BackColor = ThemeColors.InputBg,
                Padding = new Padding(14, 11, 14, 11)
            };

            panel.Paint += (s, e) =>
            {
                e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
                using var pen = new Pen(panel.ContainsFocus ? ThemeColors.BorderFocus : ThemeColors.Border, 1.5f);
                using var borderPath = RoundedRect(new Rectangle(0, 0, panel.Width - 1, panel.Height - 1), 8);
                e.Graphics.DrawPath(pen, borderPath);
            };
            ApplyRoundedRegion(panel, 8);

            var tb = new TextBox
            {
                Dock = DockStyle.Fill,
                BorderStyle = BorderStyle.None,
                Font = ThemeColors.FontBody,
                ForeColor = ThemeColors.InputFg,
                BackColor = ThemeColors.InputBg
            };
            if (isPassword) tb.PasswordChar = '•';

            if (!string.IsNullOrEmpty(placeholder))
            {
                tb.Text = placeholder;
                tb.ForeColor = ThemeColors.TextSecondary;
                tb.GotFocus += (s, e) =>
                {
                    if (tb.Text == placeholder)
                    {
                        tb.Text = "";
                        tb.ForeColor = ThemeColors.InputFg;
                        if (isPassword) tb.PasswordChar = '•';
                    }
                };
                tb.LostFocus += (s, e) =>
                {
                    if (string.IsNullOrWhiteSpace(tb.Text))
                    {
                        tb.Text = placeholder;
                        tb.ForeColor = ThemeColors.TextSecondary;
                        if (isPassword) tb.PasswordChar = '\0';
                    }
                };
                if (isPassword) tb.PasswordChar = '\0';
            }

            tb.Enter += (s, e) => panel.Invalidate();
            tb.Leave += (s, e) => panel.Invalidate();

            textBox = tb;
            panel.Controls.Add(tb);
            return panel;
        }

        public static Button CreateThemeToggleButton(Action onThemeToggled, int width = 160, int height = 36)
        {
            string GetThemeText() => ThemeColors.CurrentTheme == AppTheme.Light
                ? "Giao diện sáng"
                : "Giao diện tối";

            var btn = CreateRoundedButton(GetThemeText(), ThemeColors.PrimaryLight, ThemeColors.TextOnPrimaryLight, width, height, 8);
            btn.Font = ThemeColors.FontSmallBold;
            btn.Click += (s, e) =>
            {
                ThemeColors.ToggleTheme();
                onThemeToggled();
            };
            return btn;
        }
    }

    /// <summary>
    /// Custom Panel với DoubleBuffering mượt mà để chống giật/nhấp nháy khi vẽ GDI+.
    /// </summary>
    public class DoubleBufferedPanel : Panel
    {
        public DoubleBufferedPanel()
        {
            DoubleBuffered = true;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer, true);
            UpdateStyles();
        }
    }
}
