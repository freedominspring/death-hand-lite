using System;
using System.Collections.Generic;

namespace DeadSignalNative
{
    internal sealed partial class GameForm
    {
        private sealed class DeathmatchPerceptionFixture { }

        // Synthetic world only: no assets, profiles, timers, transport or live stores.
        private GameForm(DeathmatchPerceptionFixture fixture)
        {
            content = new NativeContent { MapW = 32, MapH = 32, BaseMap = new int[32, 32] };
            for (int n = 0; n < 32; n++)
                content.BaseMap[n, 0] = content.BaseMap[n, 31] = content.BaseMap[0, n] = content.BaseMap[31, n] = 1;
            random = new Random(408);
            profile = new Profile();
            online = new NativeOnlineState();
            worldProps = new List<WorldProp>();
            worldDoors = new List<WorldDoor>();
            deathmatchBots = new List<DeathmatchBot>();
            enemyFirePings = new List<EnemyFirePing>();
            roomUnlockCache = new Dictionary<string, bool>();
            pickups = new List<Pickup>();
            nearbyPickups = new List<Pickup>();
            pickupSpatialIndex = new WorldSpatialIndex<Pickup>(SpatialCellSize);
            botCrowdSpatialIndex = new WorldSpatialIndex<DeathmatchBot>(CrowdSpatialCellSize);
            nearbyCrowdBots = new List<DeathmatchBot>();
            weapons = Weapon.CreateLoadout(content);
            deathmatchMode = "bots";
            playerHp = 0;
        }

        internal static void RunDeathmatchPerceptionSelfTest()
        {
            foreach (Action<GameForm> test in new Action<GameForm>[] {
                TestDeathmatchPerceptionFairness, TestDeathmatchPerceptionDamageCues,
                TestDeathmatchPerceptionAwareness, TestDeathmatchPerceptionDuelRetention,
                TestDeathmatchPerceptionSoundPersistence, TestDeathmatchPerceptionSoundBounds,
                TestDeathmatchPerceptionCoverSafety })
                using (GameForm form = new GameForm(new DeathmatchPerceptionFixture())) test(form);
            Console.WriteLine(ClientEdition + " deathmatch perception HP/identity/cues/awareness/duels/sound bounds/cover PASS");
        }

        private static void PerceptionCheck(bool pass, string message)
        {
            if (!pass) throw new InvalidOperationException("Deathmatch perception: " + message);
        }

        private static DeathmatchBot PerceptionBot(double x, double y)
        {
            return new DeathmatchBot { Id = "observer", X = x, Y = y, Angle = 0, TargetPlayerIndex = int.MinValue,
                MistakeRate = 0, DeathmatchBrain = new DeathmatchBrain() };
        }

        private static double PerceptionCandidateScore(GameForm form, DeathmatchBot observer, double x, double y,
            double hp, int key, DeathmatchBot candidate)
        {
            double score = double.MaxValue, tx = 0, ty = 0;
            int index = 0; DeathmatchBot target = null; bool found = false;
            form.ConsiderDeathmatchBotTargetCandidate(observer, x, y, hp, key, candidate,
                ref score, ref tx, ref ty, ref index, ref target, ref found);
            return found ? score : double.MaxValue;
        }

        private static EnemyFirePing PerceptionPing(GameForm form, double x, double y, string source)
        {
            EnemyFirePing ping = new EnemyFirePing(x, y, DateTime.UtcNow.AddSeconds(EnemyFirePingSeconds), source, true, 1);
            form.enemyFirePings.Add(ping);
            return ping;
        }

        private static void PerceptionWall(GameForm form, int x)
        {
            for (int y = 1; y < 31; y++) form.content.BaseMap[x, y] = 1;
            form.InvalidatePerformanceNavigationWorld();
        }

