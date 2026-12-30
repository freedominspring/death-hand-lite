using System;
using System.Collections.Generic;
using System.Threading;

namespace DeadSignalNative
{
    internal sealed class HordeLedgerCommand
    {
        public NativeWorldEvent Event;
        public string RunId = "";
        public int Sequence;
        public List<Dictionary<string, object>> Shots;
    }

    internal sealed class HordeRatingClock
    {
        public double CombatTime, RecentUntil, PerfectUntil, Meter;
        public int Chain;
    }

    internal sealed partial class GameForm
    {
        private readonly List<HordeLedgerCommand> hordePendingCommands = new List<HordeLedgerCommand>();
        private readonly Dictionary<Profile, HordeRatingClock> hordeRatingClocks = new Dictionary<Profile, HordeRatingClock>();
        private readonly Dictionary<Profile, double> hordeHealingDebts = new Dictionary<Profile, double>();

        private double ConsumeHordeHealingDebt(double restored)
        {
            if (!HordeRewardTracking()) return restored;
            Profile owner = ActiveProgressProfile();
            double debt; hordeHealingDebts.TryGetValue(owner, out debt);
            double eligible = Math.Min(debt, restored);
            hordeHealingDebts[owner] = Math.Max(0, debt - eligible);
            return eligible;
        }

        private void ClearDefeatedHordeHealingDebts()
        {
            if (!HordeRewardTracking()) return;
            if (playerHp <= 0) hordeHealingDebts[ActiveProgressProfile()] = 0;
            if (splitScreenActive && splitSecondProfile != null && splitSecondPlayer != null && splitSecondPlayer.Hp <= 0)
                hordeHealingDebts[splitSecondProfile] = 0;
        }

        private void RestoreHordeRatingClock()
        {
            if (!HordeRewardTracking()) return;
            HordeRatingClock clock;
            if (!hordeRatingClocks.TryGetValue(ActiveProgressProfile(), out clock)) clock = new HordeRatingClock();
            double now = Math.Round(combatTime * 1000) / 1000.0;
            double decayStart = Math.Max(clock.CombatTime, Math.Max(clock.RecentUntil, clock.PerfectUntil));
            perfectMeter = Math.Max(0, clock.Meter - Math.Max(0, now - decayStart) * 4);
            perfectModeTimer = Math.Max(0, clock.PerfectUntil - now);
            recentKillCount = clock.Chain; recentKillWindowUntil = clock.RecentUntil;
        }

        private void CaptureHordeRatingClock()
        {
            if (!HordeRewardTracking()) return;
            double now = Math.Round(combatTime * 1000) / 1000.0;
            hordeRatingClocks[ActiveProgressProfile()] = new HordeRatingClock { CombatTime = now,
                RecentUntil = now + 1.35, PerfectUntil = now + perfectModeTimer,
                Chain = recentKillCount, Meter = perfectMeter };
        }

        private bool HordeRewardTracking()
        {
            return !deathmatchActive && !IsExplorationSmp() && !NetworkCoopActive
                && !string.IsNullOrEmpty(currentRunId) && !ClientOfflineProgressionAllowed();
        }

        private void StampHordeReward(NativeWorldEvent item)
        {
            if (!HordeRewardTracking()) return;
            item.RewardProtocol = 1;
            if (string.IsNullOrEmpty(item.ActionId)) item.ActionId = Guid.NewGuid().ToString("N");
            item.CombatTimeMs = (long)Math.Max(0, Math.Round(combatTime * 1000));
            item.RunTimeMs = runStartedAt == DateTime.MinValue ? 0 : (long)Math.Max(0, (DateTime.UtcNow - runStartedAt).TotalMilliseconds);
            item.PlayerX = playerX; item.PlayerY = playerY;
        }

        private void EnsureHordeEnemyRegistered(Zombie enemy)
        {
            if (!HordeRewardTracking() || enemy == null || enemy.RewardRegistered) return;
            enemy.RewardRegistered = true;
            if (string.IsNullOrEmpty(enemy.SourceEnemyId)) enemy.SourceEnemyId = Guid.NewGuid().ToString("N");
            SendWorldEventAsync(new NativeWorldEvent { Type = "horde_spawn", EnemyId = enemy.SourceEnemyId,
                Category = enemy.Category == null ? "rotter" : enemy.Category.Key, X = enemy.X, Y = enemy.Y });
        }

        private void TrackHordeHeadshot(Zombie enemy, double damage)
        {
            if (!HordeRewardTracking()) return;
            EnsureHordeEnemyRegistered(enemy);
            SendWorldEventAsync(new NativeWorldEvent { Type = "horde_headshot", EnemyId = enemy.SourceEnemyId,
                X = enemy.X, Y = enemy.Y, Headshot = true, Damage = damage, Hp = Math.Max(0, enemy.Hp), HasHp = true });
        }

