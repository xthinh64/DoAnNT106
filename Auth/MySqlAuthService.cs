using MySqlConnector;
using OnlineChessGame.Network;

namespace OnlineChessGame.Auth;

public sealed class MySqlAuthService(string connectionString, bool allowLegacyMigration = false) : IAuthService, IPlayerProfileReader, ILeaderboardReader, IDisplayNameStore
{
    public async Task<PlayerProfile?> ReadProfileAsync(int userId, CancellationToken ct)
    {
        await using var db = new MySqlConnection(connectionString);
        await db.OpenAsync(ct);
        await using var command = new MySqlCommand("SELECT u.user_id,u.username,u.display_name,COALESCE(c.elo,@defaultElo),COALESCE(r.elo,@defaultElo) FROM Users u LEFT JOIN UserGameStats c ON c.user_id=u.user_id AND c.game_type='CHESS' LEFT JOIN UserGameStats r ON r.user_id=u.user_id AND r.game_type='CARO' WHERE u.user_id=@id", db);
        command.Parameters.AddWithValue("@id", userId);
        command.Parameters.AddWithValue("@defaultElo", PlayerProfile.DefaultElo);
        await using var row = await command.ExecuteReaderAsync(ct);
        return await row.ReadAsync(ct) ? new PlayerProfile(row.GetInt32(0),row.GetString(1),row.IsDBNull(2) ? row.GetString(1) : row.GetString(2),row.GetInt32(3),row.GetInt32(4)) : null;
    }

    // ================= THÊM HÀM LẤY TOP 5 ELO VÀO MySqlAuthService =================
    public async Task<IReadOnlyList<LeaderboardEntry>> GetTopEloAsync(
        string gameMode, int limit = 5, CancellationToken ct = default)
    {
        string mode = string.IsNullOrWhiteSpace(gameMode) ? "CHESS" : gameMode.Trim().ToUpperInvariant();
        if (mode is not ("CHESS" or "CARO" or "ALL"))
            throw new ArgumentException("Invalid leaderboard game mode.", nameof(gameMode));
        int safeLimit = Math.Clamp(limit, 1, 50);

        await using var db = new MySqlConnection(connectionString);
        await db.OpenAsync(ct);

        // Nếu mode == "ALL" thì lấy Elo cao nhất giữa Cờ Vua và Caro của mỗi người chơi;
        // ngược lại lấy đúng Elo của chế độ chơi được yêu cầu ("CHESS" hoặc "CARO").
        string sql = mode == "ALL"
            ? """
          SELECT u.user_id,
                 u.username,
                 COALESCE(NULLIF(u.display_name, ''), u.username) AS display_name,
                 GREATEST(COALESCE(c.elo, @defaultElo), COALESCE(r.elo, @defaultElo)) AS best_elo
          FROM Users u
          LEFT JOIN UserGameStats c ON c.user_id = u.user_id AND c.game_type = 'CHESS'
          LEFT JOIN UserGameStats r ON r.user_id = u.user_id AND r.game_type = 'CARO'
          ORDER BY best_elo DESC, u.user_id ASC
          LIMIT @limit
          """
            : """
          SELECT u.user_id,
                 u.username,
                 COALESCE(NULLIF(u.display_name, ''), u.username) AS display_name,
                 COALESCE(s.elo, @defaultElo) AS effective_elo
          FROM Users u
          LEFT JOIN UserGameStats s ON s.user_id = u.user_id AND s.game_type = @mode
          ORDER BY effective_elo DESC, u.user_id ASC
          LIMIT @limit
          """;

        await using var cmd = new MySqlCommand(sql, db);
        if (mode != "ALL")
            cmd.Parameters.AddWithValue("@mode", mode);
        cmd.Parameters.AddWithValue("@defaultElo", PlayerProfile.DefaultElo);
        cmd.Parameters.AddWithValue("@limit", safeLimit);

        var list = new List<LeaderboardEntry>();
        await using var reader = await cmd.ExecuteReaderAsync(ct);
        int rank = 1;
        while (await reader.ReadAsync(ct))
        {
            list.Add(new LeaderboardEntry(
                Rank: rank++,
                UserId: reader.GetInt32(0),
                Username: reader.GetString(1),
                DisplayName: reader.GetString(2),
                Elo: reader.GetInt32(3),
                GameMode: mode
            ));
        }
        return list;
    }

