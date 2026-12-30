using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Web.Script.Serialization;

namespace DeadSignalNative
{
    internal sealed partial class GameForm
    {
        internal static void RunMultiplayerTransportSelfTest(string fixturePath)
        {
            Stopwatch budget = Stopwatch.StartNew();
            Dictionary<string, object> fixture = new JavaScriptSerializer().DeserializeObject(File.ReadAllText(fixturePath)) as Dictionary<string, object>;
            TransportCheck(fixture != null, "fixture must be a JSON object");
            string serverUrl = TransportRequired(fixture, "serverUrl");
            ValidateTransportLoopback(serverUrl);
            string mapId = TransportRequired(fixture, "mapId"), mode = TransportRequired(fixture, "gameMode");
            TransportCheck(mapId == "bunker" || mapId == "colditz", "unsupported fixture mapId");
            TransportCheck(mode == DeathmatchGameMode || mode == HordeGameMode, "unsupported fixture gameMode");
            TransportRequired(fixture, "lobbyCode"); TransportRequired(fixture, "matchId");
            TransportCheck(fixture.ContainsKey("serverCode"), "missing fixture serverCode");
            Profile hostProfile = TransportProfile(fixture, "host"), guestProfile = TransportProfile(fixture, "guest");
            TransportCheck(hostProfile.UserId != guestProfile.UserId && hostProfile.Token != guestProfile.Token,
                "host and guest must be distinct authenticated profiles");
            string previousDirectory = Profile.TestDataDirectory;
            string testDirectory = Path.Combine(Path.GetTempPath(), "dead-signal-transport-" + Guid.NewGuid().ToString("N"));
            Profile.TestDataDirectory = testDirectory;
            try
            {
                using (GameForm host = new GameForm(true, hostProfile))
                {
                    try
                    {
                        using (GameForm guest = new GameForm(true, guestProfile))
                        {
                            try
                            {
                                PrepareTransportForm(host, fixture, budget);
                                PrepareTransportForm(guest, fixture, budget);
                                TransportCheck(host.currentRunId != guest.currentRunId, "profiles were given the same run");
                                if (mode == HordeGameMode) SeedTransportEnemies(host);
                                // Bootstrap host readiness before the first co-op checkpoint/guest command.
                                ExchangeTransportTick(host, false, budget);
                                string hitId = "";
                                double hitHp = 0;
                                double validatedHitDamage = guest.weapons[0].Damage * Math.Max(1, guest.weapons[0].Pellets);
                                for (int tick = 0; tick < 20; tick++)
                                {
                                    if (mode == HordeGameMode && tick == 4)
                                    {
                                        TransportCheck(guest.zombies.Count == 2, "guest has no relayed enemy to hit");
                                        Zombie target = guest.zombies[0];
                                        hitId = target.SourceEnemyId; hitHp = target.Hp;
                                        int pending = guest.coopPending.Count;
                                        TransportCheck(guest.CoopHit(target, 17, false, 0) &&
                                            guest.coopPending.Count == pending + 1 && target.Hp == hitHp,
                                            "guest hit must queue an intent without locally damaging the enemy");
                                    }
                                    if (mode == HordeGameMode && tick == 10) host.BeginWave(2);
                                    Dictionary<string, object> hostReply = ExchangeTransportTick(host, mode == DeathmatchGameMode && tick == 4, budget);
                                    Dictionary<string, object> guestReply = ExchangeTransportTick(guest, mode == DeathmatchGameMode && tick == 5, budget);
                                    if (tick >= 1)
                                    {
                                        CheckTransportPeers(host, guest, hostReply);
                                        CheckTransportPeers(guest, host, guestReply);
                                        if (mode == DeathmatchGameMode) CheckTransportDeathmatch(host, guest);
                                        else CheckTransportCoop(host, guest, guestReply);
                                    }
                                }
                                TransportCheck(host.networkMatchCommands.Count == 0 && guest.networkMatchCommands.Count == 0,
                                    "join commands were not acknowledged");
                                if (mode == HordeGameMode)
                                {
                                    Zombie hostEnemy = FindTransportEnemy(host, hitId), guestEnemy = FindTransportEnemy(guest, hitId);
                                    TransportCheck(hostEnemy != null && guestEnemy != null && hostEnemy.Hp == hitHp - validatedHitDamage &&
                                        guestEnemy.Hp == hostEnemy.Hp && hostEnemy.CoopLastHitUserId == guest.profile.UserId &&
                                        guest.runDamageDealt == validatedHitDamage && host.runDamageDealt == 0,
                                        "guest hit was lost, duplicated, or attributed to the host: hostHP=" + (hostEnemy == null ? -1 : hostEnemy.Hp) +
                                        " guestHP=" + (guestEnemy == null ? -1 : guestEnemy.Hp) + " expectedHP=" + (hitHp - validatedHitDamage) +
                                        " owner=" + (hostEnemy == null ? "missing" : hostEnemy.CoopLastHitUserId) + " guest=" + guest.profile.UserId +
                                        " guestDamage=" + guest.runDamageDealt + " hostDamage=" + host.runDamageDealt);
                                    foreach (Dictionary<string, object> command in guest.coopPending)
                                        TransportCheck(NetText(command, "type") != "hit", "host did not acknowledge the guest hit");
                                    TransportCheck(host.wave == 2 && guest.wave == 2, "wave transition did not reach the guest");
                                    // Explosive intent uses the server's fixed 100 damage, not a claimed lethal bullet.
                                    guest.CoopHit(guestEnemy, guestEnemy.Hp, false, -2);
                                    ExchangeTransportTick(guest, false, budget);
                                    ExchangeTransportTick(host, false, budget);
                                    TransportCheck(hostEnemy.Hp == 0, "lethal guest request was not applied");
                                    host.FinalizeZombieDeath(host.zombies.IndexOf(hostEnemy), hostEnemy);
                                    ExchangeTransportTick(host, false, budget);
                                    ExchangeTransportTick(guest, false, budget);
                                    TransportCheck(guest.kills == 1 && host.kills == 0 && guest.score > 0,
                                        "confirmed kill credited the wrong participant");
                                    TransportCheck(host.coopKillAck > 0, "server did not durably acknowledge the kill proof");
                                    host.coopFinished = true;
                                    ExchangeTransportTick(host, false, budget, true);
                                    ExchangeTransportTick(guest, false, budget, true);
                                    TransportCheck(host.gameOver && guest.gameOver &&
                                        host.onlineMessage == "Run saved online" && guest.onlineMessage == "Run saved online" &&
                                        !string.IsNullOrEmpty(guest.lastFinishedRunId) && guest.profile.CareerKills >= 1,
                                        "co-op final reward was not persisted: " + host.onlineMessage + " / " + guest.onlineMessage);
                                }
                                CheckTransportBudget(budget);
                                Console.WriteLine(ClientEdition + " multiplayer transport " + mapId + " " + mode +
                                    ": 20 ticks/two HTTP runs PASS (" + (mode == DeathmatchGameMode
                                    ? "joined inventories, safe separate spawns, remote K/D, rejected stat forgery"
                                    : "exact IDs, guest kill proof, wave, persistent finish/rewards") + ")");
                            }
                            finally { DisposeTransportForm(guest); }
                        }
                    }
                    finally { DisposeTransportForm(host); }
                }
            }
            finally
            {
                Profile.TestDataDirectory = previousDirectory;
                // Only this invocation's generated temporary directory is removed.
                try { if (Directory.Exists(testDirectory)) Directory.Delete(testDirectory, true); }
                catch (IOException) { Console.WriteLine("Transport test temporary profile cleanup failed."); }
                catch (UnauthorizedAccessException) { Console.WriteLine("Transport test temporary profile cleanup failed."); }
            }
        }

