using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;

namespace DeadSignalNative
{
    internal sealed partial class GameForm
    {
        // Trusted-host co-op, not server authority. Full bounded checkpoints every 200ms;
        // migration resumes the latest relayed interval; simulation freezes after 1s
        // without an exchange. Hits have distance/damage
        // bounds, not historical raycasts or inventory validation. No assets cross the wire.
        private const int CoopEnemyLimit = 32;
        private const int CoopPickupLimit = 64;
        private const int CoopCommandLimit = 128;
        private const int CoopRemoteTargetBase = 10000;
        private readonly List<Dictionary<string, object>> coopPending = new List<Dictionary<string, object>>();
        private readonly Dictionary<string, int> coopAck = new Dictionary<string, int>();
        private readonly Dictionary<string, CoopMember> coopMembers = new Dictionary<string, CoopMember>();
        private readonly List<string> coopTargetIds = new List<string>();
        private readonly List<Dictionary<string, object>> coopKillProofs = new List<Dictionary<string, object>>();
        private readonly Dictionary<string, int> coopAppliedSpecialKills = new Dictionary<string, int>();
        private List<object> coopRatingFeedback;
        private int coopNextProof, coopKillAck, coopPresentedProof, coopAppliedHeadshots;
        private int coopSequence, coopSentSequence, coopRevision, coopNextEnemy, coopNextPickup;
        private int coopAppliedScore, coopAppliedPoints, coopAppliedKills, coopAppliedXp;
        private double coopAppliedDamage, coopAppliedHurt, coopAppliedArmor;
        private int coopAppliedRedDotSpend;
        private readonly int[] coopAppliedPickups = new int[32];
        private string coopHost = "", coopMatch = "", coopAttacker = "";
        private bool coopReady, coopFinished, coopApplyingState, coopRenderingSpectator;
        private DateTime coopNextCapture, coopNextStatus, coopLastExchange;
        private double coopWipeSeconds;

        private sealed class CoopMember
        {
            public string Id, Username = "";
            public double X, Y, Hp = 100, Armor, Damage, Hurt, ArmorHurt;
            public int Score, Points, Kills, Xp, DownWave, Headshots;
            public int RedDotSpend;
            public readonly HashSet<int> RedDots = new HashSet<int>();
            public readonly HashSet<string> OwnedWeaponIds = new HashSet<string>();
            public readonly Dictionary<string, int> SpecialKills = new Dictionary<string, int>();
            public readonly SplitScreenPlayerState Rating = new SplitScreenPlayerState();
            public double RatingAt;
            public double HealCreditHurt, LastHealRewardAt, HealEnergy = 100, HealEnergyAt;
            public readonly int[] Pickups = new int[32];
            public DateTime Seen = DateTime.UtcNow;
        }

        public bool NetworkCoopActive { get { return NetworkMatchActive && !deathmatchActive; } }
        private bool CoopHost { get { return NetworkCoopActive && string.Equals(profile.UserId, string.IsNullOrEmpty(coopHost) ? online.HostUserId : coopHost, StringComparison.Ordinal); } }
        private bool CoopSimulates { get { return !NetworkCoopActive || (CoopHost && coopReady && !coopFinished && (DateTime.UtcNow - coopLastExchange).TotalSeconds < 1); } }

        private void ResetCoopNetworkState()
        {
            coopPending.Clear(); coopAck.Clear(); coopMembers.Clear(); coopTargetIds.Clear();
            coopKillProofs.Clear(); coopAppliedSpecialKills.Clear(); coopRatingFeedback = null;
            coopNextProof = coopKillAck = coopPresentedProof = coopAppliedHeadshots = 0;
            coopSequence = coopSentSequence = coopRevision = coopNextEnemy = coopNextPickup = 0;
            coopAppliedScore = coopAppliedPoints = coopAppliedKills = coopAppliedXp = 0;
            coopAppliedDamage = coopAppliedHurt = coopAppliedArmor = coopWipeSeconds = 0;
            coopAppliedRedDotSpend = 0;
            Array.Clear(coopAppliedPickups, 0, coopAppliedPickups.Length);
            coopHost = coopMatch = coopAttacker = "";
            coopReady = coopFinished = coopApplyingState = coopRenderingSpectator = false;
            coopNextCapture = coopNextStatus = coopLastExchange = DateTime.MinValue;
        }

        private static Dictionary<string, object> CoopData(params object[] fields)
        {
            Dictionary<string, object> result = new Dictionary<string, object>();
            for (int i = 0; i + 1 < fields.Length; i += 2) result[(string)fields[i]] = fields[i + 1];
            return result;
        }

        private static double CoopNumber(Dictionary<string, object> data, string key, double fallback)
        {
            double value = NetNumber(data, key, fallback);
            return double.IsNaN(value) || double.IsInfinity(value) ? fallback : value;
        }

        private CoopMember CoopPlayer(string id)
        {
            if (string.IsNullOrEmpty(id)) return null;
            CoopMember member;
            if (!coopMembers.TryGetValue(id, out member))
            {
                if (coopMembers.Count >= 32) return null;
                member = new CoopMember { Id = id }; coopMembers.Add(id, member);
                member.Rating.LastCloseCallFeedbackTime = member.Rating.LastHordeClearFeedbackTime = -999;
            }
            return member;
        }

        private void CoopQueue(Dictionary<string, object> command)
        {
            if (!NetworkCoopActive || coopFinished || coopPending.Count >= CoopCommandLimit) return;
            command["id"] = ++coopSequence;
            coopPending.Add(command);
        }

        private string CoopEnemyId(Zombie enemy)
        {
            if (string.IsNullOrEmpty(enemy.SourceEnemyId) && CoopHost)
                enemy.SourceEnemyId = profile.UserId + ":e:" + (++coopNextEnemy).ToString(CultureInfo.InvariantCulture);
            return enemy.SourceEnemyId;
        }

        private string CoopPickupId(Pickup pickup)
        {
            if (string.IsNullOrEmpty(pickup.DropId) && CoopHost)
                pickup.DropId = profile.UserId + ":p:" + (++coopNextPickup).ToString(CultureInfo.InvariantCulture);
            return pickup.DropId;
        }

        private bool CoopHit(Zombie enemy, double damage, bool headshot, int weapon)
        {
            if (!NetworkCoopActive) return false;
            if (enemy == null || enemy.Hp <= 0 || BadNumber(damage) || damage <= 0 || coopFinished) return true;
            if (!CoopHost)
            {
                if (playerHp > 0 && !string.IsNullOrEmpty(enemy.SourceEnemyId))
                {
                    // Coalesce unsent area damage only; sent IDs remain immutable until ACK.
                    if (weapon == -2)
                        foreach (Dictionary<string, object> queued in coopPending)
                            if (NetInt(queued, "id", 0) > coopSentSequence && NetText(queued, "enemyId", "") == enemy.SourceEnemyId && NetInt(queued, "weaponIndex", 0) == -2)
                            { queued["damage"] = Math.Min(10000, CoopNumber(queued, "damage", 0) + damage); return true; }
                    CoopQueue(CoopData("type", "hit", "enemyId", enemy.SourceEnemyId, "damage", Math.Min(10000, damage),
                        "weaponIndex", weapon, "headshot", headshot, "x", playerX, "y", playerY));
                }
                return true;
            }
            if (!CoopSimulates) return true;
            if (headshot && !CoopProofRoom()) return true;
            string owner = string.IsNullOrEmpty(coopAttacker) ? profile.UserId : coopAttacker;
            CoopMember member = CoopPlayer(owner);
            if (member == null) return true;
            CoopEnemyId(enemy);
            double actual = Math.Min(enemy.Hp, Math.Min(10000, damage));
            enemy.Hp = Math.Max(0, enemy.Hp - actual);
            enemy.CoopLastHitUserId = owner;
            enemy.LastHitWeaponId = weapon >= 0 && weapon < weapons.Length ? weapons[weapon].Id : "";
            enemy.LastHitHeadshot = headshot; enemy.LastHitZone = headshot ? HitZone.Head : HitZone.Torso;
            enemy.LastHitDamage = actual; enemy.LastHitAngle = playerAngle;
            enemy.Hurt = 0.24; enemy.ReactionTimer = enemy.ReactionDuration = 0.22;
            enemy.HitSlowTimer = 0.2; enemy.HitSlowStrength = 0.4;
            member.Damage += actual;
            if (headshot)
            {
                member.Headshots++;
                int bonus = doublePointsTimer > 0 ? 50 : 25;
                CoopCredit(member, bonus, bonus, 0);
                coopKillProofs.Add(CoopData("kind", "headshot", "proofSeq", ++coopNextProof, "enemyId", CoopEnemyId(enemy),
                    "ownerUserId", owner, "ownerUsername", member.Username, "category", enemy.Category == null ? "" : enemy.Category.Key,
                    "wave", wave, "x", enemy.X, "y", enemy.Y, "headshot", true, "score", bonus, "points", bonus,
                    "xp", Math.Max(1, (int)Math.Round(bonus * content.XpPerScore)), "ratingBonus", 0));
            }
            ApplyCoopLocalLedger();
            PresentCoopKillProofs();
            return true;
        }

