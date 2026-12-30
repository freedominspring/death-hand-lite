using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Web.Script.Serialization;

namespace DeadSignalNative
{
    internal sealed partial class GameForm
    {
        internal static void RunMultiplayerAuthorityClientSelfTest()
        {
            string previousDirectory = Profile.TestDataDirectory;
            Profile.TestDataDirectory = Path.Combine(Path.GetTempPath(), "dead-signal-authority-" + Guid.NewGuid().ToString("N"));
            try
            {
                TestAuthoritySnapshotParser();
                RunAuthorityFixture(TestAuthorityEventDelivery);
                RunAuthorityFixture(TestAuthorityStateAndRewards);
                RunAuthorityFixture(TestAuthorityLifeTransitions);
                RunAuthorityFixture(TestAuthorityPickups);
                RunAuthorityFixture(TestAuthorityHostFinish);
                RunAuthorityFixture(TestAuthorityPendingShots);
                RunAuthorityFixture(TestAuthorityMeleeFeedback);
                Console.WriteLine(ClientEdition + " multiplayer authority parser/events/state/rewards/lives/pickups/finish PASS");
            }
            finally { Profile.TestDataDirectory = previousDirectory; }
        }

        private static void AuthorityCheck(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException("Multiplayer authority: " + message);
        }

        private static void RunAuthorityFixture(Action<GameForm> test)
        {
            using (GameForm form = new GameForm(true, new Profile {
                Username = "AuthorityOne", ProfileId = "authority-one", UserId = "authority-self",
                ServerUrl = "http://127.0.0.1:1"
            }))
            {
                try
                {
                    // No ResetRun, timer, transport exchange, or application message loop is needed.
                    form.activeGameMode = DeathmatchGameMode;
                    form.deathmatchActive = true;
                    form.running = true;
                    form.paused = form.gameOver = form.splitScreenActive = false;
                    form.online.InLobby = true;
                    form.online.LobbyCode = "AUTHORITY";
                    form.online.StartNonce = "authority-match";
                    form.online.HostUserId = form.profile.UserId;
                    form.currentRunId = "";
                    form.networkMatchReady = true;
                    form.networkMatchReceived = DateTime.UtcNow;
                    form.profile.BeginExperiencePreview("");
                    AuthorityCheck(form.NetworkDeathmatchActive, "fixture must enter online deathmatch");
                    test(form);
                }
                finally
                {
                    form.timer.Dispose();
                    form.socketClient.Dispose();
                    form.audio.Dispose();
                    form.assets.Dispose();
                    form.frame.Dispose();
                    form.splitViewFrame.Dispose();
                    form.menuHitScratch.Dispose();
                    form.minimapStaticFrame.Dispose();
                    foreach (System.Drawing.SolidBrush brush in form.wallShadeBrushes) brush.Dispose();
                    form.wallSideShadeBrush.Dispose();
                    form.performance.Dispose();
                    form.drawCache.Dispose();
                }
            }
        }

        private static Dictionary<string, object> AuthorityInventory(int index, int ammo, int reserve, int upgrade)
        {
            return new Dictionary<string, object> {
                { "weaponIndex", index }, { "ammo", ammo }, { "reserve", reserve }, { "upgradeLevel", upgrade }
            };
        }

        private static Dictionary<string, object> AuthorityPlayer(string userId)
        {
            return new Dictionary<string, object> {
                { "userId", userId }, { "username", userId == "authority-self" ? "AuthorityOne" : "AuthorityTwo" },
                { "lifeId", 7 }, { "hp", 73.0 }, { "armor", 19.0 },
                { "x", 5.25 }, { "y", 6.5 }, { "angle", 1.25 }, { "pitch", 0.0 },
                { "kills", 2 }, { "deaths", 3 }, { "score", 600 }, { "weaponIndex", 0 },
                { "character", 1 }, { "stance", "crouch" }, { "respawnRemaining", 0.0 },
                { "inventory", new object[] { AuthorityInventory(0, 3, 17, 1) } }
            };
        }

