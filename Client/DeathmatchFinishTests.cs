using System;
using System.Drawing;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Windows.Forms;

namespace DeadSignalNative
{
    internal sealed partial class GameForm
    {
        internal static void RunDeathmatchFinishSelfTest()
        {
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.ThrowException);
            string previous = Profile.TestDataDirectory;
            Profile.TestDataDirectory = Path.Combine(Path.GetTempPath(), "deathmatch-finish-" + Guid.NewGuid().ToString("N"));
            try
            {
                NativeServerClient.RunFinishProfileGateSelfTest();
                RunAuthorityFixture(TestDeathmatchSlowFinish);
                RunAuthorityFixture(delegate(GameForm form) { TestDeathmatchSlowFinish(form, true); });
                RunAuthorityFixture(TestOfflineDeathmatchFinish);
                foreach (string map in new[] { "bunker", "colditz" })
                    foreach (string winner in new[] { "player", "split", "bot", "timer" })
                        RunAuthorityFixture(delegate(GameForm form) { TestDeathmatchFinish(form, map, winner); });
                RunAuthorityFixture(TestAuthorityHostFinish);
                foreach (string map in new[] { "bunker", "colditz" })
                    foreach (bool split in new[] { false, true }) TestDeathmatchFinishWindow(map, split);
                Console.WriteLine(ClientEdition + " deathmatch finish/win/results/idempotency PASS");
            }
            finally { Profile.TestDataDirectory = previous; }
        }

        internal static void FinishGateCheck(bool ok, string message) { AuthorityCheck(ok, message); }

        private static void TestDeathmatchFinish(GameForm form, string map, string winner)
        {
            Console.WriteLine("Finish scenario: " + map + "/" + winner);
            form.online.InLobby = false; form.audio.Enabled = false;
            form.selectedMapIndex = map == "bunker" ? 0 : 1;
            form.pendingGameMode = form.activeGameMode = DeathmatchGameMode;
            form.deathmatchMode = "bots";
            form.LoadContentForCurrentMap(); form.ResetRun();
            form.running = true; form.paused = form.gameOver = false; form.currentRunId = "";
            form.deathmatchBots.Clear();
            DeathmatchBot bot = PolishTestBot(form, 0, form.playerX + 4, form.playerY);
            bot.Hp = 0; bot.RespawnTimer = 20;
            form.splitSecondProfile = new Profile { Username = "FinishTwo", ProfileId = "finish-two" };
            form.splitSecondPlayer = new SplitScreenPlayerState { Username = "FinishTwo", ProfileId = "finish-two",
                Weapons = Weapon.CreateLoadout(form.content), Hp = 100, X = form.playerX + 2, Y = form.playerY, Score = 100 };
            form.splitScreenActive = winner == "split";
            form.kills = winner == "player" ? DeathmatchScoreLimit : 2;
            form.deathmatchPlayer2Kills = winner == "split" ? DeathmatchScoreLimit : 0;
            bot.Kills = winner == "bot" ? DeathmatchScoreLimit : 1;
            form.score = winner == "player" ? 5000 : 200;
            form.splitSecondPlayer.Score = winner == "split" ? 5000 : 100;
            form.deathmatchTimeRemaining = winner == "timer" ? 0 : 100;
            form.menuPage = NativeMenuPage.Main;
            form.gameRect = new Rectangle(0, 0, 1280, 720);
            form.RenderFrame();
            int games = form.profile.GamesPlayed;
            form.UpdateDeathmatch(.016);
            AuthorityCheck(form.gameOver && !form.running && form.paused, "finish did not stop gameplay");
            AuthorityCheck(form.profile.GamesPlayed == games + 1, "finish did not save exactly one game");
            AuthorityCheck(form.deathmatchPlacementRewardsApplied, "placement rewards missing");
            form.RenderFrame();
            using (Bitmap menu = new Bitmap(1280, 720))
                form.TestRenderMenu(menu);
            int score = form.score, xp = form.profile.DisplayTotalXp;
            form.EndDeathmatch("Duplicate finish");
            AuthorityCheck(form.profile.GamesPlayed == games + 1 && form.score == score &&
                form.profile.DisplayTotalXp == xp, "duplicate finish awarded twice");
        }

