using OnlineChessGame.Chess;

namespace OnlineChessGame;

internal sealed class ChessDifficultyDialog : Form
{
    public ChessDifficulty? SelectedDifficulty { get; private set; }

    public ChessDifficultyDialog()
    {
        Text = "Chọn độ khó cờ vua";
        StartPosition = FormStartPosition.CenterParent;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        ClientSize = new Size(520, 404);
        BackColor = ThemeColors.Background;

        var title = new Label
        {
            Text = "Chọn trình độ máy",
            Font = ThemeColors.FontTitle,
            ForeColor = ThemeColors.TextPrimary,
            AutoSize = true,
            Location = new Point(24, 20),
            UseMnemonic = false
        };
        Controls.Add(title);

        var subtitle = new Label
        {
            Text = "Bạn có thể đổi mức độ bằng cách quay lại sảnh và mở ván mới.",
            Font = ThemeColors.FontBody,
            ForeColor = ThemeColors.TextSecondary,
            AutoSize = true,
            Location = new Point(24, 58),
            UseMnemonic = false
        };
        Controls.Add(subtitle);

        int y = 98;
        bool local = StockfishClient.FindExecutable() is null;
        foreach (ChessDifficulty difficulty in ChessDifficulty.All.Where(d => !local || d != ChessDifficulty.Expert))
        {
            var button = new Button
            {
                Text = local ? difficulty.DisplayName : $"{difficulty.DisplayName}  ·  Elo khoảng {difficulty.DisplayElo}\r\n{difficulty.Description}",
                Tag = difficulty,
                Font = ThemeColors.FontBodyBold,
                TextAlign = ContentAlignment.MiddleLeft,
                Padding = new Padding(16, 0, 12, 0),
                Size = new Size(472, 60),
                Location = new Point(24, y),
                Cursor = Cursors.Hand
            };
            UIHelper.StyleButton(button, ThemeColors.Surface, ThemeColors.TextPrimary, ThemeColors.Border);
            UIHelper.ApplyRoundedRegion(button, 10);
            button.Click += (_, _) =>
            {
                SelectedDifficulty = (ChessDifficulty)button.Tag;
                DialogResult = DialogResult.OK;
                Close();
            };
            Controls.Add(button);
            y += 68;
        }
    }
}