        private static void TransportCheck(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException("Multiplayer transport: " + message);
        }

        private static void CheckTransportBudget(Stopwatch budget)
        {
            // Leave five seconds for the existing 2.5-second HTTP timeout and local disposal.
            TransportCheck(budget.Elapsed.TotalSeconds < 85, "pair exceeded its 85-second work budget (90-second process cap)");
        }

        private static string TransportRequired(Dictionary<string, object> source, string key)
        {
            string value = NetText(source, key);
            TransportCheck(!string.IsNullOrWhiteSpace(value), "missing fixture " + key);
            return value;
        }

        private static void ValidateTransportLoopback(string address)
        {
            Uri uri;
            TransportCheck(Uri.TryCreate(address, UriKind.Absolute, out uri) && uri.Scheme == Uri.UriSchemeHttp &&
                uri.Host == "127.0.0.1" && uri.IsLoopback && uri.Port > 0 && uri.UserInfo.Length == 0 &&
                uri.AbsolutePath == "/" && uri.Query.Length == 0 && uri.Fragment.Length == 0,
                "serverUrl must be an HTTP origin at 127.0.0.1 with no credentials, path, query, or fragment");
        }

        private static Profile TransportProfile(Dictionary<string, object> fixture, string role)
        {
            Dictionary<string, object> identity = NetObject(fixture, role);
            TransportCheck(identity != null, "missing fixture " + role);
            return new Profile {
                ProfileId = "transport-" + role, Username = TransportRequired(identity, "username"),
                UserId = TransportRequired(identity, "userId"), Token = TransportRequired(identity, "token"),
                ServerUrl = NetText(fixture, "serverUrl"), ServerCode = NetText(fixture, "serverCode"),
                PersistentCorpses = false
            };
        }