        private void CoopCredit(CoopMember member, int earnedScore, int earnedPoints, int earnedKills)
        {
            member.Score += earnedScore; member.Points += earnedPoints; member.Kills += earnedKills;
            member.Xp += Math.Max(1, (int)Math.Round(earnedScore * content.XpPerScore));
        }

        private void RequestCoopHealXp(double restored)
        {
            if (!NetworkCoopActive || !IsCastleMap() || restored <= 0 || restored > AmuletHealAmount + 0.01) return;
            if (!CoopHost) { CoopQueue(CoopData("type", "heal", "restoredHealth", restored)); return; }
            CoopMember member = CoopPlayer(profile.UserId);
            if (member != null) CreditCoopHeal(member, restored);
        }

        private void CreditCoopHeal(CoopMember member, double restored)
        {
            if (!IsCastleMap() || !CoopProofRoom() || member.Hp <= 0 || double.IsNaN(restored) || double.IsInfinity(restored)
                || restored <= 0 || restored > AmuletHealAmount + 0.01) return;
            double debt = Math.Max(0, member.Hurt - member.HealCreditHurt);
            double elapsed = Math.Max(0, combatTime - member.LastHealRewardAt);
            double maxEnergy = AmuletEnergyBaseMax + member.Pickups[(int)PickupKind.AmuletShard] * AmuletShardEnergyBonus;
            member.HealEnergy = Math.Min(maxEnergy, member.HealEnergy + Math.Max(0, combatTime - member.HealEnergyAt) * AmuletEnergyRegenRate);
            member.HealEnergyAt = combatTime;
            double energyCost = restored * AmuletEnergyDrainRate * AmuletHealDuration / AmuletHealAmount;
            if (restored > debt + 0.01 || restored > elapsed * AmuletHealAmount / AmuletHealDuration + 1 || energyCost > member.HealEnergy + 0.01) return;
            member.HealEnergy -= energyCost; member.HealCreditHurt += restored; member.LastHealRewardAt = combatTime;
            int xp = Math.Max(1, (int)Math.Round(restored * AmuletHealScoreValuePerHp * content.XpPerScore));
            member.Xp += xp;
            coopKillProofs.Add(CoopData("kind", "heal", "proofSeq", ++coopNextProof,
                "enemyId", "heal:" + Guid.NewGuid().ToString("N"), "ownerUserId", member.Id, "ownerUsername", member.Username,
                "category", "amulet", "wave", wave, "x", member.X, "y", member.Y,
                "score", 0, "points", 0, "xp", xp, "restoredHealth", restored, "hurt", member.Hurt,
                "healCreditHurt", member.HealCreditHurt, "combatTimeMs", (long)Math.Round(combatTime * 1000)));
            ApplyCoopLocalLedger(); PresentCoopKillProofs();
        }

        private bool FinalizeCoopEnemy(int index, Zombie enemy)
        {
            if (!NetworkCoopActive) return false;
            if (!CoopSimulates) return true;
            if (!CoopProofRoom()) return true;
            CoopMember member = CoopPlayer(FirstNonEmpty(enemy.CoopLastHitUserId, profile.UserId));
            if (member == null) return true;
            int mult = doublePointsTimer > 0 ? 2 : 1;
            int bonus = enemy.LastHitHeadshot ? 50 * mult : 0;
            int reward = Math.Max(50, enemy.Reward) * mult;
            int nearby = 0;
            foreach (Zombie other in zombies) if (DistanceSquared(member.X, member.Y, other.X, other.Y) <= 3.2 * 3.2) nearby++;
            if (persistentCorpses) corpses.Add(CreateStyledCorpse(enemy, CorpseFrameForZombie(enemy), enemy.LastHitHeadshot));
            zombies.RemoveAt(index);
            object[] feedback;
            KillRatingReward rating = CoopRateKill(member, enemy, nearby, reward, out feedback);
            int earned = reward + bonus + rating.Bonus, earnedPoints = Math.Max(30, enemy.PointReward) * mult + bonus + rating.Bonus;
            CoopCredit(member, earned, earnedPoints, 1);
            // Reuse the original special-enemy classifier without crediting the host's run.
            Dictionary<string, int> savedSpecial = new Dictionary<string, int>(runSpecialEnemiesKilled);
            runSpecialEnemiesKilled.Clear();
            try
            {
                TrackSpecialEnemyKill(enemy);
                foreach (KeyValuePair<string, int> pair in runSpecialEnemiesKilled)
                { int count; member.SpecialKills.TryGetValue(pair.Key, out count); member.SpecialKills[pair.Key] = count + pair.Value; }
            }
            finally
            {
                runSpecialEnemiesKilled.Clear();
                foreach (KeyValuePair<string, int> pair in savedSpecial) runSpecialEnemiesKilled[pair.Key] = pair.Value;
            }
            Dictionary<string, object> proof = CoopData("kind", "kill", "proofSeq", ++coopNextProof, "enemyId", CoopEnemyId(enemy),
                "ownerUserId", member.Id, "ownerUsername", member.Username, "category", enemy.Category == null ? "" : enemy.Category.Key,
                "wave", wave, "x", enemy.X, "y", enemy.Y, "headshot", enemy.LastHitHeadshot, "score", earned, "points", earnedPoints,
                "xp", Math.Max(1, (int)Math.Round(earned * content.XpPerScore)), "ratingBonus", rating.Bonus,
                "baseReward", reward, "headshotBonus", bonus, "feedback", feedback, "rating", CaptureCoopRating(member));
            coopKillProofs.Add(proof);
            if (!string.IsNullOrEmpty(enemy.LastHitWeaponId)) proof["weaponId"] = enemy.LastHitWeaponId;
            if (pickups.Count < CoopPickupLimit) TryDropPickup(enemy.X, enemy.Y);
            ApplyCoopLocalLedger();
            PresentCoopKillProofs();
            return true;
        }

        private bool CoopProofRoom()
        {
            while (coopKillProofs.Count > 32 && NetInt(coopKillProofs[0], "proofSeq", 0) <= coopKillAck) coopKillProofs.RemoveAt(0);
            return coopKillProofs.Count < 128;
        }

        private bool CaptureCoopKillFeedback(string text, Color color, double x, double y, double seconds)
        {
            if (coopRatingFeedback == null) return false;
            if (coopRatingFeedback.Count < 8) coopRatingFeedback.Add(CoopData("text", text, "color", color.ToArgb(), "seconds", seconds));
            return true;
        }

