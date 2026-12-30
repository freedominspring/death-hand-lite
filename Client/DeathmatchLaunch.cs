using System;
using System.Collections.Generic;
using System.Threading;

namespace DeadSignalNative
{
    internal sealed partial class GameForm
    {
        private readonly SmpRequestPump botDeathmatchLaunch = new SmpRequestPump();
        private bool botDeathmatchLaunchPending;
        private int botDeathmatchLaunchGeneration;
        private NativeMenuPage botDeathmatchLaunchPage;
        private bool botDeathmatchRosterPrepared;
        private List<NativeDeathmatchBotProfile> preparedDeathmatchBots;
        private readonly Queue<Action> botReports = new Queue<Action>();
        private bool botReportWorker;

        private void CancelBotDeathmatchLaunch()
        {
            botDeathmatchLaunchGeneration++;
            botDeathmatchLaunchPending = false;
        }

        private void UpdateBotDeathmatchLaunch()
        {
            if (botDeathmatchLaunchPending && menuPage != botDeathmatchLaunchPage)
                CancelBotDeathmatchLaunch();
            botDeathmatchLaunch.Drain();
        }

        private void BeginBotDeathmatchLaunch()
        {
            if (liteRustHosted)
            {
                // Rust keeps drawing its window while the engine prepares a local match.
                pendingGameMode = activeGameMode = DeathmatchGameMode;
                deathmatchActive = true;
                PrepareBotDeathmatchContent();
                if (!TryStartOfflineLocalRun()) return;
                ResetRun();
                running = true; paused = gameOver = fireHeld = false;
                menuPage = NativeMenuPage.Pause;
                CaptureMouseLook();
                audio.Play("powerup");
                return;
            }
            if (pendingRunFinish != null)
            {
                menuStatus = "Previous match results are still saving. Please wait or reconnect to the server.";
                return;
            }
            NativeServerClient owner = serverClient;
            NativeServerClient worker = owner.CreateSmpWorkerClient();
            var identity = new PerformanceEconomyIdentity(profile, owner);
            string map = CurrentMap().Id;
            int generation = ++botDeathmatchLaunchGeneration;
            Profile snapshot = new Profile();
            snapshot.CopyFrom(profile);
            Dictionary<string, object> metadata = RunHistoryPayload(0.0);
            CombatClass selectedClass = SelectedCombatClass(profile, DeathmatchGameMode, map);
            metadata.Remove("combatClassId");
            if (selectedClass != null) metadata["combatClassId"] = selectedClass.Id;
            ((Dictionary<string, object>)metadata["settingsSnapshot"])["gameMode"] = DeathmatchGameMode;
            bool offline = !onlineReady;
            botDeathmatchLaunchPage = menuPage;
            botDeathmatchLaunchPending = true;
            menuStatus = offline ? "Preparing offline bot deathmatch..." : "Starting bot deathmatch on the server...";
            bool queued = botDeathmatchLaunch.Enqueue("start", delegate
            {
                NativeServerResult result;
                if (offline) { return new NativeServerResult { Ok = true, RunId = LocalJsonStore.StartRun(snapshot, map, DeathmatchGameMode, metadata) }; }
                result = worker.StartRun(map, "", DeathmatchGameMode, metadata);
                if (!result.Ok)
                {
                    if (IsTransientServerError(result.Error)) { return new NativeServerResult { Ok = true, RunId = LocalJsonStore.StartRun(snapshot, map, DeathmatchGameMode, metadata) }; }
                    return result;
                }
                if (string.IsNullOrWhiteSpace(result.RunId))
                    return new NativeServerResult { Error = "The server returned no match ID. Retry starting deathmatch." };
                // An unavailable roster must not prevent the already-created match from starting.
                try
                {
                    NativeServerResult roster = worker.DeathmatchBots(DeathmatchBotCount);
                    result.DeathmatchBots = roster.Ok ? roster.DeathmatchBots : null;
                }
                catch { result.DeathmatchBots = null; }
                return result;
            }, delegate(NativeServerResult result)
            {
                bool current = botDeathmatchLaunchPending && generation == botDeathmatchLaunchGeneration &&
                    identity.Matches(profile, serverClient) && menuPage == botDeathmatchLaunchPage &&
                    CurrentMap().Id == map && IsPendingDeathmatch() && deathmatchMode == "bots" && !online.InLobby;
                botDeathmatchLaunchPending = false;
                if (!current || IsDisposed || Disposing)
                {
                    AbandonBotDeathmatchLaunch(worker, snapshot, result, map);
                    return;
                }
                if (!result.Ok)
                {
                    menuStatus = "Could not start bot deathmatch: " + result.Error;
                    return;
                }
                try
                {
                    CrashReporter.Phase("bot deathmatch / content preparation");
                    PrepareBotDeathmatchContent();
                    activeGameMode = DeathmatchGameMode;
                    deathmatchActive = true;
                    currentRunId = result.RunId;
                    currentRunUsesSocket = false;
                    offline = LocalJsonStore.IsLocalRun(currentRunId);
                    if (offline) onlineReady = false;
                    runStartedAt = DateTime.UtcNow;
                    serverHeartbeatFailures = 0;
                    serverHeartbeatTimer = 3.0;
                    preparedDeathmatchBots = result.DeathmatchBots;
                    botDeathmatchRosterPrepared = true;
                    CrashReporter.Phase("bot deathmatch / reset");
                    ResetRun();
                    running = true;
                    paused = gameOver = fireHeld = false;
                    menuPage = NativeMenuPage.Pause;
                    menuStatus = offline ? "Offline bot deathmatch started." : "Bot deathmatch started.";
                    CaptureMouseLook();
                    audio.Play("powerup");
                    profile.Save();
                }
                catch (Exception ex)
                {
                    running = false; paused = true;
                    menuPage = NativeMenuPage.Deathmatch;
                    menuStatus = "Could not prepare bot deathmatch: " + ex.Message;
                    currentRunId = "";
                    AbandonBotDeathmatchLaunch(worker, snapshot, result, map);
                    CrashReporter.WriteReport("bot_deathmatch_start", ex, false);
                }
                finally
                {
                    botDeathmatchRosterPrepared = false;
                    preparedDeathmatchBots = null;
                }
            });
            if (!queued) { botDeathmatchLaunchPending = false; menuStatus = "A bot match is already being prepared."; }
        }