        private static void TestDeathmatchPerceptionFairness(GameForm form)
        {
            DeathmatchBot observer = PerceptionBot(5.5, 8.5), candidate = PerceptionBot(9.5, 8.5);
            foreach (string personality in new[] { "hunter", "rusher", "opportunist", "duelist", "anchor", "wanderer" })
            {
                observer.Personality = personality;
                foreach (int key in new[] { 1, 2, 1000 })
                {
                    double baseline = PerceptionCandidateScore(form, observer, 9.5, 8.5, 100, key, key >= 1000 ? candidate : null);
                    foreach (double hp in new[] { 1.0, 10.0, 41.0, 42.0, 99.0 })
                        PerceptionCheck(PerceptionCandidateScore(form, observer, 9.5, 8.5, hp, key, key >= 1000 ? candidate : null) == baseline,
                            personality + " preference read exact HP");
                }
                double human = PerceptionCandidateScore(form, observer, 9.5, 8.5, 100, 1, null);
                PerceptionCheck(PerceptionCandidateScore(form, observer, 9.5, 8.5, 100, 1, candidate) == human,
                    personality + " scoring has human/bot identity bias");
            }
            observer.Personality = "duelist";
            observer.TargetPlayerIndex = 1;
            form.playerHp = 100; form.playerX = 10.2; form.playerY = 8.5;
            form.deathmatchBots.Add(observer); form.deathmatchBots.Add(candidate);
            double tx, ty; int index; DeathmatchBot target;
            PerceptionCheck(form.TrySelectDeathmatchBotTarget(observer, out tx, out ty, out index, out target) &&
                ReferenceEquals(target, candidate), "duelist/default target index preferred a farther human");
            observer.TargetPlayerIndex = int.MinValue;
            form.playerX = 8.8;
            PerceptionCheck(form.TrySelectDeathmatchBotTarget(observer, out tx, out ty, out index, out target) && index == 1,
                "duelist refused a nearer human");
        }

        private static void TestDeathmatchPerceptionDamageCues(GameForm form)
        {
            DeathmatchBot observer = PerceptionBot(5.5, 8.5), candidate = PerceptionBot(9.5, 8.5);
            observer.Personality = "opportunist";
            form.splitSecondPlayer = new SplitScreenPlayerState { X = 9.5, Y = 8.5, Hp = 100 };
            foreach (int key in new[] { 1, 2, 1000 })
            {
                DeathmatchBot target = key >= 1000 ? candidate : null;
                double baseline = PerceptionCandidateScore(form, observer, 9.5, 8.5, 1, key, target);
                form.deathmatchDamageCueTimer = form.splitSecondPlayer.DamageCueTimer = candidate.LastHitTimer = 0.2;
                double signalled = PerceptionCandidateScore(form, observer, 9.5, 8.5, 100, key, target);
                PerceptionCheck(Math.Abs(baseline - signalled - 1.1) < 1e-9, "observable damage bonus differs for P1/P2/bots");
                form.deathmatchDamageCueTimer = form.splitSecondPlayer.DamageCueTimer = candidate.LastHitTimer = 0;
                PerceptionCheck(PerceptionCandidateScore(form, observer, 9.5, 8.5, 1, key, target) == baseline,
                    "damage preference survived cue expiry");
            }
            PerceptionWall(form, 7);
            candidate.LastHitTimer = form.deathmatchDamageCueTimer = form.splitSecondPlayer.DamageCueTimer = 0.3;
            foreach (int key in new[] { 1, 2, 1000 })
                PerceptionCheck(PerceptionCandidateScore(form, observer, 9.5, 8.5, 1, key, key >= 1000 ? candidate : null) == double.MaxValue,
                    "damage cue acquired a hidden opponent");
        }

        private static void TestDeathmatchPerceptionAwareness(GameForm form)
        {
            DeathmatchBot observer = PerceptionBot(8.5, 8.5);
            PerceptionCheck(PerceptionCandidateScore(form, observer, 4.5, 8.5, 1, 1, null) == double.MaxValue,
                "rear target bypassed awareness cone");
            observer.LastHitTimer = 0.2;
            PerceptionCheck(PerceptionCandidateScore(form, observer, 4.5, 8.5, 100, 1, null) < double.MaxValue,
                "being-hit awareness rule lost");
            observer.LastHitTimer = 0;
            PerceptionCheck(PerceptionCandidateScore(form, observer, 7.0, 8.5, 100, 1, null) < double.MaxValue,
                "close awareness rule lost");
            PerceptionCheck(PerceptionCandidateScore(form, observer, 18.5, 8.5, 1, 1, null) == double.MaxValue,
                "target beyond awareness acquired");
            form.worldDoors.Add(new WorldDoor(new DoorDef { X = 10, Y = 8, W = 1, H = 1 }));
            form.InvalidatePerformanceNavigationWorld();
            PerceptionCheck(PerceptionCandidateScore(form, observer, 12.5, 8.5, 1, 1, null) == double.MaxValue,
                "closed door allowed target acquisition");
            form.worldDoors[0].Open = true; form.InvalidatePerformanceNavigationWorld();
            DeathmatchBot candidate = PerceptionBot(12.5, 8.5);
            form.deathmatchBots.Add(observer); form.deathmatchBots.Add(candidate);
            double tx, ty; int index; DeathmatchBot target;
            PerceptionCheck(form.TrySelectDeathmatchBotTarget(observer, out tx, out ty, out index, out target) &&
                ReferenceEquals(target, candidate), "bot-v-bot acquisition lost");
            form.deathmatchMode = "duel";
            PerceptionCheck(!form.TrySelectDeathmatchBotTarget(observer, out tx, out ty, out index, out target),
                "bot-v-bot mode gate lost");
            form.deathmatchMode = "bots"; candidate.Hp = 0;
            PerceptionCheck(!form.TrySelectDeathmatchBotTarget(observer, out tx, out ty, out index, out target),
                "dead bot acquired");
            candidate.Hp = 100; candidate.RespawnTimer = 1;
            PerceptionCheck(!form.TrySelectDeathmatchBotTarget(observer, out tx, out ty, out index, out target),
                "respawning bot acquired");
        }