        private KillRatingReward CoopRateKill(CoopMember member, Zombie enemy, int nearby, int reward, out object[] feedback)
        {
            SplitScreenPlayerState saved = new SplitScreenPlayerState();
            SaveActivePlayerTo(saved);
            // Only the established rating routine is run in this context; no profile/XP
            // or enemy ownership is temporarily switched to another user's identity.
            SplitScreenPlayerState r = member.Rating;
            double elapsed = Math.Max(0, combatTime - member.RatingAt);
            r.PerfectModeTimer = Math.Max(0, r.PerfectModeTimer - elapsed);
            if (r.PerfectModeTimer <= 0 && combatTime > r.RecentKillWindowUntil) r.PerfectMeter = Math.Max(0, r.PerfectMeter - elapsed * 4);
            playerX = member.X; playerY = member.Y; playerHp = member.Hp;
            recentKillCount = r.RecentKillCount; recentKillWindowUntil = r.RecentKillWindowUntil;
            headshotChainCount = r.HeadshotChainCount; headshotChainUntil = r.HeadshotChainUntil;
            lastCloseCallFeedbackTime = r.LastCloseCallFeedbackTime; lastHordeClearFeedbackTime = r.LastHordeClearFeedbackTime;
            perfectMeter = r.PerfectMeter; perfectModeTimer = r.PerfectModeTimer;
            coopRatingFeedback = new List<object>();
            try
            {
                KillRatingReward result = RegisterKillFeedback(enemy, enemy.LastHitHeadshot, nearby, reward);
                SaveActivePlayerTo(r); member.RatingAt = combatTime;
                feedback = coopRatingFeedback.ToArray();
                return result;
            }
            finally { coopRatingFeedback = null; ApplyPlayerState(saved); }
        }

        private Dictionary<string, object> CaptureCoopRating(CoopMember member)
        {
            SplitScreenPlayerState r = member.Rating;
            return CoopData("chain", r.RecentKillCount, "chainLeft", Math.Max(0, r.RecentKillWindowUntil - combatTime),
                "heads", r.HeadshotChainCount, "headsLeft", Math.Max(0, r.HeadshotChainUntil - combatTime),
                "closeAge", Math.Min(999, Math.Max(0, combatTime - r.LastCloseCallFeedbackTime)),
                "clearAge", Math.Min(999, Math.Max(0, combatTime - r.LastHordeClearFeedbackTime)),
                "meter", r.PerfectMeter, "perfect", Math.Max(0, r.PerfectModeTimer - Math.Max(0, combatTime - member.RatingAt)));
        }

        private void ApplyCoopRating(CoopMember member, Dictionary<string, object> data)
        {
            if (data == null) return;
            SplitScreenPlayerState r = member.Rating;
            r.RecentKillCount = NetInt(data, "chain", 0); r.RecentKillWindowUntil = combatTime + CoopNumber(data, "chainLeft", 0);
            r.HeadshotChainCount = NetInt(data, "heads", 0); r.HeadshotChainUntil = combatTime + CoopNumber(data, "headsLeft", 0);
            r.LastCloseCallFeedbackTime = combatTime - CoopNumber(data, "closeAge", 999);
            r.LastHordeClearFeedbackTime = combatTime - CoopNumber(data, "clearAge", 999);
            r.PerfectMeter = CoopNumber(data, "meter", 0); r.PerfectModeTimer = CoopNumber(data, "perfect", 0); member.RatingAt = combatTime;
        }

        private void PresentCoopKillProofs()
        {
            foreach (Dictionary<string, object> proof in coopKillProofs)
            {
                int seq = NetInt(proof, "proofSeq", 0);
                if (seq <= coopPresentedProof) continue;
                coopPresentedProof = seq;
                if (NetText(proof, "ownerUserId", "") != profile.UserId) continue;
                string kind = NetText(proof, "kind", "kill");
                if (kind == "wave") continue;
                if (kind == "heal")
                {
                    AddFloater(playerX, playerY, "+" + NetInt(proof, "xp", 0).ToString(CultureInfo.InvariantCulture) + " XP", Color.FromArgb(126, 247, 194));
                    continue;
                }
                bool headshot = NetBool(proof, "headshot");
                double x = CoopNumber(proof, "x", playerX), y = CoopNumber(proof, "y", playerY);
                int headBonus = NetInt(proof, "headshotBonus", 0);
                if (kind == "headshot")
                {
                    headshotMarkerTimer = Math.Max(headshotMarkerTimer, 0.36);
                    headshotBonusPopupValue = NetInt(proof, "score", 0); headshotBonusPopupTimer = Math.Max(headshotBonusPopupTimer, 0.72);
                    AddFloater(x, y, "HEADSHOT +" + headshotBonusPopupValue.ToString(CultureInfo.InvariantCulture), Color.FromArgb(247, 211, 106));
                    continue;
                }
                audio.Play("kill");
                ZombieCategoryDef category = null;
                foreach (ZombieCategoryDef candidate in content.Zombies) if (candidate.Key == NetText(proof, "category", "")) { category = candidate; break; }
                if (IsColditzInfectedCategory(category)) audio.Play("zombie");
                else PlayGuardVoice("death", 5, 1.8, 35, headshot ? 0.72 : 0.46);
                killMarkerTimer = headshot ? 0.55 : 0.35;
                if (headshot)
                {
                    headshotMarkerTimer = Math.Max(headshotMarkerTimer, 0.54); headshotKillMarkerTimer = Math.Max(headshotKillMarkerTimer, 0.62);
                    headshotBonusPopupValue = headBonus; headshotBonusPopupTimer = Math.Max(headshotBonusPopupTimer, 1.35);
                    AddFloater(x, y, "HEADSHOT KILL +" + headBonus.ToString(CultureInfo.InvariantCulture), Color.FromArgb(255, 238, 116));
                }
                foreach (Dictionary<string, object> item in CoopRows(proof, "feedback"))
                    ShowKillFeedback(NetText(item, "text", ""), Color.FromArgb(NetInt(item, "color", Color.White.ToArgb())), x, y, CoopNumber(item, "seconds", 1));
                Dictionary<string, object> r = NetObject(proof, "rating");
                if (r != null)
                {
                    perfectMeter = CoopNumber(r, "meter", perfectMeter); perfectModeTimer = CoopNumber(r, "perfect", perfectModeTimer);
                    recentKillCount = NetInt(r, "chain", recentKillCount); recentKillWindowUntil = combatTime + CoopNumber(r, "chainLeft", 0);
                    headshotChainCount = NetInt(r, "heads", headshotChainCount); headshotChainUntil = combatTime + CoopNumber(r, "headsLeft", 0);
                }
                AddFloater(x, y, "+" + NetInt(proof, "baseReward", 0).ToString(CultureInfo.InvariantCulture), headshot ? Color.FromArgb(255, 245, 168) : Color.FromArgb(247, 211, 106));
            }
        }

        private bool CoopWaveCleared()
        {
            if (!NetworkCoopActive) return false;
            if (!CoopSimulates || pendingWave > 0) return true;
            CoopProofRoom();
            if (coopKillProofs.Count + coopMembers.Count >= 128) return true;
            lastClearedWave = wave; waveClearRewardPoints = WaveClearRewardForWave(wave);
            CoopPlayer(profile.UserId);
            foreach (CoopMember member in coopMembers.Values)
                if ((DateTime.UtcNow - member.Seen).TotalSeconds <= 8)
                {
                    CoopCredit(member, waveClearRewardPoints, waveClearRewardPoints, 0);
                    coopKillProofs.Add(CoopData("kind", "wave", "proofSeq", ++coopNextProof,
                        "enemyId", "wave:" + wave.ToString(CultureInfo.InvariantCulture) + ":" + member.Id,
                        "ownerUserId", member.Id, "ownerUsername", member.Username, "category", "wave",
                        "wave", wave, "x", member.X, "y", member.Y, "headshot", false,
                        "score", waveClearRewardPoints, "points", waveClearRewardPoints,
                        "xp", Math.Max(1, (int)Math.Round(waveClearRewardPoints * content.XpPerScore)), "ratingBonus", 0));
                }
            pendingWave = wave + 1; nextWaveCountdownTimer = InterWaveCountdownSeconds();
            waveClearBannerDuration = waveClearBannerTimer = 2.55;
            ApplyCoopLocalLedger();
            return true;
        }

