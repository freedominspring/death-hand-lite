using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Threading;

namespace DeadSignalNative
{
    internal sealed partial class GameForm
    {
        private readonly List<Dictionary<string, object>> networkMatchCommands = new List<Dictionary<string, object>>();
        private readonly Dictionary<string, double> networkPickupAttempts = new Dictionary<string, double>();
        private int networkCommandId;
        private int networkMatchGeneration;
        private int networkLifeId = -1;
        private int networkAwardedScore;
        private int networkResultId;
        private bool networkMatchBusy;
        private bool networkMatchReady;
        private double networkMatchTimer;
        private DateTime networkMatchReceived;
        private string networkMatchKey = "";
        private string deathmatchWinner = "";
        private int networkManualPickupCommand, networkManualPickupWeapon = -1, networkManualPickupLife, networkManualPickupSource;

        private bool NetworkMatchActive
        {
            get { return online.InLobby && running && !splitScreenActive && !IsExplorationSmp(); }
        }

        private bool NetworkDeathmatchActive
        {
            get { return NetworkMatchActive && deathmatchActive; }
        }

        private void ResetNetworkMatch()
        {
            ResetDeathmatchKillCams();
            ResetThirdPersonNetwork();
            networkMatchGeneration++;
            networkMatchBusy = false;
            networkMatchReady = false;
            networkMatchKey = "";
            deathmatchWinner = "";
            networkMatchTimer = 0;
            networkCommandId = networkResultId = networkAwardedScore = 0;
            networkLifeId = -1;
            networkManualPickupCommand = 0;
            networkManualPickupWeapon = -1;
            networkMatchCommands.Clear();
            networkPickupAttempts.Clear();
            receivedWorldEvents.Clear();
            receivedWorldEventOrder.Clear();
            ResetCoopNetworkState();
        }

        private bool NetworkCombatReady()
        {
            return !NetworkDeathmatchActive || (networkMatchReady &&
                (DateTime.UtcNow - networkMatchReceived).TotalSeconds < 3 && networkMatchCommands.Count < 120);
        }

        private void QueueNetworkCommand(Dictionary<string, object> command)
        {
            if (!NetworkMatchActive || command == null || networkMatchCommands.Count >= 128) return;
            command["id"] = ++networkCommandId;
            networkMatchCommands.Add(command);
            networkMatchTimer = 0;
        }

        private void QueueNetworkFire(double yaw, double viewPitch)
        {
            RecordThirdPersonFire();
            if (!NetworkDeathmatchActive) return;
            QueueNetworkCommand(new Dictionary<string, object> {
                { "type", "fire" }, { "weaponIndex", weaponIndex },
                { "angle", yaw }, { "pitch", viewPitch / Math.Max(1, RenderHeight) },
                { "ads", adsAmount > 0.5 }, { "lifeId", networkLifeId }
            });
        }

