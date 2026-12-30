using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Web.Script.Serialization;

namespace DeadSignalNative
{
    internal sealed partial class GameForm
    {
        private NativeServerClient splitCombatClient;
        private string splitCombatRunId = "";
        private int splitCombatSequence;
        private int splitCombatKills;
        private readonly Queue<Action> splitCombatWork = new Queue<Action>();
        private bool splitCombatWorker;
        private readonly List<HordeLedgerCommand> splitPendingCommands = new List<HordeLedgerCommand>();
        private PendingRunFinish pendingSplitFinish;
        private NativeServerClient pendingSplitClient;
        private Profile pendingSplitOwner;
        private bool pendingSplitInFlight;
        private double pendingSplitRetry;

        private void StartSplitCombatRun()
        {
            splitCombatClient = null; splitCombatRunId = ""; splitCombatSequence = splitCombatKills = 0;
            if (LiteOffline.Enabled)
            {
                if (splitScreenActive && splitSecondProfile != null)
                    splitCombatRunId = LocalJsonStore.StartRun(splitSecondProfile, CurrentMap().Id, activeGameMode);
                return;
            }
            if (!splitScreenActive || splitSecondProfile == null || ClientOfflineProgressionAllowed() || IsExplorationSmp()) return;
            Profile owner = splitSecondProfile;
            owner.ChangeServerEndpoint(profile.ServerUrl, profile.ServerCode);
            if (LocalServerStartup.RestoreOwnedProfile(localServerSession, owner)) owner.Save();
            NativeServerClient client = new NativeServerClient(owner);
            NativeServerResult login = LoginWithAccountPrompt(owner, client);
            if (!login.Ok) { menuStatus = "Player 2 progression unavailable: " + login.Error; return; }
            if (pendingSplitFinish == null)
            {
                string path = SplitFinishPath(owner);
                if (File.Exists(path)) try
                {
                    PendingRunFinish saved = new JavaScriptSerializer { MaxJsonLength = int.MaxValue }.Deserialize<PendingRunFinish>(File.ReadAllText(path));
                    if (saved == null || !string.Equals(saved.ServerUrl.TrimEnd('/'), owner.ServerUrl.TrimEnd('/'), StringComparison.OrdinalIgnoreCase)
                        || saved.ServerCode != owner.ServerCode || saved.Username != owner.Username)
                    { menuStatus = "Player 2 has pending XP on another server. Reconnect there to save it."; return; }
                    pendingSplitFinish = saved;
                    pendingSplitClient = client; pendingSplitOwner = owner; pendingSplitRetry = 0;
                }
                catch (Exception ex) { menuStatus = "Player 2 pending XP record: " + ex.Message; return; }
            }
            if (pendingSplitFinish != null) { UpdatePendingSplitCombatFinish(0); menuStatus = "Player 2 previous XP is still saving."; return; }
            Dictionary<string, object> extra = new Dictionary<string, object>();
            if (!deathmatchActive)
            {
                extra["rewardProtocol"] = 1;
                extra["splitPrimaryRunId"] = currentRunId;
                extra["splitPrimaryToken"] = profile.Token;
                extra["splitPrimaryUserId"] = profile.UserId;
            }
            CombatClass selected = SelectedCombatClass(owner, activeGameMode, CurrentMap().Id);
            if (selected != null) extra["combatClassId"] = selected.Id;
            NativeServerResult result = client.StartRun(CurrentMap().Id, "", activeGameMode, extra);
            if (!result.Ok) { menuStatus = "Player 2 progression unavailable: " + result.Error; return; }
            splitCombatClient = client; splitCombatRunId = result.RunId;
            owner.BeginExperiencePreview(result.RunId);
            lock (splitPendingCommands) splitPendingCommands.Clear();
        }

