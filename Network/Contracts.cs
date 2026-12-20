namespace OnlineChessGame.Network;

public sealed record AuthRequest(string Action, string Username, string Password, string? DisplayName = null);
public sealed record PlayerProfile(int UserId, string Username, string DisplayName, int ChessElo, int CaroElo)
{
    public const int DefaultElo = 600;
}
public sealed record AuthResponse(bool Success, string Code, string Message, PlayerProfile? Player = null, string? GameToken = null, string? SessionToken = null);
public interface IPlayerProfileReader
{
    Task<PlayerProfile?> ReadProfileAsync(int userId, CancellationToken ct);
}

public interface IAuthService
{
    Task<AuthResponse> HandleAsync(AuthRequest request, CancellationToken ct);
}

// Dữ liệu 1 người chơi trên bảng xếp hạng Top 5
public sealed record LeaderboardEntry(
    int Rank,
    int UserId,
    string Username,
    string DisplayName,
    int Elo,
    string GameMode
);

// Thông tin tóm tắt của 1 phòng đang diễn ra để hiển thị ở sảnh
public sealed record ActiveRoomInfo(
    string RoomId,
    string GameMode,   // "CHESS" hoặc "CARO"
    string Player1,
    int Player1Elo,
    string Player2,
    int Player2Elo,
    int SpectatorCount,
    bool IsRecovering = false
);

// Interface đọc bảng xếp hạng (MySqlAuthService sẽ implement interface này)
public interface ILeaderboardReader
{
    Task<IReadOnlyList<LeaderboardEntry>> GetTopEloAsync(string gameMode, int limit = 5, CancellationToken ct = default);
}

public enum DisplayNameUpdateResult
{
    Updated,
    Taken,
    PermissionDenied,
    Unavailable
}

public interface IDisplayNameStore
{
    Task<bool> HasDuplicateDisplayNameAsync(int userId, string displayName, CancellationToken ct = default);
    Task<DisplayNameUpdateResult> TryUpdateDisplayNameAsync(int userId, string newDisplayName, CancellationToken ct = default);
}
