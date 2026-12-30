using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Text;
using System.Web.Script.Serialization;

namespace DeadSignalNative
{
    internal sealed partial class GameForm
    {
        private static void CoopAssert(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException("Co-op: " + message);
        }

        private static GameForm CreateCoopFixture(string id, string map)
        {
            GameForm form = new GameForm(true, new Profile { ProfileId = "coop-" + id, UserId = id, Username = id, ServerUrl = "http://127.0.0.1:1" });
            form.assets.Dispose();
            form.content = NativeContent.Load(map); form.assets = NativeAssets.Load(form.content);
            form.weapons = Weapon.CreateLoadout(form.content);
            int cells = Math.Max(1, form.content.MapW * form.content.MapH);
            form.pathDistances = new int[cells]; form.pathQueueX = new int[cells]; form.pathQueueY = new int[cells];
            form.pathWalkableCache = new bool[cells]; form.disconnectedPathVisit = new int[cells];
            form.RebuildWorldState();
            form.playerX = form.content.PlayerStartX; form.playerY = form.content.PlayerStartY;
            form.playerHp = 100; form.armor = 0; form.wave = 1; form.spawnLeft = 8; form.spawnTimer = 0.1;
            form.profile.BeginExperiencePreview(""); form.currentRunId = "";
            form.activeGameMode = HordeGameMode; form.deathmatchActive = form.splitScreenActive = form.paused = false;
            form.running = true; form.gameOver = false; form.hordeBotCount = 0; form.hordeBots.Clear();
            form.online.InLobby = true; form.online.LobbyCode = "COOPTEST"; form.online.StartNonce = "coop-test-" + map;
            form.online.HostUserId = "host";
            form.ResetCoopNetworkState();
            form.ForceRebuildPathField("co-op fixture");
            return form;
        }

        private static void DisposeCoopFixture(GameForm form)
        {
            form.timer.Dispose(); form.socketClient.Dispose(); form.audio.Dispose(); form.assets.Dispose();
            form.frame.Dispose(); form.splitViewFrame.Dispose(); form.menuHitScratch.Dispose(); form.minimapStaticFrame.Dispose();
            foreach (SolidBrush brush in form.wallShadeBrushes) brush.Dispose();
            form.wallSideShadeBrush.Dispose(); form.drawCache.Dispose(); form.performance.Dispose(); form.Dispose();
        }

        private static Dictionary<string, object> CoopTestResponse(GameForm host, GameForm guest, Dictionary<string, object> state, object[] commands)
        {
            object[] players = new object[] {
                CoopData("userId", host.profile.UserId, "username", host.profile.Username, "x", host.playerX, "y", host.playerY, "hp", host.playerHp, "armor", host.armor),
                CoopData("userId", guest.profile.UserId, "username", guest.profile.Username, "x", guest.playerX, "y", guest.playerY, "hp", guest.playerHp, "armor", guest.armor)
            };
            return CoopData("ok", true, "match", CoopData("id", host.online.StartNonce, "hostUserId", host.online.HostUserId, "players", players),
                "coopState", state, "coopKillAck", state == null ? 0 : NetInt(state, "nextProof", 0), "coopCommands", commands ?? new object[0]);
        }

        private static Dictionary<string, object> CoopTestCheckpoint(GameForm host)
        {
            host.coopNextCapture = DateTime.MinValue;
            host.coopLastExchange = DateTime.UtcNow;
            Dictionary<string, object> state = host.CaptureCoopState();
            CoopAssert(state != null, "host must produce a checkpoint");
            // Go through the real JSON shapes: arrays become object[], numbers may become decimal/int.
            JavaScriptSerializer serializer = new JavaScriptSerializer();
            return serializer.DeserializeObject(serializer.Serialize(state)) as Dictionary<string, object>;
        }

        private static object[] CoopTestCommands(GameForm guest)
        {
            object[] commands = guest.CaptureCoopCommands();
            foreach (Dictionary<string, object> command in commands)
            { command["userId"] = guest.profile.UserId; command["username"] = guest.profile.Username; }
            return commands;
        }

        internal static void RunMultiplayerCoopSelfTest()
        {
            string previous = Profile.TestDataDirectory;
            Profile.TestDataDirectory = Path.Combine(Path.GetTempPath(), "dead-signal-coop-" + Guid.NewGuid().ToString("N"));
            try
            {
                foreach (string map in new string[] { "bunker", "colditz" })
                {
                    GameForm host = CreateCoopFixture("host", map), guest = CreateCoopFixture("guest", map);
                    try { if (map == "colditz") TestCoopHealingXp(host, guest); TestCoopSession(host, guest); }
                    finally { DisposeCoopFixture(guest); DisposeCoopFixture(host); }
                }
                Console.WriteLine(ClientEdition + " co-op GameForm shared enemies/credits/damage/world/retry/migration/wipe PASS");
            }
            finally { Profile.TestDataDirectory = previous; }
        }