        private static void TestDeathmatchPerceptionDuelRetention(GameForm form)
        {
            DeathmatchBot observer = PerceptionBot(5.5, 8.5);
            form.playerHp = 100; form.playerX = 9.5; form.playerY = 8.5;
            form.deathmatchBots.Add(observer);
            observer.HasLineOfSight = true;
            double tx, ty, score; int index; DeathmatchBot target;
            foreach (string personality in new[] { "hunter", "rusher", "opportunist", "duelist", "anchor", "wanderer" })
            {
                observer.Personality = personality; observer.TargetPlayerIndex = 1;
                for (int n = 0; n < 32; n++)
                {
                    form.enemyFirePings.Clear();
                    PerceptionPing(form, 6.7, 8.5, "other-shot").Loudness = 1.45;
                    PerceptionCheck(form.TrySelectDeathmatchBotTarget(observer, out tx, out ty, out index, out target) && index == 1,
                        personality + " sound repeatedly hijacked a visible duel");
                    PerceptionCheck(!form.TrySelectDeathmatchGunfireTarget(observer, 1000, true, out tx, out ty, out score),
                        personality + " far visible target was overridden by sound");
                }
            }
            DeathmatchBot challenger = PerceptionBot(8.8, 8.5);
            form.deathmatchBots.Add(challenger); observer.Personality = "duelist";
            PerceptionCheck(form.TrySelectDeathmatchBotTarget(observer, out tx, out ty, out index, out target) && index == 1,
                "small distance change broke retained-target hysteresis");
            challenger.X = 7.3;
            PerceptionCheck(form.TrySelectDeathmatchBotTarget(observer, out tx, out ty, out index, out target) &&
                ReferenceEquals(target, challenger), "retention prevented switching to a materially nearer visible bot");
            form.playerX = 7.8;
            PerceptionCheck(form.TrySelectDeathmatchBotTarget(observer, out tx, out ty, out index, out target) &&
                ReferenceEquals(target, challenger), "sound/human stole a visible bot duel");
        }