        private void UpdateNetworkMatch(double dt)
        {
            if (!NetworkMatchActive) return;
            string key = online.LobbyCode + ":" + online.StartNonce;
            if (networkMatchKey != key)
            {
                ResetNetworkMatch();
                networkMatchKey = key;
                QueueNetworkCommand(new Dictionary<string, object> {
                    { "type", "join" }, { "primary", NormalizeDeathmatchPrimaryIndex(deathmatchWeaponAIndex) },
                    { "sidearm", NormalizeDeathmatchSidearmIndex(deathmatchWeaponBIndex) },
                    { "runId", currentRunId ?? "" }
                });
                CombatClass selected = deployedClasses[0];
                if (selected != null) networkMatchCommands[networkMatchCommands.Count - 1]["classId"] = selected.Id;
            }
            networkMatchTimer -= dt;
            if (networkMatchBusy || networkMatchTimer > 0) return;
            networkMatchTimer = 0.10;
            Dictionary<string, object> snapshot = new Dictionary<string, object> {
                { "x", playerX }, { "y", playerY }, { "angle", playerAngle }, { "pitch", pitch },
                { "hp", playerHp }, { "armor", armor }, { "score", score }, { "kills", kills },
                { "lifeId", networkLifeId },
                { "deaths", deathmatchActive ? deathmatchDeaths : runDeaths }, { "weaponIndex", weaponIndex },
                { "stance", stance == Stance.Prone ? "prone" : stance == Stance.Crouch ? "crouch" : "stand" },
                { "character", profile.Character }, { "runId", currentRunId ?? "" }
            };
            snapshot["presentation"] = CaptureThirdPersonNetwork();
            object[] commands = new object[networkMatchCommands.Count];
            for (int i = 0; i < commands.Length; i++) commands[i] = networkMatchCommands[i];
            Dictionary<string, object> coopState = deathmatchActive ? null : CaptureCoopState();
            object[] coopCommands = deathmatchActive ? new object[0] : CaptureCoopCommands();
            int generation = networkMatchGeneration;
            string lobby = online.LobbyCode, matchId = online.StartNonce;
            int commandSeq = networkCommandId;
            networkMatchBusy = true;
            ThreadPool.QueueUserWorkItem(delegate
            {
                Dictionary<string, object> result;
                try { result = serverClient.ExchangeMultiplayerMatch(lobby, matchId, snapshot, commands, commandSeq, coopState, coopCommands); }
                catch (Exception ex) { result = new Dictionary<string, object> { { "ok", false }, { "error", ex.Message } }; }
                RunOnUi(delegate {
                    if (generation != networkMatchGeneration || key != networkMatchKey || !NetworkMatchActive) return;
                    networkMatchBusy = false;
                    if (!NetBool(result, "ok"))
                    {
                        onlineMessage = "Match connection: " + NetText(result, "error", "retrying");
                        networkMatchTimer = 0.5;
                        return;
                    }
                    Dictionary<string, object> match = NetObject(result, "match");
                    if (match == null || NetText(match, "id") != matchId) return;
                    networkMatchReceived = DateTime.UtcNow;
                    networkMatchReady = !deathmatchActive;
                    foreach (Dictionary<string, object> participant in NetObjects(NetValue(match, "players")))
                    {
                        if (NetText(participant, "userId") == profile.UserId) ApplyNetworkCombatClass(participant);
                        if (NetText(participant, "userId") == profile.UserId && NetInt(participant, "lifeId") > 0)
                            networkMatchReady = true;
                    }
                    foreach (Dictionary<string, object> commandResult in NetObjects(NetValue(result, "commandResults")))
                        if (NetInt(commandResult, "id") == 1 && !NetBool(commandResult, "accepted"))
                        {
                            networkMatchReady = false;
                            onlineMessage = "Match join failed: " + NetText(commandResult, "reason", "class rejected");
                            SetMessage(onlineMessage, 5);
                        }
                    int ack = NetInt(result, "acceptedCommandId", 0);
                    networkMatchCommands.RemoveAll(delegate(Dictionary<string, object> c) { return NetInt(c, "id") <= ack; });
                    ApplyNetworkPlayers(match);
                    if (deathmatchActive) ApplyNetworkDeathmatch(result, match);
                    else ApplyCoopExchange(result);
                });
            });
        }

        private void ApplyNetworkPlayers(Dictionary<string, object> match)
        {
            HashSet<string> present = new HashSet<string>();
            foreach (Dictionary<string, object> p in NetObjects(NetValue(match, "players")))
            {
                string id = NetText(p, "userId");
                if (id.Length == 0 || id == profile.UserId) continue;
                present.Add(id);
                RemotePlayer remote = new RemotePlayer();
                remote.Id = id; remote.Username = NetText(p, "username");
                remote.LifeId = NetInt(p, "lifeId");
                remote.X = NetNumber(p, "x"); remote.Y = NetNumber(p, "y");
                remote.Angle = NetNumber(p, "angle"); remote.Pitch = NetNumber(p, "pitch");
                remote.Hp = NetNumber(p, "hp"); remote.Armor = NetNumber(p, "armor");
                remote.Kills = NetInt(p, "kills"); remote.Deaths = NetInt(p, "deaths");
                remote.Score = NetInt(p, "score"); remote.WeaponIndex = NetInt(p, "weaponIndex");
                remote.Character = NetInt(p, "character"); remote.Stance = NetText(p, "stance", "stand");
                remote.LastSeen = DateTime.UtcNow;
                ThirdPersonNetworkPacket.Attach(remote, p);
                lock (onlineLock) online.RemotePlayers[id] = remote;
            }
            lock (onlineLock)
            {
                List<string> removed = new List<string>();
                foreach (string id in online.RemotePlayers.Keys) if (!present.Contains(id)) removed.Add(id);
                foreach (string id in removed) { online.RemotePlayers.Remove(id); remoteThirdPerson.Remove(id); }
            }
        }