        private static Dictionary<string, object> AuthorityResponse(Dictionary<string, object> self,
            int acceptedCommandId = 0, params object[] results)
        {
            Dictionary<string, object> remote = AuthorityPlayer("authority-remote");
            remote["x"] = 8.5; remote["hp"] = 42.0;
            remote["kills"] = 8; remote["deaths"] = 6; remote["score"] = 1600;
            return new Dictionary<string, object> {
                { "ok", true }, { "acceptedCommandId", acceptedCommandId }, { "commandResults", results },
                { "match", new Dictionary<string, object> {
                    { "id", "authority-match" }, { "players", new object[] { self, remote } },
                    { "drops", new object[0] }, { "remainingSeconds", 123.5 }, { "finished", false }
                } }
            };
        }

        private static void ApplyAuthorityFixture(GameForm form, Dictionary<string, object> response)
        {
            // Exercise production consumers directly; transport/ack processing belongs to UpdateNetworkMatch.
            Dictionary<string, object> match = NetObject(response, "match");
            form.ApplyNetworkPlayers(match);
            form.ApplyNetworkDeathmatch(response, match);
        }

        private static void TestAuthoritySnapshotParser()
        {
            MethodInfo parser = typeof(NativeServerClient).GetMethod("ParseRemotePlayers", BindingFlags.Static | BindingFlags.NonPublic);
            AuthorityCheck(parser != null, "production snapshot parser was not found");
            Dictionary<string, object> idOnly = AuthorityPlayer("authority-self");
            idOnly.Remove("userId");
            idOnly["id"] = "local-id-only";
            Dictionary<string, object> userId = AuthorityPlayer("authority-remote");
            userId["kills"] = 8; userId["deaths"] = 6;
            Dictionary<string, object> source = new Dictionary<string, object> { { "snapshots", new object[] { idOnly, userId } } };
            JavaScriptSerializer serializer = new JavaScriptSerializer();
            source = serializer.DeserializeObject(serializer.Serialize(source)) as Dictionary<string, object>;
            List<RemotePlayer> players = (List<RemotePlayer>)parser.Invoke(null, new object[] { source, "snapshots" });
            AuthorityCheck(players.Count == 2 && players[0].Id == "local-id-only" && players[1].Id == "authority-remote",
                "id-only local and userId snapshots must both retain identity");
            AuthorityCheck(players[0].Kills == 2 && players[0].Deaths == 3 && players[1].Kills == 8 && players[1].Deaths == 6,
                "snapshot parser lost remote K/D");
            AuthorityCheck(players[0].Hp == 73 && players[0].Armor == 19 && players[0].Score == 600 &&
                players[0].X == 5.25 && players[0].Y == 6.5, "snapshot parser lost combat/position fields");
            userId["id"] = "wrong-fallback";
            source["snapshots"] = new object[] { idOnly, userId };
            players = (List<RemotePlayer>)parser.Invoke(null, new object[] { source, "snapshots" });
            AuthorityCheck(players[1].Id == "authority-remote", "userId must take precedence over id");
        }