        private static void TestDeathmatchPerceptionSoundPersistence(GameForm form)
        {
            DeathmatchBot observer = PerceptionBot(6.5, 8.5);
            PerceptionWall(form, 10);
            EnemyFirePing ping = PerceptionPing(form, 14.5, 8.5, "hidden-shooter");
            double x, y, score; int index; DeathmatchBot target;
            PerceptionCheck(form.TrySelectDeathmatchBotTarget(observer, out x, out y, out index, out target) &&
                index == -700 && target == null, "hidden gunfire did not create an investigation-only target");
            double firstX = x, firstY = y, error = Distance(x, y, ping.X, ping.Y);
            PerceptionCheck(error > 0.3 && error <= DeathmatchSoundEstimateMaxRadius, "hidden sound estimate is exact or unbounded");
            PerceptionCheck(!form.IsBlocked(x, y, PlayerBodyRadius, true), "sound estimate lies inside cover");
            DeathmatchPerceptionState state = form.DeathmatchPerceptionFor(observer);
            DeathmatchSoundEstimate estimate = state.Sounds[0];
            PerceptionCheck(estimate.ExpiresAt <= ping.ExpiresAt &&
                (estimate.ExpiresAt - DateTime.UtcNow).TotalSeconds <= DeathmatchSoundEstimateSeconds,
                "sound estimate lifetime is unbounded");
            for (int n = 0; n < 64; n++)
            {
                ping.X += 0.001; ping.ExpiresAt = DateTime.UtcNow.AddSeconds(EnemyFirePingSeconds);
                PerceptionCheck(form.TrySelectDeathmatchGunfireTarget(observer, double.MaxValue, false, out x, out y, out score) &&
                    x == firstX && y == firstY, "coalesced sound refresh jittered or tracked hidden movement");
            }
            DeathmatchBot second = PerceptionBot(6.5, 8.5);
            PerceptionCheck(form.TrySelectDeathmatchGunfireTarget(second, double.MaxValue, false, out x, out y, out score) &&
                DistanceSquared(x, y, firstX, firstY) > 1e-9, "bots share a sound estimate");
            observer.X += 0.25;
            PerceptionCheck(form.TrySelectDeathmatchGunfireTarget(observer, double.MaxValue, false, out x, out y, out score) &&
                x == firstX && y == firstY, "observer movement refined hidden sound coordinates");
            estimate.ExpiresAt = DateTime.UtcNow.AddSeconds(-1);
            form.TrySelectDeathmatchGunfireTarget(observer, double.MaxValue, false, out x, out y, out score);
            PerceptionCheck(!state.Sounds.Contains(estimate), "expired hypothesis retained");
            ping.ExpiresAt = DateTime.UtcNow.AddSeconds(-1);
            PerceptionCheck(!form.TrySelectDeathmatchGunfireTarget(observer, double.MaxValue, false, out x, out y, out score) &&
                state.Sounds.Count == 0 && state.Investigation == null, "expired sound retained");
            observer.DeathmatchBrain = new DeathmatchBrain();
            DeathmatchPerceptionState newLife = form.DeathmatchPerceptionFor(observer);
            PerceptionCheck(!ReferenceEquals(state, newLife) && newLife.Sounds.Count == 0, "respawn inherited perception");
            observer.Deaths++;
            PerceptionCheck(!ReferenceEquals(newLife, form.DeathmatchPerceptionFor(observer)), "death count failed to reset perception");
        }

        private static void TestDeathmatchPerceptionSoundBounds(GameForm form)
        {
            DeathmatchBot observer = PerceptionBot(6.5, 8.5);
            double x, y, score;
            foreach (EnemyFirePing rejected in new[] {
                new EnemyFirePing(8.5, 8.5, DateTime.UtcNow.AddSeconds(-1)),
                new EnemyFirePing(8.5, 8.5, DateTime.UtcNow.AddSeconds(5), "OBSERVER", true, 1),
                new EnemyFirePing(30.5, 8.5, DateTime.UtcNow.AddSeconds(5)),
                new EnemyFirePing(6.6, 8.5, DateTime.UtcNow.AddSeconds(5)),
                new EnemyFirePing(double.NaN, 8.5, DateTime.UtcNow.AddSeconds(5)) })
            {
                form.enemyFirePings.Clear(); form.enemyFirePings.Add(rejected);
                PerceptionCheck(!form.TrySelectDeathmatchGunfireTarget(observer, double.MaxValue, false, out x, out y, out score),
                    "expired/self/distant/near/invalid sound bypassed gate");
            }
            form.enemyFirePings.Clear(); form.weapons[0].Name = "Suppressed Pistol";
            form.AddDeathmatchGunfireCue(12.5, 8.5, form.weapons[0], "quiet", true);
            PerceptionCheck(form.enemyFirePings.Count == 0, "suppressed weapon generated a sound investigation");
            EnemyFirePing ping = PerceptionPing(form, 10.5, 8.5, "front");
            PerceptionCheck(form.TrySelectDeathmatchGunfireTarget(observer, double.MaxValue, false, out x, out y, out score) &&
                x == ping.X && y == ping.Y, "observable sound unnecessarily lost precision");
            observer.Angle = Math.PI;
            PerceptionCheck(form.TrySelectDeathmatchGunfireTarget(observer, double.MaxValue, false, out x, out y, out score) &&
                Distance(x, y, ping.X, ping.Y) > 0.3, "rear gunfire supplied exact unseen coordinates");
            form.enemyFirePings.Clear(); observer.Angle = 0; ping = PerceptionPing(form, 16.5, 8.5, "far");
            PerceptionCheck(form.TrySelectDeathmatchGunfireTarget(observer, double.MaxValue, false, out x, out y, out score) &&
                Distance(x, y, ping.X, ping.Y) > 0.3, "beyond-awareness gunfire supplied exact coordinates");
            form.enemyFirePings.Clear(); observer.Angle = Math.PI;
            for (int n = 0; n < EnemyFirePingMax; n++) PerceptionPing(form, 12.5 + n * 0.01, 8.5, "shot-" + n);
            form.TrySelectDeathmatchGunfireTarget(observer, double.MaxValue, false, out x, out y, out score);
            DeathmatchPerceptionState state = form.DeathmatchPerceptionFor(observer);
            DeathmatchSoundEstimate[] snapshots = state.Sounds.ToArray();
            for (int n = 0; n < 32; n++)
            {
                form.TrySelectDeathmatchGunfireTarget(observer, double.MaxValue, false, out x, out y, out score);
                PerceptionCheck(state.Sounds.Count == EnemyFirePingMax, "sound state exceeded ping bound");
                foreach (DeathmatchSoundEstimate snapshot in snapshots)
                    PerceptionCheck(state.Sounds.Contains(snapshot), "bounded cache thrashed valid sound hypotheses");
            }
            form.enemyFirePings.RemoveAt(0); PerceptionPing(form, 12.8, 8.5, "replacement");
            form.TrySelectDeathmatchGunfireTarget(observer, double.MaxValue, false, out x, out y, out score);
            PerceptionCheck(state.Sounds.Count == EnemyFirePingMax, "replacement exceeded bounded sound state");
            form.enemyFirePings.Clear();
            for (int xx = 14; xx <= 18; xx++) for (int yy = 6; yy <= 10; yy++) form.content.BaseMap[xx, yy] = 1;
            form.InvalidatePerformanceNavigationWorld(); PerceptionPing(form, 16.5, 8.5, "sealed");
            PerceptionCheck(!form.TrySelectDeathmatchGunfireTarget(observer, double.MaxValue, false, out x, out y, out score),
                "failed probes fell back to an exact blocked position");
            DeathmatchSoundEstimate failed = state.Sounds[0];
            for (int n = 0; n < 16; n++)
                PerceptionCheck(!form.TrySelectDeathmatchGunfireTarget(observer, double.MaxValue, false, out x, out y, out score) &&
                    state.Sounds.Count == 1 && ReferenceEquals(state.Sounds[0], failed), "failed probes rerolled every call");
            form.content = new NativeContent { MapW = 32, MapH = 32, BaseMap = new int[32, 32] };
            PerceptionCheck(!ReferenceEquals(state, form.DeathmatchPerceptionFor(observer)), "map change retained sound state");
        }