        private void ApplyNetworkDeathmatch(Dictionary<string, object> response, Dictionary<string, object> match)
        {
            Dictionary<string, object> self = null;
            foreach (Dictionary<string, object> p in NetObjects(NetValue(match, "players")))
                if (NetText(p, "userId") == profile.UserId) self = p;
            if (self == null) return;
            ApplyNetworkCombatClass(self);
            int life = NetInt(self, "lifeId");
            double hp = NetNumber(self, "hp");
            bool respawned = life != networkLifeId;
            if (respawned)
            {
                deathmatchKillCams[0] = null;
                networkManualPickupCommand = 0;
                networkLifeId = life;
                playerX = NetNumber(self, "x"); playerY = NetNumber(self, "y");
                playerAngle = NetNumber(self, "angle", playerAngle);
                playerZ = playerVz = playerVelX = playerVelY = 0;
                stance = Stance.Stand;
                CancelNetworkCombatActions();
            }
            else if (NetBool(self, "forcePosition"))
            {
                playerX = NetNumber(self, "x"); playerY = NetNumber(self, "y");
            }
            if (hp < playerHp && !respawned)
            {
                RecordRunDamageTaken(playerHp - hp);
                AddDeathmatchDamageCue(playerHp - hp, false, NetText(self, "lastAttacker", "Enemy"), -1);
                audio.Play("playerhit");
                AddMeleeScreenShake(3.3);
            }
            if (hp <= 0 && playerHp > 0)
            {
                string killerId = NetText(self, "killerUserId");
                BeginDeathmatchKillCam(1, NetText(self, "killerUsername", NetText(self, "lastAttacker")),
                    killerId.Length > 0 ? "net:" + killerId : "", NetInt(self, "killerLifeId", -1),
                    NetInt(self, "killerWeaponIndex", -1), NetText(self, "killerAttack"));
                CancelNetworkCombatActions();
            }
            playerHp = hp;
            armor = NetNumber(self, "armor");
            playerDownAnnounced = hp <= 0;
            playerRespawnTimer = hp <= 0 ? Math.Max(0.05, NetNumber(self, "respawnRemaining", 3)) : 0;
            int newKills = NetInt(self, "kills");
            if (newKills > kills) { killMarkerTimer = 0.45; audio.Play("kill"); }
            kills = newKills;
            deathmatchDeaths = NetInt(self, "deaths");
            score = NetInt(self, "score");
            points = score;
            if (score > networkAwardedScore)
            {
                AwardExperience(Math.Max(1, (int)Math.Round((score - networkAwardedScore) * content.XpPerScore)));
                networkAwardedScore = score;
            }
            deathmatchTimeRemaining = Math.Max(0, NetNumber(match, "remainingSeconds"));
            foreach (Weapon weapon in weapons) weapon.Owned = false;
            foreach (Dictionary<string, object> w in NetObjects(NetValue(self, "inventory")))
            {
                int index = NetInt(w, "weaponIndex", -1);
                if (index < 0 || index >= weapons.Length) continue;
                Weapon weapon = weapons[index];
                weapon.Owned = true;
                weapon.Ammo = ClampInt(NetInt(w, "ammo"), 0, weapon.MagSize);
                weapon.Reserve = Math.Max(0, NetInt(w, "reserve"));
                weapon.DamageUpgradeLevel = ClampInt(NetInt(w, "upgradeLevel"), 0, WeaponDamageUpgradeMaxLevel);
                weapon.RedDotEquipped = NetBool(w, "redDot");
                // Preserve already-predicted shots newer than this acknowledged snapshot.
                foreach (Dictionary<string, object> pending in networkMatchCommands)
                    if (NetText(pending, "type") == "fire" && NetInt(pending, "weaponIndex") == index &&
                        NetInt(pending, "lifeId", -1) == networkLifeId)
                        weapon.Ammo = Math.Max(0, weapon.Ammo - 1);
            }
            if (respawned || weaponIndex < 0 || weaponIndex >= weapons.Length || !weapons[weaponIndex].Owned)
                weaponIndex = ClampInt(NetInt(self, "weaponIndex"), 0, weapons.Length - 1);
            ammo = weapons[weaponIndex].Ammo; reserve = weapons[weaponIndex].Reserve;
            ApplyNetworkDrops(match);
            foreach (Dictionary<string, object> result in NetObjects(NetValue(response, "commandResults")))
            {
                int id = NetInt(result, "id");
                if (id <= networkResultId) continue;
                networkResultId = id;
                if (id == networkManualPickupCommand)
                {
                    if (NetBool(result, "accepted") && hp > 0 && networkLifeId == networkManualPickupLife &&
                        networkManualPickupWeapon >= 0 && weapons[networkManualPickupWeapon].Owned)
                    {
                        if (weaponIndex == networkManualPickupSource || !weapons[weaponIndex].Owned ||
                            weaponIndex == networkManualPickupWeapon)
                        {
                            weaponIndex = networkManualPickupWeapon;
                            ammo = weapons[weaponIndex].Ammo; reserve = weapons[weaponIndex].Reserve;
                            CancelDeathmatchPickupActions();
                        }
                        audio.Play("pickup");
                        SetMessage("Picked up " + weapons[networkManualPickupWeapon].Name, 1);
                    }
                    else if (!NetBool(result, "accepted")) SetMessage(NetText(result, "reason", "Weapon unavailable"), 1.2);
                    networkManualPickupCommand = 0;
                }
                if (NetBool(result, "accepted") && NetBool(result, "hit"))
                {
                    hitMarkerTimer = 0.18;
                    bool headshot = NetBool(result, "headshot");
                    if (headshot) { runHeadshots++; headshotMarkerTimer = 0.34; audio.PlayBoosted("headshot", 120); }
                    RemotePlayer target;
                    if (online.RemotePlayers.TryGetValue(NetText(result, "targetUserId"), out target))
                    {
                        SpawnImpact("blood", target.X, target.Y, headshot ? 0.64 : 0.42, headshot ? 0.62 : 0.48, headshot ? 3 : 2);
                        AddFloater(target.X, target.Y, headshot ? "HEAD HIT" : "HIT", headshot ? HtmlGold() : HtmlDanger());
                    }
                    RecordRunDamageDealt(NetNumber(result, "damage"));
                }
            }
            if (NetBool(match, "finished") && !gameOver)
            {
                deathmatchWinner = NetText(match, "winner");
                foreach (Dictionary<string, object> p in NetObjects(NetValue(match, "players")))
                    if (NetText(p, "userId") == deathmatchWinner) { deathmatchWinner = NetText(p, "username"); break; }
                deathmatchPlacementRewardsApplied = true;
                matchScoreboardOpen = true;
                EndRun();
                SetMessage("Match complete: " + (string.IsNullOrEmpty(deathmatchWinner) ? "Draw" : deathmatchWinner), 999);
            }
        }

