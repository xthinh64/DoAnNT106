using OnlineChessGame.Network;

namespace OnlineChessGame.ServerManager;

/// <summary>Bounded, sanitized operational events; never retain requests or player profiles.</summary>
public sealed class AuthMonitor(IAuthService inner) : IAuthService, IPlayerProfileReader, ILeaderboardReader, IDisplayNameStore, IOperationalLog
{
    private readonly object gate = new();
    private readonly Queue<string> events = new();
    private long successful, failed;
    public long Successful => Interlocked.Read(ref successful);
    public long Failed => Interlocked.Read(ref failed);

    public void Log(string message)
    {
        lock (gate)
        {
            if (events.Count == 500) events.Dequeue();
            events.Enqueue($"[{DateTimeOffset.Now:HH:mm:ss}] {OperationalLog.Safe(message, 1024, field: false)}");
        }
    }

    public string[] DrainEvents()
    {
        lock (gate)
        {
            var result = events.ToArray();
            events.Clear();
            return result;
        }
    }

    public Task<PlayerProfile?> ReadProfileAsync(int userId, CancellationToken ct) =>
        inner is IPlayerProfileReader reader ? reader.ReadProfileAsync(userId, ct)
            : throw new InvalidOperationException("Profile reader is not configured.");

    public Task<IReadOnlyList<LeaderboardEntry>> GetTopEloAsync(string gameMode, int limit = 5, CancellationToken ct = default) =>
        inner is ILeaderboardReader reader ? reader.GetTopEloAsync(gameMode, limit, ct)
            : throw new InvalidOperationException("Leaderboard reader is not configured.");

    public Task<bool> HasDuplicateDisplayNameAsync(int userId, string displayName, CancellationToken ct = default) =>
        inner is IDisplayNameStore store ? store.HasDuplicateDisplayNameAsync(userId, displayName, ct)
            : Task.FromResult(false);

    public Task<DisplayNameUpdateResult> TryUpdateDisplayNameAsync(int userId, string newDisplayName, CancellationToken ct = default) =>
        inner is IDisplayNameStore store ? store.TryUpdateDisplayNameAsync(userId, newDisplayName, ct)
            : Task.FromResult(DisplayNameUpdateResult.Updated);

    public async Task<AuthResponse> HandleAsync(AuthRequest request, CancellationToken ct)
    {
        string action = request.Action switch { "signin" => "Đăng nhập", "signup" => "Đăng ký", _ => "Yêu cầu không hợp lệ" };
        try
        {
            var response = await inner.HandleAsync(request, ct).ConfigureAwait(false);
            if (response.Success) Interlocked.Increment(ref successful);
            else Interlocked.Increment(ref failed);
            string result = response.Code switch
            {
                "ok" => "thành công",
                "invalid_credentials" => "thông tin xác thực không đúng",
                "username_taken" => "tên tài khoản đã được sử dụng",
                "display_name_duplicate" => "tên hiển thị bị trùng, yêu cầu đổi tên",
                "display_name_taken" => "tên hiển thị mới đã được sử dụng",
                "invalid_display_name" => "tên hiển thị mới không hợp lệ",
                "display_name_update_denied" => "thiếu quyền cập nhật tên hiển thị trong MySQL",
                "reset_required" => "cần đặt lại mật khẩu",
                "service_unavailable" => "dịch vụ dữ liệu không sẵn sàng",
                "service_busy" => "server đang bận",
                "invalid_request" => "dữ liệu không hợp lệ",
                _ => "đã nhận phản hồi"
            };
            Log($"{action}: {result}.");
            return response;
        }
        catch (OperationCanceledException)
        {
            Log($"{action}: đã hủy hoặc hết thời gian.");
            throw;
        }
        catch
        {
            Interlocked.Increment(ref failed);
            Log($"{action}: lỗi xử lý nội bộ.");
            throw;
        }
    }
}