        private static void TestCoopSession(GameForm host, GameForm guest)
        {
            host.ApplyCoopExchange(CoopTestResponse(host, guest, null, null));
            guest.ApplyCoopExchange(CoopTestResponse(host, guest, null, null));
            CoopAssert(!guest.SpawnZombie(), "guest cannot spawn even before first state");
            guest.UpdateSpawning(1); CoopAssert(guest.spawnLeft == 8 && guest.zombies.Count == 0, "guest spawn budget is host-owned");
            CoopAssert(host.SpawnZombie(), "host spawns using actual map");
            Zombie enemy = host.zombies[0]; enemy.X = host.playerX + 0.25; enemy.Y = host.playerY; enemy.Hp = enemy.MaxHp = 100;
            string id = enemy.SourceEnemyId;
            Dictionary<string, object> state = CoopTestCheckpoint(host);
            guest.ApplyCoopExchange(CoopTestResponse(host, guest, state, null));
            CoopAssert(guest.zombies.Count == 1 && guest.zombies[0].SourceEnemyId == id, "stable enemy identity");
            Zombie remote = guest.zombies[0]; double x = remote.X, y = remote.Y;
            guest.UpdateZombies(2); guest.UpdateZombieTactics(2);
            CoopAssert(remote.X == x && remote.Y == y && remote.Hp == 100, "guest does not simulate enemies");
            guest.ApplyRemoteEnemyKilled(new NativeWorldEvent { X = x, Y = y, Category = enemy.Category.Key });
            CoopAssert(guest.zombies.Count == 1, "legacy nearest enemy delete disabled");
            guest.ApplyZombieHitReaction(remote, 25, true, HitZone.Head, 0, 0, 1);
            CoopAssert(remote.Hp == 100 && guest.kills == 0 && guest.score == 0, "guest hit has no speculative HP/credit");
            object[] commands = CoopTestCommands(guest);
            host.ApplyCoopExchange(CoopTestResponse(host, guest, state, commands));
            CoopAssert(enemy.Hp == 75 && host.score == 0 && host.runDamageDealt == 0, "guest hit damages host enemy but not host credit");
            host.ApplyCoopExchange(CoopTestResponse(host, guest, state, commands));
            CoopAssert(enemy.Hp == 75, "retransmit hit applied once");
            state = CoopTestCheckpoint(host);
            guest.ApplyCoopExchange(CoopTestResponse(host, guest, state, null));
            int headshotScore = guest.score;
            CoopAssert(headshotScore == 25 && guest.runDamageDealt == 25, "host confirmed guest headshot and damage credit");
            guest.ApplyCoopExchange(CoopTestResponse(host, guest, state, null));
            CoopAssert(guest.score == headshotScore, "duplicate checkpoint does not award twice");
            remote = guest.zombies[0];
            guest.ApplyZombieExplosionReaction(remote, 100, guest.playerX, guest.playerY, 5, 1, 1);
            host.ApplyCoopExchange(CoopTestResponse(host, guest, state, CoopTestCommands(guest)));
            CoopAssert(enemy.Hp == 0, "explosion command reaches host");
            host.FinalizeZombieDeath(0, enemy);
            state = CoopTestCheckpoint(host);
            guest.ApplyCoopExchange(CoopTestResponse(host, guest, state, null));
            CoopAssert(host.kills == 0 && guest.kills == 1 && guest.zombies.Count == 0, "guest kill owner and exact deletion");
            CoopAssert(guest.killMarkerTimer > 0 && guest.coopPresentedProof == host.coopNextProof, "host-confirmed owner kill feedback");
            CoopAssert(host.coopKillProofs.Count == 2 && NetText(host.coopKillProofs[0], "kind", "") == "headshot"
                && NetText(host.coopKillProofs[1], "enemyId", "") == id, "named headshot and kill proof journal");
            int proofScore = 0;
            foreach (Dictionary<string, object> proof in host.coopKillProofs) proofScore += NetInt(proof, "score", 0);
            CoopAssert(proofScore == guest.score, "all earned score has host proof, not a raw summary");
            int presented = guest.coopPresentedProof, floaters = guest.floaters.Count;
            guest.ApplyCoopExchange(CoopTestResponse(host, guest, state, null));
            CoopAssert(guest.coopPresentedProof == presented && guest.floaters.Count == floaters, "kill feedback not replayed");
            TestCoopMeleeOcclusion(host, guest);
            Zombie special = new Zombie { Category = host.content.Zombies[0], X = guest.playerX + 0.3, Y = guest.playerY,
                Hp = 0, MaxHp = 200, LastHitHeadshot = true, CoopLastHitUserId = guest.profile.UserId, Reward = 100, PointReward = 70 };
            host.CoopEnemyId(special); host.zombies.Add(special);
            host.FinalizeZombieDeath(0, special);
            state = CoopTestCheckpoint(host); guest.ApplyCoopExchange(CoopTestResponse(host, guest, state, null));
            Dictionary<string, object> rated = host.coopKillProofs[host.coopKillProofs.Count - 1];
            CoopAssert(NetInt(rated, "ratingBonus", 0) > 0 && guest.recentKillCount >= 2, "existing kill-rating chain preserved per owner");
            CoopAssert(guest.headshotKillMarkerTimer > 0 && guest.headshotBonusPopupValue == 50 && guest.headshotBonusPopupTimer > 0,
                "owner receives original headshot kill popup and markers");
            CoopAssert(guest.runSpecialEnemiesKilled.Count == 1 && host.runSpecialEnemiesKilled.Count == 0, "special enemy stats belong to guest");
            CoopAssert(host.recentKillCount == 0 && host.score == 0, "guest rating does not pollute host feedback or credit");

            // The actual targeting + melee AI path must reduce guest HP, including armor.
            host.playerX += 4; host.playerHp = 100; guest.armor = 10;
            host.coopMembers["guest"].Armor = 10;
            CoopAssert(host.SpawnZombie(), "second host spawn");
            enemy = host.zombies[0]; enemy.X = guest.playerX + 0.2; enemy.Y = guest.playerY;
            enemy.Category = new ZombieCategoryDef { Key = "zombie", Radius = 0.25, Size = 0.9 }; enemy.Damage = 20; enemy.AttackTimer = 0;
            enemy.RescueCheckTimer = 1;
            TargetPoint target = host.DecoyTargetFor(enemy);
            CoopAssert(target.PlayerIndex >= CoopRemoteTargetBase, "AI chooses the living remote");
            host.UpdateZombies(0.05);
            CoopAssert(host.coopMembers["guest"].Hurt > 0, "real melee AI produced remote damage");
            state = CoopTestCheckpoint(host); guest.ApplyCoopExchange(CoopTestResponse(host, guest, state, null));
            CoopAssert(guest.playerHp < 100 && guest.armor < 10 && host.playerHp == 100, "attack hurt guest and armor, not host");
            double hp = guest.playerHp;
            guest.ApplyCoopExchange(CoopTestResponse(host, guest, state, null));
            CoopAssert(guest.playerHp == hp, "attack checkpoint cannot damage twice");
            host.ApplyEnemyDamageToTarget(target.PlayerIndex, 1000, 0.62, "Shot!");
            state = CoopTestCheckpoint(host); guest.ApplyCoopExchange(CoopTestResponse(host, guest, state, null));
            CoopAssert(guest.playerHp == 0 && !guest.gameOver && guest.running, "guest is down, not game over");
            host.playerHp = 0; host.HandlePlayerDown(1);
            host.coopMembers["guest"].Hp = 70;
            host.UpdateCoopLife(2);
            CoopAssert(!host.coopFinished, "downed host waits for living remote");
            host.BeginWave(2);
            CoopAssert(host.playerHp > 0, "downed host revives on next wave");
            state = CoopTestCheckpoint(host); guest.ApplyCoopExchange(CoopTestResponse(host, guest, state, null));
            CoopAssert(guest.playerHp > 0 && !guest.playerDownAnnounced && guest.wave == 2, "downed guest revives on shared wave");
            hp = guest.playerHp; guest.ApplyCoopExchange(CoopTestResponse(host, guest, state, null));
            CoopAssert(guest.playerHp == hp, "wave revival idempotent");

            // Authoritative mutable world resync and pickup claim deduplication.
            host.worldDoors[0].Open = true;
            if (host.worldProps.Count > 0) { host.worldProps[0].Hp = 0; host.worldProps[0].Destroyed = true; }
            host.powerOn = true; host.pickups.Clear();
            Pickup drop = new Pickup(guest.playerX, guest.playerY, PickupKind.Ammo); host.pickups.Add(drop);
            state = CoopTestCheckpoint(host); guest.ApplyCoopExchange(CoopTestResponse(host, guest, state, null));
            CoopAssert(guest.worldDoors[0].Open && guest.powerOn && guest.pickups.Count == 1, "world late-join checkpoint");
            if (host.worldProps.Count > 0) CoopAssert(guest.worldProps[0].Destroyed, "prop checkpoint");
            int ammo = guest.weapons[0].Reserve;
            guest.UpdatePickups(0.1); guest.UpdatePickups(0.1);
            CoopAssert(guest.weapons[0].Reserve == ammo && guest.pickups.Count == 1, "guest pickup waits for host claim");
            commands = CoopTestCommands(guest);
            host.ApplyCoopExchange(CoopTestResponse(host, guest, state, commands));
            host.ApplyCoopExchange(CoopTestResponse(host, guest, state, commands));
            state = CoopTestCheckpoint(host); guest.ApplyCoopExchange(CoopTestResponse(host, guest, state, null));
            CoopAssert(host.pickups.Count == 0 && guest.pickups.Count == 0 && guest.weapons[0].Reserve == ammo + guest.weapons[0].MagSize, "pickup granted once");

            host.zombies.Clear(); host.spawnLeft = 0;
            int oldScore = guest.score;
            host.UpdateSpawning(0.1); state = CoopTestCheckpoint(host);
            guest.ApplyCoopExchange(CoopTestResponse(host, guest, state, null));
            CoopAssert(guest.pendingWave == 3 && guest.score > oldScore, "shared wave reward and countdown");
            Dictionary<string, object> waveProof = host.coopKillProofs[host.coopKillProofs.Count - 1];
            CoopAssert(NetText(waveProof, "kind", "") == "wave" && NetInt(waveProof, "score", 0) == host.WaveClearRewardForWave(2), "wave reward has independent proof");
            double countdown = guest.nextWaveCountdownTimer; guest.UpdateSpawning(10);
            CoopAssert(guest.nextWaveCountdownTimer == countdown && guest.wave == 2, "guest cannot advance countdown");

            // Migration keeps enemy IDs, ledgers, ACKs, pending wave, world and spawn budget.
            host.online.HostUserId = guest.online.HostUserId = "guest";
            guest.ApplyCoopExchange(CoopTestResponse(host, guest, state, commands));
            CoopAssert(guest.CoopSimulates && guest.pendingWave == 3 && guest.pickups.Count == 0, "host migration resumes checkpoint");
            int credit = guest.score;
            guest.ApplyCoopExchange(CoopTestResponse(host, guest, state, commands));
            CoopAssert(guest.score == credit, "migration does not replay rewards");
            guest.coopLastExchange = DateTime.UtcNow.AddSeconds(-2);
            guest.UpdateSpawning(10);
            CoopAssert(guest.wave == 2, "disconnected host freezes simulation");
            guest.coopLastExchange = DateTime.UtcNow;
            guest.UpdateSpawning(10); CoopAssert(guest.wave == 3, "new host advances retained wave");
            guest.paused = true;
            CoopAssert(guest.NetworkCoopActive && guest.CaptureCoopCommands() != null, "paused co-op remains on transport");
            guest.paused = false;

            // Worst-case real map mutation plus capped enemies/drops remains transport-sized.
            foreach (WorldProp prop in guest.worldProps) { prop.Hp = 0; prop.Destroyed = true; }
            guest.zombies.Clear(); guest.spawnLeft = 100;
            for (int i = 0; i < CoopEnemyLimit; i++) CoopAssert(guest.SpawnZombie(), "bounded stress spawn");
            guest.pickups.Clear();
            for (int i = 0; i < CoopPickupLimit; i++) guest.pickups.Add(new Pickup(guest.playerX + 2, guest.playerY, PickupKind.Ammo));
            Stopwatch watch = Stopwatch.StartNew();
            state = CoopTestCheckpoint(guest); watch.Stop();
            int bytes = Encoding.UTF8.GetByteCount(new JavaScriptSerializer().Serialize(state));
            CoopAssert(bytes < 180 * 1024, "checkpoint must fit 192KiB request including commands");
            CoopAssert(guest.CaptureCoopState() == null, "checkpoint cadence limited to 200ms");
            Console.WriteLine(guest.content.MapId + " checkpoint " + bytes + " bytes, " + watch.Elapsed.TotalMilliseconds.ToString("F1") + "ms; props=" + guest.worldProps.Count);

            guest.zombies.Clear(); guest.spawnLeft = 1; guest.playerHp = 0;
            foreach (CoopMember member in guest.coopMembers.Values) member.Hp = 0;
            guest.UpdateCoopLife(1.1); CoopAssert(guest.coopFinished, "only host confirms squad wipe");
            state = CoopTestCheckpoint(guest);
            Dictionary<string, object> waiting = CoopTestResponse(host, guest, state, null);
            waiting["coopKillAck"] = 0; guest.coopKillAck = 0;
            guest.ApplyCoopExchange(waiting);
            CoopAssert(!guest.gameOver, "finish must wait for durable host-proof ACK");
            guest.ApplyCoopExchange(CoopTestResponse(host, guest, state, null));
            CoopAssert(guest.gameOver && !guest.running, "published squad wipe ends run with temp profile only");
            host.online.InLobby = false;
            CoopAssert(!host.NetworkCoopActive && host.CoopSimulates, "singleplayer path remains enabled");
            Console.WriteLine(host.content.MapId + " shared enemies, real guest melee damage, ledger ACK, world, migration and wipe PASS");
        }