        private void CancelNetworkCombatActions()
        {
            fireHeld = false; adsHeld = false; adsAmount = 0; playerSprinting = false;
            reloadTimer = reloadDuration = meleeTimer = meleeCooldown = throwTimer = throwDuration = 0;
            reloadWeaponIndex = -1; reloadAmmoCommitted = false; throwPendingRelease = false;
            playerVelX = playerVelY = 0;
        }

        private void ApplyNetworkDrops(Dictionary<string, object> match)
        {
            pickups.RemoveAll(delegate(Pickup p) { return p.Kind == PickupKind.Weapon; });
            foreach (Dictionary<string, object> d in NetObjects(NetValue(match, "drops")))
            {
                int index = NetInt(d, "weaponIndex", -1);
                if (index < 0 || index >= weapons.Length) continue;
                Pickup p = new Pickup(NetNumber(d, "x"), NetNumber(d, "y"), PickupKind.Weapon);
                p.DropId = NetText(d, "id"); p.WeaponIndex = index;
                p.WeaponAmmo = NetInt(d, "ammo"); p.WeaponReserve = NetInt(d, "reserve");
                p.WeaponUpgradeLevel = NetInt(d, "upgradeLevel");
                p.PrimaryWeapon = NetBool(d, "primary"); p.Life = NetNumber(d, "lifeSeconds", 45);
                pickups.Add(p);
            }
            pickupSpatialDirty = true;
        }