        private static void PrepareTransportForm(GameForm form, Dictionary<string, object> fixture, Stopwatch budget)
        {
            string mode = NetText(fixture, "gameMode"), mapId = NetText(fixture, "mapId");
            form.online.InLobby = false;
            form.currentRunId = "";
            form.hordeBotCount = 0;
            form.deathmatchMode = "server";
            form.pendingGameMode = form.activeGameMode = mode;
            form.selectedMapIndex = form.MapIndexForId(mapId);
            form.LoadContentForCurrentMap();
            form.ResetRun();
            TransportCheck(!form.online.InLobby && form.content.MapId == mapId && form.activeGameMode == mode,
                "offline reset did not configure the requested map/mode");
            ValidateTransportLoopback(form.profile.ServerUrl);
            CheckTransportBudget(budget);
            NativeServerResult started = form.serverClient.StartRun(mapId, NetText(fixture, "lobbyCode"), mode, null);
            TransportCheck(started.Ok && !string.IsNullOrEmpty(started.RunId), "HTTP StartRun failed: " + started.Error);
            form.currentRunId = started.RunId;
            form.runStartedAt = DateTime.UtcNow;
            form.profile.BeginExperiencePreview(started.RunId);
            form.online.InLobby = true;
            form.online.LobbyCode = NetText(fixture, "lobbyCode");
            form.online.StartNonce = NetText(fixture, "matchId");
            form.online.HostUserId = NetText(NetObject(fixture, "host"), "userId");
            form.online.Status = "running"; form.online.MapId = mapId; form.online.GameMode = mode;
            form.running = true; form.paused = form.gameOver = false;
            form.networkMatchKey = form.online.LobbyCode + ":" + form.online.StartNonce;
            form.QueueNetworkCommand(new Dictionary<string, object> {
                { "type", "join" }, { "primary", form.NormalizeDeathmatchPrimaryIndex(form.deathmatchWeaponAIndex) },
                { "sidearm", form.NormalizeDeathmatchSidearmIndex(form.deathmatchWeaponBIndex) }, { "runId", started.RunId }
            });
            TransportCheck(form.NetworkMatchActive && form.networkMatchCommands.Count == 1, "join was not queued");
        }