        private static void TestDeathmatchPerceptionCoverSafety(GameForm form)
        {
            DeathmatchBot observer = PerceptionBot(5.5, 8.5);
            form.InitializeDeathmatchBotLife(observer, true);
            form.playerHp = 100; form.playerX = 9.5; form.playerY = 8.5;
            form.deathmatchBots.Add(observer);
            observer.WeaponIndex = 0; observer.MagazineAmmo = 3; observer.ReserveAmmo = 4;
            observer.CachedTargetValid = true; observer.CachedTargetPlayerIndex = 1; observer.AiTargetRefreshTimer = 2;
            observer.HasLineOfSight = true; observer.DeathmatchBrain.SeenTarget = 1;
            PerceptionCheck(form.DeathmatchBotHasCachedShotLineOfSight(observer, form.playerX, form.playerY, 0.24),
                "cover fixture did not warm a positive LOS cache");
            PerceptionWall(form, 7);
            form.UpdateDeathmatchBot(observer, 0);
            PerceptionCheck(observer.ShotsFired == 0 && observer.MagazineAmmo == 3 && form.playerHp == 100,
                "warm cached visibility fired through new cover");
            form.enemyFirePings.Clear(); PerceptionPing(form, form.playerX, form.playerY, "hidden-human");
            double x, y; int index; DeathmatchBot target;
            PerceptionCheck(form.TrySelectDeathmatchBotTarget(observer, out x, out y, out index, out target) && index == -700,
                "cover allowed acquiring a hidden live target");
            observer.CachedTargetPlayerIndex = index; observer.CachedTargetX = x; observer.CachedTargetY = y;
            observer.AiTargetRefreshTimer = 2; observer.DeathmatchBrain.Memory = 0;
            form.UpdateDeathmatchBot(observer, 0);
            PerceptionCheck(!observer.HasLineOfSight && observer.ShotsFired == 0 && observer.MagazineAmmo == 3,
                "investigation target authorized firing");
        }
    }

#if DEATHMATCH_PERCEPTION_TEST_EXE
    internal static class DeathmatchPerceptionTestRunner
    {
        [STAThread]
        private static int Main()
        {
            try { GameForm.RunDeathmatchPerceptionSelfTest(); return 0; }
            catch (Exception error) { Console.Error.WriteLine(error); return 1; }
        }
    }
#endif
}