        private void CoopWaveStarting(int nextWave)
        {
            if (!NetworkCoopActive || nextWave <= wave || nextWave <= 1) return;
            if (playerHp <= 0)
            {
                double x = content.PlayerStartX, y = content.PlayerStartY;
                foreach (CoopMember member in coopMembers.Values)
                    if (member.Id != profile.UserId && member.Hp > 0) { x = member.X; y = member.Y; break; }
                PointF spawn = NearbyRevivePoint(x, y, 3);
                RevivePrimaryPlayerAt(spawn.X, spawn.Y);
            }
            if (CoopHost && !coopApplyingState)
                foreach (CoopMember member in coopMembers.Values)
                    if (member.Hp <= 0) { member.Hp = 70; member.DownWave = 0; }
        }

        private bool CoopHasLivingRemote()
        {
            if (!NetworkCoopActive) return false;
            foreach (CoopMember member in coopMembers.Values)
                if (member.Id != profile.UserId && member.Hp > 0 && (DateTime.UtcNow - member.Seen).TotalSeconds <= 8) return true;
            return false;
        }

        private void UpdateCoopLife(double dt)
        {
            if (!NetworkCoopActive || !CoopHost || !coopReady || coopFinished) return;
            CoopMember self = CoopPlayer(profile.UserId);
            if (self != null) { self.Hp = playerHp; self.Armor = armor; self.X = playerX; self.Y = playerY; self.Seen = DateTime.UtcNow; }
            bool alive = playerHp > 0 || SplitSecondPlayerAlive() || AnyLivingHordeBot() || CoopHasLivingRemote();
            // Do not declare a wipe from a disconnected transport or a just-arriving HP update.
            coopWipeSeconds = alive || (DateTime.UtcNow - coopLastExchange).TotalSeconds > 3 ? 0 : coopWipeSeconds + dt;
            if (coopWipeSeconds >= 1.0) coopFinished = true;
        }

        private TargetPoint CoopTarget(Zombie enemy, TargetPoint fallback, double bestDistanceSquared)
        {
            if (!CoopHost) return fallback;
            TargetPoint result = fallback;
            foreach (CoopMember member in coopMembers.Values)
            {
                if (member.Id == profile.UserId || member.Hp <= 0 || (DateTime.UtcNow - member.Seen).TotalSeconds > 8) continue;
                double distance = DistanceSquared(enemy.X, enemy.Y, member.X, member.Y);
                if (distance >= bestDistanceSquared) continue;
                bestDistanceSquared = distance;
                int index = coopTargetIds.IndexOf(member.Id);
                if (index < 0) { index = coopTargetIds.Count; coopTargetIds.Add(member.Id); }
                result = new TargetPoint(member.X, member.Y, false, CoopRemoteTargetBase + index);
            }
            return result;
        }

        private bool CoopDamageTarget(int target, double damage, double armorScale)
        {
            if (!NetworkCoopActive || target < CoopRemoteTargetBase) return false;
            int index = target - CoopRemoteTargetBase;
            if (!CoopSimulates || index >= coopTargetIds.Count) return true;
            CoopMember member = CoopPlayer(coopTargetIds[index]);
            if (member == null || member.Hp <= 0) return true;
            double absorbed = Math.Min(member.Armor, Math.Max(0, damage * armorScale));
            double hurt = Math.Min(member.Hp, Math.Max(0, damage - absorbed));
            member.Armor -= absorbed; member.Hp -= hurt;
            member.Hurt += hurt; member.ArmorHurt += absorbed;
            if (member.Hp <= 0) member.DownWave = wave;
            return true;
        }

        private void ApplyCoopLocalLedger()
        {
            CoopMember self;
            if (!coopMembers.TryGetValue(profile.UserId, out self)) return;
            score += Math.Max(0, self.Score - coopAppliedScore); points += Math.Max(0, self.Points - coopAppliedPoints);
            int newKills = Math.Max(0, self.Kills - coopAppliedKills);
            kills += newKills; profile.CareerKills += newKills;
            runHeadshots += Math.Max(0, self.Headshots - coopAppliedHeadshots); coopAppliedHeadshots = self.Headshots;
            foreach (KeyValuePair<string, int> pair in self.SpecialKills)
            {
                int applied, current;
                coopAppliedSpecialKills.TryGetValue(pair.Key, out applied); runSpecialEnemiesKilled.TryGetValue(pair.Key, out current);
                runSpecialEnemiesKilled[pair.Key] = current + Math.Max(0, pair.Value - applied); coopAppliedSpecialKills[pair.Key] = pair.Value;
            }
            AwardExperience(Math.Max(0, self.Xp - coopAppliedXp));
            RecordRunDamageDealt(Math.Max(0, self.Damage - coopAppliedDamage));
            double hurt = Math.Max(0, self.Hurt - coopAppliedHurt);
            playerHp = Math.Max(0, playerHp - hurt); armor = Math.Max(0, armor - Math.Max(0, self.ArmorHurt - coopAppliedArmor));
            RecordRunDamageTaken(hurt);
            coopAppliedScore = self.Score; coopAppliedPoints = self.Points; coopAppliedKills = self.Kills; coopAppliedXp = self.Xp;
            coopAppliedDamage = self.Damage; coopAppliedHurt = self.Hurt; coopAppliedArmor = self.ArmorHurt;
            points = Math.Max(0, points - Math.Max(0, self.RedDotSpend - coopAppliedRedDotSpend));
            coopAppliedRedDotSpend = self.RedDotSpend;
            foreach (int sight in self.RedDots) if (sight >= 0 && sight < weapons.Length) weapons[sight].RedDotEquipped = true;
            if (hurt > 0 && playerHp <= 0) HandlePlayerDown(1);
            for (int i = 0; i < self.Pickups.Length; i++)
            {
                int count = Math.Min(64, Math.Max(0, self.Pickups[i] - coopAppliedPickups[i]));
                coopAppliedPickups[i] = self.Pickups[i];
                for (int j = 0; j < count; j++)
                    if (playerHp > 0 && Enum.IsDefined(typeof(PickupKind), i) && (PickupKind)i != PickupKind.Nuke)
                        CollectPickup(new Pickup(playerX, playerY, (PickupKind)i));
            }
        }

        private object[] CaptureCoopCommands()
        {
            if (!NetworkCoopActive) return new object[0];
            if (!CoopHost && DateTime.UtcNow >= coopNextStatus && coopPending.Count < CoopCommandLimit)
            {
                coopNextStatus = DateTime.UtcNow.AddSeconds(0.2);
                CoopQueue(CoopData("type", "status", "hp", playerHp, "armor", armor, "x", playerX, "y", playerY,
                    "hurtAck", coopAppliedHurt, "armorAck", coopAppliedArmor, "wave", wave, "ownedWeaponIds", OwnedCombatWeaponIds()));
            }
            int count = Math.Min(32, coopPending.Count);
            object[] result = new object[count];
            for (int i = 0; i < count; i++)
            {
                result[i] = new Dictionary<string, object>(coopPending[i]);
                coopSentSequence = Math.Max(coopSentSequence, NetInt(coopPending[i], "id", 0));
            }
            return result;
        }