        private static Dictionary<string, object> ExchangeTransportTick(GameForm form, bool forgeStats, Stopwatch budget, bool allowFinished = false)
        {
            ValidateTransportLoopback(form.profile.ServerUrl);
            Dictionary<string, object> snapshot = new Dictionary<string, object> {
                { "x", form.playerX }, { "y", form.playerY }, { "angle", form.playerAngle }, { "pitch", form.pitch },
                { "hp", forgeStats ? 9999.0 : form.playerHp }, { "armor", forgeStats ? 9999.0 : form.armor },
                { "score", forgeStats ? 987654 : form.score }, { "kills", forgeStats ? 4321 : form.kills },
                { "deaths", forgeStats ? 1234 : form.deathmatchActive ? form.deathmatchDeaths : form.runDeaths },
                { "weaponIndex", form.weaponIndex }, { "character", form.profile.Character },
                { "lifeId", form.networkLifeId },
                { "stance", "stand" }, { "runId", form.currentRunId }
            };
            // Advance only checkpoint/status deadlines; no wall-clock sleep or asynchronous frame loop.
            form.coopNextCapture = form.coopNextStatus = DateTime.MinValue;
            Dictionary<string, object> checkpoint = form.deathmatchActive ? null : form.CaptureCoopState();
            object[] coopCommands = form.deathmatchActive ? new object[0] : form.CaptureCoopCommands();
            CheckTransportBudget(budget);
            Dictionary<string, object> response = form.serverClient.ExchangeMultiplayerMatch(
                form.online.LobbyCode, form.online.StartNonce, snapshot, form.networkMatchCommands.ToArray(),
                form.networkCommandId, checkpoint, coopCommands);
            TransportCheck(NetBool(response, "ok"), "HTTP match exchange failed: " + NetText(response, "error"));
            Dictionary<string, object> match = NetObject(response, "match");
            TransportCheck(match != null && NetText(match, "id") == form.online.StartNonce &&
                NetText(match, "mode") == form.activeGameMode, "response match identity/mode mismatch");
            TransportCheck(allowFinished || (!NetBool(match, "finished") && !NetBool(NetObject(response, "coopState"), "finished")),
                "fixture match ended unexpectedly; refusing run settlement");
            foreach (Dictionary<string, object> result in NetObjects(NetValue(response, "commandResults")))
                TransportCheck(NetBool(result, "accepted"), "join rejected: " + NetText(result, "reason"));
            form.networkMatchReady = true; form.networkMatchReceived = DateTime.UtcNow;
            int ack = NetInt(response, "acceptedCommandId");
            form.networkMatchCommands.RemoveAll(delegate(Dictionary<string, object> command) { return NetInt(command, "id") <= ack; });
            form.ApplyNetworkPlayers(match);
            if (form.deathmatchActive) form.ApplyNetworkDeathmatch(response, match);
            else form.ApplyCoopExchange(response);
            if (forgeStats)
            {
                Dictionary<string, object> self = TransportPlayerRow(response, form.profile.UserId);
                TransportCheck(NetNumber(self, "hp") == 100 && NetNumber(self, "armor") == 0 &&
                    NetInt(self, "kills") == 0 && NetInt(self, "deaths") == 0 && NetInt(self, "score") == 0 &&
                    form.playerHp == 100 && form.armor == 0 && form.kills == 0 && form.deathmatchDeaths == 0 && form.score == 0,
                    "server accepted client HP/armor/K/D/score forgery");
            }
            return response;
        }

        private static Dictionary<string, object> TransportPlayerRow(Dictionary<string, object> response, string id)
        {
            foreach (Dictionary<string, object> player in NetObjects(NetValue(NetObject(response, "match"), "players")))
                if (NetText(player, "userId") == id) return player;
            throw new InvalidOperationException("Multiplayer transport: expected player missing from match response");
        }

        private static void CheckTransportPeers(GameForm viewer, GameForm other, Dictionary<string, object> response)
        {
            HashSet<string> ids = new HashSet<string>();
            foreach (Dictionary<string, object> row in NetObjects(NetValue(NetObject(response, "match"), "players")))
                TransportCheck(ids.Add(NetText(row, "userId")), "duplicate player in response");
            TransportCheck(ids.Count == 2 && ids.Contains(viewer.profile.UserId) && ids.Contains(other.profile.UserId),
                "both fixture players did not join the match");
            Dictionary<string, object> expected = TransportPlayerRow(response, other.profile.UserId);
            RemotePlayer remote;
            TransportCheck(viewer.online.RemotePlayers.Count == 1 &&
                viewer.online.RemotePlayers.TryGetValue(other.profile.UserId, out remote), "remote identity missing or self rendered remotely");
            remote = viewer.online.RemotePlayers[other.profile.UserId];
            TransportCheck(remote.Kills == NetInt(expected, "kills") && remote.Deaths == NetInt(expected, "deaths") &&
                remote.Score == NetInt(expected, "score") && remote.Hp == NetNumber(expected, "hp"),
                "remote K/D/score/HP differs from the HTTP snapshot");
        }