    public async Task<bool> HasDuplicateDisplayNameAsync(int userId, string displayName, CancellationToken ct = default)
    {
        string normalized = displayName.Trim();
        if (normalized.Length == 0) return false;
        await using var db = new MySqlConnection(connectionString);
        await db.OpenAsync(ct);
        await using var cmd = new MySqlCommand("""
            SELECT 1
            FROM Users
            WHERE user_id < @id
              AND LOWER(TRIM(COALESCE(NULLIF(display_name, ''), username))) = LOWER(@display)
            LIMIT 1
            """, db);
        cmd.Parameters.AddWithValue("@id", userId);
        cmd.Parameters.AddWithValue("@display", normalized);
        return await cmd.ExecuteScalarAsync(ct) is not null;
    }

    public async Task<DisplayNameUpdateResult> TryUpdateDisplayNameAsync(int userId, string newDisplayName, CancellationToken ct = default)
    {
        string trimmed = newDisplayName.Trim();
        if (!DisplayNameRules.IsValid(trimmed))
            return DisplayNameUpdateResult.Unavailable;

        try
        {
            await using var db = new MySqlConnection(connectionString);
            await db.OpenAsync(ct);
            await using var tx = await db.BeginTransactionAsync(ct);
            await using (var check = new MySqlCommand("""
                SELECT 1
                FROM Users
                WHERE user_id <> @id
                  AND LOWER(TRIM(COALESCE(NULLIF(display_name, ''), username))) = LOWER(@display)
                LIMIT 1
                FOR UPDATE
                """, db, tx))
            {
                check.Parameters.AddWithValue("@id", userId);
                check.Parameters.AddWithValue("@display", trimmed);
                if (await check.ExecuteScalarAsync(ct) is not null)
                {
                    await tx.RollbackAsync(ct);
                    return DisplayNameUpdateResult.Taken;
                }
            }

            await using (var update = new MySqlCommand(
                "UPDATE Users SET display_name = @display WHERE user_id = @id", db, tx))
            {
                update.Parameters.AddWithValue("@display", trimmed);
                update.Parameters.AddWithValue("@id", userId);
                await update.ExecuteNonQueryAsync(ct);
            }

            await tx.CommitAsync(ct);
            return DisplayNameUpdateResult.Updated;
        }
        catch (MySqlException ex) when (!ct.IsCancellationRequested && ex.Number == 1142)
        {
            return DisplayNameUpdateResult.PermissionDenied;
        }
        catch (MySqlException) when (!ct.IsCancellationRequested)
        {
            return DisplayNameUpdateResult.Unavailable;
        }
    }

    private static readonly string DummyHash = PasswordHasher.Hash("dummy-not-an-account-password");
    private static AuthResponse Invalid() => new(false, "invalid_request", "Invalid authentication request.");
    private static AuthResponse Failed() => new(false, "invalid_credentials", "Invalid username or password.");

    public async Task<AuthResponse> HandleAsync(AuthRequest request, CancellationToken ct = default)
    {
        try { return await HandleCoreAsync(request, ct); }
        catch (MySqlException e) when (!ct.IsCancellationRequested && e.Number == 1062 && request?.Action == "signup")
        { return new(false, "username_taken", "Username is unavailable."); }
        catch (MySqlException) when (!ct.IsCancellationRequested)
        { return new(false, "service_unavailable", "Authentication service is temporarily unavailable."); }
    }

