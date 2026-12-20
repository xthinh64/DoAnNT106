namespace OnlineChessGame;

internal sealed class PromotionDialog : Form
{
    public char? SelectedPiece { get; private set; }

    public PromotionDialog()
    {
        Text = "Phong cấp tốt";
        StartPosition = FormStartPosition.CenterParent;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        ClientSize = new Size(372, 156);
        BackColor = ThemeColors.Background;

        Controls.Add(new Label
        {
            Text = "Chọn quân muốn phong cấp",
            Font = ThemeColors.FontHeading,
            ForeColor = ThemeColors.TextPrimary,
            AutoSize = true,
            Location = new Point(24, 20),
            UseMnemonic = false
        });

        (char Code, string Text)[] options =
        [
            ('q', "♛ Hậu"),
            ('r', "♜ Xe"),
            ('b', "♝ Tượng"),
            ('n', "♞ Mã")
        ];

        for (int i = 0; i < options.Length; i++)
        {
            var option = options[i];
            var button = new Button
            {
                Text = option.Text,
                Tag = option.Code,
                Font = ThemeColors.FontPromotionPiece,
                Size = new Size(78, 52),
                Location = new Point(20 + i * 84, 72),
                Cursor = Cursors.Hand
            };
            UIHelper.StyleButton(button, ThemeColors.Surface, ThemeColors.TextPrimary, ThemeColors.Border);
            UIHelper.ApplyRoundedRegion(button, 10);
            button.Click += (_, _) =>
            {
                SelectedPiece = (char)button.Tag;
                DialogResult = DialogResult.OK;
                Close();
            };
            Controls.Add(button);
        }
    }
}