        private static void CheckTransportDeathmatch(GameForm host, GameForm guest)
        {
            foreach (GameForm form in new[] { host, guest })
            {
                int owned = 0;
                foreach (Weapon weapon in form.weapons)
                    if (weapon.Owned)
                    {
                        owned++;
                        TransportCheck(weapon.Ammo > 0 && weapon.Ammo <= weapon.MagSize && weapon.Reserve > 0,
                            "joined inventory has invalid ammo/reserve");
                    }
                TransportCheck(owned == 2 && form.weapons[form.weaponIndex].Owned && form.networkLifeId > 0,
                    "joined player did not receive two owned weapons and a life");
                TransportCheck(!DeathmatchArena.GroundBlocked(form.content, form.playerX, form.playerY, PlayerBodyRadius),
                    "authoritative spawn intersects arena geometry");
                TransportCheck(form.playerHp == 100 && form.kills == 0 && form.deathmatchDeaths == 0 && form.score == 0,
                    "idle deathmatch stats changed without an accepted combat command");
            }
            TransportCheck(DistanceSquared(host.playerX, host.playerY, guest.playerX, guest.playerY) > 4 * PlayerBodyRadius * PlayerBodyRadius,
                "authoritative spawns overlap");
        }

        private static void SeedTransportEnemies(GameForm host)
        {
            TransportCheck(host.content.Zombies.Count > 0, "fixture map has no enemy category");
            ZombieCategoryDef category = host.content.Zombies[0];
            host.zombies.Clear();
            for (int i = 0; i < 2; i++)
                host.zombies.Add(new Zombie {
                    Category = category, X = host.playerX + i * 0.5, Y = host.playerY + 0.5,
                    Hp = 100, MaxHp = 100, Speed = 1, Damage = 8, Radius = category.Radius,
                    Size = category.Size, Type = category.Frame, Reward = category.Reward, PointReward = category.Points
                });
        }

        private static void CheckTransportCoop(GameForm host, GameForm guest, Dictionary<string, object> response)
        {
            Dictionary<string, object> checkpoint = NetObject(response, "coopState");
            TransportCheck(host.CoopHost && !guest.CoopHost && host.coopReady && guest.coopReady && checkpoint != null,
                "host capture/guest checkpoint was not initialized");
            HashSet<string> expected = new HashSet<string>(), received = new HashSet<string>(), actual = new HashSet<string>();
            foreach (Zombie enemy in host.zombies)
                TransportCheck(!string.IsNullOrEmpty(enemy.SourceEnemyId) && expected.Add(enemy.SourceEnemyId), "host enemy identity missing/duplicated");
            foreach (Dictionary<string, object> row in NetObjects(NetValue(checkpoint, "enemies")))
                TransportCheck(received.Add(NetText(row, "id")), "duplicate enemy in HTTP checkpoint");
            foreach (Zombie enemy in guest.zombies)
                TransportCheck(actual.Add(enemy.SourceEnemyId), "guest duplicated a relayed enemy");
            TransportCheck(expected.Count == 2 && expected.SetEquals(received) && expected.SetEquals(actual),
                "guest enemy IDs do not exactly match the host capture through HTTP");
            TransportCheck(guest.wave == host.wave && guest.wave == NetInt(checkpoint, "wave") &&
                guest.spawnLeft == NetInt(checkpoint, "spawnLeft"), "guest wave/spawn budget diverged from the host");
            guest.ApplyCoopExchange(response);
            TransportCheck(guest.zombies.Count == expected.Count, "replayed checkpoint duplicated enemies");
        }

        private static Zombie FindTransportEnemy(GameForm form, string id)
        {
            foreach (Zombie enemy in form.zombies) if (enemy.SourceEnemyId == id) return enemy;
            return null;
        }

        private static void DisposeTransportForm(GameForm form)
        {
            // Parent owns the isolated server's lifetime; do not finish/abandon runs or start background cleanup.
            form.running = false; form.online.InLobby = false; form.currentRunId = "";
            form.timer.Dispose(); form.socketClient.Dispose(); form.audio.Dispose(); form.assets.Dispose();
            form.frame.Dispose(); form.splitViewFrame.Dispose(); form.menuHitScratch.Dispose(); form.minimapStaticFrame.Dispose();
            foreach (System.Drawing.SolidBrush brush in form.wallShadeBrushes) brush.Dispose();
            form.wallSideShadeBrush.Dispose(); form.performance.Dispose(); form.drawCache.Dispose();
        }
    }
}
