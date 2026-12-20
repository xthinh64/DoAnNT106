using OnlineChessGame.Network;
using OnlineChessGame.ServerManager;
using Xunit;

public sealed class AuthMonitorTests
{
    private sealed class Service(Func<AuthRequest, CancellationToken, Task<AuthResponse>> handle) : IAuthService
    {
        public Task<AuthResponse> HandleAsync(AuthRequest request, CancellationToken ct) => handle(request, ct);
    }

    [Fact]
    public async Task Monitoring_preserves_response_without_recording_credentials_or_response_text()
    {
        var response = new AuthResponse(true, "ok", "private-message", new(1, "private-name", "private-display", 1200, 1200));
        var monitor = new AuthMonitor(new Service((_, _) => Task.FromResult(response)));
        Assert.Same(response, await monitor.HandleAsync(new("signin", "private-name", "private-password"), default));
        string log = string.Join("\n", monitor.DrainEvents());
        Assert.DoesNotContain("private-", log);
        Assert.Contains("Đăng nhập", log);
        Assert.Equal(1, monitor.Successful);
        Assert.Equal(0, monitor.Failed);
        Assert.Empty(monitor.DrainEvents());
    }

    [Fact]
    public async Task Untrusted_action_code_and_exception_messages_never_enter_the_log()
    {
        var monitor = new AuthMonitor(new Service((_, _) => Task.FromResult(new AuthResponse(false, "private-code\nforged-entry", "private-message"))));
        await monitor.HandleAsync(new("private-action\nforged-entry", "private-name", "private-password"), default);
        string log = string.Join("\n", monitor.DrainEvents());
        Assert.DoesNotContain("private-", log);
        Assert.DoesNotContain("forged-entry", log);
        var failing = new AuthMonitor(new Service((_, _) => throw new InvalidOperationException("private-connection-string")));
        await Assert.ThrowsAsync<InvalidOperationException>(() => failing.HandleAsync(new("signup", "name", "password"), default));
        Assert.DoesNotContain("private-", string.Join("\n", failing.DrainEvents()));
        Assert.Equal(1, failing.Failed);
    }

    [Fact]
    public async Task Cancellation_is_propagated_and_not_counted_as_a_business_failure()
    {
        using var stop = new CancellationTokenSource();
        stop.Cancel();
        var monitor = new AuthMonitor(new Service((_, ct) => Task.FromCanceled<AuthResponse>(ct)));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => monitor.HandleAsync(new("signin", "name", "password"), stop.Token));
        Assert.Equal(0, monitor.Failed);
        Assert.Equal(0, monitor.Successful);
        Assert.Contains("đã hủy", Assert.Single(monitor.DrainEvents()));
    }

    [Fact]
    public async Task Concurrent_auth_counts_are_exact_and_pending_events_are_bounded()
    {
        var monitor = new AuthMonitor(new Service((r, _) => Task.FromResult(new AuthResponse(r.Action == "signin", "ok", ""))));
        await Task.WhenAll(Enumerable.Range(0, 1200).Select(i => Task.Run(() => monitor.HandleAsync(new(i % 2 == 0 ? "signin" : "signup", "name", "password"), default))));
        Assert.Equal(600, monitor.Successful);
        Assert.Equal(600, monitor.Failed);
        Assert.Equal(500, monitor.DrainEvents().Length);
    }

    private sealed class LeaderboardService(IReadOnlyList<LeaderboardEntry> entries) : IAuthService, ILeaderboardReader
    {
        public Task<AuthResponse> HandleAsync(AuthRequest request, CancellationToken ct) =>
            Task.FromResult(new AuthResponse(true, "ok", ""));
        public Task<IReadOnlyList<LeaderboardEntry>> GetTopEloAsync(string gameMode, int limit = 5, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<LeaderboardEntry>>(entries.Where(e => e.GameMode == gameMode).Take(limit).ToArray());
    }

    [Fact]
    public async Task Leaderboard_reader_is_forwarded_and_missing_reader_throws_explicitly()
    {
        var entries = new[]
        {
            new LeaderboardEntry(1, 1, "alice", "Alice", 632, "CHESS"),
            new LeaderboardEntry(2, 2, "bob", "Bob", 600, "CHESS")
        };
        var monitor = new AuthMonitor(new LeaderboardService(entries));
        var top = await monitor.GetTopEloAsync("CHESS", 5);
        Assert.Equal(2, top.Count);
        Assert.Equal("alice", top[0].Username);
        Assert.Equal(632, top[0].Elo);

        var withoutLeaderboard = new AuthMonitor(new Service((_, _) => Task.FromResult(new AuthResponse(true, "ok", ""))));
        await Assert.ThrowsAsync<InvalidOperationException>(() => withoutLeaderboard.GetTopEloAsync("CHESS", 5));
    }

    [Fact]
    public async Task Duplicate_display_name_codes_are_logged_without_leaking_user_values()
    {
        var monitor = new AuthMonitor(new Service((req, _) => Task.FromResult(
            req.DisplayName is null
                ? new AuthResponse(false, "display_name_duplicate", "duplicate", new(2, "secret-user", "secret-display", 600, 600))
                : new AuthResponse(false, "display_name_taken", "taken", new(2, "secret-user", "secret-display", 600, 600)))));

        await monitor.HandleAsync(new("signin", "secret-user", "secret-pass"), default);
        await monitor.HandleAsync(new("signin", "secret-user", "secret-pass", "secret-new-display"), default);
        string log = string.Join("\n", monitor.DrainEvents());
        Assert.DoesNotContain("secret-", log);
        Assert.Contains("tên hiển thị bị trùng", log);
        Assert.Contains("tên hiển thị mới đã được sử dụng", log);
        Assert.Equal(2, monitor.Failed);
    }
}