        private static void TestAuthorityEventDelivery(GameForm form)
        {
            AuthorityCheck(!form.AcceptMultiplayerEvent(new NativeWorldEvent { Type = "prop" }) &&
                !form.AcceptMultiplayerEvent(new NativeWorldEvent { Type = "window" }),
                "online deathmatch accepted a client-side cover mutation");
            form.deathmatchActive = false;
            form.online.LastEventSeq = 40;
            NativeWorldEvent socket = new NativeWorldEvent { Seq = 42, Type = "door", UserId = "authority-remote" };
            NativeWorldEvent poll = new NativeWorldEvent { Seq = 42, Type = "door", UserId = "authority-remote" };
            AuthorityCheck(form.AcceptMultiplayerEvent(socket), "first socket event was rejected");
            AuthorityCheck(form.online.LastEventSeq == 40, "socket delivery advanced the polling recovery cursor");
            AuthorityCheck(form.AcceptMultiplayerEvent(new NativeWorldEvent { Seq = 41, Type = "door", UserId = "authority-remote" }),
                "socket delivery prevented polling from recovering an earlier event");
            AuthorityCheck(!form.AcceptMultiplayerEvent(poll), "poll duplicated a socket event");
            AuthorityCheck(form.AcceptMultiplayerEvent(new NativeWorldEvent { Seq = 43, Type = "door", UserId = "authority-remote" }) &&
                !form.AcceptMultiplayerEvent(new NativeWorldEvent { Seq = 43, Type = "door", UserId = "authority-remote" }),
                "socket duplicated an event delivered by polling first");
            AuthorityCheck(!form.AcceptMultiplayerEvent(new NativeWorldEvent { Seq = 44, Type = "door", UserId = form.profile.UserId }),
                "self event was applied");
            AuthorityCheck(!form.AcceptMultiplayerEvent(new NativeWorldEvent { Seq = 44, Type = "door", UserId = "authority-remote" }),
                "self event was not recorded for sequence deduplication");
            AuthorityCheck(form.AcceptMultiplayerEvent(new NativeWorldEvent { Seq = 45, Type = "door" }), "server event was rejected");
            form.deathmatchActive = true;
            AuthorityCheck(!form.AcceptMultiplayerEvent(new NativeWorldEvent { Seq = 46, Type = "dm_kill", UserId = "authority-remote" }),
                "legacy deathmatch kill bypassed server authority");
            AuthorityCheck(form.online.LastEventSeq == 40, "event acceptance changed the poll cursor");
            form.deathmatchActive = false;
            form.online.LobbyCode = "ANOTHER";
            AuthorityCheck(form.AcceptMultiplayerEvent(poll), "sequence IDs leaked between lobbies");
            form.ResetNetworkMatch();
            AuthorityCheck(form.AcceptMultiplayerEvent(poll), "match reset retained event deduplication state");
        }

        private static void TestAuthorityStateAndRewards(GameForm form)
        {
            foreach (Weapon weapon in form.weapons) weapon.Owned = true;
            Dictionary<string, object> self = AuthorityPlayer(form.profile.UserId);
            Dictionary<string, object> result = new Dictionary<string, object> {
                { "id", 1 }, { "accepted", true }, { "hit", true }, { "headshot", true }, { "damage", 31.0 }
            };
            Dictionary<string, object> response = AuthorityResponse(self, 1, result);
            form.online.RemotePlayers["departed"] = new RemotePlayer { Id = "departed" };
            ApplyAuthorityFixture(form, response);
            AuthorityCheck(form.playerHp == 73 && form.armor == 19 && form.networkLifeId == 7 &&
                form.deathmatchDeaths == 3 && form.kills == 2 && form.score == 600 && form.points == 600,
                "authoritative HP/armor/life/K/D/score was not applied");
            AuthorityCheck(form.playerX == 5.25 && form.playerY == 6.5 && form.playerAngle == 1.25 &&
                form.deathmatchTimeRemaining == 123.5, "spawn or match clock was not applied");
            AuthorityCheck(form.weapons[0].Owned && form.weapons[0].Ammo == 3 && form.weapons[0].Reserve == 17 &&
                form.weapons[0].DamageUpgradeLevel == 1 && form.ammo == 3 && form.reserve == 17,
                "authoritative inventory/HUD was not applied");
            for (int i = 1; i < form.weapons.Length; i++)
                AuthorityCheck(!form.weapons[i].Owned, "weapon absent from authoritative inventory remained owned");
            AuthorityCheck(form.online.RemotePlayers.Count == 1 && !form.online.RemotePlayers.ContainsKey(form.profile.UserId),
                "snapshot retained self or departed remote");
            RemotePlayer remote = form.online.RemotePlayers["authority-remote"];
            AuthorityCheck(remote.Kills == 8 && remote.Deaths == 6 && remote.Score == 1600 && remote.Hp == 42,
                "authoritative remote K/D/score/HP was lost");
            int xp = Math.Max(1, (int)Math.Round(600 * form.content.XpPerScore));
            AuthorityCheck(form.runXp == xp && form.profile.DisplayTotalXp == xp && form.runDamageDealt == 31 &&
                form.hitMarkerTimer > 0 && form.headshotMarkerTimer > 0 && form.killMarkerTimer > 0,
                "first accepted response did not award XP/damage/hit/kill feedback");
            form.hitMarkerTimer = form.headshotMarkerTimer = form.killMarkerTimer = 0;
            ApplyAuthorityFixture(form, response);
            AuthorityCheck(form.runXp == xp && form.profile.DisplayTotalXp == xp && form.runDamageDealt == 31 &&
                form.kills == 2 && form.score == 600 && form.hitMarkerTimer == 0 &&
                form.headshotMarkerTimer == 0 && form.killMarkerTimer == 0,
                "replayed response duplicated XP, kill credit, damage, or feedback");
            result["id"] = 2; result["accepted"] = false; result["damage"] = 999.0;
            ApplyAuthorityFixture(form, AuthorityResponse(self, 2, result));
            AuthorityCheck(form.runDamageDealt == 31 && form.hitMarkerTimer == 0 && form.runXp == xp,
                "rejected command awarded damage, feedback, or XP");
            form.ApplyDeathmatchDamageToPlayer(999, false, remote.Username, 0);
            AuthorityCheck(form.playerHp == 73 && form.deathmatchDeaths == 3, "legacy damage changed authoritative health/deaths");
        }