        private Dictionary<string, object> CaptureCoopState()
        {
            if (!CoopHost || !coopReady || DateTime.UtcNow < coopNextCapture) return null;
            coopNextCapture = DateTime.UtcNow.AddSeconds(0.2);
            List<object> enemies = new List<object>();
            for (int i = 0; i < zombies.Count && i < CoopEnemyLimit; i++)
            {
                Zombie z = zombies[i];
                enemies.Add(CoopData("id", CoopEnemyId(z), "category", z.Category == null ? "" : z.Category.Key,
                    "x", Math.Round(z.X, 3), "y", Math.Round(z.Y, 3), "hp", z.Hp, "maxHp", z.MaxHp,
                    "speed", z.Speed, "damage", z.Damage, "angle", Math.Round(z.Facing, 3), "phase", Math.Round(z.Phase, 2),
                    "attack", z.AttackTimer, "pose", z.AttackPose, "rise", z.SpawnRise, "moving", z.Moving,
                    "owner", z.CoopLastHitUserId, "headshot", z.LastHitHeadshot, "fall", z.DeathFallTimer,
                    "fallStarted", z.DeathFallStarted, "fallDuration", z.DeathFallDuration, "fallStyle", (int)z.DeathStyle,
                    "deathX", z.DeathStartX, "deathY", z.DeathStartY, "fallStartAngle", z.DeathFallStartAngle,
                    "fallAngle", z.DeathFallAngle, "fallMoveAngle", z.DeathFallMoveAngle, "fallVelocity", z.DeathFallVelocity,
                    "stagger", z.DeathStaggerStarted, "dying", z.DyingTimer, "hurt", z.Hurt,
                    "reaction", z.ReactionTimer, "reactionDuration", z.ReactionDuration, "reactionKind", z.ReactionKind));
            }
            List<object> members = new List<object>();
            CoopMember localMember = CoopPlayer(profile.UserId);
            if (localMember != null) { localMember.OwnedWeaponIds.Clear(); foreach (string id in OwnedCombatWeaponIds()) localMember.OwnedWeaponIds.Add(id); }
            foreach (CoopMember member in coopMembers.Values)
                members.Add(CoopData("id", member.Id, "username", member.Username, "x", member.X, "y", member.Y, "hp", member.Hp, "armor", member.Armor,
                    "score", member.Score, "points", member.Points, "kills", member.Kills, "xp", member.Xp, "damage", member.Damage,
                    "redDotSpend", member.RedDotSpend, "redDots", new List<int>(member.RedDots).ToArray(),
                    "ownedWeaponIds", new List<string>(member.OwnedWeaponIds).ToArray(),
                    "hurt", member.Hurt, "armorHurt", member.ArmorHurt, "downWave", member.DownWave, "pickups", (int[])member.Pickups.Clone(),
                    "healCreditHurt", member.HealCreditHurt, "lastHealRewardAt", member.LastHealRewardAt,
                    "healEnergy", member.HealEnergy, "healEnergyAt", member.HealEnergyAt,
                    "headshots", member.Headshots, "specialKills", new Dictionary<string, int>(member.SpecialKills), "rating", CaptureCoopRating(member)));
            Dictionary<string, object> ack = new Dictionary<string, object>();
            foreach (KeyValuePair<string, int> pair in coopAck) ack[pair.Key] = pair.Value;
            return CoopData("revision", ++coopRevision, "matchId", online.StartNonce, "hostUserId", profile.UserId, "mapId", content.MapId,
                "wave", wave, "spawnLeft", spawnLeft, "spawnTimer", spawnTimer, "pendingWave", pendingWave,
                "countdown", nextWaveCountdownTimer, "clearedWave", lastClearedWave, "finished", coopFinished,
                "nextEnemy", coopNextEnemy, "nextPickup", coopNextPickup, "enemies", enemies.ToArray(), "members", members.ToArray(),
                "commandAck", ack, "nextProof", coopNextProof, "killProofs", coopKillProofs.ToArray(), "world", CaptureCoopWorld());
        }

        private void ApplyCoopExchange(Dictionary<string, object> response)
        {
            if (!NetworkCoopActive || response == null) return;
            Dictionary<string, object> match = NetObject(response, "match");
            if (match == null || NetText(match, "id", "") != online.StartNonce) return;
            string host = NetText(match, "hostUserId", online.HostUserId);
            bool changedHost = coopHost != host;
            coopHost = host; coopMatch = online.StartNonce; coopLastExchange = DateTime.UtcNow;
            coopKillAck = Math.Max(coopKillAck, NetInt(response, "coopKillAck", 0));
            foreach (Dictionary<string, object> result in CoopRows(response, "coopCommandResults"))
            {
                if (NetBool(result, "accepted")) continue;
                int rejected = NetInt(result, "id", 0);
                coopPending.RemoveAll(delegate(Dictionary<string, object> c) { return NetInt(c, "id", 0) == rejected; });
            }
            Dictionary<string, object> state = NetObject(response, "coopState");
            if (state != null && NetText(state, "matchId", "") == coopMatch && NetText(state, "mapId", "") == content.MapId)
            {
                int revision = NetInt(state, "revision", 0);
                if (revision > coopRevision || changedHost || !coopReady)
                    ApplyCoopCheckpoint(state);
                Dictionary<string, object> ack = NetObject(state, "commandAck");
                int accepted = ack == null ? 0 : NetInt(ack, profile.UserId, 0);
                coopSequence = Math.Max(coopSequence, accepted);
                coopPending.RemoveAll(delegate(Dictionary<string, object> c) { return NetInt(c, "id", 0) <= accepted; });
                if (NetBool(state, "finished") && revision >= coopRevision && coopKillAck >= NetInt(state, "nextProof", 0))
                {
                    coopFinished = true;
                    EndRun();
                    return;
                }
            }
            if (CoopHost)
            {
                foreach (Dictionary<string, object> player in NetObjects(match.ContainsKey("players") ? match["players"] : null))
                {
                    string id = NetText(player, "userId", "");
                    bool existed = coopMembers.ContainsKey(id);
                    CoopMember member = CoopPlayer(id);
                    if (member == null) continue;
                    member.Username = NetText(player, "username", member.Username);
                    member.Seen = DateTime.UtcNow;
                    member.X = CoopNumber(player, "x", member.X); member.Y = CoopNumber(player, "y", member.Y);
                    if (!existed) { member.Hp = CoopNumber(player, "hp", 100); member.Armor = CoopNumber(player, "armor", 0); }
                }
                coopReady = true;
                List<Dictionary<string, object>> commands = new List<Dictionary<string, object>>(NetObjects(response.ContainsKey("coopCommands") ? response["coopCommands"] : null));
                commands.Sort(delegate(Dictionary<string, object> a, Dictionary<string, object> b) { return NetInt(a, "id", 0).CompareTo(NetInt(b, "id", 0)); });
                int processed = 0;
                foreach (Dictionary<string, object> command in commands)
                {
                    if (++processed > 128) break;
                    ApplyCoopCommand(command);
                }
                ApplyCoopLocalLedger();
            }
            PresentCoopKillProofs();
            ApplyCoopRemoteHud();
        }

        private void ApplyCoopRemoteHud()
        {
            foreach (CoopMember member in coopMembers.Values)
            {
                RemotePlayer remote;
                if (!online.RemotePlayers.TryGetValue(member.Id, out remote)) continue;
                remote.Hp = member.Hp; remote.Armor = member.Armor;
                remote.Score = member.Score; remote.Kills = member.Kills;
            }
        }

