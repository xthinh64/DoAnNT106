using OnlineChessGame.Auth;
using OnlineChessGame.Network;
using Xunit;

public sealed class DisplayNameFilterTests
{
    private sealed class FakeAuthAndStore : IAuthService, IPlayerProfileReader, ILeaderboardReader, IDisplayNameStore
    {
        private readonly Dictionary<string, (int Id, string Password, string DisplayName)> _users = new(StringComparer.OrdinalIgnoreCase);
        public bool DenyUpdate { get; set; }
        public int DuplicateChecks { get; private set; }
        public int UpdateAttempts { get; private set; }

        public void AddUser(int id, string username, string password, string displayName) =>
            _users[username] = (id, password, displayName);

        public string GetDisplayName(string username) => _users[username].DisplayName;

        public Task<AuthResponse> HandleAsync(AuthRequest request, CancellationToken ct)
        {
            if (request.Action == "signup")
                return Task.FromResult(new AuthResponse(true, "ok", "Account created.", new PlayerProfile(99, request.Username, request.DisplayName ?? request.Username, 600, 600)));

            if (!_users.TryGetValue(request.Username.Trim(), out var u) || u.Password != request.Password)
                return Task.FromResult(new AuthResponse(false, "invalid_credentials", "Invalid username or password."));

            return Task.FromResult(new AuthResponse(true, "ok", "Signed in.", new PlayerProfile(u.Id, request.Username.Trim(), u.DisplayName, 600, 600)));
        }

        public Task<bool> HasDuplicateDisplayNameAsync(int userId, string displayName, CancellationToken ct = default)
        {
            DuplicateChecks++;
            string key = DisplayNameRules.NormalizeKey(displayName);
            bool dup = _users.Values.Any(u => u.Id < userId && DisplayNameRules.NormalizeKey(u.DisplayName) == key);
            return Task.FromResult(dup);
        }

        public Task<DisplayNameUpdateResult> TryUpdateDisplayNameAsync(int userId, string newDisplayName, CancellationToken ct = default)
        {
            UpdateAttempts++;
            if (DenyUpdate)
                return Task.FromResult(DisplayNameUpdateResult.PermissionDenied);

            string key = DisplayNameRules.NormalizeKey(newDisplayName);
            if (_users.Values.Any(u => u.Id != userId && DisplayNameRules.NormalizeKey(u.DisplayName) == key))
                return Task.FromResult(DisplayNameUpdateResult.Taken);

            var entry = _users.First(kv => kv.Value.Id == userId);
            _users[entry.Key] = (entry.Value.Id, entry.Value.Password, newDisplayName.Trim());
            return Task.FromResult(DisplayNameUpdateResult.Updated);
        }

        public Task<PlayerProfile?> ReadProfileAsync(int userId, CancellationToken ct)
        {
            var entry = _users.FirstOrDefault(kv => kv.Value.Id == userId);
            return Task.FromResult<PlayerProfile?>(entry.Key is null ? null : new PlayerProfile(entry.Value.Id, entry.Key, entry.Value.DisplayName, 600, 600));
        }

        public Task<IReadOnlyList<LeaderboardEntry>> GetTopEloAsync(string gameMode, int limit = 5, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<LeaderboardEntry>>(Array.Empty<LeaderboardEntry>());
    }