    private async Task<AuthResponse> HandleCoreAsync(AuthRequest request, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        if (request is null || request.Action is not ("signin" or "signup") || request.Username is null || request.Password is null) return Invalid();
        var username = request.Username.Trim();
        var display = request.DisplayName?.Trim();
        if (username.Length is < 1 or > 50 || request.Username.Length > 256 || request.Password.Length is < 1 or > 128 ||
            request.DisplayName?.Length > 100 || (request.Action == "signup" && request.Password.Length < 8)) return Invalid();
        display = string.IsNullOrEmpty(display) ? username : display;
        await using var connection = new MySqlConnection(connectionString);
        await connection.OpenAsync(ct);
        if (request.Action == "signup")
        {
            var hash = PasswordHasher.Hash(request.Password);
            await using var transaction = await connection.BeginTransactionAsync(ct);
            await using var insert = new MySqlCommand("INSERT INTO Users(username,password_hash,display_name) VALUES(@username,@hash,@display)", connection, transaction);
            insert.Parameters.AddWithValue("@username", username);
            insert.Parameters.AddWithValue("@hash", hash);
            insert.Parameters.AddWithValue("@display", display);
            await insert.ExecuteNonQueryAsync(ct);
            var id = checked((int)insert.LastInsertedId);
            await using var stats = new MySqlCommand("INSERT INTO UserGameStats(user_id,game_type,elo) VALUES(@id,'CHESS',@defaultElo),(@id,'CARO',@defaultElo)",connection,transaction);
            stats.Parameters.AddWithValue("@id",id);
            stats.Parameters.AddWithValue("@defaultElo",PlayerProfile.DefaultElo);
            await stats.ExecuteNonQueryAsync(ct);
            await transaction.CommitAsync(ct);
            return new(true,"ok","Account created.",new PlayerProfile(id,username,display,PlayerProfile.DefaultElo,PlayerProfile.DefaultElo));
        }
        await using var select = new MySqlCommand("SELECT u.user_id,u.username,u.display_name,u.password_hash,c.elo,r.elo FROM Users u LEFT JOIN UserGameStats c ON c.user_id=u.user_id AND c.game_type='CHESS' LEFT JOIN UserGameStats r ON r.user_id=u.user_id AND r.game_type='CARO' WHERE u.username=@username",connection);
        select.Parameters.AddWithValue("@username",username);
        await using var reader = await select.ExecuteReaderAsync(ct);
        if (!await reader.ReadAsync(ct))
        {
            PasswordHasher.Verify(request.Password,DummyHash);
            return Failed();
        }
        var stored = reader.GetString(3);
        var profile = new PlayerProfile(reader.GetInt32(0),reader.GetString(1),reader.IsDBNull(2) ? reader.GetString(1) : reader.GetString(2),reader.IsDBNull(4) ? PlayerProfile.DefaultElo : reader.GetInt32(4),reader.IsDBNull(5) ? PlayerProfile.DefaultElo : reader.GetInt32(5));
        await reader.DisposeAsync();
        if (!stored.StartsWith("pbkdf2-", StringComparison.Ordinal))
        {
            // Always pay the normal hashing cost, including legacy failures.
            PasswordHasher.Verify(request.Password,DummyHash);
            var expected = System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(stored));
            var actual = System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(request.Password));
            if (!System.Security.Cryptography.CryptographicOperations.FixedTimeEquals(actual,expected)) return Failed();
            if (!allowLegacyMigration) return new(false,"reset_required","Password reset is required.");
            await using var migrate = new MySqlCommand("UPDATE Users SET password_hash=@hash WHERE user_id=@id AND BINARY password_hash=BINARY @old",connection);
            migrate.Parameters.AddWithValue("@hash", PasswordHasher.Hash(request.Password));
            migrate.Parameters.AddWithValue("@id", profile.UserId);
            migrate.Parameters.AddWithValue("@old", stored);
            if (await migrate.ExecuteNonQueryAsync(ct) != 1) return Failed();
        }
        else if (!PasswordHasher.Verify(request.Password,stored)) return Failed();
        return new(true,"ok","Signed in.",profile);
    }
}