        private void QueueSplitCombatWork(Action action)
        {
            lock (splitCombatWork)
            {
                splitCombatWork.Enqueue(action);
                if (splitCombatWorker) return;
                splitCombatWorker = true;
            }
            ThreadPool.QueueUserWorkItem(delegate {
                for (;;)
                {
                    Action next;
                    lock (splitCombatWork)
                    {
                        if (splitCombatWork.Count == 0) { splitCombatWorker = false; return; }
                        next = splitCombatWork.Dequeue();
                    }
                    try { next(); } catch (Exception ex) { RunOnUi(delegate { menuStatus = "Player 2 run sync: " + ex.Message; }); }
                }
            });
        }

        private void RouteSplitCombatEvent(NativeWorldEvent original, bool forceSecondPlayer = false)
        {
            NativeServerClient client = splitCombatClient;
            string id = splitCombatRunId;
            if (client == null || id.Length == 0 || !splitScreenActive) return;
            bool modernHorde = original.RewardProtocol == 1;
            bool shared = original.Type == "wave_complete" || (modernHorde && (original.Type == "horde_spawn" || original.Type == "horde_defeat"));
            if (!shared && !forceSecondPlayer && !splitScreenUpdatingSecondPlayer) return;
            if (!shared && !modernHorde && original.Type != "kill" && original.Type != "dm_kill") return;
            if (original.Type == "dm_kill" && original.Message != splitSecondProfile.Username) return;
            if (original.Type == "kill" || original.Type == "dm_kill") splitCombatKills++;
            NativeWorldEvent item = new NativeWorldEvent { Type = original.Type, RunId = id, Seq = ++splitCombatSequence,
                X = original.X, Y = original.Y, Wave = original.Wave, Headshot = original.Headshot,
                Category = original.Category, Message = original.Type == "dm_kill" ? splitSecondProfile.Username : original.Message,
                Name = original.Name, Cost = original.Cost, Action = original.Action,
                RewardProtocol = original.RewardProtocol, ActionId = original.ActionId, EnemyId = original.EnemyId,
                CombatTimeMs = original.CombatTimeMs, RunTimeMs = original.RunTimeMs, CloseCall = original.CloseCall,
                PlayerX = original.PlayerX, PlayerY = original.PlayerY, Damage = original.Damage,
                HasHp = original.HasHp, Hp = original.Hp, PickupType = original.PickupType,
                WeaponIndex = original.WeaponIndex, WeaponId = original.WeaponId, NoWeaponMastery = original.NoWeaponMastery };
            HordeLedgerCommand command = new HordeLedgerCommand { Event = item, RunId = id, Sequence = item.Seq };
            if (modernHorde) lock (splitPendingCommands) splitPendingCommands.Add(command);
            ManualResetEvent primaryReady = null;
            if (modernHorde && item.Type == "wave_complete")
            {
                primaryReady = new ManualResetEvent(false);
                QueueDeathmatchLedgerWork(delegate { primaryReady.Set(); });
            }
            QueueSplitCombatWork(delegate {
                if (primaryReady != null && !primaryReady.WaitOne(45000)) return;
                NativeServerResult result = null;
                for (int attempt = 0; attempt < 3; attempt++)
                {
                    if (modernHorde) lock (splitPendingCommands)
                        if (splitPendingCommands.Count > 0 && !ReferenceEquals(splitPendingCommands[0], command)) return;
                    result = client.SendRunEvent(item);
                    if (result.Ok || !IsTransientServerError(result.Error)) break;
                    Thread.Sleep(150 * (attempt + 1));
                }
                if (modernHorde && result.Ok) lock (splitPendingCommands) splitPendingCommands.Remove(command);
                if (!result.Ok) RunOnUi(delegate { menuStatus = "Player 2 run sync: " + result.Error; });
            });
        }

