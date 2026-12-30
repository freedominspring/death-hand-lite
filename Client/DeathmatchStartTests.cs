using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;

namespace DeadSignalNative
{
    internal sealed partial class GameForm
    {
        internal static void RunDeathmatchStartSelfTest()
        {
            string previous = Profile.TestDataDirectory;
            Profile.TestDataDirectory = Path.Combine(Path.GetTempPath(), "death-hand-dm-start-" + Guid.NewGuid().ToString("N"));
            try
            {
                PerformanceEconomyTests.Run();
                RunPerformanceEconomyUiSelfTest();
                foreach (string map in new[] { "bunker", "colditz" })
                foreach (string scenario in string.Equals(ClientEdition, "local", StringComparison.Ordinal) ?
                    new[] { "hosted", "roster-failure", "offline" } : new[] { "hosted", "roster-failure" })
                using (var server = new BotStartServer { FailRoster = scenario == "roster-failure" })
                    RunAuthorityFixture(delegate(GameForm form) { TestBotStart(form, server, map, scenario); });
                foreach (bool cancel in new[] { true, false })
                using (var server = new BotStartServer { FailStart = !cancel })
                    RunAuthorityFixture(delegate(GameForm form)
                    {
                        PrepareBotStart(form, server, "bunker", false);
                        form.StartDeathmatch("bots");
                        AuthorityCheck(server.StartReceived.WaitOne(3000), "delayed start was not submitted");
                        if (cancel) form.BackMenuAction();
                        DrainBotStart(form);
                        AuthorityCheck(!form.running && form.currentRunId == "", "cancelled/rejected start launched gameplay");
                        AuthorityCheck(cancel ? SpinWait.SpinUntil(delegate { return server.Abandons == 1; }, 5000) :
                            form.menuStatus.Contains("Could not start"), "abandon/error missing");
                        form.ReleaseProfileLock();
                        Console.WriteLine((cancel ? "Cancelled delayed" : "Rejected") + " start PASS");
                    });
                Console.WriteLine(ClientEdition + " bot deathmatch start PASS");
            }
            finally { Profile.TestDataDirectory = previous; }
        }

        private static void PrepareBotStart(GameForm form, BotStartServer server, string map, bool offline)
        {
            form.online.InLobby = false; form.onlineReady = false;
            form.selectedMapIndex = map == "colditz" ? 1 : 0;
            form.pendingGameMode = form.activeGameMode = HordeGameMode;
            form.deathmatchActive = false;
            form.LoadContentForCurrentMap(); form.ResetRun();
            form.playerHp = 0; form.running = false; form.paused = form.gameOver = true;
            form.menuPage = NativeMenuPage.Main;
            form.OpenDeathmatchMenu(NativeMenuPage.Main);
            form.profile.ServerUrl = server.Url;
            form.onlineReady = !offline;
            // Exercise the confirmed economy continuation; inventory refresh has its own suite.
            form.performanceEconomyRunContinuation = true;
        }

        private static void DrainBotStart(GameForm form)
        {
            Stopwatch wait = Stopwatch.StartNew();
            while (form.botDeathmatchLaunch.Count > 0 && wait.ElapsedMilliseconds < 15000)
            {
                form.UpdateBotDeathmatchLaunch(); Thread.Sleep(10);
            }
            AuthorityCheck(form.botDeathmatchLaunch.Count == 0, "launch did not complete");
        }

        private static void TestBotStart(GameForm form, BotStartServer server, string map, string scenario)
        {
            bool offline = scenario == "offline", fallback = scenario == "roster-failure";
            PrepareBotStart(form, server, map, offline);
            NativeAssets preparedAssets = form.assets;
            if (form.worldProps.Count > 0) form.worldProps[0].Destroyed = true;
            form.splitScreenActive = true;
            Stopwatch elapsed = Stopwatch.StartNew();
            form.StartDeathmatch("bots");
            long inputMs = elapsed.ElapsedMilliseconds;
            AuthorityCheck(inputMs < 300 && form.botDeathmatchLaunchPending, "start blocked the menu/input thread");
            form.StartDeathmatch("bots");
            DrainBotStart(form);
            AuthorityCheck(form.running && !form.paused && !form.gameOver && form.deathmatchActive,
                "Bot deathmatch did not start: " + form.menuStatus);
            AuthorityCheck(ReferenceEquals(form.assets, preparedAssets), "launch redundantly reloaded prepared artwork");
            AuthorityCheck(form.worldProps.Count == 0 || !form.worldProps[0].Destroyed, "old destroyed props survived reset");
            AuthorityCheck(!form.splitScreenActive && form.playerHp > 0 && form.deathmatchBots.Count == DeathmatchBotCount &&
                form.zombies.Count == 0 && !string.IsNullOrWhiteSpace(form.currentRunId), "invalid new match");
            AuthorityCheck(server.Starts == (offline ? 0 : 1), "duplicate/offline run request");
            AuthorityCheck(offline ? server.Requests == 0 : server.RequestedBotCount == 11, "offline HTTP or truncated roster");
            if (offline)
            {
                string json = File.ReadAllText(Path.Combine(Profile.TestDataDirectory, "offline_json", "local_state.json"));
                AuthorityCheck(json.Contains(form.currentRunId), "offline run ID was not persisted after JSON reload");
            }
            foreach (DeathmatchBot bot in form.deathmatchBots)
                AuthorityCheck((offline || fallback) ? bot.PersistentBotId == "" : bot.PersistentBotId.StartsWith("dm_bot_"),
                    "incorrect generated/persistent identity");
            form.RenderFrame();
            AuthorityCheck(SpinWait.SpinUntil(delegate { lock (form.botReports) return !form.botReportWorker; }, 6000), "bot reports did not drain");
            AuthorityCheck(server.BotEvents == (offline || fallback ? 0 : 11), "incorrect telemetry");
            Console.WriteLine(ClientEdition + "/" + map + "/" + scenario +
                " launch/render + 11 bots PASS; input " + inputMs + "ms; total " + elapsed.ElapsedMilliseconds + "ms");
            form.currentRunId = "";
            form.ReleaseProfileLock();
        }