        private static void SeedAuthorityOldActions(GameForm form)
        {
            form.fireHeld = form.adsHeld = form.playerSprinting = form.reloadAmmoCommitted = form.throwPendingRelease = true;
            form.adsAmount = 1;
            form.reloadTimer = form.reloadDuration = form.meleeTimer = form.meleeCooldown = form.throwTimer = form.throwDuration = 2;
            form.reloadWeaponIndex = 0;
            form.playerVelX = form.playerVelY = 3;
        }

        private static void CheckAuthorityActionsCancelled(GameForm form)
        {
            AuthorityCheck(!form.fireHeld && !form.adsHeld && !form.playerSprinting && !form.reloadAmmoCommitted &&
                !form.throwPendingRelease && form.adsAmount == 0 && form.reloadWeaponIndex == -1 &&
                form.reloadTimer == 0 && form.reloadDuration == 0 && form.meleeTimer == 0 &&
                form.meleeCooldown == 0 && form.throwTimer == 0 && form.throwDuration == 0 &&
                form.playerVelX == 0 && form.playerVelY == 0, "old-life combat action survived death/respawn");
        }

        private static void TestAuthorityLifeTransitions(GameForm form)
        {
            Dictionary<string, object> self = AuthorityPlayer(form.profile.UserId);
            ApplyAuthorityFixture(form, AuthorityResponse(self));
            form.CommitReloadAmmo(0);
            AuthorityCheck(form.ammo == 3 && form.weapons[0].Ammo == 3 && form.reserve == 17,
                "predicted reload granted ammo without server acceptance");
            SeedAuthorityOldActions(form);
            self["hp"] = 0.0; self["deaths"] = 4; self["respawnRemaining"] = 2.5;
            ApplyAuthorityFixture(form, AuthorityResponse(self));
            CheckAuthorityActionsCancelled(form);
            AuthorityCheck(form.playerHp == 0 && form.playerDownAnnounced && form.playerRespawnTimer == 2.5 &&
                form.deathmatchDeaths == 4, "authoritative death/respawn countdown was not applied");
            form.UpdateDeathmatch(10);
            AuthorityCheck(form.playerHp == 0 && form.networkLifeId == 7, "local timer resurrected an online player");
            SeedAuthorityOldActions(form);
            form.playerZ = form.playerVz = 2; form.stance = Stance.Prone;
            self["lifeId"] = 8; self["hp"] = 100.0; self["x"] = 9.25; self["y"] = 10.5;
            ApplyAuthorityFixture(form, AuthorityResponse(self));
            CheckAuthorityActionsCancelled(form);
            AuthorityCheck(form.networkLifeId == 8 && form.playerHp == 100 && !form.playerDownAnnounced &&
                form.playerRespawnTimer == 0 && form.playerX == 9.25 && form.playerY == 10.5 &&
                form.playerZ == 0 && form.playerVz == 0 && form.stance == Stance.Stand,
                "new-life spawn failed to reset movement/down state");
            form.playerX = 11; form.playerY = 12; form.fireHeld = true;
            ApplyAuthorityFixture(form, AuthorityResponse(self));
            AuthorityCheck(form.playerX == 11 && form.playerY == 12 && form.fireHeld, "same-life snapshot cancelled live movement/actions");
            self["forcePosition"] = true;
            ApplyAuthorityFixture(form, AuthorityResponse(self));
            AuthorityCheck(form.playerX == 9.25 && form.playerY == 10.5, "forced authoritative position was ignored");
        }