        private void ApplyCoopCommand(Dictionary<string, object> command)
        {
            string id = NetText(command, "userId", "");
            int seq = NetInt(command, "id", 0), previous;
            coopAck.TryGetValue(id, out previous);
            if (string.IsNullOrEmpty(id) || seq <= previous || coopFinished) return;
            CoopMember member;
            if (!coopMembers.TryGetValue(id, out member)) return;
            // Server buffers per-user ordered IDs. ACK rejected intents as well as accepted ones.
            coopAck[id] = seq;
            string type = NetText(command, "type", "");
            if (type == "status")
            {
                int statusWave = NetInt(command, "wave", 0);
                if (statusWave != wave) return;
                double hurtDebt = Math.Max(0, member.Hurt - CoopNumber(command, "hurtAck", 0));
                double armorDebt = Math.Max(0, member.ArmorHurt - CoopNumber(command, "armorAck", 0));
                member.Hp = member.DownWave == wave ? 0 : Clamp(CoopNumber(command, "hp", 0) - hurtDebt, 0, 100);
                member.Armor = Clamp(CoopNumber(command, "armor", 0) - armorDebt, 0, 100);
                ReadCoopOwnedWeapons(member, command);
                member.Seen = DateTime.UtcNow;
                return;
            }
            if (member.Hp <= 0 || (DateTime.UtcNow - member.Seen).TotalSeconds > 8) return;
            coopAttacker = id;
            try
            {
                if (type == "hit")
                {
                    string enemyId = NetText(command, "enemyId", "");
                    int weapon = NetInt(command, "weaponIndex", -1);
                    double damage = Clamp(CoopNumber(command, "damage", 0), 0, 10000);
                    double x = CoopNumber(command, "x", member.X), y = CoopNumber(command, "y", member.Y);
                    if (weapon < -2 || weapon >= weapons.Length || Distance(x, y, member.X, member.Y) > 4) return;
                    foreach (Zombie enemy in zombies)
                        if (enemy.SourceEnemyId == enemyId && enemy.Hp > 0 && Distance(x, y, enemy.X, enemy.Y) <= (weapon == -1 ? MeleeRange + enemy.Radius + 0.35 : 48)
                            && (weapon != -1 || HasShotLineOfSight(x, y, enemy.X, enemy.Y, enemy.Radius + 0.12)))
                        { CoopHit(enemy, damage, NetBool(command, "headshot"), weapon); break; }
                }
                else if (type == "heal") CreditCoopHeal(member, CoopNumber(command, "restoredHealth", 0));
                else ApplyCoopWorldCommand(command, member);
            }
            finally { coopAttacker = ""; }
        }

        private void ApplyCoopCheckpoint(Dictionary<string, object> state)
        {
            coopRevision = NetInt(state, "revision", coopRevision); coopReady = true;
            coopNextEnemy = NetInt(state, "nextEnemy", 0); coopNextPickup = NetInt(state, "nextPickup", 0);
            coopNextProof = Math.Max(coopKillAck, NetInt(state, "nextProof", 0));
            coopKillProofs.Clear();
            foreach (Dictionary<string, object> proof in CoopRows(state, "killProofs"))
            { if (coopKillProofs.Count >= 128) break; coopKillProofs.Add(new Dictionary<string, object>(proof)); }
            coopAck.Clear();
            Dictionary<string, object> ack = NetObject(state, "commandAck");
            if (ack != null) foreach (string id in ack.Keys) { if (coopAck.Count >= 32) break; coopAck[id] = NetInt(ack, id, 0); }
            foreach (Dictionary<string, object> data in NetObjects(state.ContainsKey("members") ? state["members"] : null))
            {
                CoopMember member = CoopPlayer(NetText(data, "id", ""));
                if (member == null) continue;
                member.Username = NetText(data, "username", member.Username); member.Headshots = NetInt(data, "headshots", 0);
                member.SpecialKills.Clear();
                Dictionary<string, object> special = NetObject(data, "specialKills");
                if (special != null) foreach (string key in special.Keys) { if (member.SpecialKills.Count >= 64) break; member.SpecialKills[key] = NetInt(special, key, 0); }
                ApplyCoopRating(member, NetObject(data, "rating"));
                member.X = CoopNumber(data, "x", 0); member.Y = CoopNumber(data, "y", 0);
                member.Hp = CoopNumber(data, "hp", 0); member.Armor = CoopNumber(data, "armor", 0);
                member.Score = NetInt(data, "score", 0); member.Points = NetInt(data, "points", 0);
                member.RedDotSpend = NetInt(data, "redDotSpend", 0);
                ReadCoopOwnedWeapons(member, data);
                member.RedDots.Clear();
                object redDotRows;
                if (data.TryGetValue("redDots", out redDotRows) && redDotRows is System.Collections.IEnumerable)
                    foreach (object raw in (System.Collections.IEnumerable)redDotRows) { int sight; if (int.TryParse(Convert.ToString(raw, CultureInfo.InvariantCulture), out sight) && sight >= 0 && sight < weapons.Length) member.RedDots.Add(sight); }
                member.Kills = NetInt(data, "kills", 0); member.Xp = NetInt(data, "xp", 0);
                member.Damage = CoopNumber(data, "damage", 0); member.Hurt = CoopNumber(data, "hurt", 0); member.ArmorHurt = CoopNumber(data, "armorHurt", 0);
                member.HealCreditHurt = CoopNumber(data, "healCreditHurt", 0); member.LastHealRewardAt = CoopNumber(data, "lastHealRewardAt", 0);
                member.HealEnergy = CoopNumber(data, "healEnergy", 100); member.HealEnergyAt = CoopNumber(data, "healEnergyAt", 0);
                member.DownWave = NetInt(data, "downWave", 0); member.Seen = DateTime.UtcNow;
                object value;
                System.Collections.IEnumerable counts = data.TryGetValue("pickups", out value) ? value as System.Collections.IEnumerable : null;
                int i = 0;
                if (counts != null) foreach (object count in counts) { if (i >= 32) break; member.Pickups[i++] = Convert.ToInt32(count, CultureInfo.InvariantCulture); }
            }
            ApplyCoopLocalLedger();
            int newWave = Math.Max(1, NetInt(state, "wave", 1));
            coopApplyingState = true;
            try { if (newWave > wave) BeginWave(newWave); }
            finally { coopApplyingState = false; }
            wave = newWave; online.CurrentWave = wave;
            spawnLeft = Math.Max(0, NetInt(state, "spawnLeft", 0)); spawnTimer = CoopNumber(state, "spawnTimer", 0.2);
            pendingWave = NetInt(state, "pendingWave", 0); nextWaveCountdownTimer = CoopNumber(state, "countdown", 0);
            int cleared = NetInt(state, "clearedWave", 0);
            if (cleared > lastClearedWave) { lastClearedWave = cleared; waveClearBannerDuration = waveClearBannerTimer = 2.55; }
            Dictionary<string, Zombie> old = new Dictionary<string, Zombie>();
            foreach (Zombie enemy in zombies) if (!string.IsNullOrEmpty(enemy.SourceEnemyId)) old[enemy.SourceEnemyId] = enemy;
            zombies.Clear();
            foreach (Dictionary<string, object> data in NetObjects(state.ContainsKey("enemies") ? state["enemies"] : null))
            {
                if (zombies.Count >= CoopEnemyLimit) break;
                string id = NetText(data, "id", ""), key = NetText(data, "category", "");
                if (string.IsNullOrEmpty(id)) continue;
                Zombie z;
                if (!old.TryGetValue(id, out z))
                {
                    ZombieCategoryDef category = null;
                    foreach (ZombieCategoryDef candidate in content.Zombies) if (candidate.Key == key) { category = candidate; break; }
                    if (category == null) continue;
                    z = new Zombie { SourceEnemyId = id, Category = category, Radius = category.Radius, Size = category.Size,
                        Type = category.Frame, Reward = category.Reward, PointReward = category.Points };
                }
                old.Remove(id);
                z.X = CoopNumber(data, "x", z.X); z.Y = CoopNumber(data, "y", z.Y);
                z.Hp = CoopNumber(data, "hp", 0); z.MaxHp = CoopNumber(data, "maxHp", 100);
                z.Speed = CoopNumber(data, "speed", 1); z.Damage = CoopNumber(data, "damage", 8);
                z.Facing = CoopNumber(data, "angle", 0); z.Phase = CoopNumber(data, "phase", 0);
                z.AttackTimer = CoopNumber(data, "attack", 0); z.AttackPose = CoopNumber(data, "pose", 0);
                z.SpawnRise = CoopNumber(data, "rise", 0); z.Moving = CoopNumber(data, "moving", 0);
                z.CoopLastHitUserId = NetText(data, "owner", ""); z.LastHitHeadshot = NetBool(data, "headshot");
                // Render exactly the host's death phase, and resume it on migration.
                z.DeathFallStarted = NetBool(data, "fallStarted"); z.DeathFallTimer = CoopNumber(data, "fall", 0);
                z.DeathFallDuration = CoopNumber(data, "fallDuration", 0.4); z.DeathStyle = (DeathStyle)NetInt(data, "fallStyle", 0);
                z.DeathStartX = CoopNumber(data, "deathX", z.X); z.DeathStartY = CoopNumber(data, "deathY", z.Y);
                z.DeathFallStartAngle = CoopNumber(data, "fallStartAngle", z.Facing); z.DeathFallAngle = CoopNumber(data, "fallAngle", z.Facing);
                z.DeathFallMoveAngle = CoopNumber(data, "fallMoveAngle", z.Facing); z.DeathFallVelocity = CoopNumber(data, "fallVelocity", 0);
                z.DeathStaggerStarted = NetBool(data, "stagger"); z.DyingTimer = CoopNumber(data, "dying", 0);
                z.Hurt = CoopNumber(data, "hurt", 0); z.ReactionTimer = CoopNumber(data, "reaction", 0);
                z.ReactionDuration = CoopNumber(data, "reactionDuration", 0.2); z.ReactionKind = NetInt(data, "reactionKind", 0);
                zombies.Add(z);
            }
            if (persistentCorpses) foreach (Zombie dead in old.Values) corpses.Add(new Corpse(dead.X, dead.Y, CorpseFrameForZombie(dead), dead.Facing));
            ApplyCoopWorld(NetObject(state, "world"));
            MarkAllSpatialIndexesDirty();
        }