        private sealed class BotStartServer : IDisposable
        {
            private readonly TcpListener listener = new TcpListener(IPAddress.Loopback, 0);
            private readonly Thread thread;
            private volatile bool stopped;
            private int clients;
            internal readonly ManualResetEvent StartReceived = new ManualResetEvent(false);
            internal readonly string Url;
            internal bool FailRoster, FailStart;
            internal int Requests, Starts, RequestedBotCount, BotEvents, Abandons;
            internal BotStartServer()
            {
                listener.Start();
                Url = "http://127.0.0.1:" + ((IPEndPoint)listener.LocalEndpoint).Port;
                thread = new Thread(delegate()
                {
                    while (!stopped)
                    {
                        TcpClient client;
                        try { client = listener.AcceptTcpClient(); } catch { return; }
                        Interlocked.Increment(ref clients);
                        ThreadPool.QueueUserWorkItem(delegate { try { Serve(client); } finally { Interlocked.Decrement(ref clients); } });
                    }
                }) { IsBackground = true };
                thread.Start();
            }
            private void Serve(TcpClient client)
            {
                using (client)
                using (NetworkStream stream = client.GetStream())
                {
                    stream.ReadTimeout = stream.WriteTimeout = 5000;
                    var reader = new StreamReader(stream, Encoding.UTF8);
                    string request = reader.ReadLine(), line;
                    int length = 0;
                    while (!string.IsNullOrEmpty(line = reader.ReadLine()))
                        if (line.StartsWith("Content-Length:", StringComparison.OrdinalIgnoreCase)) length = int.Parse(line.Substring(15).Trim());
                    char[] data = new char[length];
                    for (int read = 0; read < length;) { int n = reader.Read(data, read, length-read); if (n == 0) break; read += n; }
                    Interlocked.Increment(ref Requests);
                    var serializer = new JavaScriptSerializer();
                    var body = length == 0 ? new Dictionary<string, object>() : serializer.Deserialize<Dictionary<string, object>>(new string(data));
                    var response = new Dictionary<string, object> { { "ok", true } };
                    if (request.StartsWith("POST /api/native/run/start "))
                    {
                        Interlocked.Increment(ref Starts); StartReceived.Set(); Thread.Sleep(600);
                        response["ok"] = !FailStart; response["error"] = FailStart ? "Test start rejected." : "";
                        response["runId"] = FailStart ? "" : "test-bot-run";
                    }
                    else if (request.StartsWith("POST /api/native/deathmatch/bots "))
                    {
                        RequestedBotCount = Convert.ToInt32(body["count"]); response["ok"] = !FailRoster;
                        var bots = new List<object>();
                        for (int i = 0; i < RequestedBotCount; i++)
                            bots.Add(new { id = "dm_bot_" + i, username = "TestBot " + i, level = 1 });
                        response["bots"] = bots;
                    }
                    else if (request.StartsWith("POST /api/native/deathmatch/bot-event ")) Interlocked.Increment(ref BotEvents);
                    else if (request.StartsWith("POST /api/native/run/abandon ")) Interlocked.Increment(ref Abandons);
                    else { response["ok"] = false; response["error"] = "Unexpected fixture request: " + request; }
                    byte[] bytes = Encoding.UTF8.GetBytes(serializer.Serialize(response));
                    byte[] header = Encoding.ASCII.GetBytes("HTTP/1.1 200 OK\r\nContent-Type: application/json\r\nConnection: close\r\nContent-Length: " + bytes.Length + "\r\n\r\n");
                    stream.Write(header, 0, header.Length); stream.Write(bytes, 0, bytes.Length);
                }
            }
            public void Dispose()
            {
                stopped = true; listener.Stop(); thread.Join(1000);
                AuthorityCheck(SpinWait.SpinUntil(delegate { return Volatile.Read(ref clients) == 0; }, 6000), "fixture connections still active");
                StartReceived.Dispose();
            }
        }
    }
}

