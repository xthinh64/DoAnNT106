using OnlineChessGame.Network;
using OnlineChessGame.ServerManager;
using Xunit;

[CollectionDefinition("Console logging", DisableParallelization = true)]
public sealed class ConsoleLoggingCollection { }

[Collection("Console logging")]
public sealed class LifecycleLogTests
{
    [Fact]
    public void OperationalWriteFansOutSameSanitizedLineToConsoleAndDashboard()
    {
        var monitor = new AuthMonitor(new ClusterTests.Service());
        var original = Console.Out;
        using var output = new StringWriter();
        try
        {
            Console.SetOut(output);
            OperationalLog.Write(monitor, "probe\r\n\u001b\u202e\u2028" + new string('x', 2000));
        }
        finally { Console.SetOut(original); }
        var console = output.ToString().TrimEnd('\r', '\n');
        Assert.Equal(1024, console.Length);
        Assert.StartsWith("probe_____", console);
        Assert.EndsWith(console, Assert.Single(monitor.DrainEvents()));
    }

    [Fact]
    public void ClosedAdmissionNeverLogsCreatedAndCloseSerializesWithAdmission()
    {
        using var a = new System.Net.Sockets.TcpClient(); using var b = new System.Net.Sockets.TcpClient();
        var monitor = new AuthMonitor(new ClusterTests.Service());
        var room = new OnlineChessGame.Server.GameRoom {
            RoomId = "close-race", GameMode = "CHESS", Log = monitor,
            Player1 = new OnlineChessGame.Server.ClientSession(a, Stream.Null),
            Player2 = new OnlineChessGame.Server.ClientSession(b, Stream.Null) };
        room.Close(logExit: true);
        room.LogAdmission();
        Assert.Empty(monitor.DrainEvents());
    }

    [Fact]
    public void NamesCannotForgeFieldsOrUnicodeLines()
    {
        string safe = OperationalLog.Safe("alice\u2028room.created\u2029=Client #9\u0085\u001b");
        Assert.DoesNotContain('\u2028', safe);
        Assert.DoesNotContain('\u2029', safe);
        Assert.DoesNotContain('=', safe);
        Assert.DoesNotContain('\u0085', safe);
        Assert.DoesNotContain('\u001b', safe);
    }

    [Fact]
    public void DashboardLogIsBoundedAndCannotInjectLinesOrTerminalControls()
    {
        var log = new AuthMonitor(new ClusterTests.Service());
        Parallel.For(0, 800, i => log.Log("\r\n\u001b[31m\u202e" + new string('x', 2000)));
        var events = log.DrainEvents();
        Assert.Equal(500, events.Length);
        Assert.All(events, line => {
            Assert.True(line.Length <= 1040);
            Assert.DoesNotContain('\r', line);
            Assert.DoesNotContain('\n', line);
            Assert.DoesNotContain('\u001b', line);
            Assert.DoesNotContain('\u202e', line);
        });
    }
}