        private void UpdateNetworkDeathmatchPickups(double dt)
        {
            if (playerHp <= 0 || !networkMatchReady) return;
            double now = clock.Elapsed.TotalSeconds;
            for (int i = 0; i < pickups.Count; i++)
            {
                Pickup p = pickups[i];
                if (p.Kind != PickupKind.Weapon || string.IsNullOrEmpty(p.DropId) ||
                    p.WeaponIndex < 0 || p.WeaponIndex >= weapons.Length || !weapons[p.WeaponIndex].Owned ||
                    weapons[p.WeaponIndex].Reserve >= Math.Max(weapons[p.WeaponIndex].StartReserve, weapons[p.WeaponIndex].MagSize * 8) ||
                    p.WeaponAmmo + p.WeaponReserve <= 0 ||
                    DistanceSquared(playerX, playerY, p.X, p.Y) > 0.76 * 0.76 ||
                    !HasLineOfSight(playerX, playerY, p.X, p.Y)) continue;
                double retry;
                if (networkPickupAttempts.TryGetValue(p.DropId, out retry) && now < retry) continue;
                networkPickupAttempts[p.DropId] = now + 1;
                QueueNetworkCommand(new Dictionary<string, object> { { "type", "pickup" }, { "dropId", p.DropId }, { "lifeId", networkLifeId } });
            }
            if (networkPickupAttempts.Count > 256) networkPickupAttempts.Clear();
        }

        private bool TryNetworkWeaponPickup()
        {
            if (!NetworkDeathmatchActive || !NetworkCombatReady() || playerHp <= 0) return false;
            if (networkManualPickupCommand > 0) return true;
            Pickup nearest = NearestDeathmatchDrop(playerX, playerY, 1.65);
            if (nearest == null) return false;
            QueueNetworkCommand(new Dictionary<string, object> { { "type", "pickup" }, { "dropId", nearest.DropId },
                { "lifeId", networkLifeId }, { "replace", true }, { "replaceWeaponIndex", weaponIndex } });
            networkManualPickupCommand = networkCommandId;
            networkManualPickupWeapon = nearest.WeaponIndex;
            networkManualPickupSource = weaponIndex;
            networkManualPickupLife = networkLifeId;
            SetMessage("Picking up " + DeathmatchDropWeaponName(nearest), 0.8);
            return true;
        }

        internal static object NetValue(Dictionary<string, object> source, string key)
        {
            object value;
            return source != null && source.TryGetValue(key, out value) ? value : null;
        }
        internal static Dictionary<string, object> NetObject(Dictionary<string, object> source, string key)
        { return NetValue(source, key) as Dictionary<string, object>; }
        internal static string NetText(Dictionary<string, object> source, string key, string fallback = "")
        { object value = NetValue(source, key); return value == null ? fallback : Convert.ToString(value, CultureInfo.InvariantCulture); }
        internal static double NetNumber(Dictionary<string, object> source, string key, double fallback = 0)
        {
            double value;
            return double.TryParse(NetText(source, key), NumberStyles.Float, CultureInfo.InvariantCulture, out value) &&
                !double.IsNaN(value) && !double.IsInfinity(value) ? value : fallback;
        }
        internal static int NetInt(Dictionary<string, object> source, string key, int fallback = 0)
        { return (int)Math.Max(int.MinValue, Math.Min(int.MaxValue, NetNumber(source, key, fallback))); }
        internal static bool NetBool(Dictionary<string, object> source, string key)
        { return string.Equals(NetText(source, key), "true", StringComparison.OrdinalIgnoreCase); }
        internal static IEnumerable<Dictionary<string, object>> NetObjects(object value)
        {
            IEnumerable items = value as IEnumerable;
            if (items == null || value is string) yield break;
            foreach (object item in items) { Dictionary<string, object> row = item as Dictionary<string, object>; if (row != null) yield return row; }
        }
    }

    internal sealed partial class NativeServerClient
    {
        public Dictionary<string, object> ExchangeMultiplayerMatch(string lobby, string matchId,
            Dictionary<string, object> snapshot, object[] commands, int commandSeq,
            Dictionary<string, object> coopState, object[] coopCommands)
        {
            Dictionary<string, object> payload = IdentityPayload();
            payload["lobbyCode"] = lobby; payload["matchId"] = matchId;
            payload["startNonce"] = matchId;
            payload["snapshot"] = snapshot; payload["commands"] = commands; payload["commandSeq"] = commandSeq;
            payload["runId"] = snapshot.ContainsKey("runId") ? snapshot["runId"] : "";
            if (coopState != null) payload["coopState"] = coopState;
            payload["coopCommands"] = coopCommands;
            return Post("/api/native/session/match", payload);
        }
    }
}