        private static void AbandonBotDeathmatchLaunch(NativeServerClient worker, Profile snapshot, NativeServerResult result, string map)
        {
            if (result == null || !result.Ok || string.IsNullOrWhiteSpace(result.RunId)) return;
            ThreadPool.QueueUserWorkItem(delegate
            {
                try { if (LocalJsonStore.IsLocalRun(result.RunId)) { LocalJsonStore.AbandonRun(snapshot, result.RunId, map); return; } worker.AbandonRun(result.RunId, map); }
                catch { }
            });
        }

        private void PrepareBotDeathmatchContent()
        {
            if (content == null || assets == null || content.MapId != CurrentMap().Id || !DeathmatchArsenalAlreadyCombined(content))
            {
                LoadContentForCurrentMap();
                return;
            }
            // The deathmatch menu already prepared this arena and arsenal. ResetRun rebuilds
            // all doors, props, windows, traps and actors from definitions, not old run state.
            ClearShooterCapture();
            weapons = Weapon.CreateLoadout(content);
            Array.Clear(pathDistances, 0, pathDistances.Length);
            Array.Clear(pathWalkableCache, 0, pathWalkableCache.Length);
            ResetPathFieldInvalidation("bot deathmatch start");
            minimapRefreshTimer = 0.0;
            floorFrameReady = false;
        }

        // Bot telemetry never occupies the gameplay/profile client's request lock or launches
        // one competing thread per event. Keep event order and exact amounts unchanged.
        private void QueueBotReport(Action send)
        {
            lock (botReports)
            {
                botReports.Enqueue(send);
                if (botReportWorker) return;
                botReportWorker = true;
            }
            ThreadPool.QueueUserWorkItem(delegate
            {
                for (;;)
                {
                    Action next;
                    lock (botReports)
                    {
                        if (botReports.Count == 0) { botReportWorker = false; return; }
                        next = botReports.Dequeue();
                    }
                    try { next(); } catch { }
                }
            });
        }
    }
}