        private void TrackHordeKill(Zombie enemy, bool closeCall)
        {
            if (!HordeRewardTracking() || enemy == null || enemy.RewardClaimed) return;
            EnsureHordeEnemyRegistered(enemy);
            enemy.RewardClaimed = true;
            SendWorldEventAsync(new NativeWorldEvent { Type = "kill", EnemyId = enemy.SourceEnemyId,
                X = enemy.X, Y = enemy.Y, Category = enemy.Category == null ? "rotter" : enemy.Category.Key,
                Headshot = enemy.LastHitHeadshot, CloseCall = closeCall, Hp = playerHp, HasHp = true,
                WeaponId = enemy.LastHitWeaponId, NoWeaponMastery = string.IsNullOrEmpty(enemy.LastHitWeaponId) });
        }

        private void TrackHordeDamage(int playerIndex, double amount, double hp, Zombie source)
        {
            if (!HordeRewardTracking() || amount <= 0) return;
            Profile owner = playerIndex == 2 && splitScreenActive ? splitSecondProfile : ActiveProgressProfile();
            double debt; hordeHealingDebts.TryGetValue(owner, out debt);
            hordeHealingDebts[owner] = source == null ? Math.Min(debt, 100 - hp) : debt + amount;
            if (source != null) EnsureHordeEnemyRegistered(source);
            NativeWorldEvent item = new NativeWorldEvent { Type = source == null ? "horde_health" : "horde_damage",
                EnemyId = source == null ? "" : source.SourceEnemyId, Damage = Math.Min(100, amount),
                Hp = Math.Max(0, hp), HasHp = true, X = playerX, Y = playerY, Wave = wave };
            StampHordeReward(item);
            if (playerIndex == 2 && splitScreenActive && !splitScreenUpdatingSecondPlayer)
            {
                item.PlayerX = item.X = splitSecondPlayer.X; item.PlayerY = item.Y = splitSecondPlayer.Y;
                RouteSplitCombatEvent(item, true);
                return;
            }
            SendWorldEventAsync(item);
        }

        private void TrackHordeBotDefeat(Zombie enemy, DeathmatchBot bot)
        {
            if (!HordeRewardTracking() || enemy == null || enemy.RewardClaimed) return;
            EnsureHordeEnemyRegistered(enemy); enemy.RewardClaimed = true;
            SendWorldEventAsync(new NativeWorldEvent { Type = "horde_defeat", EnemyId = enemy.SourceEnemyId,
                Category = enemy.Category.Key, X = enemy.X, Y = enemy.Y,
                Name = bot.PersistentBotId, Message = bot.Username, NoWeaponMastery = true });
        }

        private static NativeServerResult SubmitHordeCommand(NativeServerClient client, HordeLedgerCommand command)
        {
            return command.Event != null ? client.SendRunEvent(command.Event)
                : client.SendShotBatch(command.RunId, command.Sequence, command.Shots);
        }

        private void QueueHordeCommand(HordeLedgerCommand command)
        {
            lock (hordePendingCommands) hordePendingCommands.Add(command);
            NativeServerClient worker = serverClient.CreateRunFinishWorkerClient();
            ManualResetEvent companionReady = null;
            if (command.Event != null && command.Event.Type == "wave_complete" && splitScreenActive && splitCombatClient != null)
            {
                companionReady = new ManualResetEvent(false);
                QueueSplitCombatWork(delegate { companionReady.Set(); });
            }
            QueueDeathmatchLedgerWork(delegate
            {
                // A shared wave cannot settle before the companion's killing events have arrived.
                if (companionReady != null && !companionReady.WaitOne(45000)) return;
                NativeServerResult result = null;
                for (int attempt = 0; attempt < 3; attempt++)
                {
                    lock (hordePendingCommands)
                        if (hordePendingCommands.Count > 0 && !ReferenceEquals(hordePendingCommands[0], command)) return;
                    result = SubmitHordeCommand(worker, command);
                    if (result.Ok || !IsTransientServerError(result.Error)) break;
                    Thread.Sleep(150 * (attempt + 1));
                }
                if (result != null && result.Ok)
                {
                    lock (hordePendingCommands) hordePendingCommands.Remove(command);
                }
                else RunOnUi(delegate { menuStatus = "XP sync pending: " + (result == null ? "Connection unavailable" : result.Error); });
            });
        }

        private List<HordeLedgerCommand> CapturePendingHordeCommands()
        {
            lock (hordePendingCommands) return new List<HordeLedgerCommand>(hordePendingCommands);
        }

        private static NativeServerResult SubmitHordeRunFinish(PendingRunFinish finish, NativeServerClient worker)
        {
            if (finish.HordeCommands != null)
                foreach (HordeLedgerCommand command in finish.HordeCommands)
                {
                    NativeServerResult receipt = SubmitHordeCommand(worker, command);
                    if (!receipt.Ok) return receipt;
                }
            return worker.FinishRun(finish.RunId, finish.Score, finish.Wave, finish.Kills,
                finish.DurationSeconds, finish.Message, finish.MapId, finish.GameMode, finish.Metadata);
        }
    }
}