        private static void TestAuthorityPickups(GameForm form)
        {
            AuthorityCheck(form.weapons.Length > 1, "pickup fixture requires two weapons");
            Dictionary<string, object> self = AuthorityPlayer(form.profile.UserId);
            Dictionary<string, object> response = AuthorityResponse(self);
            Dictionary<string, object> match = NetObject(response, "match");
            match["drops"] = new object[] { new Dictionary<string, object> {
                { "id", "authority-drop" }, { "x", 5.25 }, { "y", 6.5 }, { "weaponIndex", 1 },
                { "ammo", 2 }, { "reserve", 11 }, { "upgradeLevel", 1 }, { "primary", true }, { "lifeSeconds", 45.0 }
            } };
            ApplyAuthorityFixture(form, response);
            form.networkMatchReady = false;
            form.UpdateDeathmatchWeaponPickups(0.1);
            AuthorityCheck(form.networkMatchCommands.Count == 0 && !form.weapons[1].Owned, "unready client requested/granted pickup");
            form.networkMatchReady = true;
            form.UpdateDeathmatchWeaponPickups(0.1);
            AuthorityCheck(!form.weapons[1].Owned && form.pickups.Count == 1 && form.networkMatchCommands.Count == 0,
                "proximity requested an incompatible weapon");
            AuthorityCheck(form.TryNetworkWeaponPickup(), "manual Use did not request the nearby weapon");
            AuthorityCheck(!form.weapons[1].Owned && form.pickups.Count == 1 && form.networkMatchCommands.Count == 1 &&
                form.ammo == 3 && form.score == 600, "manual pickup was granted/removed before accepted response");
            Dictionary<string, object> command = form.networkMatchCommands[0];
            AuthorityCheck(NetText(command, "type") == "pickup" && NetText(command, "dropId") == "authority-drop" &&
                NetInt(command, "lifeId") == 7 && NetBool(command, "replace") && NetInt(command, "replaceWeaponIndex", -1) == 0,
                "pickup command lost drop, life or active replacement identity");
            form.networkPickupAttempts["authority-drop"] = double.MaxValue;
            form.UpdateDeathmatchWeaponPickups(0.1);
            AuthorityCheck(form.networkMatchCommands.Count == 1, "pending pickup was immediately queued twice");
            response["acceptedCommandId"] = NetInt(command, "id");
            response["commandResults"] = new object[] { new Dictionary<string, object> {
                { "id", NetInt(command, "id") }, { "accepted", false }
            } };
            ApplyAuthorityFixture(form, response);
            AuthorityCheck(!form.weapons[1].Owned && form.pickups.Count == 1, "rejected pickup granted inventory");
            AuthorityCheck(form.TryNetworkWeaponPickup(), "manual pickup could not retry after rejection");
            int retryId = form.networkManualPickupCommand;
            self["inventory"] = new object[] { AuthorityInventory(0, 3, 17, 1), AuthorityInventory(1, 2, 11, 1) };
            match["drops"] = new object[0];
            response["acceptedCommandId"] = retryId;
            response["commandResults"] = new object[] { new Dictionary<string, object> {
                { "id", retryId }, { "accepted", true }
            } };
            ApplyAuthorityFixture(form, response);
            AuthorityCheck(form.weapons[1].Owned && form.weapons[1].Ammo == 2 && form.weapons[1].Reserve == 11 &&
                form.weapons[1].DamageUpgradeLevel == 1 && form.pickups.Count == 0 && form.weaponIndex == 1 &&
                form.networkManualPickupCommand == 0, "accepted pickup snapshot/active weapon was not applied");
        }

