"""Focused wiring checks; runtime controls are exercised by UiSmoke."""
import pathlib
import re
import unittest
ROOT = pathlib.Path(__file__).resolve().parents[1]

class GameUiContract(unittest.TestCase):
    def test_lobby_does_not_invent_history(self):
        source = (ROOT / 'Design/DashboardForm.cs').read_text(encoding='utf-8-sig')
        self.assertNotIn('GrandMaster_VN', source)
        self.assertIn('AuthConnection.Player = null', source)

    def test_caro_uses_engine_and_owned_delay(self):
        source = (ROOT / 'Design/CaroBoardForm.cs').read_text(encoding='utf-8-sig')
        self.assertIn('CaroEngine.FindBestMove', source)
        self.assertIn('botDelay?.Dispose()', source)
        self.assertNotIn('new Random()', source)
        self.assertNotIn('MessageBox.Show(message', source)

    def test_p2_3_leaderboard_ui_and_no_gdi_leaks(self):
        dashboard = (ROOT / 'Design/DashboardForm.cs').read_text(encoding='utf-8-sig')
        self.assertIn('OnLeaderboardReceived += LeaderboardReceived', dashboard)
        self.assertIn('OnLeaderboardReceived -= LeaderboardReceived', dashboard)
        self.assertIn('OnLeaderboardError += LeaderboardError', dashboard)
        self.assertIn('OnLeaderboardError -= LeaderboardError', dashboard)
        self.assertIn('RequestLeaderboardAsync', dashboard)
        self.assertIn('dgvLeaderboard', dashboard)

        for path in (ROOT / 'Design').glob('*.cs'):
            if path.name.endswith('.Designer.cs'):
                continue
            source = path.read_text(encoding='utf-8-sig')
            self.assertNotIn('new Region(UIHelper.RoundedRect(', source, f'Leaked Region/GraphicsPath in {path.name}')
            self.assertNotIn('new Region(RoundedRect(', source, f'Leaked Region/GraphicsPath in {path.name}')
            self.assertNotIn('DrawPath(borderPen, UIHelper.RoundedRect(', source, f'Leaked Paint GraphicsPath in {path.name}')
            self.assertNotIn('SelectionFont = new Font(', source, f'Leaked chat Font in {path.name}')
            self.assertNotIn('DefaultCellStyle.Font = new Font(', source, f'Leaked grid Font in {path.name}')
            self.assertIsNone(re.search(r'(?<!using\s)var\s+\w+\s*=\s*new\s+StringFormat', source), f'Leaked StringFormat in {path.name}')

if __name__ == '__main__':
    unittest.main()
