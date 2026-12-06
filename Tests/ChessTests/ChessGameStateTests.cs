using Chess;
using OnlineChessGame.Chess;
using Xunit;

namespace ChessTests;

public sealed class ChessGameStateTests
{
    [Theory]
    [InlineData("easy")]
    [InlineData("medium")]
    [InlineData("hard")]
    public void LocalEngineCanReplyWithoutExecutable(string level)
    {
        var game = new ChessGameState();
        Apply(game, "f2f3", "e7e5", "g2g4");
        var difficulty = ChessDifficulty.All.Single(d => d.Id == level);
        string reply = LocalChessEngine.ChooseMove(game.Fen, difficulty);
        Assert.Contains(reply, game.GetAllLegalMoves());
        if (difficulty != ChessDifficulty.Easy) Assert.Equal("d8h4", reply);
    }

    [Fact]
    public void InitialPositionHasTwentyLegalMoves()
    {
        var game = new ChessGameState();

        Assert.True(game.WhiteToMove);
        Assert.Equal(20, game.GetAllLegalMoves().Count);
        Assert.Contains("e2e4", game.GetAllLegalMoves());
    }

    [Fact]
    public void FoolsMateIsDetectedAsBlackCheckmate()
    {
        var game = new ChessGameState();

        Apply(game, "f2f3", "e7e5", "g2g4", "d8h4");

        Assert.True(game.IsEndGame);
        Assert.Equal(EndgameType.Checkmate, game.EndgameType);
        Assert.False(game.WhiteWon);
    }

    [Fact]
    public void CastlingMovesKingAndRookAndUpdatesFen()
    {
        var game = new ChessGameState();

        Apply(game, "e2e4", "e7e5", "g1f3", "b8c6", "f1e2", "g8f6", "e1g1");

        Assert.StartsWith("r1bqkb1r/pppp1ppp/2n2n2/4p3/4P3/5N2/PPPPBPPP/RNBQ1RK1", game.Fen);
    }

    [Fact]
    public void EnPassantRemovesCapturedPawn()
    {
        var game = new ChessGameState();

        Apply(game, "e2e4", "a7a6", "e4e5", "d7d5", "e5d6");

        Assert.StartsWith("rnbqkbnr/1pp1pppp/p2P4/8/8/8/PPPP1PPP/RNBQKBNR", game.Fen);
    }

    [Theory]
    [InlineData("a7a8q", "Q3k3")]
    [InlineData("a7a8n", "N3k3")]
    public void PawnCanPromoteToSelectedPiece(string move, string expectedFirstRank)
    {
        var game = new ChessGameState("4k3/P7/8/8/8/8/8/4K3 w - - 0 1");

        Assert.True(game.TryApplyMove(move, out string error), error);

        Assert.StartsWith(expectedFirstRank, game.Fen);
    }

    [Fact]
    public void BlackPerspectiveFlipsBoard180DegreesAndMapsClicksToUci()
    {
        // Quân Trắng (flipped = false): e1 ở hàng dưới (7,4), a8 ở góc trên trái (0,0)
        Assert.Equal((0, 0), ChessGameState.BoardToDisplay(0, 0, flipped: false));
        Assert.Equal((7, 4), ChessGameState.BoardToDisplay(7, 4, flipped: false));

        // Quân Đen (flipped = true): h8 (0,7) ở góc dưới trái (7,0), e8 (0,4) ở (7,3), d8 (0,3) ở (7,4), a8 (0,0) ở góc dưới phải (7,7)
        Assert.Equal((7, 0), ChessGameState.BoardToDisplay(0, 7, flipped: true));
        Assert.Equal((7, 3), ChessGameState.BoardToDisplay(0, 4, flipped: true));
        Assert.Equal((7, 4), ChessGameState.BoardToDisplay(0, 3, flipped: true));
        Assert.Equal((7, 7), ChessGameState.BoardToDisplay(0, 0, flipped: true));

        for (int r = 0; r < 8; r++)
        {
            for (int c = 0; c < 8; c++)
            {
                var normal = ChessGameState.BoardToDisplay(r, c, flipped: false);
                Assert.Equal((r, c), ChessGameState.DisplayToBoard(normal.DisplayRow, normal.DisplayColumn, flipped: false));

                var black = ChessGameState.BoardToDisplay(r, c, flipped: true);
                Assert.Equal((r, c), ChessGameState.DisplayToBoard(black.DisplayRow, black.DisplayColumn, flipped: true));
            }
        }

        // Sau khi Trắng đi e2e4, người chơi Quân Đen bấm từ vị trí hiển thị (6,3) -> (4,3) tương ứng e7 -> e5
        var game = new ChessGameState();
        Assert.True(game.TryApplyMove("e2e4", out _));
        var from = ChessGameState.DisplayToBoard(6, 3, flipped: true);
        var to = ChessGameState.DisplayToBoard(4, 3, flipped: true);
        Assert.Equal("e7", ChessGameState.CoordinatesToSquare(from.Row, from.Column));
        Assert.Equal("e5", ChessGameState.CoordinatesToSquare(to.Row, to.Column));
        Assert.Contains("e7e5", game.GetLegalMovesFrom(from.Row, from.Column));
    }

    private static void Apply(ChessGameState game, params string[] moves)
    {
        foreach (string move in moves)
            Assert.True(game.TryApplyMove(move, out string error), error);
    }
}