        private static void TestCoopHealingXp(GameForm host, GameForm guest)
        {
            host.ApplyCoopExchange(CoopTestResponse(host, guest, null, null));
            guest.ApplyCoopExchange(CoopTestResponse(host, guest, null, null));
            CoopMember member = host.CoopPlayer(guest.profile.UserId);
            host.combatTime = 5;
            member.Hp = 100; member.Hurt = 20;
            int hostXp = host.profile.DisplayTotalXp, guestXp = guest.profile.DisplayTotalXp;
            host.CreditCoopHeal(member, 20);
            CoopAssert(member.Xp == 20 && member.Score == 0 && member.HealCreditHurt == 20, "heal is XP-only and consumes damage debt");
            host.CreditCoopHeal(member, 20);
            CoopAssert(member.Xp == 20, "repeat healing claim must not duplicate XP");
            Dictionary<string, object> state = CoopTestCheckpoint(host);
            guest.ApplyCoopExchange(CoopTestResponse(host, guest, state, null));
            guest.ApplyCoopExchange(CoopTestResponse(host, guest, state, null));
            CoopAssert(guest.profile.DisplayTotalXp == guestXp + 20 && host.profile.DisplayTotalXp == hostXp, "heal checkpoint replay or profile isolation");
            guest.ApplyCoopCheckpoint(state);
            CoopAssert(guest.CoopPlayer(guest.profile.UserId).HealCreditHurt == 20, "host migration lost healing receipt state");
            host.ResetCoopNetworkState(); guest.ResetCoopNetworkState();
            host.combatTime = guest.combatTime = 0;
            host.profile.BeginExperiencePreview(""); guest.profile.BeginExperiencePreview("");
            host.playerHp = guest.playerHp = 100;
            host.runDamageTaken = guest.runDamageTaken = 0;
            Console.WriteLine("Colditz co-op healing debt/XP-only/replay/migration/isolation PASS");
        }

