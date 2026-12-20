using System.Collections.Concurrent;
using MySqlConnector;
using OnlineChessGame.Network;

namespace OnlineChessGame.Auth;

public static class DisplayNameRules
{
    public const int MaxLength = 100;

    public static string EffectiveDisplayName(PlayerProfile profile) =>
        string.IsNullOrWhiteSpace(profile.DisplayName) ? profile.Username.Trim() : profile.DisplayName.Trim();

    public static string NormalizeKey(string displayName) =>
        displayName.Trim().ToLowerInvariant();

    public static bool IsValid(string? displayName)
    {
        if (string.IsNullOrWhiteSpace(displayName))
            return false;
        string trimmed = displayName.Trim();
        if (trimmed.Length is < 1 or > MaxLength)
            return false;
        foreach (char ch in trimmed)
        {
            if (char.IsControl(ch))
                return false;
        }
        return true;
    }
}

/// <summary>
/// Lớp filter kiểm tra trùng tên hiển thị khi đăng nhập và yêu cầu đổi tên hiển thị mới trước khi cấp phiên.
/// </summary>
public sealed class DisplayNameFilterService : IAuthService, IPlayerProfileReader, ILeaderboardReader, IDisplayNameStore
{
    private readonly IAuthService _inner;
    private readonly IDisplayNameStore? _store;
    private readonly ConcurrentDictionary<int, string> _activeDisplayNames = new();
    private readonly SemaphoreSlim _renameGate = new(1, 1);

    public DisplayNameFilterService(IAuthService inner, IDisplayNameStore? store = null)
    {
        ArgumentNullException.ThrowIfNull(inner);
        _inner = inner;
        _store = store ?? inner as IDisplayNameStore;
    }

    public Task<PlayerProfile?> ReadProfileAsync(int userId, CancellationToken ct) =>
        _inner is IPlayerProfileReader reader
            ? reader.ReadProfileAsync(userId, ct)
            : throw new InvalidOperationException("Profile reader is not configured.");

    public Task<IReadOnlyList<LeaderboardEntry>> GetTopEloAsync(string gameMode, int limit = 5, CancellationToken ct = default) =>
        _inner is ILeaderboardReader reader
            ? reader.GetTopEloAsync(gameMode, limit, ct)
            : throw new InvalidOperationException("Leaderboard reader is not configured.");

    public Task<bool> HasDuplicateDisplayNameAsync(int userId, string displayName, CancellationToken ct = default) =>
        _store is not null
            ? _store.HasDuplicateDisplayNameAsync(userId, displayName, ct)
            : Task.FromResult(IsTakenByOtherActiveUser(userId, DisplayNameRules.NormalizeKey(displayName)));

    public Task<DisplayNameUpdateResult> TryUpdateDisplayNameAsync(int userId, string newDisplayName, CancellationToken ct = default) =>
        _store is not null
            ? _store.TryUpdateDisplayNameAsync(userId, newDisplayName, ct)
            : Task.FromResult(DisplayNameUpdateResult.Updated);

    public async Task<AuthResponse> HandleAsync(AuthRequest request, CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        var response = await _inner.HandleAsync(request, ct).ConfigureAwait(false);
        if (request?.Action != "signin" || !response.Success || response.Player is null)
            return response;

        var profile = response.Player;

        // Nhánh 1: Người dùng gửi kèm tên hiển thị mới để đổi tên khi đăng nhập
        if (request.DisplayName is not null)
        {
            string requested = request.DisplayName.Trim();
            if (!DisplayNameRules.IsValid(requested))
            {
                return new AuthResponse(
                    false,
                    "invalid_display_name",
                    "Tên hiển thị mới phải từ 1 đến 100 ký tự và không chứa ký tự điều khiển.",
                    profile);
            }

            string newKey = DisplayNameRules.NormalizeKey(requested);
            await _renameGate.WaitAsync(ct).ConfigureAwait(false);
            try
            {
                if (IsTakenByOtherActiveUser(profile.UserId, newKey))
                {
                    return new AuthResponse(
                        false,
                        "display_name_taken",
                        "Tên hiển thị mới đã được người chơi khác sử dụng. Vui lòng chọn tên khác.",
                        profile);
                }

                if (_store is not null)
                {
                    var updateResult = await _store.TryUpdateDisplayNameAsync(profile.UserId, requested, ct).ConfigureAwait(false);
                    switch (updateResult)
                    {
                        case DisplayNameUpdateResult.Taken:
                            return new AuthResponse(
                                false,
                                "display_name_taken",
                                "Tên hiển thị mới đã được người chơi khác sử dụng. Vui lòng chọn tên khác.",
                                profile);
                        case DisplayNameUpdateResult.PermissionDenied:
                            return new AuthResponse(
                                false,
                                "display_name_update_denied",
                                "Máy chủ chưa được cấp quyền cập nhật tên hiển thị (UPDATE display_name). Liên hệ quản trị viên.",
                                profile);
                        case DisplayNameUpdateResult.Unavailable:
                            return new AuthResponse(
                                false,
                                "service_unavailable",
                                "Không thể cập nhật tên hiển thị lúc này. Vui lòng thử lại.");
                    }
                }

                _activeDisplayNames[profile.UserId] = newKey;
                return response with { Player = profile with { DisplayName = requested } };
            }
            catch (MySqlException) when (!ct.IsCancellationRequested)
            {
                return new AuthResponse(
                    false,
                    "service_unavailable",
                    "Không thể cập nhật tên hiển thị lúc này. Vui lòng thử lại.");
            }
            finally
            {
                _renameGate.Release();
            }
        }

        // Nhánh 2: Đăng nhập thông thường — kiểm tra tên hiển thị hiện tại có bị trùng với người khác không
        string currentDisplay = DisplayNameRules.EffectiveDisplayName(profile);
        string currentKey = DisplayNameRules.NormalizeKey(currentDisplay);

        await _renameGate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            bool duplicate = IsTakenByOtherActiveUser(profile.UserId, currentKey);
            if (!duplicate && _store is not null)
                duplicate = await _store.HasDuplicateDisplayNameAsync(profile.UserId, currentDisplay, ct).ConfigureAwait(false);

            if (duplicate)
            {
                return new AuthResponse(
                    false,
                    "display_name_duplicate",
                    $"Tên hiển thị \"{currentDisplay}\" đang bị trùng với người chơi khác. Vui lòng đổi tên hiển thị mới để tiếp tục đăng nhập.",
                    profile with { DisplayName = currentDisplay });
            }

            _activeDisplayNames[profile.UserId] = currentKey;
            return response with { Player = profile with { DisplayName = currentDisplay } };
        }
        catch (MySqlException) when (!ct.IsCancellationRequested)
        {
            return new AuthResponse(
                false,
                "service_unavailable",
                "Authentication service is temporarily unavailable.");
        }
        finally
        {
            _renameGate.Release();
        }
    }

    private bool IsTakenByOtherActiveUser(int userId, string normalizedKey)
    {
        foreach (var pair in _activeDisplayNames)
        {
            if (pair.Key != userId && string.Equals(pair.Value, normalizedKey, StringComparison.Ordinal))
                return true;
        }
        return false;
    }
}