        private object CaptureCoopWorld()
        {
            List<object> props = new List<object>(), doors = new List<object>(), windows = new List<object>(), holes = new List<object>(), traps = new List<object>(), drops = new List<object>();
            for (int i = 0; i < worldProps.Count; i++)
            {
                WorldProp p = worldProps[i]; PropDef original = content.Props[i];
                int hp = original.MaxHp > 0 ? original.MaxHp : VisualFor(original.Key).MaxHp;
                if (p.Destroyed || p.Hp != hp || p.Key != original.Key)
                    props.Add(CoopData("i", i, "hp", p.Hp, "maxHp", p.MaxHp, "key", p.Key, "destroyed", p.Destroyed));
            }
            for (int i = 0; i < worldDoors.Count; i++) doors.Add(CoopData("i", i, "open", worldDoors[i].Open));
            for (int i = 0; i < worldWindows.Count; i++) windows.Add(CoopData("i", i, "hp", worldWindows[i].Hp, "broken", worldWindows[i].Broken));
            for (int i = 0; i < spawnHoles.Count; i++) holes.Add(CoopData("i", i, "hp", spawnHoles[i].Hp));
            for (int i = 0; i < trapStates.Count; i++) traps.Add(CoopData("i", i, "active", trapStates[i].Active, "cooldown", trapStates[i].Cooldown));
            // Bound transient drops. Map state uses fixed local indices, never geometry/assets.
            while (pickups.Count > CoopPickupLimit) pickups.RemoveAt(pickups.Count - 1);
            foreach (Pickup p in pickups) drops.Add(CoopData("id", CoopPickupId(p), "x", p.X, "y", p.Y, "kind", (int)p.Kind, "life", p.Life));
            return CoopData("props", props.ToArray(), "doors", doors.ToArray(), "windows", windows.ToArray(), "holes", holes.ToArray(),
                "traps", traps.ToArray(), "pickups", drops.ToArray(), "power", powerOn, "double", doublePointsTimer, "insta", instaKillTimer);
        }

        private IEnumerable<Dictionary<string, object>> CoopRows(Dictionary<string, object> data, string key)
        {
            object value;
            return NetObjects(data != null && data.TryGetValue(key, out value) ? value : null);
        }

        private void ApplyCoopWorld(Dictionary<string, object> world)
        {
            if (world == null) return;
            bool changed = false;
            // Sparse props are a full checkpoint against the map's immutable defaults.
            Dictionary<int, Dictionary<string, object>> modified = new Dictionary<int, Dictionary<string, object>>();
            foreach (Dictionary<string, object> row in CoopRows(world, "props")) modified[NetInt(row, "i", -1)] = row;
            for (int i = 0; i < worldProps.Count; i++)
            {
                WorldProp p = worldProps[i]; PropDef original = content.Props[i]; Dictionary<string, object> row;
                int hp = original.MaxHp > 0 ? original.MaxHp : VisualFor(original.Key).MaxHp;
                bool has = modified.TryGetValue(i, out row);
                string key = has ? NetText(row, "key", original.Key) : original.Key;
                bool destroyed = has && NetBool(row, "destroyed");
                changed |= p.Key != key || p.Destroyed != destroyed;
                p.Key = key; p.Destroyed = destroyed; p.MaxHp = has ? NetInt(row, "maxHp", hp) : hp; p.Hp = has ? CoopNumber(row, "hp", hp) : hp;
            }
            foreach (Dictionary<string, object> row in CoopRows(world, "doors"))
            { int i = NetInt(row, "i", -1); if (i < 0 || i >= worldDoors.Count) continue; bool open = NetBool(row, "open"); changed |= worldDoors[i].Open != open; worldDoors[i].Open = open; }
            foreach (Dictionary<string, object> row in CoopRows(world, "windows"))
            { int i = NetInt(row, "i", -1); if (i < 0 || i >= worldWindows.Count) continue; worldWindows[i].Hp = CoopNumber(row, "hp", 0); worldWindows[i].Broken = NetBool(row, "broken"); }
            foreach (Dictionary<string, object> row in CoopRows(world, "holes"))
            { int i = NetInt(row, "i", -1); if (i >= 0 && i < spawnHoles.Count) spawnHoles[i].Hp = CoopNumber(row, "hp", 0); }
            foreach (Dictionary<string, object> row in CoopRows(world, "traps"))
            { int i = NetInt(row, "i", -1); if (i >= 0 && i < trapStates.Count) { trapStates[i].Active = CoopNumber(row, "active", 0); trapStates[i].Cooldown = CoopNumber(row, "cooldown", 0); } }
            pickups.Clear();
            foreach (Dictionary<string, object> row in CoopRows(world, "pickups"))
            {
                int kind = NetInt(row, "kind", -1);
                if (pickups.Count >= CoopPickupLimit) break;
                if (!Enum.IsDefined(typeof(PickupKind), kind)) continue;
                Pickup p = new Pickup(CoopNumber(row, "x", 0), CoopNumber(row, "y", 0), (PickupKind)kind);
                p.DropId = NetText(row, "id", ""); p.Life = CoopNumber(row, "life", 0); pickups.Add(p);
            }
            powerOn = NetBool(world, "power"); doublePointsTimer = CoopNumber(world, "double", 0); instaKillTimer = CoopNumber(world, "insta", 0);
            pickupSpatialDirty = true;
            if (changed) { InvalidateRoomUnlockCache(); InvalidatePerformanceNavigationWorld(); MarkPathFieldDirty("co-op checkpoint", true); }
        }

        private bool UpdateCoopPickups(double dt)
        {
            if (!NetworkCoopActive) return false;
            for (int i = pickups.Count - 1; i >= 0; i--)
            {
                Pickup p = pickups[i]; p.Phase += dt * 4;
                if (CoopSimulates) { p.Life -= dt; if (p.Life <= 0) { pickups.RemoveAt(i); continue; } }
                if (playerHp <= 0 || Distance(playerX, playerY, p.X, p.Y) >= 0.72) continue;
                if (CoopHost) { if (CoopSimulates) CoopClaimPickup(CoopPlayer(profile.UserId), p); continue; }
                bool queued = false;
                foreach (Dictionary<string, object> command in coopPending) if (NetText(command, "pickupId", "") == p.DropId) { queued = true; break; }
                if (!queued && !string.IsNullOrEmpty(p.DropId)) CoopQueue(CoopData("type", "pickup", "pickupId", p.DropId));
            }
            pickupSpatialDirty = true;
            return true;
        }