        private void FinishSplitCombatRun(bool quit)
        {
            NativeServerClient client = splitCombatClient; string id = splitCombatRunId;
            if (LiteOffline.Enabled)
            {
                if (id.Length == 0 || splitSecondProfile == null) return;
                splitCombatRunId = "";
                if (splitSecondPlayer == null)
                    LocalJsonStore.AbandonRun(splitSecondProfile, id, CurrentMap().Id);
                else
                    LocalJsonStore.FinishRun(splitSecondProfile, id, splitSecondPlayer.Score, wave,
                        deathmatchActive ? deathmatchPlayer2Kills : splitSecondPlayer.HordeKills,
                        (DateTime.UtcNow - runStartedAt).TotalSeconds, "Split-screen player 2", CurrentMap().Id, activeGameMode,
                        new Dictionary<string, object> { { "runXp", splitSecondPlayer.HordeRunXp },
                            { "matchOutcome", quit ? "quit" : "survived" },
                            { "deaths", splitSecondPlayer.Deaths },
                            { "headshots", splitSecondPlayer.RunHeadshots },
                            { "shotEvents", new List<Dictionary<string, object>>(liteSecondShots) },
                            { "actionEvents", new List<Dictionary<string, object>>(liteSecondActions) },
                            { "playersPresent", new[] { profile.Username, splitSecondProfile.Username } } });
                return;
            }
            if (client == null || id.Length == 0 || splitSecondPlayer == null) return;
            splitCombatClient = null; splitCombatRunId = "";
            int finalScore = splitSecondPlayer.Score, finalKills = splitCombatKills, finalWave = wave;
            string map = CurrentMap().Id, mode = activeGameMode;
            double duration = Math.Max(1, (DateTime.UtcNow - runStartedAt).TotalSeconds);
            Profile owner = splitSecondProfile;
            List<HordeLedgerCommand> commands;
            lock (splitPendingCommands) commands = new List<HordeLedgerCommand>(splitPendingCommands);
            pendingSplitFinish = new PendingRunFinish { RunId = id, ProfileId = owner.ProfileId, Username = owner.Username,
                ServerUrl = owner.ServerUrl, ServerCode = owner.ServerCode, Score = finalScore, Wave = finalWave,
                Kills = finalKills, DurationSeconds = duration, Message = "Split-screen player 2", MapId = map,
                GameMode = mode, Metadata = new Dictionary<string, object> { { "quit", quit } }, HordeCommands = commands };
            pendingSplitClient = client; pendingSplitOwner = owner; pendingSplitRetry = 0;
            try { File.WriteAllText(SplitFinishPath(owner), new JavaScriptSerializer { MaxJsonLength = int.MaxValue }.Serialize(pendingSplitFinish)); }
            catch (Exception ex) { menuStatus = "Player 2 XP disk retry record unavailable: " + ex.Message; }
            UpdatePendingSplitCombatFinish(0);
        }

        private static string SplitFinishPath(Profile owner)
        {
            return Path.Combine(PendingRunFinishDir, "split-" + SafePendingRunPart(owner.ProfileId) + ".json");
        }

        private void UpdatePendingSplitCombatFinish(double dt)
        {
            if (pendingSplitFinish == null || pendingSplitInFlight) return;
            pendingSplitRetry -= dt;
            if (pendingSplitRetry > 0) return;
            PendingRunFinish finish = pendingSplitFinish;
            NativeServerClient client = pendingSplitClient;
            Profile owner = pendingSplitOwner;
            if (client == null || owner == null) return;
            pendingSplitInFlight = true;
            QueueSplitCombatWork(delegate {
                NativeServerResult result;
                try { result = SubmitHordeRunFinish(finish, client); }
                catch (Exception ex) { result = new NativeServerResult { Ok = false, Error = "Connection: " + ex.Message }; }
                RunOnUi(delegate {
                    if (!ReferenceEquals(finish, pendingSplitFinish)) return;
                    pendingSplitInFlight = false;
                    if (result.Ok)
                    {
                        owner.EndExperiencePreview(finish.RunId); owner.Save();
                        try { File.Delete(SplitFinishPath(owner)); }
                        catch (Exception ex) { menuStatus = "Player 2 XP saved; retry record cleanup: " + ex.Message; }
                        pendingSplitFinish = null;
                        lock (splitPendingCommands) splitPendingCommands.Clear();
                        menuStatus = result.Accepted ? "Player 2 XP saved." : "Player 2 run rejected by server.";
                    }
                    else { pendingSplitRetry = 3; menuStatus = "Player 2 run save pending: " + result.Error; }
                });
            });
        }
    }
}