        private static void TestDeathmatchSlowFinish(GameForm form)
        {
            TestDeathmatchSlowFinish(form, false);
        }

        private static void TestDeathmatchSlowFinish(GameForm form, bool retry)
        {
            PrepareDeathmatchPolishFixture(form);
            using (var server = new DelayedDeathmatchFinishServer(retry))
            {
                form.profile.ServerUrl = server.Url;
                form.currentRunId = "finish-slow";
                form.runStartedAt = DateTime.UtcNow.AddMinutes(-10);
                form.kills = DeathmatchScoreLimit; form.score = 2000;
                int finalKillSent = 0;
                form.QueueDeathmatchLedgerWork(delegate { Thread.Sleep(300); Interlocked.Exchange(ref finalKillSent, 1); });
                Stopwatch elapsed = Stopwatch.StartNew();
                form.EndDeathmatch("Score limit reached");
                elapsed.Stop();
                Console.WriteLine("Delayed server win transition: " + elapsed.ElapsedMilliseconds + "ms");
                AuthorityCheck(elapsed.ElapsedMilliseconds < 300, "win blocked the UI waiting for server requests");
                AuthorityCheck(form.gameOver && !form.running, "slow save prevented results");
                var saved = new System.Web.Script.Serialization.JavaScriptSerializer().Deserialize<PendingRunFinish>(
                    File.ReadAllText(form.PendingRunFinishPath()));
                AuthorityCheck(saved.PlacementEvent != null && saved.PlacementEvent.RunId == "finish-slow",
                    "pending finish lost the placement event on disk");
                int games = form.profile.GamesPlayed, score = form.score;
                form.EndDeathmatch("Duplicate finish");
                AuthorityCheck(form.profile.GamesPlayed == games && form.score == score, "pending save duplicated win rewards");
                Stopwatch wait = Stopwatch.StartNew();
                while (form.pendingRunFinish != null && wait.ElapsedMilliseconds < 8000)
                {
                    form.UpdatePendingRunFinish(.05);
                    Application.DoEvents(); Thread.Sleep(10);
                }
                server.Complete();
                AuthorityCheck(form.pendingRunFinish == null && form.lastFinishedRunId == "finish-slow", "background save never settled");
                AuthorityCheck(finalKillSent == 1 && !File.Exists(form.PendingRunFinishPath()), "last kill/durable pending cleanup failed");
                AuthorityCheck(form.profile.GamesPlayed == games && form.score == score, "retry awarded placement twice");
                Console.WriteLine(retry ? "Transient finish failure -> stable-event retry PASS" : "Ordered asynchronous finish PASS");
            }
        }

        private static void TestOfflineDeathmatchFinish(GameForm form)
        {
            PrepareDeathmatchPolishFixture(form);
            form.currentRunId = LocalJsonStore.StartRun(form.profile, "bunker", DeathmatchGameMode);
            string id = form.currentRunId;
            form.profile.BeginExperiencePreview(id, false);
            form.kills = DeathmatchScoreLimit; form.score = 2000;
            form.runStartedAt = DateTime.UtcNow.AddMinutes(-10);
            int games = form.profile.GamesPlayed;
            form.EndDeathmatch("Score limit reached");
            AuthorityCheck(form.gameOver && form.pendingRunFinish == null && form.lastFinishedRunId == id &&
                form.onlineMessage == "Offline run saved locally", "offline win tried to contact a server");
            AuthorityCheck(form.profile.GamesPlayed == games + 1, "offline win counted incorrectly");
            form.EndRun();
            AuthorityCheck(form.profile.GamesPlayed == games + 1, "offline duplicate finish credited twice");
            Console.WriteLine("Private offline JSON win/save/idempotency PASS");
        }