        private static void TestAuthorityHostFinish(GameForm form)
        {
            form.deathmatchTimeRemaining = 0;
            form.kills = DeathmatchScoreLimit;
            form.UpdateDeathmatch(10);
            AuthorityCheck(!form.gameOver && form.running && !form.matchScoreboardOpen &&
                !form.deathmatchPlacementRewardsApplied, "host locally finished/awarded an authoritative match");
            Dictionary<string, object> self = AuthorityPlayer(form.profile.UserId);
            Dictionary<string, object> response = AuthorityResponse(self);
            Dictionary<string, object> match = NetObject(response, "match");
            match["finished"] = true; match["winner"] = "AuthorityTwo"; match["remainingSeconds"] = 0.0;
            // EndRun may save this temporary profile; its empty run ID prevents FinishServerRun networking.
            AuthorityCheck(string.IsNullOrEmpty(form.currentRunId), "finish fixture must never submit a server run");
            ApplyAuthorityFixture(form, response);
            int xp = form.runXp;
            AuthorityCheck(form.gameOver && !form.running && form.paused && form.matchScoreboardOpen &&
                form.deathmatchPlacementRewardsApplied && form.profile.GamesPlayed == 1 &&
                form.score == 600 && form.points == 600 && form.message.Contains("AuthorityTwo"),
                "server finish flags/winner/score were not applied");
            ApplyAuthorityFixture(form, response);
            AuthorityCheck(form.profile.GamesPlayed == 1 && form.runXp == xp && form.score == 600 &&
                form.currentRunId == "", "duplicate finish repeated settlement or rewards");
        }

        private static void TestAuthorityPendingShots(GameForm form)
        {
            Dictionary<string, object> self = AuthorityPlayer(form.profile.UserId);
            ApplyAuthorityFixture(form, AuthorityResponse(self));
            form.QueueNetworkFire(0.5, 0);
            AuthorityCheck(form.networkMatchCommands.Count == 1 && NetInt(form.networkMatchCommands[0], "lifeId") == 7,
                "fire command was not tied to its originating life");
            ApplyAuthorityFixture(form, AuthorityResponse(self));
            AuthorityCheck(form.ammo == 2, "same-life pending shot was not preserved during ammo reconciliation");
            ApplyAuthorityFixture(form, AuthorityResponse(self));
            AuthorityCheck(form.ammo == 2, "snapshot replay subtracted pending shot twice");
            self["lifeId"] = 8;
            self["inventory"] = new object[] { AuthorityInventory(0, 3, 17, 1) };
            ApplyAuthorityFixture(form, AuthorityResponse(self));
            AuthorityCheck(form.networkLifeId == 8 && form.ammo == 3 && form.weapons[0].Ammo == 3,
                "pending fire from the old life consumed the respawned loadout");
        }

        private static void TestAuthorityMeleeFeedback(GameForm form)
        {
            foreach (WorldProp prop in form.worldProps)
            {
                double hp = prop.Hp; bool destroyed = prop.Destroyed;
                form.DamageProp(prop, 100000);
                AuthorityCheck(prop.Hp == hp && prop.Destroyed == destroyed, "online deathmatch cover diverged from server geometry");
            }
            form.zombies.Clear(); form.message = "Awaiting authority";
            form.playerHp = 100; form.meleeCooldown = 0;
            form.reloadTimer = 1; form.reloadWeaponIndex = 0;
            form.MeleeAttack();
            AuthorityCheck(form.networkMatchCommands.Count == 1 &&
                NetText(form.networkMatchCommands[0], "type") == "melee" &&
                form.meleeTimer > 0 && form.reloadTimer == 0 && form.reloadWeaponIndex == -1,
                "network melee failed to queue, animate or cancel reload");
            AuthorityCheck(form.message == "Awaiting authority",
                "network melee declared a miss before the server replied");
        }
    }
}