        private void CoopClaimPickup(CoopMember member, Pickup pickup)
        {
            if (member == null || !pickups.Remove(pickup)) return;
            int kind = (int)pickup.Kind;
            if (kind >= 0 && kind < member.Pickups.Length) member.Pickups[kind]++;
            if (pickup.Kind == PickupKind.Nuke)
            {
                foreach (Zombie z in zombies) { z.Hp = 0; z.CoopLastHitUserId = member.Id; z.LastHitHeadshot = false; }
            }
            if (pickup.Kind == PickupKind.Double) doublePointsTimer = 18;
            if (pickup.Kind == PickupKind.InstaKill) instaKillTimer = 12;
            ApplyCoopLocalLedger();
        }

        private bool CoopWorldEvent(NativeWorldEvent item)
        {
            if (!NetworkCoopActive || item == null) return false;
            string type = item.Type;
            if (type == "kill" || type == "enemy_state" || type == "wave_complete" || type == "wave_state" || type == "pickup") return true;
            if (type != "door" && type != "power" && type != "trap" && type != "barricade" && type != "prop" && type != "window") return smpProbeMode;
            if (!CoopHost)
                CoopQueue(CoopData("type", "world", "action", type, "x", item.X, "y", item.Y, "index", item.Index,
                    "name", item.Name, "room", item.Room, "label", item.Label, "hp", item.Hp));
            return true;
        }

        private bool CoopNuke()
        {
            if (!NetworkCoopActive) return false;
            if (!CoopHost) CoopQueue(CoopData("type", "nuke", "x", playerX, "y", playerY));
            else if (CoopSimulates)
                foreach (Zombie z in zombies) { z.Hp = 0; z.CoopLastHitUserId = FirstNonEmpty(coopAttacker, profile.UserId); z.LastHitHeadshot = false; }
            return true;
        }

        private bool CoopIgnoreLegacyEvent(NativeWorldEvent item)
        {
            if (!NetworkCoopActive) return false;
            string type = item.Type;
            return type == "kill" || type == "enemy_state" || type == "wave_state" || type == "door" || type == "pickup"
                || type == "prop" || type == "power" || type == "trap" || type == "barricade" || type == "window";
        }

        private bool CoopPropDamage(WorldProp prop, double damage)
        {
            if (!NetworkCoopActive) return false;
            if (CoopHost) return !CoopSimulates;
            if (playerHp > 0) CoopQueue(CoopData("type", "propHit", "index", worldProps.IndexOf(prop), "damage", damage));
            return true;
        }

        private bool CoopWindowDamage(WallWindowState window, double damage)
        {
            if (!NetworkCoopActive) return false;
            if (CoopHost) return !CoopSimulates;
            if (playerHp > 0) CoopQueue(CoopData("type", "windowHit", "index", worldWindows.IndexOf(window), "damage", damage));
            return true;
        }

        private void ApplyCoopWorldCommand(Dictionary<string, object> command, CoopMember member)
        {
            string type = NetText(command, "type", "");
            if (type == "nuke") { CoopNuke(); return; }
            if (type == "redDot")
            {
                int sight = NetInt(command, "weaponIndex", -1);
                if (sight < 0 || sight >= weapons.Length || member.RedDots.Contains(sight)) return;
                WallBuyDef buy = NearestWallBuyAt(member.X, member.Y, 1.25);
                RoomDef room = buy == null ? null : content.RoomAt(buy.X, buy.Y);
                if (buy == null || buy.Weapon != sight || room == null || !IsRoomUnlocked(room.Id)) return;
                Weapon w = weapons[sight];
                if (!member.OwnedWeaponIds.Contains(w.Id)) return;
                int cost = RedDotWallBuyCost(w);
                if (NetInt(command, "availablePoints", 0) < cost || member.Points + 500 - member.RedDotSpend < cost) return;
                member.RedDotSpend += cost; member.RedDots.Add(sight);
                return;
            }
            if (type == "pickup")
            {
                string id = NetText(command, "pickupId", "");
                for (int i = 0; i < pickups.Count; i++)
                    if (CoopPickupId(pickups[i]) == id && Distance(member.X, member.Y, pickups[i].X, pickups[i].Y) < 1.8)
                    { CoopClaimPickup(member, pickups[i]); break; }
                return;
            }
            int index = NetInt(command, "index", -1);
            double damage = Clamp(CoopNumber(command, "damage", 0), 0, 10000);
            if (type == "propHit" && index >= 0 && index < worldProps.Count)
            { WorldProp p = worldProps[index]; if (Distance(member.X, member.Y, p.X, p.Y) <= 48) DamageProp(p, damage); return; }
            if (type == "windowHit" && index >= 0 && index < worldWindows.Count)
            { WallWindowState w = worldWindows[index]; if (Distance(member.X, member.Y, w.Def.X, w.Def.Y) <= 48) DamageWallWindow(w, damage); return; }
            if (type != "world") return;
            NativeWorldEvent item = new NativeWorldEvent { Type = NetText(command, "action", ""), Index = index,
                X = CoopNumber(command, "x", member.X), Y = CoopNumber(command, "y", member.Y), Name = NetText(command, "name", ""),
                Label = NetText(command, "label", ""), Room = NetText(command, "room", ""), Hp = CoopNumber(command, "hp", 0), HasHp = true };
            if (Distance(member.X, member.Y, item.X, item.Y) > 6) return;
            if (item.Type == "door") ApplyRemoteDoor(item);
            else if (item.Type == "power") powerOn = true;
            else if (item.Type == "trap") { TrapState trap = TrapForEvent(item); if (trap != null && trap.Cooldown <= 0) { trap.Active = 7; trap.Cooldown = 20; } }
            else if (item.Type == "barricade") ApplyRemoteBarricade(item);
        }

        private string[] OwnedCombatWeaponIds()
        {
            List<string> result = new List<string>();
            foreach (Weapon w in weapons) if (w.Owned) result.Add(w.Id);
            return result.ToArray();
        }

        private static void ReadCoopOwnedWeapons(CoopMember member, Dictionary<string, object> data)
        {
            object value;
            if (!data.TryGetValue("ownedWeaponIds", out value)) return;
            System.Collections.IEnumerable ids = value as System.Collections.IEnumerable;
            if (ids == null || value is string) return;
            member.OwnedWeaponIds.Clear();
            foreach (object raw in ids) if (raw is string && CombatProgressionRules.IsWeaponId((string)raw)) member.OwnedWeaponIds.Add((string)raw);
        }

        private bool RenderCoopSpectator(Graphics g, bool drawHud)
        {
            if (!NetworkCoopActive || playerHp > 0 || coopRenderingSpectator || splitScreenActive) return false;
            RemotePlayer target = null;
            foreach (RemotePlayer remote in online.RemotePlayers.Values)
                if (remote.Id != profile.UserId && remote.Hp > 0 && (DateTime.UtcNow - remote.LastSeen).TotalSeconds <= 8) { target = remote; break; }
            if (target == null) return false;
            double x = playerX, y = playerY, angle = playerAngle, oldPitch = pitch, z = playerZ;
            bool oldThirdPerson = thirdPerson;
            coopRenderingSpectator = true;
            try
            {
                playerX = target.X; playerY = target.Y; playerAngle = target.Angle; pitch = target.Pitch; playerZ = 0; thirdPerson = false;
                RenderSingleGameplayView(g, false);
            }
            finally
            {
                playerX = x; playerY = y; playerAngle = angle; pitch = oldPitch; playerZ = z; thirdPerson = oldThirdPerson;
                coopRenderingSpectator = false; UpdateRenderCamera();
            }
            if (drawHud)
                using (Font font = new Font(FontFamily.GenericSansSerif, 15, FontStyle.Bold))
                    g.DrawString("SPECTATING " + target.Username + "  |  Revive next wave", font, Brushes.White, 18, 18);
            return true;
        }
    }
}