        private static void TestCoopMeleeOcclusion(GameForm host, GameForm guest)
        {
            double oldX = guest.playerX;
            guest.playerX = Math.Floor(guest.playerX) + 0.8;
            ZombieCategoryDef category = host.content.Zombies[0];
            Zombie enemy = new Zombie { Category = category, X = guest.playerX + 1.2, Y = guest.playerY, Hp = 100, MaxHp = 100, Radius = 0.25 };
            host.CoopEnemyId(enemy); host.zombies.Add(enemy);
            int cellX = (int)Math.Floor(guest.playerX + 0.6), cellY = (int)Math.Floor(guest.playerY);
            int before = host.content.BaseMap[cellX, cellY];
            try
            {
                host.content.BaseMap[cellX, cellY] = 1;
                CoopAssert(!host.HasShotLineOfSight(guest.playerX, guest.playerY, enemy.X, enemy.Y, enemy.Radius + 0.12), "fixture ray must be occluded");
                guest.CoopQueue(CoopData("type", "hit", "enemyId", enemy.SourceEnemyId, "damage", 50, "weaponIndex", -1, "headshot", false, "x", guest.playerX, "y", guest.playerY));
                host.ApplyCoopExchange(CoopTestResponse(host, guest, null, CoopTestCommands(guest)));
                CoopAssert(enemy.Hp == 100, "host rejects guest knife through a wall");
            }
            finally
            {
                host.content.BaseMap[cellX, cellY] = before; guest.playerX = oldX; host.zombies.Remove(enemy);
                host.coopMembers[guest.profile.UserId].X = oldX;
            }
        }
    }
}
