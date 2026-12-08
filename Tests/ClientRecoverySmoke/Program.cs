using System.Reflection;
using OnlineChessGame;
using OnlineChessGame.Network;

internal static class Program
{
    [System.Runtime.InteropServices.DllImport("user32.dll")]
    static extern IntPtr GetLastActivePopup(IntPtr window);
    [System.Runtime.InteropServices.DllImport("user32.dll")]
    static extern bool PostMessage(IntPtr window, uint message, IntPtr wParam, IntPtr lParam);
    const BindingFlags Hidden = BindingFlags.Instance | BindingFlags.NonPublic;
    static void Set(object target, string field, object? value) => target.GetType().GetField(field, Hidden)!.SetValue(target, value);
    static object? Call(object target, string method, params object[] args) => target.GetType().GetMethod(method, Hidden)!.Invoke(target, args);
    static void Check(bool value, string message) { if (!value) throw new Exception(message); }

    [STAThread]
    static int Main()
    {
        Application.EnableVisualStyles();
        var client = GameClient.Instance;
        using var context = new ChessApplicationContext();
        int passed = 0;
        try
        {
            client.Disconnect();
            using var cancelled = new CancellationTokenSource();
            cancelled.Cancel();
            var retry = (Task)Call(client, "ReconnectAsync", cancelled.Token)!;
            retry.GetAwaiter().GetResult();
            Check(!client.IsConnected, "Cancelled retry opened a connection");
            Console.WriteLine("PASS cancelled recovery does not open transport"); passed++;

            var gate = (SemaphoreSlim)typeof(GameClient).GetField("_connectLock", Hidden)!.GetValue(client)!;
            gate.Wait();
            var connecting = client.ConnectAsync("cancelled");
            client.Disconnect();
            gate.Release();
            while (!connecting.IsCompleted) { Application.DoEvents(); Thread.Sleep(1); }
            try { connecting.GetAwaiter().GetResult(); throw new Exception("Queued connection survived logout"); }
            catch (OperationCanceledException) { }
            Console.WriteLine("PASS logout cancels connection waiting on serialized gate"); passed++;

            // Packet A reaches the real receive loop only AFTER cancel A and requeue B.
            var lateQueue = new DashboardForm("smoke", 1200);
            context.SwitchTo(lateQueue);
            Set(lateQueue, "queuedMode", "CHESS");
            Call(lateQueue, "ResetQueue");
            Set(lateQueue, "queuedMode", "CHESS");
            typeof(DashboardForm).GetField("queueAttemptId", Hidden)?.SetValue(lateQueue, "attempt-B");
            using (var key = System.Security.Cryptography.RSA.Create(2048))
            {
                var request = new System.Security.Cryptography.X509Certificates.CertificateRequest("CN=localhost", key,
                    System.Security.Cryptography.HashAlgorithmName.SHA256, System.Security.Cryptography.RSASignaturePadding.Pkcs1);
                using var generated = request.CreateSelfSigned(DateTimeOffset.UtcNow.AddMinutes(-1), DateTimeOffset.UtcNow.AddHours(1));
                using var cert = new System.Security.Cryptography.X509Certificates.X509Certificate2(generated.Export(System.Security.Cryptography.X509Certificates.X509ContentType.Pfx), (string?)null, System.Security.Cryptography.X509Certificates.X509KeyStorageFlags.UserKeySet);
                using var listener = new System.Net.Sockets.TcpListener(System.Net.IPAddress.Loopback, 0);
                listener.Start();
                using var tcp = new System.Net.Sockets.TcpClient();
                var connect = Task.Run(() => tcp.ConnectAsync(System.Net.IPAddress.Loopback, ((System.Net.IPEndPoint)listener.LocalEndpoint).Port));

                using var peer = listener.AcceptTcpClient();
                connect.GetAwaiter().GetResult();
                using var serverTls = new System.Net.Security.SslStream(peer.GetStream());
                using var clientTls = new System.Net.Security.SslStream(tcp.GetStream(), false, (_, _, _, _) => true);
                var handshake = Task.Run(() => serverTls.AuthenticateAsServerAsync(cert, false, System.Security.Authentication.SslProtocols.Tls12, false));

                var clientHandshake = Task.Run(() => clientTls.AuthenticateAsClient("localhost", null, System.Security.Authentication.SslProtocols.Tls12, false));
                while (!clientHandshake.IsCompleted || !handshake.IsCompleted) { Application.DoEvents(); Thread.Sleep(1); }
                clientHandshake.GetAwaiter().GetResult();

                handshake.GetAwaiter().GetResult();
                Set(client, "_tcp", tcp); Set(client, "_stream", clientTls);
                var receive = (Task)Call(client, "ListenLoopAsync", tcp, clientTls)!;
                var packet = System.Text.Json.JsonSerializer.Deserialize<GamePacket>("""
                    {"Type":4,"RoomId":"late-A","GameMode":"CHESS","Payload":"FIRST|1200","QueueAttemptId":"attempt-A"}
                    """)!;

                Task.Run(() => GameWire.WriteAsync(serverTls, packet)).GetAwaiter().GetResult();
                var timeout = DateTime.UtcNow.AddSeconds(5);
                while (DateTime.UtcNow < timeout && string.IsNullOrEmpty(client.CurrentRoomId)) { Application.DoEvents(); Thread.Sleep(1); }
                // Drain the queued UI callback after the actual receive event.
                Application.DoEvents();
                Check(ReferenceEquals(context.MainForm, lateQueue), "Incoming A after same-mode requeue B opened a board");
                Check(string.IsNullOrEmpty(client.CurrentRoomId), "Late A was not left");
                using var readDeadline = new CancellationTokenSource(TimeSpan.FromSeconds(5));
                var left = Task.Run(() => GameWire.ReadAsync<GamePacket>(serverTls, readDeadline.Token)).GetAwaiter().GetResult();
                Check(left?.Type == PacketType.LEAVE_ROOM && left.RoomId == "late-A", "Late A leave was not sent");
                Check((string?)typeof(DashboardForm).GetField("queuedMode", Hidden)!.GetValue(lateQueue) == "CHESS", "Late A reset B queue");
                var valid = packet with { RoomId = "valid-B", QueueAttemptId = "attempt-B" };
                Task.Run(() => GameWire.WriteAsync(serverTls, valid)).GetAwaiter().GetResult();
                timeout = DateTime.UtcNow.AddSeconds(5);
                while (DateTime.UtcNow < timeout && ReferenceEquals(context.MainForm, lateQueue)) { Application.DoEvents(); Thread.Sleep(1); }
                Check(context.MainForm is ChessBoardForm, "Correlated B did not open board");
                client.Disconnect();
                while (!receive.IsCompleted) { Application.DoEvents(); Thread.Sleep(1); }
            }
            Console.WriteLine("PASS actual incoming A after cancel/requeue B is rejected and left without opening board"); passed++;
            context.SwitchTo(new LoginForm());

            foreach (bool requeue in new[] { false, true })
            {
            var cancelledQueue = new DashboardForm("smoke", 1200);
            context.SwitchTo(cancelledQueue);
            Set(cancelledQueue, "queuedMode", "CHESS");
            client.CurrentRoomId = "cancelled-new-room";
            Set(client, "<CurrentMatchState>k__BackingField", new MatchState(1, 0, "", 1, 600000, 600000, 0, 0));
            Call(cancelledQueue, "MatchFound", client.CurrentRoomId, "opponent", 1200, true, "CHESS");
            Call(cancelledQueue, "ResetQueue");
            if (requeue) Set(cancelledQueue, "queuedMode", "CHESS");
            Application.DoEvents();
            Check(ReferenceEquals(context.MainForm, cancelledQueue), "Cancelled ordinary MATCH_FOUND with State opened a board");
            Check(string.IsNullOrEmpty(client.CurrentRoomId), "Cancelled ordinary match was not left");
            Console.WriteLine($"PASS cancelled ordinary snapshot match is rejected and left (same-mode requeue={requeue})"); passed++;
            client.Disconnect();
            context.SwitchTo(new LoginForm());
            }

            foreach (string mode in new[] { "CHESS", "CARO" })
            {
                var dashboard = new DashboardForm("smoke", 1200);
                context.SwitchTo(dashboard);
                Set(client, "<IsResumedMatch>k__BackingField", true);
                client.CurrentRoomId = "recovered-" + mode;
                Set(client, "<CurrentMatchState>k__BackingField", new MatchState(2, 1, mode == "CHESS" ? "e2e4" : "7,7", 2, 600000, 600000, 0, 0));
                // Recovered CARO wins over a CHESS queue; recovered CHESS works from idle lobby.
                if (mode == "CARO") Set(dashboard, "queuedMode", "CHESS");
                Call(dashboard, "MatchFound", client.CurrentRoomId, "opponent", 1200, true, mode);
                Application.DoEvents();
                Check(mode == "CHESS" ? context.MainForm is ChessBoardForm : context.MainForm is CaroBoardForm, "Recovered mode did not open from lobby");
                var opened = context.MainForm;
                Call(dashboard, "MatchFound", client.CurrentRoomId, "opponent", 1200, true, mode);
                Application.DoEvents();
                Check(ReferenceEquals(opened, context.MainForm), "Duplicate match opened a second board");
                var state = (MatchState?)opened!.GetType().GetField("onlineState", Hidden)!.GetValue(opened);
                Check(state?.Revision == 1 && state.Moves == (mode == "CHESS" ? "e2e4" : "7,7"), "Board did not load retained authoritative snapshot");
                Call(opened, "OnlineChatReceived", "opponent", "must-not-appear");
                client.Disconnect();
                Application.DoEvents();
                var chat = (RichTextBox)opened.GetType().GetField("rtbChat", Hidden)!.GetValue(opened)!;
                Check(!chat.Text.Contains("must-not-appear"), "Stale board callback ran after connection invalidation");
                Console.WriteLine($"PASS {mode} recovered snapshot opens exactly once; stale board callback rejected"); passed++;
                client.Disconnect();
                context.SwitchTo(new LoginForm());
            }

            foreach (string callback in new[] { "GameDisconnected", "MatchUnavailable" })
            foreach (string invalidation in new[] { "connection", "attempt", "lifetime" })
            {
                var dashboard = new DashboardForm("smoke", 1200);
                context.SwitchTo(dashboard);
                Set(dashboard, "queuedMode", "CHESS");
                if (callback == "GameDisconnected") Call(dashboard, callback);
                else Call(dashboard, callback, "stale error must not show a modal");
                if (invalidation == "connection") client.Disconnect();
                else if (invalidation == "attempt") Call(dashboard, "ResetQueue");
                else ((CancellationTokenSource)typeof(DashboardForm).GetField("lifetime", Hidden)!.GetValue(dashboard)!).Cancel();
                Set(dashboard, "queuedMode", "CARO");
                // A stale modal would block the harness; close it, then assert it never appeared.
                bool modalShown = false;
                using var modalWatch = new System.Windows.Forms.Timer { Interval = 25 };
                modalWatch.Tick += (_, _) =>
                {
                    IntPtr popup = GetLastActivePopup(dashboard.Handle);
                    if (popup != IntPtr.Zero && popup != dashboard.Handle)
                    {
                        modalShown = true;
                        PostMessage(popup, 0x0010, IntPtr.Zero, IntPtr.Zero); // WM_CLOSE
                    }
                };
                modalWatch.Start();
                Application.DoEvents();
                modalWatch.Stop();
                Check((string?)typeof(DashboardForm).GetField("queuedMode", Hidden)!.GetValue(dashboard) == "CARO", $"Stale {callback}/{invalidation} reset newer queue");
                Check(!modalShown, $"Stale {callback}/{invalidation} showed a modal");
                Console.WriteLine($"PASS stale {callback}/{invalidation} cannot reset queue or show modal"); passed++;
                context.SwitchTo(new LoginForm());
            }

            var stale = new DashboardForm("smoke", 1200);
            context.SwitchTo(stale);
            client.CurrentRoomId = "stale";
            Set(client, "<CurrentMatchState>k__BackingField", new MatchState(2, 1, "e2e4", 2, 600000, 600000, 0, 0));
            Call(stale, "MatchFound", "stale", "opponent", 1200, true, "CHESS");
            client.Disconnect();
            Application.DoEvents();
            Check(ReferenceEquals(context.MainForm, stale), "Stale match callback opened board after disconnect");
            Console.WriteLine("PASS stale queued MATCH_FOUND cannot navigate after disconnect"); passed++;
            Call(stale, "RecoveryFailed", "Phiên đã hết hạn. Vui lòng đăng nhập lại.");
            Application.DoEvents();
            Check(context.MainForm is LoginForm, "Invalid session did not show re-login flow");
            var status = (Label)context.MainForm!.GetType().GetField("lblError", Hidden)!.GetValue(context.MainForm)!;
            Check(status.Text.Contains("đăng nhập lại"), "Re-login reason not visible");
            Console.WriteLine("PASS invalid session returns to login with visible reason and no modal"); passed++;

            // 4.6.1: PacketType.ERROR while in a room notifies OnErrorReceived without dropping ListenLoopAsync
            using (var key = System.Security.Cryptography.RSA.Create(2048))
            {
                var req = new System.Security.Cryptography.X509Certificates.CertificateRequest("CN=localhost", key,
                    System.Security.Cryptography.HashAlgorithmName.SHA256, System.Security.Cryptography.RSASignaturePadding.Pkcs1);
                using var generated = req.CreateSelfSigned(DateTimeOffset.UtcNow.AddMinutes(-1), DateTimeOffset.UtcNow.AddHours(1));
                using var cert = new System.Security.Cryptography.X509Certificates.X509Certificate2(generated.Export(System.Security.Cryptography.X509Certificates.X509ContentType.Pfx), (string?)null, System.Security.Cryptography.X509Certificates.X509KeyStorageFlags.UserKeySet);
                using var listener = new System.Net.Sockets.TcpListener(System.Net.IPAddress.Loopback, 0);
                listener.Start();
                using var tcp = new System.Net.Sockets.TcpClient();
                var connect = Task.Run(() => tcp.ConnectAsync(System.Net.IPAddress.Loopback, ((System.Net.IPEndPoint)listener.LocalEndpoint).Port));
                using var peer = listener.AcceptTcpClient();
                connect.GetAwaiter().GetResult();
                typeof(GameClient).GetMethod("ConfigureKeepAlive", BindingFlags.Static | BindingFlags.NonPublic)!.Invoke(null, new object[] { tcp });
                Check((int)tcp.Client.GetSocketOption(System.Net.Sockets.SocketOptionLevel.Socket, System.Net.Sockets.SocketOptionName.KeepAlive)! != 0, "TCP KeepAlive was not enabled");
                Check((int)tcp.Client.GetSocketOption(System.Net.Sockets.SocketOptionLevel.Tcp, System.Net.Sockets.SocketOptionName.TcpKeepAliveTime)! == 15, "TcpKeepAliveTime was not 15s");
                Check((int)tcp.Client.GetSocketOption(System.Net.Sockets.SocketOptionLevel.Tcp, System.Net.Sockets.SocketOptionName.TcpKeepAliveInterval)! == 5, "TcpKeepAliveInterval was not 5s");
                Check((int)tcp.Client.GetSocketOption(System.Net.Sockets.SocketOptionLevel.Tcp, System.Net.Sockets.SocketOptionName.TcpKeepAliveRetryCount)! == 3, "TcpKeepAliveRetryCount was not 3");

                using var serverTls = new System.Net.Security.SslStream(peer.GetStream());
                using var clientTls = new System.Net.Security.SslStream(tcp.GetStream(), false, (_, _, _, _) => true);
                var sh = Task.Run(() => serverTls.AuthenticateAsServerAsync(cert, false, System.Security.Authentication.SslProtocols.Tls12, false));
                var ch = Task.Run(() => clientTls.AuthenticateAsClient("localhost", null, System.Security.Authentication.SslProtocols.Tls12, false));
                while (!ch.IsCompleted || !sh.IsCompleted) { Application.DoEvents(); Thread.Sleep(1); }
                ch.GetAwaiter().GetResult();
                sh.GetAwaiter().GetResult();

                Set(client, "_tcp", tcp); Set(client, "_stream", clientTls);
                client.CurrentRoomId = "room-in-game-error";
                var chessErrBoard = new ChessBoardForm("Alice", 600, "Bob", 600, isSolo: false, isFirstPlayer: true);
                context.SwitchTo(chessErrBoard);

                string? receivedError = null;
                string? receivedChat = null;
                Action<string> errHandler = msg => receivedError = msg;
                Action<string, string> chatHandler = (_, msg) => receivedChat = msg;
                client.OnErrorReceived += errHandler;
                client.OnChatReceived += chatHandler;
                var receive = (Task)Call(client, "ListenLoopAsync", tcp, clientTls)!;
                try
                {
                    Task.Run(() => GameWire.WriteAsync(serverTls, new GamePacket(PacketType.ERROR, Payload: "Thao tác không hợp lệ"))).GetAwaiter().GetResult();
                    Task.Run(() => GameWire.WriteAsync(serverTls, new GamePacket(PacketType.CHAT, Sender: "Bob", RoomId: "room-in-game-error", Payload: "still-alive"))).GetAwaiter().GetResult();
                    var deadline = DateTime.UtcNow.AddSeconds(5);
                    while (DateTime.UtcNow < deadline && (receivedError is null || receivedChat is null))
                    {
                        Application.DoEvents();
                        Thread.Sleep(5);
                    }
                    Application.DoEvents();
                    Check(receivedError == "Thao tác không hợp lệ", "In-room ERROR did not fire OnErrorReceived");
                    Check(receivedChat == "still-alive", "In-room ERROR closed ListenLoopAsync instead of keeping socket alive");
                    Check(client.IsConnected && !receive.IsCompleted, "Socket unexpectedly closed on in-room ERROR");
                    var errChatBox = (RichTextBox)chessErrBoard.GetType().GetField("rtbChat", Hidden)!.GetValue(chessErrBoard)!;
                    Check(errChatBox.Text.Contains("Lỗi: Thao tác không hợp lệ"), "ChessBoardForm did not display in-room ERROR in chat");

                    // 4.6.4: SendAsync hits SendTimeout (without caller ct) and throws IOException
                    var timeoutField = typeof(GameClient).GetField("_sendTimeout", BindingFlags.Static | BindingFlags.NonPublic)!;
                    var originalTimeout = (TimeSpan)timeoutField.GetValue(null)!;
                    var sendLock = (SemaphoreSlim)typeof(GameClient).GetField("_sendLock", Hidden)!.GetValue(client)!;
                    timeoutField.SetValue(null, TimeSpan.FromMilliseconds(150));
                    sendLock.Wait();
                    try
                    {
                        var timedSend = client.SendAsync(new GamePacket(PacketType.CHAT, RoomId: "room-in-game-error", Payload: "blocked"));
                        while (!timedSend.IsCompleted) { Application.DoEvents(); Thread.Sleep(5); }
                        Check(timedSend.IsFaulted && timedSend.Exception?.InnerException is IOException,
                            $"Expected IOException on SendTimeout, got: {timedSend.Exception?.InnerException?.GetType().Name}");

                        // 4.6.3: Real in-flight double-click on ChessBoardForm.BtnLeave_Click while LeaveOnlineGameAsync awaits _sendLock
                        var btnLeave = (Button)chessErrBoard.GetType().GetField("btnLeave", Hidden)!.GetValue(chessErrBoard)!;
                        var btnSurr = (Button)chessErrBoard.GetType().GetField("btnSurr", Hidden)!.GetValue(chessErrBoard)!;
                        timeoutField.SetValue(null, originalTimeout);
                        Call(chessErrBoard, "BtnLeave_Click", btnLeave, EventArgs.Empty);
                        Check(!btnLeave.Enabled && !btnSurr.Enabled, "BtnLeave_Click did not immediately disable controls while leaving");
                        Call(chessErrBoard, "BtnLeave_Click", btnLeave, EventArgs.Empty);
                        sendLock.Release();
                        sendLock = null!;
                        var switchDeadline = DateTime.UtcNow.AddSeconds(5);
                        while (DateTime.UtcNow < switchDeadline && ReferenceEquals(context.MainForm, chessErrBoard))
                        {
                            Application.DoEvents();
                            Thread.Sleep(5);
                        }
                        Check(context.MainForm is DashboardForm, "BtnLeave_Click did not return to DashboardForm");
                        var firstDashboard = context.MainForm;
                        Application.DoEvents();
                        Check(ReferenceEquals(context.MainForm, firstDashboard), "Double-click BtnLeave_Click switched DashboardForm twice");
                    }
                    finally
                    {
                        timeoutField.SetValue(null, originalTimeout);
                        sendLock?.Release();
                    }
                }
                finally
                {
                    client.OnErrorReceived -= errHandler;
                    client.OnChatReceived -= chatHandler;
                    client.Disconnect();
                    while (!receive.IsCompleted) { Application.DoEvents(); Thread.Sleep(1); }
                    context.SwitchTo(new LoginForm());
                }
            }
            Console.WriteLine("PASS in-room ERROR keeps socket alive & logs to board, TCP KeepAlive 15/5/3, SendTimeout -> IOException, in-flight BtnLeave double-click guarded"); passed++;

            // 4.6.2: dgvActiveRooms preserves CurrentCell/CurrentRow across 4s refreshes and clears selection if room disappears
            var roomsDash = new DashboardForm("Alice", 600);
            context.SwitchTo(roomsDash);
            var grid = (DataGridView)typeof(DashboardForm).GetField("dgvActiveRooms", Hidden)!.GetValue(roomsDash)!;
            var initialRooms = new[]
            {
                new ActiveRoomInfo("room-1", "CHESS", "P1", 600, "P2", 600, 0, false),
                new ActiveRoomInfo("room-2", "CARO", "P3", 620, "P4", 610, 2, false),
                new ActiveRoomInfo("room-3", "CHESS", "P5", 640, "P6", 630, 1, true)
            };
            Call(roomsDash, "ActiveRoomsReceived", (object)initialRooms);
            Application.DoEvents();
            grid.CurrentCell = grid.Rows[1].Cells[2];
            var refreshedRooms = new[]
            {
                new ActiveRoomInfo("room-3", "CHESS", "P5", 640, "P6", 630, 1, true),
                new ActiveRoomInfo("room-1", "CHESS", "P1", 600, "P2", 600, 0, false),
                new ActiveRoomInfo("room-2", "CARO", "P3", 620, "P4", 610, 3, false)
            };
            Call(roomsDash, "ActiveRoomsReceived", (object)refreshedRooms);
            Application.DoEvents();
            Check((grid.CurrentRow?.Tag as ActiveRoomInfo)?.RoomId == "room-2", "dgvActiveRooms lost CurrentRow selection on refresh");
            Check(grid.CurrentCell?.ColumnIndex == 2, "dgvActiveRooms lost CurrentCell column on refresh");

            // Disappearing selected room must clear selection rather than silently jumping to row 0
            var withoutSelected = new[]
            {
                new ActiveRoomInfo("room-3", "CHESS", "P5", 640, "P6", 630, 1, true),
                new ActiveRoomInfo("room-1", "CHESS", "Alice", 600, "P2", 600, 0, false)
            };
            Call(roomsDash, "ActiveRoomsReceived", (object)withoutSelected);
            Application.DoEvents();
            Check(grid.CurrentRow is null, "dgvActiveRooms silently jumped to row 0 when selected room disappeared");

            // Clicking own room invokes forceReconnect path and cleanly handles expired/missing session without hanging spectateRequested
            grid.CurrentCell = grid.Rows[1].Cells[0];
            typeof(GameClient).Assembly.GetType("OnlineChessGame.AuthConnection")!
                .GetProperty("SessionToken", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic)!
                .SetValue(null, null);
            var ownRoomTask = (Task)Call(roomsDash, "SpectateSelectedRoomAsync")!;
            while (!ownRoomTask.IsCompleted) { Application.DoEvents(); Thread.Sleep(5); }
            ownRoomTask.GetAwaiter().GetResult();
            Application.DoEvents();
            Check(!(bool)typeof(DashboardForm).GetField("spectateRequested", Hidden)!.GetValue(roomsDash)!,
                "spectateRequested remained stuck true after own-room resume attempt");
            Check(context.MainForm is LoginForm, "Own-room resume with expired session did not route to LoginForm");
            Console.WriteLine("PASS dgvActiveRooms preserves CurrentCell, clears disappeared selection, and own-room resume does not hang"); passed++;

            // 4.6.3: OnlineSurrenderReceived shows actual sender name & CaroBoardForm OnlineErrorReceived logs to chat
            foreach (bool isChess in new[] { true, false })
            {
                Form board = isChess
                    ? new ChessBoardForm("Alice", 600, "Bob", 600, isSolo: false, isFirstPlayer: true, isSpectating: true)
                    : new CaroBoardForm("Alice", 600, "Bob", 600, isSolo: false, isFirstPlayer: true, isSpectating: true);
                context.SwitchTo(board);
                Call(board, "OnlineErrorReceived", "Lỗi thử nghiệm");
                Call(board, "OnlineSurrenderReceived", "Alice");
                Application.DoEvents();
                var chatBox = (RichTextBox)board.GetType().GetField("rtbChat", Hidden)!.GetValue(board)!;
                Check(chatBox.Text.Contains("Lỗi: Lỗi thử nghiệm"), $"{board.GetType().Name} OnlineErrorReceived did not display error in chat");
                Check(chatBox.Text.Contains("Alice đã đầu hàng.") && !chatBox.Text.Contains("Bob đã đầu hàng."),
                    $"{board.GetType().Name} OnlineSurrenderReceived did not display actual sender name");
                context.SwitchTo(new LoginForm());
            }
            Console.WriteLine("PASS OnlineSurrenderReceived uses actual sender and both boards render OnlineErrorReceived"); passed++;

            // P2.3: DashboardForm renders Top 5 Leaderboard, filters mismatched modes, isolates leaderboard errors from queue, and reuses shared Fonts
            var lbDash = new DashboardForm("Alice", 600);
            context.SwitchTo(lbDash);
            var lbGrid = (DataGridView)typeof(DashboardForm).GetField("dgvLeaderboard", Hidden)!.GetValue(lbDash)!;
            var lbEmpty = (Label)typeof(DashboardForm).GetField("lblLeaderboardEmpty", Hidden)!.GetValue(lbDash)!;
            var roomsGrid = (DataGridView)typeof(DashboardForm).GetField("dgvActiveRooms", Hidden)!.GetValue(lbDash)!;
            var topEntries = new[]
            {
                new LeaderboardEntry(1, 10, "alice", "Kỳ thủ A", 712, "CHESS"),
                new LeaderboardEntry(2, 11, "bob", "", 680, "CHESS"),
                new LeaderboardEntry(3, 12, "charlie", "Kỳ thủ C", 645, "CHESS"),
                new LeaderboardEntry(4, 13, "dave", "Kỳ thủ D", 630, "CHESS"),
                new LeaderboardEntry(5, 14, "eve", "Kỳ thủ E", 615, "CHESS"),
                new LeaderboardEntry(6, 15, "frank", "Kỳ thủ F", 600, "CHESS")
            };
            Call(lbDash, "LeaderboardReceived", "CHESS", (object)topEntries);
            Application.DoEvents();
            Check(lbGrid.Rows.Count == 5 && !lbEmpty.Visible, "Leaderboard did not cap and render Top 5 entries");
            Check((string?)lbGrid.Rows[0].Cells[1].Value == "Kỳ thủ A" && (string?)lbGrid.Rows[1].Cells[1].Value == "bob",
                "Leaderboard display name / username fallback mismatch");
            Call(lbDash, "BtnLbCaro_Click", lbDash, EventArgs.Empty);
            Check((string?)typeof(DashboardForm).GetField("leaderboardMode", Hidden)!.GetValue(lbDash) == "CARO",
                "Leaderboard filter did not switch to CARO");
            // Stale CHESS response must be ignored when CARO tab is active
            Call(lbDash, "LeaderboardReceived", "CHESS", (object)topEntries);
            Application.DoEvents();
            Check(lbGrid.Rows.Count == 0 && lbEmpty.Visible, "Stale CHESS leaderboard overwrote CARO tab");
            // Leaderboard error must not abort active queue
            Set(lbDash, "queuedMode", "CARO");
            Call(lbDash, "LeaderboardError", "Dịch vụ bảng xếp hạng tạm thời không khả dụng.");
            Application.DoEvents();
            Check((string?)typeof(DashboardForm).GetField("queuedMode", Hidden)!.GetValue(lbDash) == "CARO",
                "LeaderboardError aborted active matchmaking queue");
            Check(lbEmpty.Visible && lbEmpty.Text.Contains("bảng xếp hạng"),
                "LeaderboardError did not display status in leaderboard card");
            Set(lbDash, "queuedMode", null);
            Call(lbDash, "LeaderboardReceived", "CARO", (object)Array.Empty<LeaderboardEntry>());
            Application.DoEvents();
            Check(lbGrid.Rows.Count == 0 && lbEmpty.Visible, "Leaderboard empty state did not show");
            for (int i = 0; i < 10; i++)
                Call(lbDash, "BtnThemeToggle_Click", lbDash, EventArgs.Empty);
            Check(ReferenceEquals(roomsGrid.DefaultCellStyle.Font, ThemeColors.FontGridCell) &&
                  ReferenceEquals(lbGrid.DefaultCellStyle.Font, ThemeColors.FontGridCell),
                "Theme toggle allocated new DataGridView Font handles instead of reusing ThemeColors");
            Console.WriteLine("PASS Top 5 Leaderboard UI renders/filters/isolates errors cleanly and reuses ThemeColors fonts"); passed++;
            context.SwitchTo(new LoginForm());

            Console.WriteLine($"RESULT {passed} passed");
            return 0;
        }
        catch (Exception ex) { Console.Error.WriteLine(ex); return 1; }
        finally { client.Disconnect(); context.MainForm?.Dispose(); }
    }
}