        private sealed class DelayedDeathmatchFinishServer : IDisposable
        {
            private readonly TcpListener listener = new TcpListener(IPAddress.Loopback, 0);
            private readonly Thread thread;
            private Exception failure;
            private readonly bool retry;
            private string placementBody;
            internal readonly string Url;
            internal DelayedDeathmatchFinishServer(bool retry)
            {
                this.retry = retry;
                listener.Start();
                Url = "http://127.0.0.1:" + ((IPEndPoint)listener.LocalEndpoint).Port;
                thread = new Thread(Serve) { IsBackground = true }; thread.Start();
            }
            private void Serve()
            {
                try
                {
                    for (int i = 0; i < (retry ? 4 : 2); i++)
                    using (TcpClient client = listener.AcceptTcpClient())
                    using (NetworkStream stream = client.GetStream())
                    {
                        stream.ReadTimeout = stream.WriteTimeout = 5000;
                        var reader = new StreamReader(stream, Encoding.UTF8);
                        string request = reader.ReadLine(), line; int length = 0;
                        while (!string.IsNullOrEmpty(line = reader.ReadLine()))
                            if (line.StartsWith("Content-Length:", StringComparison.OrdinalIgnoreCase)) length = int.Parse(line.Substring(15).Trim());
                        StringBuilder payload = new StringBuilder();
                        for (int n = 0; n < length; n++) { int c = reader.Read(); AuthorityCheck(c >= 0, "truncated finish payload"); payload.Append((char)c); }
                        if (request.StartsWith("GET ", StringComparison.Ordinal))
                        {
                            byte[] rejected = Encoding.ASCII.GetBytes("HTTP/1.1 404 Not Found\r\nConnection: close\r\nContent-Length: 2\r\n\r\n{}");
                            stream.Write(rejected, 0, rejected.Length); i--; continue;
                        }
                        AuthorityCheck(request.Contains(i % 2 == 0 ? "/run/event" : "/run/finish"), "placement/finish order changed");
                        if (i == 0) placementBody = payload.ToString();
                        if (i == 2) AuthorityCheck(placementBody == payload.ToString(), "retry changed placement identity/sequence");
                        Thread.Sleep(700);
                        byte[] body = Encoding.UTF8.GetBytes(retry && i == 1 ? "{\"ok\":false,\"error\":\"Connection temporarily unavailable\"}" :
                            "{\"ok\":true,\"accepted\":true,\"runId\":\"finish-slow\"}");
                        byte[] header = Encoding.ASCII.GetBytes("HTTP/1.1 200 OK\r\nContent-Type: application/json\r\nConnection: close\r\nContent-Length: " + body.Length + "\r\n\r\n");
                        stream.Write(header, 0, header.Length); stream.Write(body, 0, body.Length);
                    }
                }
                catch (Exception ex) { failure = ex; }
            }
            internal void Complete()
            {
                AuthorityCheck(thread.Join(6000), "delayed finish server hung");
                if (failure != null) throw new InvalidOperationException("Delayed finish server failed", failure);
            }
            public void Dispose() { listener.Stop(); thread.Join(6000); }
        }
    }
    internal sealed partial class NativeServerClient
    {
        internal static void RunFinishProfileGateSelfTest()
        {
            var client = new NativeServerClient(new Profile { Username = "FinishGate", ProfileId = "finish-gate" });
            using (var entered = new ManualResetEvent(false))
            using (var release = new ManualResetEvent(false))
            {
                var holder = new Thread(delegate()
                {
                    lock (client.requestLock) { entered.Set(); release.WaitOne(5000); }
                }) { IsBackground = true };
                holder.Start();
                try
                {
                    GameForm.FinishGateCheck(entered.WaitOne(1000), "profile gate fixture did not enter");
                    var timer = Stopwatch.StartNew();
                    bool applied = client.TryApplyFinishedProfile(new System.Collections.Generic.Dictionary<string, object>());
                    timer.Stop();
                    GameForm.FinishGateCheck(!applied && timer.ElapsedMilliseconds < 100, "finish callback blocked behind an HTTP poll");
                }
                finally { release.Set(); holder.Join(5000); }
                GameForm.FinishGateCheck(client.TryApplyFinishedProfile(new System.Collections.Generic.Dictionary<string, object>()),
                    "finish reply never recovered after profile gate release");
            }
            Console.WriteLine("Nonblocking results/profile reply gate PASS");
        }
    }
}