    [Fact]
    public async Task DuplicateDisplayNameOnSigninRequiresRenameAndPersistsNewUniqueName()
    {
        var store = new FakeAuthAndStore();
        store.AddUser(1, "alice", "secret123", "Kỳ thủ Pro");
        store.AddUser(2, "bob", "secret123", "  kỳ thủ pro ");
        var filter = new DisplayNameFilterService(new AuthAdmissionService(store));

        // Người dùng đầu tiên (id=1) đăng nhập bình thường
        var first = await filter.HandleAsync(new AuthRequest("signin", "alice", "secret123"));
        Assert.True(first.Success);
        Assert.Equal("ok", first.Code);
        Assert.Equal("Kỳ thủ Pro", first.Player!.DisplayName);

        // Người dùng thứ hai (id=2) bị chặn do trùng tên hiển thị (không phân biệt hoa/thường & khoảng trắng)
        var duplicate = await filter.HandleAsync(new AuthRequest("signin", "bob", "secret123"));
        Assert.False(duplicate.Success);
        Assert.Equal("display_name_duplicate", duplicate.Code);
        Assert.NotNull(duplicate.Player);
        Assert.Equal("kỳ thủ pro", duplicate.Player!.DisplayName);

        // Đổi sang tên vẫn đang bị trùng -> display_name_taken
        var stillTaken = await filter.HandleAsync(new AuthRequest("signin", "bob", "secret123", "KỲ THỦ PRO"));
        Assert.False(stillTaken.Success);
        Assert.Equal("display_name_taken", stillTaken.Code);

        // Đổi sang tên không hợp lệ (rỗng / ký tự điều khiển) -> invalid_display_name
        var blank = await filter.HandleAsync(new AuthRequest("signin", "bob", "secret123", "   "));
        Assert.False(blank.Success);
        Assert.Equal("invalid_display_name", blank.Code);

        var controlChar = await filter.HandleAsync(new AuthRequest("signin", "bob", "secret123", "Bob\nAdmin"));
        Assert.False(controlChar.Success);
        Assert.Equal("invalid_display_name", controlChar.Code);

        // Đổi sang tên hợp lệ & duy nhất -> thành công và lưu xuống store
        var renamed = await filter.HandleAsync(new AuthRequest("signin", "bob", "secret123", "  Kỳ thủ Bob  "));
        Assert.True(renamed.Success);
        Assert.Equal("ok", renamed.Code);
        Assert.Equal("Kỳ thủ Bob", renamed.Player!.DisplayName);
        Assert.Equal("Kỳ thủ Bob", store.GetDisplayName("bob"));

        // Đăng nhập lại bằng tài khoản cũ hoặc mới đều không bị báo trùng giả
        Assert.True((await filter.HandleAsync(new AuthRequest("signin", "alice", "secret123"))).Success);
        Assert.True((await filter.HandleAsync(new AuthRequest("signin", "bob", "secret123"))).Success);
    }

    [Fact]
    public async Task FailedCredentialsNeverConsultDisplayNameFilter()
    {
        var store = new FakeAuthAndStore();
        store.AddUser(1, "alice", "secret123", "SharedName");
        store.AddUser(2, "bob", "secret123", "SharedName");
        var filter = new DisplayNameFilterService(store);

        var bad = await filter.HandleAsync(new AuthRequest("signin", "bob", "wrong-pass"));
        Assert.False(bad.Success);
        Assert.Equal("invalid_credentials", bad.Code);
        Assert.Equal(0, store.DuplicateChecks);
        Assert.Equal(0, store.UpdateAttempts);
    }

    [Fact]
    public async Task PermissionDeniedOnUpdateReturnsClearErrorCode()
    {
        var store = new FakeAuthAndStore { DenyUpdate = true };
        store.AddUser(1, "alice", "secret123", "SharedName");
        store.AddUser(2, "bob", "secret123", "SharedName");
        var filter = new DisplayNameFilterService(store);

        var denied = await filter.HandleAsync(new AuthRequest("signin", "bob", "secret123", "UniqueBob"));
        Assert.False(denied.Success);
        Assert.Equal("display_name_update_denied", denied.Code);
    }

    [Fact]
    public async Task SecondUserLoggingInFirstStillBlockedWhenEarlierAccountOwnsDisplayName()
    {
        var store = new FakeAuthAndStore();
        store.AddUser(1, "alice", "secret123", "Minh");
        store.AddUser(2, "bob", "secret123", "Minh");
        var filter = new DisplayNameFilterService(store);

        // Bob (id=2) đăng nhập trước Alice (id=1): vẫn bị yêu cầu đổi tên vì Alice đăng ký trước
        var bobLogin = await filter.HandleAsync(new AuthRequest("signin", "bob", "secret123"));
        Assert.False(bobLogin.Success);
        Assert.Equal("display_name_duplicate", bobLogin.Code);

        // Alice (id=1) đăng nhập giữ nguyên tên "Minh"
        var aliceLogin = await filter.HandleAsync(new AuthRequest("signin", "alice", "secret123"));
        Assert.True(aliceLogin.Success);
        Assert.Equal("Minh", aliceLogin.Player!.DisplayName);
    }
}
