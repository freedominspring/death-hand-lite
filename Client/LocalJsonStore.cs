using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Web.Script.Serialization;

namespace DeadSignalNative
{
    internal static class LocalJsonStore
    {
        public const string LocalRunPrefix = "local-run-";
        private const decimal GoldCap = 21000000m;
        private const long GoldUnitScale = 100000000L;
        private const decimal PowerUnitScale = 1000000m;
        private const int MiningBlockMinutes = 10;
        private const int HalvingIntervalBlocks = 210000;
        private const int PinkPistolSupply = 5;
        private const decimal PinkPistolPriceGold = 1000m;
        private const int RedPistolSupply = 1000;
        private const decimal RedPistolPriceGold = 250m;
        private const int TransferFeeRateBasisPoints = 25;
        private const int TransferFeeSmallTransferCapBasisPoints = 200;
        private const decimal TransferFeeBaseGold = 0.01m;
        private const decimal TransferFeeMaxGold = 25m;
        private const decimal CardTransferFeeFallbackGold = 100m;
        private const int CardFeeMinRateBasisPoints = 2;
        private const int CardFeeMaxRateBasisPoints = 20;
        private const long CardFeeCurveScale = 1000000L;
        private const decimal CardFeeMaxGold = 5m;
        private const double XpPerScore = 0.5;
        private static readonly object Gate = new object();

        internal static Dictionary<string, object> ExportLiteState()
        {
            lock (Gate) { return LoadRoot(); }
        }

        internal static void ImportLiteState(Dictionary<string, object> incoming, IEnumerable<string> names, bool all)
        {
            lock (Gate)
            {
                object rawUsers, rawRuns;
                if (!incoming.TryGetValue("users", out rawUsers) || !(rawUsers is Dictionary<string, object>)
                    || !incoming.TryGetValue("runs", out rawRuns) || !(rawRuns is IEnumerable) || rawRuns is string)
                    throw new InvalidDataException("Save has invalid career data.");
                if (all)
                {
                    decimal total = DecimalValue(incoming, "totalMinedGold", 0m);
                    if (total < 0 || total > GoldCap) throw new InvalidDataException("Invalid amount of mined GOLD.");
                    var serials = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                    decimal walletTotal = 0;
                    foreach (object row in Object(incoming, "users").Values)
                    {
                        var profile = row as Dictionary<string, object>;
                        if (profile == null) throw new InvalidDataException("Invalid wallet record.");
                        decimal balance = DecimalValue(profile, "gold", 0m);
                        if (balance < 0) throw new InvalidDataException("Invalid wallet balance.");
                        walletTotal += balance;
                        foreach (object value in List(profile, "cards"))
                        {
                            var card = value as Dictionary<string, object>;
                            if (card == null) throw new InvalidDataException("Invalid card record.");
                            string type = CanonicalCardId(StringValue(card, "cardId", ""));
                            int serial = IntValue(card, "serial", IntValue(card, "serialNumber", 0));
                            NativeCardInfo def = LocalCardDefinition(type);
                            if (def == null || serial < 1 || serial > def.TotalSupply || !serials.Add(type + ":" + serial))
                                throw new InvalidDataException("Invalid or duplicated card serial.");
                        }
                    }
                    if (walletTotal > GoldCap) throw new InvalidDataException("Wallet total exceeds the supply cap.");
                    SaveRoot(incoming);
                    return;
                }
                Dictionary<string, object> local = LoadRoot();
                var wanted = new HashSet<string>(names, StringComparer.OrdinalIgnoreCase);
                Dictionary<string, object> users = Object(local, "users");
                foreach (string name in wanted)
                {
                    string key = UserKey(name);
                    if (users.ContainsKey(key)) throw new InvalidOperationException("A selected profile's local career already exists.");
                    object value;
                    if (!Object(incoming, "users").TryGetValue(key, out value)) continue;
                    var user = value as Dictionary<string, object>;
                    if (user == null) throw new InvalidDataException("Invalid profile career.");
                    var copy = new Dictionary<string, object>(user);
                    copy["gold"] = "0"; copy["cards"] = new List<object>(); copy["miners"] = new List<object>();
                    copy["miningBlocksMined"] = 0; copy["miningGoldEarned"] = "0";
                    users[key] = copy;
                }
                List<object> runs = List(local, "runs");
                foreach (object value in (IEnumerable)rawRuns)
                {
                    var run = value as Dictionary<string, object>;
                    if (run == null) throw new InvalidDataException("Invalid match record.");
                    if (wanted.Contains(StringValue(run, "username", ""))) runs.Add(run);
                }
                SaveRoot(local);
            }
        }

        internal static void RunLiteEconomySelfTest()
        {
            string previous = Profile.TestDataDirectory;
            Profile.TestDataDirectory = Path.Combine(Path.GetTempPath(), "death-hand-lite-test-" + Guid.NewGuid().ToString("N"));
            try
            {
                Profile one = Profile.CreateNew("Lite Test One", "");
                Profile two = Profile.CreateNew("Lite Test Two", "");
                NativeMinerInfo miner = Catalog()[0];
                string id = StartRun(one, "bunker", "horde_survival");
                int score = miner.PriceScorePoints + 21;
                if (FinishRun(two, id, score, 1, 1, 30, "", "bunker", "horde_survival").Ok)
                    throw new InvalidOperationException("Run ownership bypass.");
                if (!FinishRun(one, id, score, 1, 1, 30, "", "bunker", "horde_survival").Ok ||
                    !FinishRun(one, id, score, 1, 1, 30, "", "bunker", "horde_survival").AlreadyCredited ||
                    EconomyState(one).Economy.ScorePoints != score || EconomyState(two).Economy.ScorePoints != 0)
                    throw new InvalidOperationException("Private score credit is not exact.");
                if (BuyMiner(one, miner.MinerId).Ok || !ActivateLiteFarmCrew(one).Ok ||
                    !BuyMiner(one, miner.MinerId).Ok || EconomyState(one).Economy.ScorePoints != 21)
                    throw new InvalidOperationException("Lite crew/miner requirement failed.");
                var state = LoadRoot();
                state["lastMiningAt"] = DateTime.UtcNow.AddMinutes(-21).ToString("o", CultureInfo.InvariantCulture);
                SaveRoot(state);
                EconomyState(one);
                state = LoadRoot();
                if (LongValue(state, "blockHeight", 0) != 2 ||
                    DecimalValue(EnsureUser(state, one), "gold", 0m) != 100m ||
                    DecimalValue(EnsureUser(state, two), "gold", 0m) != 0m)
                    throw new InvalidOperationException("Lite mining catch-up failed.");
                LiteAchievements.Save(one.ProfileId, new[] { "lights-out" });
                var bots = new[] { new DeathmatchBot { Username = "Test Agent", Kills = 9, Score = 900, Headshots = 2 } };
                RecordLiteBotResults(id, "bunker", "horde_survival", 1, bots);
                RecordLiteBotResults(id, "bunker", "horde_survival", 1, bots);
                int startingRank = Profile.TotalXpForLevel(2);
                var stableBot = new DeathmatchBot { Username = LiteBotCareer.Roster[0], Kills = 2,
                    MatchCareerXp = startingRank, OfflineMastery = new CombatProgression() };
                stableBot.OfflineMastery.AddWeaponXp("bunker_shotgun", 50);
                stableBot.OfflineMastery.AddPerkXp("quick_hands", 30);
                RecordLiteBotResults(id, "bunker", "horde_survival", 1, new[] { stableBot });
                RecordLiteBotResults(id, "bunker", "horde_survival", 1, new[] { stableBot });
                LiteBotCareer reloaded = LoadLiteBotCareers()[0];
                if (reloaded.Xp != startingRank || reloaded.Kills != 2 ||
                    reloaded.Progress.GetWeaponXp("bunker_shotgun") != 50 ||
                    reloaded.Progress.GetPerkXp("quick_hands") != 30 ||
                    LiteBotCareer.Choose(1, 1, 3, i => i != 0, i => i == 2 ? 10 : 1) != 1 ||
                    LiteBotCareer.Choose(1, 10, 3, i => i != 0, i => i == 2 ? 10 : 1) != 2)
                    throw new InvalidOperationException("Offline bot profile loadout/XP did not round-trip exactly once.");
                List<LeaderboardRow> all = Leaderboard(one, "global").Leaderboard;
                string botName = "Test Agent [Bot]";
                LeaderboardRow row = all.Find(entry => entry.Username == botName);
                if (row == null || !row.IsBot || row.Kills != 9 || row.Runs != 1 ||
                    all.Find(entry => entry.Username == two.Username) == null ||
                    Leaderboard(one, "humans").Leaderboard.Exists(entry => entry.IsBot) ||
                    Leaderboard(one, "weekly-humans").Leaderboard.Exists(entry => entry.IsBot) ||
                    PlayerRuns(one, botName, 30).PlayerRuns.Count != 1)
                    throw new InvalidOperationException("Lite leaderboard filter or bot run history failed.");
                LeaderboardRow botPublic = PlayerRuns(one, botName, 30).LeaderboardPlayer;
                if (botPublic.Headshots != 2 || botPublic.ZombiesRuns != 1 ||
                    !botPublic.Achievements.Exists(award => award.Id == "lights-out") ||
                    !PlayerRuns(two, one.Username, 30).LeaderboardPlayer.Achievements.Exists(award => award.Id == "lights-out") ||
                    PlayerRuns(one, two.Username, 30).LeaderboardPlayer.Achievements.Count != 0)
                    throw new InvalidOperationException("Public profile stats or achievement isolation failed.");
                Console.WriteLine("Lite run ownership, idempotent rewards, crew, and mining catch-up passed.");
                Console.WriteLine("Lite leaderboard filter, bot history, stat detail, and public achievements passed.");
            }
            finally { Profile.TestDataDirectory = previous; }
        }

        public static string StartRun(Profile profile, string mapId, string gameMode, Dictionary<string, object> extra = null)
        {
            lock (Gate)
            {
                Dictionary<string, object> root = LoadRoot();
                Dictionary<string, object> user = EnsureUser(root, profile);
                Dictionary<string, object> settings = CleanSettingsSnapshot(DictionaryValue(extra, "settingsSnapshot") ?? DictionaryValue(extra, "settings"), profile, mapId, gameMode);
                string runId = LocalRunPrefix + Guid.NewGuid().ToString("N");
                List<object> runs = List(root, "runs");
                Dictionary<string, object> run = new Dictionary<string, object>();
                run["runId"] = runId;
                run["profileId"] = profile.ProfileId;
                run["username"] = profile.Username;
                run["mapId"] = string.IsNullOrWhiteSpace(mapId) ? profile.SelectedMapId : mapId;
                run["gameMode"] = CleanGameMode(gameMode);
                run["startedAt"] = DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture);
                run["status"] = "started";
                MarkOfflinePrivateRun(run, "offline run started in private local mode");
                run["character"] = HistoryCharacter(extra, settings, profile);
                run["playersPresent"] = PlayersPresentFromExtra(extra, profile);
                run["settingsSnapshot"] = settings;
                runs.Add(run);
                List<object> runIds = List(user, "runIds");
                runIds.Add(runId);
                AppendSettingsSnapshot(user, runId, "run_start", HistoryCharacter(extra, settings, profile), settings);
                AddAudit(root, profile.Username, "OFFLINE_RUN_START", "Offline run started as private unranked play", run);
                SaveRoot(root);
                return runId;
            }
        }

        public static NativeServerResult FinishRun(Profile profile, string runId, int score, int wave, int kills, double durationSeconds, string message, string mapId, string gameMode, Dictionary<string, object> extra = null)
        {
            lock (Gate)
            {
                Dictionary<string, object> root = LoadRoot();
                Dictionary<string, object> user = EnsureUser(root, profile);
                List<object> runs = List(root, "runs");
                Dictionary<string, object> run = FindRun(runs, runId);
                if (LiteOffline.Enabled && (run == null ||
                    StringValue(run, "profileId", "") != profile.ProfileId ||
                    StringValue(run, "status", "") == "abandoned"))
                    return new NativeServerResult { Ok = false, Error = "Local match ID does not belong to this active profile." };
                if (run == null)
                {
                    run = new Dictionary<string, object>();
                    run["runId"] = string.IsNullOrWhiteSpace(runId) ? LocalRunPrefix + Guid.NewGuid().ToString("N") : runId;
                    run["username"] = profile.Username;
                    runs.Add(run);
                }
                if (string.Equals(StringValue(run, "status", ""), "finished", StringComparison.OrdinalIgnoreCase))
                {
                    if (LiteOffline.Enabled) return new NativeServerResult { Ok = true, RunId = runId, AlreadyCredited = true };
                    MarkOfflinePrivateRun(run, "duplicate offline finish ignored");
                    AddAudit(root, profile.Username, "OFFLINE_RUN_FINISH_RETRY", "Duplicate offline run finish ignored; no ranked or economy rewards awarded", run);
                    SaveRoot(root);

                    NativeServerResult retryResult = new NativeServerResult();
                    retryResult.Ok = true;
                    retryResult.Accepted = false;
                    retryResult.RunId = Convert.ToString(run["runId"], CultureInfo.InvariantCulture);
                    retryResult.AlreadyCredited = false;
                    return retryResult;
                }
                Dictionary<string, object> settings = CleanSettingsSnapshot(DictionaryValue(extra, "settingsSnapshot") ?? DictionaryValue(extra, "settings"), profile, mapId, gameMode);
                int safeKills = Math.Max(0, kills);
                int deaths = BoundedInt(ExtraValue(extra, "deaths", ExtraValue(extra, "deathCount", 0)), 10000, 0);
                int revives = BoundedInt(ExtraValue(extra, "revives", ExtraValue(extra, "reviveCount", 0)), 10000, 0);
                int heals = BoundedInt(ExtraValue(extra, "heals", ExtraValue(extra, "healCount", 0)), 10000, 0);
                int headshots = Math.Min(BoundedInt(ExtraValue(extra, "headshots", ExtraValue(extra, "headshotCount", 0)), 1000000, 0), Math.Max(safeKills * 3 + 25, 25));
                int wavesSurvived = BoundedInt(ExtraValue(extra, "wavesSurvived", ExtraValue(extra, "waves_survived", wave)), 100000, Math.Max(0, wave));
                double healAmount = Math.Max(0.0, DoubleFromObject(ExtraValue(extra, "healAmount", 0.0), 0.0));
                int downs = BoundedInt(ExtraValue(extra, "downs", ExtraValue(extra, "downCount", 0)), 10000, 0);
                double damageDealt = Math.Round(Math.Max(0.0, DoubleFromObject(ExtraValue(extra, "damageDealt", ExtraValue(extra, "damage_dealt", 0.0)), 0.0)), 2);
                double damageTaken = Math.Round(Math.Max(0.0, DoubleFromObject(ExtraValue(extra, "damageTaken", ExtraValue(extra, "damage_taken", 0.0)), 0.0)), 2);
                int claimedRunXp = BoundedInt(ExtraValue(extra, "runXp", Math.Round(Math.Max(0, score) * XpPerScore)), int.MaxValue, 0);
                int character = HistoryCharacter(extra, settings, profile);
                run["mapId"] = string.IsNullOrWhiteSpace(mapId) ? profile.SelectedMapId : mapId;
                run["gameMode"] = CleanGameMode(gameMode);
                run["finishedAt"] = DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture);
                run["status"] = "finished";
                run["score"] = Math.Max(0, score);
                run["wave"] = Math.Max(0, wave);
                run["kills"] = safeKills;
                run["deaths"] = deaths;
                run["revives"] = revives;
                run["heals"] = heals;
                run["healAmount"] = Math.Round(healAmount, 1);
                run["headshots"] = headshots;
                run["wavesSurvived"] = wavesSurvived;
                run["downs"] = downs;
                run["damageDealt"] = damageDealt;
                run["damageTaken"] = damageTaken;
                run["playersPresent"] = PlayersPresentFromExtra(extra, profile);
                run["weaponsUsed"] = CounterMapFromExtra(extra, "weaponsUsed", "weapons_used", "weapons");
                run["wallBuysPurchased"] = CounterMapFromExtra(extra, "wallBuysPurchased", "wall_buys_purchased", "wallBuys");
                run["upgradesPurchased"] = CounterMapFromExtra(extra, "upgradesPurchased", "upgrades_purchased", "upgrades");
                run["pickupsCollected"] = CounterMapFromExtra(extra, "pickupsCollected", "pickups_collected", "pickups");
                run["doorUnlocks"] = CounterMapFromExtra(extra, "doorUnlocks", "door_unlocks", "doors");
                run["objectivesCompleted"] = CounterMapFromExtra(extra, "objectivesCompleted", "objectives_completed", "objectives");
                run["specialEnemiesKilled"] = CounterMapFromExtra(extra, "specialEnemiesKilled", "special_enemies_killed", "specialKills");
                run["matchOutcome"] = CleanMatchOutcome(Convert.ToString(ExtraValue(extra, "matchOutcome", ExtraValue(extra, "outcome", "survived")), CultureInfo.InvariantCulture), "survived");
                List<object> shotEvents = ShotEventsFromExtra(extra);
                run["shotEvents"] = shotEvents;
                run["shotEventsLogged"] = shotEvents.Count;
                if (LiteOffline.Enabled) run["actionEvents"] = ExtraValue(extra, "actionEvents", new List<object>());
                run["xp"] = 0;
                run["clientClaimedXp"] = claimedRunXp;
                run["character"] = character;
                run["settingsSnapshot"] = settings;
                run["durationSeconds"] = Math.Max(1.0, durationSeconds);
                run["message"] = Profile.CleanLeaderboardMessage(message);
                MarkOfflinePrivateRun(run, "offline finish saved locally only");
                if (LiteOffline.Enabled && StringValue(run, "matchOutcome", "") != "quit")
                {
                    int oldPoints = Math.Max(0, IntValue(user, "scorePoints", 0));
                    int awarded = Math.Min(Math.Max(0, score), int.MaxValue - oldPoints);
                    user["scorePoints"] = oldPoints + awarded;
                    run["scorePointsAwarded"] = awarded;
                    run["rewardCredited"] = true;
                    run["xp"] = claimedRunXp;
                }

                user["character"] = character;
                AppendSettingsSnapshot(user, Convert.ToString(run["runId"], CultureInfo.InvariantCulture), "run_finish", character, settings);
                AddAudit(root, profile.Username, "OFFLINE_RUN_FINISH_PRIVATE", "Private match recorded in the local ledger", run);
                SaveRoot(root);

                NativeServerResult result = new NativeServerResult();
                result.Ok = true;
                result.Accepted = false;
                result.RunId = Convert.ToString(run["runId"], CultureInfo.InvariantCulture);
                return result;
            }
        }

        public static NativeServerResult AbandonRun(Profile profile, string runId, string mapId)
        {
            lock (Gate)
            {
                Dictionary<string, object> root = LoadRoot();
                EnsureUser(root, profile);
                List<object> runs = List(root, "runs");
                Dictionary<string, object> run = FindRun(runs, runId);
                if (run == null)
                {
                    run = new Dictionary<string, object>();
                    run["runId"] = string.IsNullOrWhiteSpace(runId) ? LocalRunPrefix + Guid.NewGuid().ToString("N") : runId;
                    run["username"] = profile.Username;
                    run["startedAt"] = DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture);
                    runs.Add(run);
                }
                run["mapId"] = string.IsNullOrWhiteSpace(mapId) ? profile.SelectedMapId : mapId;
                run["finishedAt"] = DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture);
                run["status"] = "abandoned";
                run["matchOutcome"] = "quit";
                run["score"] = 0;
                run["wave"] = 0;
                run["kills"] = 0;
                MarkOfflinePrivateRun(run, "offline run abandoned");
                AddAudit(root, profile.Username, "OFFLINE_RUN_ABANDON", "Offline run abandoned with no ranked or economy rewards", run);
                SaveRoot(root);

                NativeServerResult result = new NativeServerResult();
                result.Ok = true;
                result.Accepted = false;
                result.RunId = Convert.ToString(run["runId"], CultureInfo.InvariantCulture);
                return result;
            }
        }

        public static NativeServerResult EconomyState(Profile profile)
        {
            lock (Gate)
            {
                Dictionary<string, object> root = LoadRoot();
                EnsureUser(root, profile);
                DateTime now = DateTime.UtcNow;
                bool due = DueBlocks(root, now) > 0;
                if (due) ProcessMining(root, now);
                NativeServerResult result = new NativeServerResult();
                result.Ok = true;
                result.Economy = BuildEconomy(root, profile);
                if (due || !File.Exists(StorePath)) SaveRoot(root);
                return result;
            }
        }

        public static NativeServerResult SyncMining(Profile profile)
        {
            return EconomyState(profile);
        }

        public static NativeServerResult ActivateLiteFarmCrew(Profile profile)
        {
            lock (Gate)
            {
                Dictionary<string, object> root = LoadRoot();
                Dictionary<string, object> user = EnsureUser(root, profile);
                ProcessMining(root, DateTime.UtcNow);
                if (!BoolValue(user, "liteFarmCrew", false))
                {
                    user["liteFarmCrew"] = true;
                    AddAudit(root, profile.Username, "CREW_HIRED", "Mining bots assigned to this farm", null);
                }
                SaveRoot(root);
                return new NativeServerResult { Ok = true, Economy = BuildEconomy(root, profile) };
            }
        }

        public static NativeServerResult BuyMiner(Profile profile, string minerId)
        {
            lock (Gate)
            {
                Dictionary<string, object> root = LoadRoot();
                Dictionary<string, object> user = EnsureUser(root, profile);
                NativeMinerInfo catalog = FindCatalogMiner(minerId);
                NativeServerResult result = new NativeServerResult();
                if (catalog == null)
                {
                    result.Ok = false;
                    result.Error = "Miner is not available in the local catalog.";
                    return result;
                }
                if (LiteOffline.Enabled && !BoolValue(user, "liteFarmCrew", false))
                    return new NativeServerResult { Ok = false, Error = "Activate the bot farm crew before buying miners." };
                int scorePoints = IntValue(user, "scorePoints", 0);
                int priceScorePoints = Math.Max(0, catalog.PriceScorePoints);
                if (scorePoints < priceScorePoints)
                {
                    result.Ok = false;
                    result.Error = "Not enough Score Points.";
                    result.Economy = BuildEconomy(root, profile);
                    return result;
                }
                ProcessMining(root, DateTime.UtcNow);
                user["scorePoints"] = Math.Max(0, scorePoints - priceScorePoints);
                Dictionary<string, object> miner = new Dictionary<string, object>();
                miner["minerId"] = catalog.MinerId;
                miner["instanceId"] = "miner-" + Guid.NewGuid().ToString("N");
                miner["name"] = catalog.Name;
                miner["rarity"] = catalog.Rarity;
                miner["miningPower"] = catalog.MiningPower;
                miner["priceGold"] = catalog.PriceGold;
                miner["priceScorePoints"] = catalog.PriceScorePoints;
                miner["listed"] = false;
                List(user, "miners").Add(miner);
                AddAudit(root, profile.Username, "BUY_MINER", catalog.Name + " bought for " + priceScorePoints.ToString(CultureInfo.InvariantCulture) + " Score Points", miner);
                SaveRoot(root);
                result.Ok = true;
                result.Economy = BuildEconomy(root, profile);
                return result;
            }
        }

        public static NativeServerResult BuyOfficialCard(Profile profile, string cardId)
        {
            lock (Gate)
            {
                Dictionary<string, object> root = LoadRoot();
                Dictionary<string, object> user = EnsureUser(root, profile);
                NativeServerResult result = new NativeServerResult();
                cardId = CanonicalCardId(cardId);
                NativeCardInfo definition = LocalCardDefinition(cardId);
                if (definition == null)
                {
                    result.Ok = false;
                    result.Error = "Card is not available in the local catalog.";
                    result.Economy = BuildEconomy(root, profile);
                    return result;
                }
                int minted = MintedCardCount(root, cardId);
                if (minted >= definition.TotalSupply)
                {
                    result.Ok = false;
                    result.Error = "Official supply is sold out.";
                    result.Economy = BuildEconomy(root, profile);
                    return result;
                }
                decimal gold = DecimalValue(user, "gold", 0m);
                decimal price;
                if (!decimal.TryParse(definition.OfficialPriceGold, NumberStyles.Number, CultureInfo.InvariantCulture, out price)) price = 0m;
                long feeUnits = CardFeeUnitsForReference(root, GoldToUnits(price));
                decimal fee = decimal.Parse(UnitsToGoldText(feeUnits), CultureInfo.InvariantCulture);
                decimal totalDebit = price + fee;
                if (gold < totalDebit)
                {
                    result.Ok = false;
                    result.Error = "Not enough GOLD. This official card buy also requires a " + UnitsToGoldText(feeUnits) + " GOLD marketplace fee.";
                    result.Economy = BuildEconomy(root, profile);
                    return result;
                }
                user["gold"] = DecimalText(gold - totalDebit);
                AddPendingTransferFee(root, feeUnits);
                Dictionary<string, object> card = new Dictionary<string, object>();
                card["instanceId"] = "card-" + Guid.NewGuid().ToString("N");
                card["cardId"] = cardId;
                card["serialNumber"] = minted + 1;
                card["acquiredFrom"] = "official";
                card["equipped"] = false;
                card["listed"] = false;
                card["createdAt"] = DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture);
                List(user, "cards").Add(card);
                Dictionary<string, object> payload = new Dictionary<string, object>(card);
                payload["priceGold"] = definition.OfficialPriceGold;
                payload["feeGold"] = UnitsToGoldText(feeUnits);
                payload["totalDebitGold"] = DecimalText(totalDebit);
                payload["feeAlgorithm"] = "scarcity_liquidity_curve_v1";
                payload["minerRewardQueued"] = true;
                payload["distribution"] = "next_mining_block_by_power";
                AddAudit(root, profile.Username, "BUY_CARD", definition.Name + " bought with GOLD", payload);
                AddAudit(root, profile.Username, "TRANSFER_FEE_COLLECT", UnitsToGoldText(feeUnits) + " GOLD official card marketplace fee queued for miners", payload);
                AssertGoldInvariant(root, "official_card_buy");
                SaveRoot(root);
                result.Ok = true;
                result.Economy = BuildEconomy(root, profile);
                return result;
            }
        }

        public static NativeServerResult EquipCard(Profile profile, string cardInstanceId)
        {
            lock (Gate)
            {
                Dictionary<string, object> root = LoadRoot();
                Dictionary<string, object> user = EnsureUser(root, profile);
                List<object> cards = List(user, "cards");
                Dictionary<string, object> selected = null;
                for (int i = 0; i < cards.Count; i++)
                {
                    Dictionary<string, object> card = cards[i] as Dictionary<string, object>;
                    if (card != null && string.Equals(StringValue(card, "instanceId", ""), cardInstanceId, StringComparison.OrdinalIgnoreCase))
                    {
                        selected = card;
                        break;
                    }
                }
                NativeServerResult result = new NativeServerResult();
                if (selected == null)
                {
                    result.Ok = false;
                    result.Error = "Card not found in your inventory.";
                    result.Economy = BuildEconomy(root, profile);
                    return result;
                }
                string selectedCardId = CanonicalCardId(StringValue(selected, "cardId", ""));
                NativeCardInfo selectedDefinition = LocalCardDefinition(selectedCardId);
                if (selectedDefinition == null)
                {
                    result.Ok = false;
                    result.Error = "Card is not available in the local catalog.";
                    result.Economy = BuildEconomy(root, profile);
                    return result;
                }
                for (int i = 0; i < cards.Count; i++)
                {
                    Dictionary<string, object> card = cards[i] as Dictionary<string, object>;
                    if (card == null) continue;
                    NativeCardInfo cardDefinition = LocalCardDefinition(CanonicalCardId(StringValue(card, "cardId", "")));
                    if (cardDefinition != null && string.Equals(cardDefinition.EffectSlot, selectedDefinition.EffectSlot, StringComparison.OrdinalIgnoreCase)) card["equipped"] = false;
                }
                selected["equipped"] = true;
                AddAudit(root, profile.Username, "EQUIP_CARD", selectedDefinition.Name + " equipped", selected);
                SaveRoot(root);
                result.Ok = true;
                result.Economy = BuildEconomy(root, profile);
                return result;
            }
        }

        public static NativeServerResult SendGold(Profile profile, string toUsername, string amountGold)
        {
            lock (Gate)
            {
                Dictionary<string, object> root = LoadRoot();
                Dictionary<string, object> user = EnsureUser(root, profile);
                NativeServerResult result = new NativeServerResult();
                Dictionary<string, object> target = FindExistingUser(root, toUsername);
                decimal amount;
                if (string.IsNullOrWhiteSpace(toUsername))
                {
                    result.Ok = false;
                    result.Error = "Enter a recipient handle.";
                    result.Economy = BuildEconomy(root, profile);
                    return result;
                }
                if (target == null)
                {
                    result.Ok = false;
                    result.Error = "Recipient handle was not found in this local JSON save.";
                    result.Economy = BuildEconomy(root, profile);
                    return result;
                }
                if (string.Equals(UserKey(profile.Username), UserKey(toUsername), StringComparison.OrdinalIgnoreCase))
                {
                    result.Ok = false;
                    result.Error = "You cannot send GOLD to yourself.";
                    result.Economy = BuildEconomy(root, profile);
                    return result;
                }
                if (!decimal.TryParse(amountGold ?? "", NumberStyles.Number, CultureInfo.InvariantCulture, out amount) || amount <= 0m)
                {
                    result.Ok = false;
                    result.Error = "Enter a valid GOLD amount.";
                    result.Economy = BuildEconomy(root, profile);
                    return result;
                }
                decimal balance = DecimalValue(user, "gold", 0m);
                long amountUnits = GoldToUnits(amount);
                long feeUnits = TransferFeeUnitsForReference(amountUnits);
                decimal totalDebit = amount + decimal.Parse(UnitsToGoldText(feeUnits), CultureInfo.InvariantCulture);
                if (balance < totalDebit)
                {
                    result.Ok = false;
                    result.Error = "Not enough GOLD. This send also requires a " + UnitsToGoldText(feeUnits) + " GOLD fee.";
                    result.Economy = BuildEconomy(root, profile);
                    return result;
                }
                user["gold"] = DecimalText(balance - totalDebit);
                target["gold"] = DecimalText(DecimalValue(target, "gold", 0m) + amount);
                AddPendingTransferFee(root, feeUnits);
                Dictionary<string, object> payload = new Dictionary<string, object>();
                payload["from"] = profile.Username;
                payload["to"] = StringValue(target, "username", toUsername);
                payload["amountGold"] = DecimalText(amount);
                payload["feeGold"] = UnitsToGoldText(feeUnits);
                AddAudit(root, profile.Username, "SEND_GOLD", DecimalText(amount) + " GOLD sent to " + StringValue(target, "username", toUsername), payload);
                AddAudit(root, profile.Username, "TRANSFER_FEE_COLLECT", UnitsToGoldText(feeUnits) + " GOLD transfer fee queued for miners", payload);
                AssertGoldInvariant(root, "send_gold");
                SaveRoot(root);
                result.Ok = true;
                result.Economy = BuildEconomy(root, profile);
                return result;
            }
        }

        public static NativeServerResult SendCard(Profile profile, string toUsername, string cardInstanceId)
        {
            lock (Gate)
            {
                Dictionary<string, object> root = LoadRoot();
                Dictionary<string, object> user = EnsureUser(root, profile);
                NativeServerResult result = new NativeServerResult();
                Dictionary<string, object> target = FindExistingUser(root, toUsername);
                if (string.IsNullOrWhiteSpace(toUsername))
                {
                    result.Ok = false;
                    result.Error = "Enter a recipient handle.";
                    result.Economy = BuildEconomy(root, profile);
                    return result;
                }
                if (target == null)
                {
                    result.Ok = false;
                    result.Error = "Recipient handle was not found in this local JSON save.";
                    result.Economy = BuildEconomy(root, profile);
                    return result;
                }
                if (string.Equals(UserKey(profile.Username), UserKey(toUsername), StringComparison.OrdinalIgnoreCase))
                {
                    result.Ok = false;
                    result.Error = "You cannot send a card to yourself.";
                    result.Economy = BuildEconomy(root, profile);
                    return result;
                }
                List<object> cards = List(user, "cards");
                Dictionary<string, object> selected = null;
                for (int i = 0; i < cards.Count; i++)
                {
                    Dictionary<string, object> card = cards[i] as Dictionary<string, object>;
                    if (card != null && string.Equals(StringValue(card, "instanceId", ""), cardInstanceId, StringComparison.OrdinalIgnoreCase))
                    {
                        selected = card;
                        break;
                    }
                }
                if (selected == null)
                {
                    result.Ok = false;
                    result.Error = "Card not found in your inventory.";
                    result.Economy = BuildEconomy(root, profile);
                    return result;
                }
                if (BoolValue(selected, "listed", false))
                {
                    result.Ok = false;
                    result.Error = "Cancel the listing before sending this card.";
                    result.Economy = BuildEconomy(root, profile);
                    return result;
                }
                long feeUnits = CardTransferFeeUnits(root, StringValue(selected, "cardId", ""));
                long balanceUnits = GoldToUnits(DecimalValue(user, "gold", 0m));
                if (balanceUnits < feeUnits)
                {
                    result.Ok = false;
                    result.Error = "Not enough GOLD for the " + UnitsToGoldText(feeUnits) + " card transfer fee.";
                    result.Economy = BuildEconomy(root, profile);
                    return result;
                }
                user["gold"] = UnitsToGoldText(balanceUnits - feeUnits);
                AddPendingTransferFee(root, feeUnits);
                cards.Remove(selected);
                selected["equipped"] = false;
                List(target, "cards").Add(selected);
                Dictionary<string, object> payload = new Dictionary<string, object>();
                payload["from"] = profile.Username;
                payload["to"] = StringValue(target, "username", toUsername);
                payload["cardInstanceId"] = cardInstanceId;
                payload["cardId"] = StringValue(selected, "cardId", "");
                payload["feeGold"] = UnitsToGoldText(feeUnits);
                payload["feeAlgorithm"] = "scarcity_liquidity_curve_v1";
                AddAudit(root, profile.Username, "SEND_CARD", "Trading card sent to " + StringValue(target, "username", toUsername), payload);
                AddAudit(root, profile.Username, "TRANSFER_FEE_COLLECT", UnitsToGoldText(feeUnits) + " GOLD card transfer fee queued for miners", payload);
                AssertGoldInvariant(root, "send_card");
                SaveRoot(root);
                result.Ok = true;
                result.Economy = BuildEconomy(root, profile);
                return result;
            }
        }

        public static NativeServerResult SendMiner(Profile profile, string toUsername, string minerInstanceId)
        {
            lock (Gate)
            {
                Dictionary<string, object> root = LoadRoot();
                Dictionary<string, object> user = EnsureUser(root, profile);
                NativeServerResult result = new NativeServerResult();
                Dictionary<string, object> target = FindExistingUser(root, toUsername);
                if (string.IsNullOrWhiteSpace(toUsername))
                {
                    result.Ok = false;
                    result.Error = "Enter a recipient handle.";
                    result.Economy = BuildEconomy(root, profile);
                    return result;
                }
                if (target == null)
                {
                    result.Ok = false;
                    result.Error = "Recipient handle was not found in this local JSON save.";
                    result.Economy = BuildEconomy(root, profile);
                    return result;
                }
                if (string.Equals(UserKey(profile.Username), UserKey(toUsername), StringComparison.OrdinalIgnoreCase))
                {
                    result.Ok = false;
                    result.Error = "You cannot send a miner to yourself.";
                    result.Economy = BuildEconomy(root, profile);
                    return result;
                }
                List<object> miners = List(user, "miners");
                Dictionary<string, object> selected = FindMiner(user, minerInstanceId);
                if (selected == null)
                {
                    result.Ok = false;
                    result.Error = "Miner not found in your farm.";
                    result.Economy = BuildEconomy(root, profile);
                    return result;
                }
                if (BoolValue(selected, "listed", false))
                {
                    result.Ok = false;
                    result.Error = "Cancel the listing before sending this miner.";
                    result.Economy = BuildEconomy(root, profile);
                    return result;
                }
                miners.Remove(selected);
                selected["listed"] = false;
                selected["listingId"] = "";
                List(target, "miners").Add(selected);
                Dictionary<string, object> payload = new Dictionary<string, object>();
                payload["from"] = profile.Username;
                payload["to"] = StringValue(target, "username", toUsername);
                payload["minerInstanceId"] = minerInstanceId;
                payload["minerId"] = StringValue(selected, "minerId", "");
                AddAudit(root, profile.Username, "SEND_MINER", "Miner sent to " + StringValue(target, "username", toUsername), payload);
                SaveRoot(root);
                result.Ok = true;
                result.Economy = BuildEconomy(root, profile);
                return result;
            }
        }

        public static NativeServerResult ListCard(Profile profile, string cardInstanceId, string priceGold)
        {
            lock (Gate)
            {
                Dictionary<string, object> root = LoadRoot();
                Dictionary<string, object> user = EnsureUser(root, profile);
                NativeServerResult result = new NativeServerResult();
                Dictionary<string, object> card = FindCard(user, cardInstanceId);
                decimal price;
                if (card == null)
                {
                    result.Ok = false;
                    result.Error = "Card not found in your inventory.";
                    result.Economy = BuildEconomy(root, profile);
                    return result;
                }
                if (BoolValue(card, "listed", false))
                {
                    result.Ok = false;
                    result.Error = "Card is already listed.";
                    result.Economy = BuildEconomy(root, profile);
                    return result;
                }
                if (!decimal.TryParse(priceGold ?? "", NumberStyles.Number, CultureInfo.InvariantCulture, out price) || price <= 0m || price > GoldCap)
                {
                    result.Ok = false;
                    result.Error = "Enter a valid GOLD listing price.";
                    result.Economy = BuildEconomy(root, profile);
                    return result;
                }
                string listingId = "card-listing-" + Guid.NewGuid().ToString("N");
                card["listed"] = true;
                card["equipped"] = false;
                card["listingId"] = listingId;
                Dictionary<string, object> listing = new Dictionary<string, object>();
                listing["listingId"] = listingId;
                listing["sellerKey"] = UserKey(profile.Username);
                listing["cardInstanceId"] = cardInstanceId;
                listing["priceGold"] = DecimalText(price);
                listing["status"] = "active";
                listing["createdAt"] = DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture);
                List(root, "cardListings").Add(listing);
                AddAudit(root, profile.Username, "LIST_CARD", "Trading card listed for " + DecimalText(price) + " GOLD", listing);
                SaveRoot(root);
                result.Ok = true;
                result.Economy = BuildEconomy(root, profile);
                return result;
            }
        }

        public static NativeServerResult CancelCardListing(Profile profile, string listingId)
        {
            lock (Gate)
            {
                Dictionary<string, object> root = LoadRoot();
                Dictionary<string, object> user = EnsureUser(root, profile);
                NativeServerResult result = new NativeServerResult();
                Dictionary<string, object> listing = FindListing(root, listingId);
                if (listing == null || !string.Equals(StringValue(listing, "sellerKey", ""), UserKey(profile.Username), StringComparison.OrdinalIgnoreCase))
                {
                    result.Ok = false;
                    result.Error = "Listing not found.";
                    result.Economy = BuildEconomy(root, profile);
                    return result;
                }
                if (!string.Equals(StringValue(listing, "status", "active"), "active", StringComparison.OrdinalIgnoreCase))
                {
                    result.Ok = false;
                    result.Error = "Listing is no longer active.";
                    result.Economy = BuildEconomy(root, profile);
                    return result;
                }
                Dictionary<string, object> card = FindCard(user, StringValue(listing, "cardInstanceId", ""));
                if (card != null)
                {
                    card["listed"] = false;
                    card["listingId"] = "";
                }
                listing["status"] = "cancelled";
                listing["updatedAt"] = DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture);
                AddAudit(root, profile.Username, "CANCEL_CARD_LISTING", "Trading card listing cancelled", listing);
                SaveRoot(root);
                result.Ok = true;
                result.Economy = BuildEconomy(root, profile);
                return result;
            }
        }

        public static NativeServerResult BuyCardListing(Profile profile, string listingId)
        {
            lock (Gate)
            {
                Dictionary<string, object> root = LoadRoot();
                Dictionary<string, object> buyer = EnsureUser(root, profile);
                NativeServerResult result = new NativeServerResult();
                Dictionary<string, object> listing = FindListing(root, listingId);
                if (listing == null || !string.Equals(StringValue(listing, "status", "active"), "active", StringComparison.OrdinalIgnoreCase))
                {
                    result.Ok = false;
                    result.Error = "Listing is no longer available.";
                    result.Economy = BuildEconomy(root, profile);
                    return result;
                }
                string buyerKey = UserKey(profile.Username);
                string sellerKey = StringValue(listing, "sellerKey", "");
                if (string.Equals(buyerKey, sellerKey, StringComparison.OrdinalIgnoreCase))
                {
                    result.Ok = false;
                    result.Error = "You cannot buy your own listing.";
                    result.Economy = BuildEconomy(root, profile);
                    return result;
                }
                Dictionary<string, object> users = Object(root, "users");
                object sellerObj;
                Dictionary<string, object> seller = users.TryGetValue(sellerKey, out sellerObj) ? sellerObj as Dictionary<string, object> : null;
                if (seller == null)
                {
                    result.Ok = false;
                    result.Error = "Seller no longer exists.";
                    result.Economy = BuildEconomy(root, profile);
                    return result;
                }
                Dictionary<string, object> card = FindCard(seller, StringValue(listing, "cardInstanceId", ""));
                if (card == null)
                {
                    result.Ok = false;
                    result.Error = "Seller no longer owns this card.";
                    result.Economy = BuildEconomy(root, profile);
                    return result;
                }
                decimal price = DecimalValue(listing, "priceGold", 0m);
                long feeUnits = CardFeeUnitsForReference(root, GoldToUnits(price));
                decimal fee = decimal.Parse(UnitsToGoldText(feeUnits), CultureInfo.InvariantCulture);
                decimal totalDebit = price + fee;
                decimal buyerGold = DecimalValue(buyer, "gold", 0m);
                if (buyerGold < totalDebit)
                {
                    result.Ok = false;
                    result.Error = "Not enough GOLD. This market buy also requires a " + UnitsToGoldText(feeUnits) + " GOLD fee.";
                    result.Economy = BuildEconomy(root, profile);
                    return result;
                }
                buyer["gold"] = DecimalText(buyerGold - totalDebit);
                seller["gold"] = DecimalText(DecimalValue(seller, "gold", 0m) + price);
                AddPendingTransferFee(root, feeUnits);
                List(seller, "cards").Remove(card);
                card["listed"] = false;
                card["equipped"] = false;
                card["listingId"] = "";
                List(buyer, "cards").Add(card);
                listing["status"] = "sold";
                listing["buyerKey"] = buyerKey;
                listing["updatedAt"] = DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture);
                Dictionary<string, object> payload = new Dictionary<string, object>(listing);
                payload["feeGold"] = UnitsToGoldText(feeUnits);
                payload["totalDebitGold"] = DecimalText(totalDebit);
                payload["sellerReceivesGold"] = DecimalText(price);
                payload["feeAlgorithm"] = "scarcity_liquidity_curve_v1";
                AddAudit(root, profile.Username, "BUY_CARD_LISTING", "Trading card listing bought for " + DecimalText(price) + " GOLD plus " + UnitsToGoldText(feeUnits) + " GOLD fee", payload);
                AddAudit(root, profile.Username, "TRANSFER_FEE_COLLECT", UnitsToGoldText(feeUnits) + " GOLD player card marketplace fee queued for miners", payload);
                AssertGoldInvariant(root, "player_card_buy");
                SaveRoot(root);
                result.Ok = true;
                result.Economy = BuildEconomy(root, profile);
                return result;
            }
        }

        public static NativeServerResult ListMiner(Profile profile, string minerInstanceId, string priceGold)
        {
            lock (Gate)
            {
                Dictionary<string, object> root = LoadRoot();
                Dictionary<string, object> user = EnsureUser(root, profile);
                NativeServerResult result = new NativeServerResult();
                Dictionary<string, object> miner = FindMiner(user, minerInstanceId);
                decimal price;
                if (miner == null)
                {
                    result.Ok = false;
                    result.Error = "Miner not found in your farm.";
                    result.Economy = BuildEconomy(root, profile);
                    return result;
                }
                if (BoolValue(miner, "listed", false))
                {
                    result.Ok = false;
                    result.Error = "Miner is already listed.";
                    result.Economy = BuildEconomy(root, profile);
                    return result;
                }
                if (!decimal.TryParse(priceGold ?? "", NumberStyles.Number, CultureInfo.InvariantCulture, out price) || price <= 0m || price > GoldCap)
                {
                    result.Ok = false;
                    result.Error = "Enter a valid GOLD listing price.";
                    result.Economy = BuildEconomy(root, profile);
                    return result;
                }
                string listingId = "miner-listing-" + Guid.NewGuid().ToString("N");
                miner["listed"] = true;
                miner["listingId"] = listingId;
                Dictionary<string, object> listing = new Dictionary<string, object>();
                listing["listingId"] = listingId;
                listing["sellerKey"] = UserKey(profile.Username);
                listing["minerInstanceId"] = minerInstanceId;
                listing["priceGold"] = DecimalText(price);
                listing["status"] = "active";
                listing["createdAt"] = DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture);
                List(root, "minerListings").Add(listing);
                AddAudit(root, profile.Username, "LIST_MINER", "Miner listed for " + DecimalText(price) + " GOLD", listing);
                SaveRoot(root);
                result.Ok = true;
                result.Economy = BuildEconomy(root, profile);
                return result;
            }
        }

        public static NativeServerResult CancelMinerListing(Profile profile, string listingId)
        {
            lock (Gate)
            {
                Dictionary<string, object> root = LoadRoot();
                Dictionary<string, object> user = EnsureUser(root, profile);
                NativeServerResult result = new NativeServerResult();
                Dictionary<string, object> listing = FindMinerListing(root, listingId);
                if (listing == null || !string.Equals(StringValue(listing, "sellerKey", ""), UserKey(profile.Username), StringComparison.OrdinalIgnoreCase))
                {
                    result.Ok = false;
                    result.Error = "Listing not found.";
                    result.Economy = BuildEconomy(root, profile);
                    return result;
                }
                if (!string.Equals(StringValue(listing, "status", "active"), "active", StringComparison.OrdinalIgnoreCase))
                {
                    result.Ok = false;
                    result.Error = "Listing is no longer active.";
                    result.Economy = BuildEconomy(root, profile);
                    return result;
                }
                Dictionary<string, object> miner = FindMiner(user, StringValue(listing, "minerInstanceId", ""));
                if (miner != null)
                {
                    miner["listed"] = false;
                    miner["listingId"] = "";
                }
                listing["status"] = "cancelled";
                listing["updatedAt"] = DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture);
                AddAudit(root, profile.Username, "CANCEL_MINER_LISTING", "Miner listing cancelled", listing);
                SaveRoot(root);
                result.Ok = true;
                result.Economy = BuildEconomy(root, profile);
                return result;
            }
        }

        public static NativeServerResult BuyMinerListing(Profile profile, string listingId)
        {
            lock (Gate)
            {
                Dictionary<string, object> root = LoadRoot();
                Dictionary<string, object> buyer = EnsureUser(root, profile);
                NativeServerResult result = new NativeServerResult();
                Dictionary<string, object> listing = FindMinerListing(root, listingId);
                if (listing == null || !string.Equals(StringValue(listing, "status", "active"), "active", StringComparison.OrdinalIgnoreCase))
                {
                    result.Ok = false;
                    result.Error = "Listing is no longer available.";
                    result.Economy = BuildEconomy(root, profile);
                    return result;
                }
                string buyerKey = UserKey(profile.Username);
                string sellerKey = StringValue(listing, "sellerKey", "");
                if (string.Equals(buyerKey, sellerKey, StringComparison.OrdinalIgnoreCase))
                {
                    result.Ok = false;
                    result.Error = "You cannot buy your own listing.";
                    result.Economy = BuildEconomy(root, profile);
                    return result;
                }
                Dictionary<string, object> users = Object(root, "users");
                object sellerObj;
                Dictionary<string, object> seller = users.TryGetValue(sellerKey, out sellerObj) ? sellerObj as Dictionary<string, object> : null;
                if (seller == null)
                {
                    result.Ok = false;
                    result.Error = "Seller no longer exists.";
                    result.Economy = BuildEconomy(root, profile);
                    return result;
                }
                Dictionary<string, object> miner = FindMiner(seller, StringValue(listing, "minerInstanceId", ""));
                if (miner == null)
                {
                    result.Ok = false;
                    result.Error = "Seller no longer owns this miner.";
                    result.Economy = BuildEconomy(root, profile);
                    return result;
                }
                decimal price = DecimalValue(listing, "priceGold", 0m);
                decimal buyerGold = DecimalValue(buyer, "gold", 0m);
                if (buyerGold < price)
                {
                    result.Ok = false;
                    result.Error = "Not enough GOLD.";
                    result.Economy = BuildEconomy(root, profile);
                    return result;
                }
                buyer["gold"] = DecimalText(buyerGold - price);
                seller["gold"] = DecimalText(DecimalValue(seller, "gold", 0m) + price);
                List(seller, "miners").Remove(miner);
                miner["listed"] = false;
                miner["listingId"] = "";
                List(buyer, "miners").Add(miner);
                listing["status"] = "sold";
                listing["buyerKey"] = buyerKey;
                listing["updatedAt"] = DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture);
                AddAudit(root, profile.Username, "BUY_MINER_LISTING", "Miner listing bought for " + DecimalText(price) + " GOLD", listing);
                AssertGoldInvariant(root, "player_miner_buy");
                SaveRoot(root);
                result.Ok = true;
                result.Economy = BuildEconomy(root, profile);
                return result;
            }
        }

        public static NativeServerResult Leaderboard(Profile profile, string scope)
        {
            lock (Gate)
            {
                Dictionary<string, object> root = LoadRoot();
                EnsureUser(root, profile);
                if (LiteOffline.Enabled)
                {
                    foreach (ProfileSummary summary in Profile.ListSummaries())
                        EnsureUser(root, new Profile { Username = summary.Username, ProfileId = summary.Id });
                }
                Dictionary<string, object> users = Object(root, "users");
                List<object> runs = List(root, "runs");
                List<LeaderboardRow> rows = new List<LeaderboardRow>();
                bool humansOnly = scope == "humans" || scope == "weekly-humans";
                string safeScope = scope == "weekly-humans" || string.Equals(scope, "weekly", StringComparison.OrdinalIgnoreCase)
                    ? "weekly" : string.Equals(scope, "friends", StringComparison.OrdinalIgnoreCase) ? "friends" : "global";
                Dictionary<string, object> currentUser = EnsureUser(root, profile);
                HashSet<string> visibleUsers = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                if (string.Equals(safeScope, "friends", StringComparison.OrdinalIgnoreCase))
                {
                    visibleUsers.Add(StringValue(currentUser, "username", profile.Username));
                    foreach (object friendValue in List(currentUser, "friends"))
                    {
                        string friendKey = Convert.ToString(friendValue, CultureInfo.InvariantCulture) ?? "";
                        Dictionary<string, object> friend = users.ContainsKey(friendKey) ? users[friendKey] as Dictionary<string, object> : null;
                        if (friend != null) visibleUsers.Add(StringValue(friend, "username", ""));
                    }
                }
                var runsByUser = new Dictionary<string, List<Dictionary<string, object>>>(StringComparer.OrdinalIgnoreCase);
                foreach (object value in runs)
                {
                    var run = value as Dictionary<string, object>;
                    if (run == null || StringValue(run, "status", "") != "finished" || !BoolValue(run, "rewardCredited", true) ||
                        (safeScope == "weekly" && !RunWithinLastDays(run, 7))) continue;
                    string name = StringValue(run, "username", "");
                    List<Dictionary<string, object>> playerRuns;
                    if (!runsByUser.TryGetValue(name, out playerRuns))
                        runsByUser[name] = playerRuns = new List<Dictionary<string, object>>();
                    playerRuns.Add(run);
                }
                foreach (object value in users.Values)
                {
                    Dictionary<string, object> user = value as Dictionary<string, object>;
                    if (user == null) continue;
                    bool isBot = BoolValue(user, "isBot", false);
                    if (humansOnly && isBot) continue;
                    string username = StringValue(user, "username", "Player");
                    if (string.Equals(safeScope, "friends", StringComparison.OrdinalIgnoreCase) && !visibleUsers.Contains(username)) continue;
                    int bestScore = 0;
                    int bestWave = 0;
                    int totalKills = 0;
                    int totalScore = 0;
                    int runCount = 0;
                    List<Dictionary<string, object>> playerRuns;
                    if (runsByUser.TryGetValue(username, out playerRuns)) foreach (var run in playerRuns)
                    {
                        int runScore = IntValue(run, "score", 0);
                        int runWave = IntValue(run, "wave", 0);
                        bestScore = Math.Max(bestScore, runScore);
                        bestWave = Math.Max(bestWave, runWave);
                        totalScore = LiteSum(totalScore, runScore);
                        totalKills = LiteSum(totalKills, IntValue(run, "kills", 0));
                        runCount++;
                    }
                    if (runCount == 0 && (!LiteOffline.Enabled || isBot || safeScope != "global")) continue;
                    rows.Add(new LeaderboardRow
                    {
                        Username = username,
                        IsBot = isBot,
                        Level = IntValue(user, "level", 1),
                        Score = bestScore,
                        Wave = bestWave,
                        Kills = totalKills,
                        TotalScore = totalScore,
                        Runs = runCount,
                        Message = StringValue(user, "bestMessage", "")
                    });
                }
                rows.Sort(delegate(LeaderboardRow a, LeaderboardRow b)
                {
                    int byTotal = b.TotalScore.CompareTo(a.TotalScore);
                    if (byTotal != 0) return byTotal;
                    int byScore = b.Score.CompareTo(a.Score);
                    if (byScore != 0) return byScore;
                    int byKills = b.Kills.CompareTo(a.Kills);
                    return byKills != 0 ? byKills : StringComparer.OrdinalIgnoreCase.Compare(a.Username, b.Username);
                });
                NativeServerResult result = new NativeServerResult();
                result.Ok = true;
                result.Leaderboard = rows;
                return result;
            }
        }

        internal static LiteBotCareer[] LoadLiteBotCareers()
        {
            lock (Gate)
            {
                var users = Object(LoadRoot(), "users");
                var careers = new LiteBotCareer[LiteBotCareer.Roster.Length];
                for (int i = 0; i < careers.Length; i++)
                {
                    var user = Object(users, UserKey(LiteBotCareer.Roster[i] + " [Bot]"));
                    careers[i] = new LiteBotCareer {
                        Xp = IntValue(user, "xp", 0), Kills = IntValue(user, "botCareerKills", 0),
                        Deaths = IntValue(user, "botCareerDeaths", 0),
                        Progress = CombatProgression.FromPayload(ExtraValue(user, "combatProgression", null))
                    };
                }
                return careers;
            }
        }

        internal static void RecordLiteBotResults(string matchId, string map, string mode, int wave, IEnumerable<DeathmatchBot> bots)
        {
            if (string.IsNullOrEmpty(matchId)) return;
            lock (Gate)
            {
                Dictionary<string, object> root = LoadRoot();
                Dictionary<string, object> users = Object(root, "users");
                List<object> runs = List(root, "runs");
                string finished = DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture);
                bool changed = false;
                foreach (DeathmatchBot bot in bots)
                {
                    if (bot == null || string.IsNullOrWhiteSpace(bot.Username)) continue;
                    string name = bot.Username + " [Bot]";
                    string key = UserKey(name);
                    string id = matchId + "/" + key;
                    if (FindRun(runs, id) != null) continue;
                    if (!users.ContainsKey(key))
                        users[key] = new Dictionary<string, object> { { "username", name }, { "isBot", true }, { "level", 1 } };
                    var user = Object(users, key);
                    if (!BoolValue(user, "isBot", false)) continue;
                    int oldLevel = IntValue(user, "level", 1);
                    int earned = Math.Max(0, bot.MatchCareerXp);
                    int total = LiteSum(IntValue(user, "xp", 0), earned);
                    int level = Profile.LevelFromXp(total);
                    user["xp"] = total;
                    user["level"] = level;
                    user["botCareerKills"] = LiteSum(IntValue(user, "botCareerKills", 0), bot.Kills);
                    user["botCareerDeaths"] = LiteSum(IntValue(user, "botCareerDeaths", 0), bot.Deaths);
                    if (bot.OfflineMastery != null) user["combatProgression"] = bot.OfflineMastery.ToPayload();
                    if (level > oldLevel) AppendLevelHistory(user, id, oldLevel, level, total, "bot_match_finish");
                    runs.Add(new Dictionary<string, object> {
                        { "username", name }, { "runId", id }, { "mapId", map }, { "gameMode", CleanGameMode(mode) },
                        { "status", "finished" }, { "finishedAt", finished }, { "score", GameForm.LiteBotMatchScore(bot, mode == "deathmatch") },
                        { "wave", wave }, { "kills", bot.Kills }, { "deaths", bot.Deaths },
                        { "revives", bot.Revives }, { "heals", bot.Heals }, { "headshots", bot.Headshots },
                        { "xp", earned }, { "class", bot.CareerClass == null ? null : bot.CareerClass.ToPayload() },
                        { "rewardCredited", true }, { "ranked", false }, { "economyEligible", false }
                    });
                    changed = true;
                }
                if (changed) SaveRoot(root);
            }
        }

        public static NativeServerResult PlayerRuns(Profile profile, string username, int limit)
        {
            lock (Gate)
            {
                Dictionary<string, object> root = LoadRoot();
                EnsureUser(root, profile);
                Dictionary<string, object> user = FindExistingUser(root, username);
                if (user == null && LiteOffline.Enabled)
                {
                    foreach (ProfileSummary summary in Profile.ListSummaries())
                        if (string.Equals(summary.Username, username, StringComparison.OrdinalIgnoreCase))
                        { user = EnsureUser(root, new Profile { Username = summary.Username, ProfileId = summary.Id }); break; }
                }
                NativeServerResult result = new NativeServerResult();
                if (user == null)
                {
                    result.Ok = false;
                    result.Error = "Player not found.";
                    return result;
                }
                string cleanUsername = StringValue(user, "username", "Player");
                List<object> source = List(root, "runs");
                List<NativeRunHistoryRow> runs = new List<NativeRunHistoryRow>();
                int allTotalScore = 0;
                int allTotalKills = 0;
                int allRunCount = 0;
                int allBestScore = 0;
                int allBestWave = 0;
                var player = new LeaderboardRow();
                var earned = new HashSet<string>(StringComparer.Ordinal);
                bool botProfile = BoolValue(user, "isBot", false);
                for (int i = 0; i < source.Count; i++)
                {
                    Dictionary<string, object> run = source[i] as Dictionary<string, object>;
                    if (run == null || !string.Equals(StringValue(run, "username", ""), cleanUsername, StringComparison.OrdinalIgnoreCase)) continue;
                    if (!string.Equals(StringValue(run, "status", ""), "finished", StringComparison.OrdinalIgnoreCase)) continue;
                    if (!BoolValue(run, "rewardCredited", true)) continue;
                    int runScore = IntValue(run, "score", 0);
                    int runWave = IntValue(run, "wave", 0);
                    int runKills = IntValue(run, "kills", 0);
                    allTotalScore = LiteSum(allTotalScore, runScore);
                    allTotalKills = LiteSum(allTotalKills, runKills);
                    player.Deaths = LiteSum(player.Deaths, IntValue(run, "deaths", 0));
                    player.Headshots = LiteSum(player.Headshots, IntValue(run, "headshots", 0));
                    player.Revives = LiteSum(player.Revives, IntValue(run, "revives", 0));
                    player.Heals = LiteSum(player.Heals, IntValue(run, "heals", 0));
                    player.Seconds += Math.Max(0, DoubleValue(run, "durationSeconds", 0.0));
                    bool dm = StringValue(run, "gameMode", "") == "deathmatch";
                    if (dm) player.DeathmatchRuns++; else player.ZombiesRuns++;
                    string arena = StringValue(run, "mapId", "");
                    if (arena == "colditz") player.ColditzRuns++;
                    else if (arena == "bunker") player.BunkerRuns++;
                    if (botProfile)
                    {
                        if (runKills > 0) earned.Add(dm ? "friendly-competition" : "first-bite");
                        if (!dm && runKills >= 25) earned.Add("not-on-list");
                        if (IntValue(run, "headshots", 0) > 0) earned.Add("lights-out");
                    }
                    allBestScore = Math.Max(allBestScore, runScore);
                    allBestWave = Math.Max(allBestWave, runWave);
                    allRunCount++;
                }
                int safeLimit = Math.Max(1, Math.Min(50, limit <= 0 ? 30 : limit));
                for (int i = source.Count - 1; i >= 0 && runs.Count < safeLimit; i--)
                {
                    Dictionary<string, object> run = source[i] as Dictionary<string, object>;
                    if (run == null || !string.Equals(StringValue(run, "username", ""), cleanUsername, StringComparison.OrdinalIgnoreCase)) continue;
                    if (string.IsNullOrEmpty(StringValue(run, "finishedAt", ""))) continue;
                    runs.Add(new NativeRunHistoryRow
                    {
                        RunId = StringValue(run, "runId", ""),
                        MapId = StringValue(run, "mapId", "bunker"),
                        GameMode = StringValue(run, "gameMode", "horde_survival"),
                        FinishedAt = StringValue(run, "finishedAt", ""),
                        Score = IntValue(run, "score", 0),
                        Wave = IntValue(run, "wave", 0),
                        Kills = IntValue(run, "kills", 0),
                        Deaths = IntValue(run, "deaths", 0),
                        Downs = IntValue(run, "downs", 0),
                        DamageDealt = DoubleValue(run, "damageDealt", 0.0),
                        DamageTaken = DoubleValue(run, "damageTaken", 0.0),
                        Revives = IntValue(run, "revives", 0),
                        Heals = IntValue(run, "heals", 0),
                        Headshots = IntValue(run, "headshots", 0),
                        WavesSurvived = IntValue(run, "wavesSurvived", IntValue(run, "wave", 0)),
                        Xp = IntValue(run, "xp", 0),
                        DurationSeconds = DoubleValue(run, "durationSeconds", 0.0),
                        Status = StringValue(run, "status", "finished"),
                        MatchOutcome = StringValue(run, "matchOutcome", ""),
                        Message = StringValue(run, "message", "")
                    });
                }

                player.Username = cleanUsername;
                player.IsBot = BoolValue(user, "isBot", false);
                if (!botProfile)
                {
                    foreach (ProfileSummary summary in Profile.ListSummaries())
                    {
                        if (!string.Equals(summary.Username, cleanUsername, StringComparison.OrdinalIgnoreCase)) continue;
                        try { earned = LiteAchievements.Load(summary.Id); }
                        catch (IOException) { } catch (UnauthorizedAccessException) { }
                        break;
                    }
                }
                foreach (LiteAchievement award in LiteAchievements.Catalog)
                    if (earned.Contains(award.Id)) player.Achievements.Add(award);
                player.Level = IntValue(user, "level", 1);
                player.Score = allBestScore;
                player.Wave = allBestWave;
                player.Kills = Math.Max(IntValue(user, "careerKills", 0), allTotalKills);
                player.Runs = Math.Max(IntValue(user, "gamesPlayed", 0), allRunCount);
                player.Message = StringValue(user, "bestMessage", "");
                player.TotalScore = allTotalScore;
                result.Ok = true;
                result.LeaderboardPlayer = player;
                result.PlayerRuns = runs;
                return result;
            }
        }

        public static NativeServerResult FriendsList()
        {
            NativeServerResult result = new NativeServerResult();
            result.Ok = true;
            result.Friends = new List<NativeFriendInfo>();
            result.Incoming = new List<NativeFriendInfo>();
            result.Outgoing = new List<NativeFriendInfo>();
            return result;
        }

        public static bool IsLocalRun(string runId)
        {
            return !string.IsNullOrEmpty(runId) && runId.StartsWith(LocalRunPrefix, StringComparison.OrdinalIgnoreCase);
        }

        private static NativeEconomyState BuildEconomy(Dictionary<string, object> root, Profile profile)
        {
            Dictionary<string, object> user = EnsureUser(root, profile);
            decimal gold = DecimalValue(user, "gold", 0m);
            decimal totalMined = DecimalValue(root, "totalMinedGold", 0m);
            decimal pendingFees = DecimalValue(root, "pendingTransferFeeGold", 0m);
            decimal pendingOfficialMarket = decimal.Parse(UnitsToGoldText(PendingOfficialMarketUnits(root)), CultureInfo.InvariantCulture);
            decimal pendingMinerPool = pendingFees + pendingOfficialMarket;
            double personalPower = UserPower(user);
            double totalPower = TotalPower(root);
            decimal nextReward = RewardForHeight(LongValue(root, "blockHeight", 0));
            decimal personalNext = totalPower > 0.0 ? nextReward * (decimal)(personalPower / totalPower) : 0m;
            decimal personalFeeNext = totalPower > 0.0 ? pendingMinerPool * (decimal)(personalPower / totalPower) : 0m;

            NativeEconomyState economy = new NativeEconomyState();
            economy.Gold = DecimalText(gold);
            economy.ScorePoints = IntValue(user, "scorePoints", 0);
            economy.LiteMinedGold = DecimalValue(user, "miningGoldEarned", 0m) > 0m;
            economy.PersonalPower = personalPower;
            economy.NextRewardGold = DecimalText(personalNext);
            economy.NextFeeRewardGold = DecimalText(personalFeeNext);
            economy.PendingFeeGold = DecimalText(pendingMinerPool);
            economy.TotalMinedGold = DecimalText(totalMined);
            economy.TotalSupplyGold = DecimalText(GoldCap);
            economy.CatchupDue = DueBlocks(root, DateTime.UtcNow);
            economy.IntervalSeconds = MiningBlockMinutes * 60;
            economy.NextBlockAt = NextBlockAt(root, DateTime.UtcNow).ToString("o", CultureInfo.InvariantCulture);
            economy.SecondsUntilNextBlock = Math.Max(0, (int)Math.Ceiling((NextBlockAt(root, DateTime.UtcNow) - DateTime.UtcNow).TotalSeconds));
            economy.SqlLedgerVerified = true;
            economy.GoldLedgerEntries = List(root, "transactions").Count;
            economy.LastGoldTransactionAt = StringValue(root, "lastTransactionAt", "");
            economy.MinerCatalog = Catalog();
            economy.Miners = UserMiners(user);
            economy.MinerListings = MinerListings(root);
            economy.CardCatalog = CardCatalog(root);
            economy.Cards = UserCards(user);
            economy.CardListings = CardListings(root);
            economy.EquippedCards = EquippedCards(user);
            economy.PublicLedger = PublicLedger(root);
            return economy;
        }

        private static List<NativeLedgerEntry> PublicLedger(Dictionary<string, object> root)
        {
            List<NativeLedgerEntry> entries = new List<NativeLedgerEntry>();
            List<object> transactions = List(root, "transactions");
            for (int i = transactions.Count - 1; i >= 0 && entries.Count < 60; i--)
            {
                Dictionary<string, object> tx = transactions[i] as Dictionary<string, object>;
                if (tx == null) continue;
                Dictionary<string, object> payload = tx.ContainsKey("payload") ? tx["payload"] as Dictionary<string, object> : null;
                NativeLedgerEntry entry = new NativeLedgerEntry();
                entry.Type = FirstNonEmpty(StringValue(tx, "type", ""), StringValue(payload, "type", ""), "ledger");
                entry.AmountGold = FirstNonEmpty(StringValue(payload, "amountGold", ""), StringValue(payload, "priceGold", ""), StringValue(payload, "rewardGold", ""), StringValue(payload, "totalGold", ""), StringValue(payload, "feeGold", ""), "0");
                entry.From = FirstNonEmpty(StringValue(payload, "fromUsername", ""), StringValue(payload, "seller", ""), StringValue(payload, "from", ""));
                entry.To = FirstNonEmpty(StringValue(payload, "toUsername", ""), StringValue(payload, "buyer", ""), StringValue(payload, "to", ""), StringValue(tx, "username", ""));
                entry.Asset = FirstNonEmpty(StringValue(payload, "cardName", ""), StringValue(payload, "cardId", ""), StringValue(payload, "minerName", ""), StringValue(payload, "minerId", ""), StringValue(payload, "transferType", ""), StringValue(payload, "referenceType", ""));
                entry.Reference = FirstNonEmpty(StringValue(payload, "referenceId", ""), StringValue(payload, "listingId", ""), StringValue(payload, "transferId", ""), StringValue(payload, "cardInstanceId", ""), StringValue(payload, "minerInstanceId", ""), StringValue(payload, "blockHeight", ""), StringValue(tx, "id", ""));
                entry.CreatedAt = FirstNonEmpty(StringValue(tx, "at", ""), StringValue(tx, "createdAt", ""));
                entry.SerialNumber = Math.Max(0, IntValue(payload, "serialNumber", 0));
                entry.TotalSupply = Math.Max(0, IntValue(payload, "totalSupply", 0));
                entries.Add(entry);
            }
            return entries;
        }

        private static void ProcessMining(Dictionary<string, object> root, DateTime now)
        {
            EnsureRoot(root);
            DateTime last = DateValue(root, "lastMiningAt", now);
            int due = Math.Max(0, (int)Math.Floor((now - last).TotalMinutes / MiningBlockMinutes));
            double totalPower = TotalPower(root);
            if (due <= 0)
            {
                root["lastMiningAt"] = last.ToString("o", CultureInfo.InvariantCulture);
                return;
            }
            if (totalPower <= 0.0)
            {
                root["lastMiningAt"] = now.ToString("o", CultureInfo.InvariantCulture);
                return;
            }

            Dictionary<string, object> users = Object(root, "users");
            long totalMinedUnits = GoldToUnits(DecimalValue(root, "totalMinedGold", 0m));
            long capUnits = GoldToUnits(GoldCap);
            long height = LongValue(root, "blockHeight", 0);
            long pendingFeeUnits = GoldToUnits(DecimalValue(root, "pendingTransferFeeGold", 0m));
            long pendingMarketUnits = PendingOfficialMarketUnits(root);
            long startingPendingMarketUnits = pendingMarketUnits;
            int processed = 0;
            for (int block = 0; block < due && (totalMinedUnits < capUnits || pendingFeeUnits > 0L || pendingMarketUnits > 0L); block++)
            {
                long rewardUnits = GoldToUnits(RewardForHeight(height));
                long remainingUnits = capUnits - totalMinedUnits;
                if (rewardUnits > remainingUnits) rewardUnits = remainingUnits;
                if (rewardUnits < 0L) rewardUnits = 0L;
                long feeRewardUnits = pendingFeeUnits > 0L ? pendingFeeUnits : 0L;
                long marketRewardUnits = pendingMarketUnits > 0L ? pendingMarketUnits : 0L;
                long distributableUnits = rewardUnits + feeRewardUnits + marketRewardUnits;
                if (distributableUnits <= 0L) break;
                List<MiningShare> shares = new List<MiningShare>();
                decimal totalPowerUnits = 0m;
                foreach (KeyValuePair<string, object> pair in users)
                {
                    Dictionary<string, object> user = pair.Value as Dictionary<string, object>;
                    if (user == null) continue;
                    double power = UserPower(user);
                    if (power <= 0.0) continue;
                    decimal powerUnits = Math.Max(0m, Math.Round((decimal)power * PowerUnitScale, 0, MidpointRounding.AwayFromZero));
                    if (powerUnits <= 0m) continue;
                    MiningShare share = new MiningShare();
                    share.User = user;
                    share.Power = power;
                    share.PowerUnits = powerUnits;
                    shares.Add(share);
                    totalPowerUnits += powerUnits;
                }
                if (shares.Count == 0 || totalPowerUnits <= 0m) break;
                long distributedUnits = 0L;
                for (int i = 0; i < shares.Count; i++)
                {
                    decimal weighted = distributableUnits * shares[i].PowerUnits;
                    shares[i].AmountUnits = (long)Math.Floor(weighted / totalPowerUnits);
                    shares[i].Remainder = weighted % totalPowerUnits;
                    distributedUnits += shares[i].AmountUnits;
                }
                long remainderUnits = distributableUnits - distributedUnits;
                shares.Sort(delegate (MiningShare a, MiningShare b)
                {
                    int remainderCompare = b.Remainder.CompareTo(a.Remainder);
                    if (remainderCompare != 0) return remainderCompare;
                    return string.Compare(StringValue(a.User, "username", ""), StringValue(b.User, "username", ""), StringComparison.OrdinalIgnoreCase);
                });
                for (int i = 0; i < shares.Count && remainderUnits > 0L; i++)
                {
                    shares[i].AmountUnits++;
                    remainderUnits--;
                }
                for (int i = 0; i < shares.Count; i++)
                {
                    if (shares[i].AmountUnits <= 0L) continue;
                    long currentUnits = GoldToUnits(DecimalValue(shares[i].User, "gold", 0m));
                    shares[i].User["gold"] = UnitsToGoldText(currentUnits + shares[i].AmountUnits);
                    shares[i].User["miningBlocksMined"] = IntValue(shares[i].User, "miningBlocksMined", 0) + 1;
                    long earnedUnits = GoldToUnits(DecimalValue(shares[i].User, "miningGoldEarned", 0m));
                    shares[i].User["miningGoldEarned"] = UnitsToGoldText(earnedUnits + shares[i].AmountUnits);
                }
                totalMinedUnits += rewardUnits;
                pendingFeeUnits -= feeRewardUnits;
                pendingMarketUnits -= marketRewardUnits;
                height++;
                last = last.AddMinutes(MiningBlockMinutes);
                processed++;
            }
            root["totalMinedGold"] = UnitsToGoldText(totalMinedUnits);
            root["pendingTransferFeeGold"] = UnitsToGoldText(pendingFeeUnits);
            root["officialMarketRewardedGold"] = UnitsToGoldText(OfficialMarketCollectedUnits(root) - Math.Max(0L, pendingMarketUnits));
            root["blockHeight"] = height;
            root["lastMiningAt"] = last > now ? now.ToString("o", CultureInfo.InvariantCulture) : last.ToString("o", CultureInfo.InvariantCulture);
            root["lastTransactionAt"] = now.ToString("o", CultureInfo.InvariantCulture);
            AddAudit(root, "system", "MINING_CATCHUP", processed.ToString(CultureInfo.InvariantCulture) + " local mining blocks processed", new Dictionary<string, object>
            {
                { "officialMarketPaidGold", UnitsToGoldText(startingPendingMarketUnits - Math.Max(0L, pendingMarketUnits)) },
                { "pendingOfficialMarketGold", UnitsToGoldText(Math.Max(0L, pendingMarketUnits)) }
            });
            AssertGoldInvariant(root, processed > 1 ? "mining_catchup" : "mining_reward");
        }

        private static int DueBlocks(Dictionary<string, object> root, DateTime now)
        {
            DateTime last = DateValue(root, "lastMiningAt", now);
            return Math.Max(0, (int)Math.Floor((now - last).TotalMinutes / MiningBlockMinutes));
        }

        private static DateTime NextBlockAt(Dictionary<string, object> root, DateTime now)
        {
            DateTime last = DateValue(root, "lastMiningAt", now);
            return last.AddMinutes(MiningBlockMinutes);
        }

        private static decimal RewardForHeight(long height)
        {
            int halvings = (int)Math.Max(0, height / HalvingIntervalBlocks);
            if (halvings >= 60) return 0m;
            decimal reward = 50m;
            for (int i = 0; i < halvings; i++) reward /= 2m;
            return reward;
        }

        private static double TotalPower(Dictionary<string, object> root)
        {
            double total = 0.0;
            Dictionary<string, object> users = Object(root, "users");
            foreach (object value in users.Values)
            {
                Dictionary<string, object> user = value as Dictionary<string, object>;
                if (user != null) total += UserPower(user);
            }
            return total;
        }

        private static double UserPower(Dictionary<string, object> user)
        {
            if (LiteOffline.Enabled && !BoolValue(user, "liteFarmCrew", false)) return 0;
            double total = 0.0;
            List<object> miners = List(user, "miners");
            for (int i = 0; i < miners.Count; i++)
            {
                Dictionary<string, object> miner = miners[i] as Dictionary<string, object>;
                if (miner == null || BoolValue(miner, "listed", false)) continue;
                total += DoubleValue(miner, "miningPower", 0.0);
            }
            return total;
        }

        private static long OfficialMarketCollectedUnits(Dictionary<string, object> root)
        {
            long total = 0L;
            Dictionary<string, object> users = Object(root, "users");
            foreach (object value in users.Values)
            {
                Dictionary<string, object> user = value as Dictionary<string, object>;
                if (user == null) continue;
                List<object> cards = List(user, "cards");
                for (int i = 0; i < cards.Count; i++)
                {
                    Dictionary<string, object> card = cards[i] as Dictionary<string, object>;
                    if (card == null) continue;
                    if (!string.Equals(StringValue(card, "acquiredFrom", "official"), "official", StringComparison.OrdinalIgnoreCase)) continue;
                    NativeCardInfo definition = LocalCardDefinition(StringValue(card, "cardId", ""));
                    if (definition == null) continue;
                    decimal price;
                    if (!decimal.TryParse(definition.OfficialPriceGold, NumberStyles.Number, CultureInfo.InvariantCulture, out price)) price = 0m;
                    total += GoldToUnits(price);
                }
            }
            return total;
        }

        private static long PendingOfficialMarketUnits(Dictionary<string, object> root)
        {
            EnsureRoot(root);
            long collected = OfficialMarketCollectedUnits(root);
            long paid = GoldToUnits(DecimalValue(root, "officialMarketRewardedGold", 0m));
            return collected > paid ? collected - paid : 0L;
        }

        private sealed class MiningShare
        {
            public Dictionary<string, object> User;
            public double Power;
            public decimal PowerUnits;
            public long AmountUnits;
            public decimal Remainder;
        }

        private static long GoldToUnits(decimal value)
        {
            decimal clean = value < 0m ? 0m : value;
            decimal units = Math.Round(clean * GoldUnitScale, 0, MidpointRounding.AwayFromZero);
            if (units <= 0m) return 0L;
            if (units > long.MaxValue) return long.MaxValue;
            return (long)units;
        }

        private static long CeilDiv(long numerator, long denominator)
        {
            if (numerator <= 0L || denominator <= 0L) return 0L;
            return (numerator + denominator - 1L) / denominator;
        }

        private static long TransferFeeUnitsForReference(long referenceUnits)
        {
            if (referenceUnits <= 0L) return 0L;
            long baseUnits = GoldToUnits(TransferFeeBaseGold);
            long maxUnits = GoldToUnits(TransferFeeMaxGold);
            long percentageUnits = CeilDiv(referenceUnits * TransferFeeRateBasisPoints, 10000L);
            long smallTransferCap = CeilDiv(referenceUnits * TransferFeeSmallTransferCapBasisPoints, 10000L);
            long feeUnits = baseUnits + percentageUnits;
            if (maxUnits > 0L && feeUnits > maxUnits) feeUnits = maxUnits;
            if (smallTransferCap > 0L && feeUnits > smallTransferCap) feeUnits = smallTransferCap;
            return feeUnits > 0L ? feeUnits : 1L;
        }

        private static int CardFeeRateBasisPoints(Dictionary<string, object> root)
        {
            long capUnits = GoldToUnits(GoldCap);
            long minedUnits = GoldToUnits(DecimalValue(root, "totalMinedGold", 0m));
            if (minedUnits < 0L) minedUnits = 0L;
            if (minedUnits > capUnits) minedUnits = capUnits;
            long minedPpm = capUnits > 0L ? (minedUnits * CardFeeCurveScale) / capUnits : 0L;
            long liquidityPpm = minedPpm <= CardFeeCurveScale / 2L
                ? minedPpm * 2L
                : (CardFeeCurveScale - minedPpm) * 2L;
            return CardFeeMinRateBasisPoints + (int)(((CardFeeMaxRateBasisPoints - CardFeeMinRateBasisPoints) * liquidityPpm) / CardFeeCurveScale);
        }

        private static long CardFeeUnitsForReference(Dictionary<string, object> root, long referenceUnits)
        {
            if (referenceUnits <= 0L) return 0L;
            long maxUnits = GoldToUnits(CardFeeMaxGold);
            long feeUnits = CeilDiv(referenceUnits * CardFeeRateBasisPoints(root), 10000L);
            if (maxUnits > 0L && feeUnits > maxUnits) feeUnits = maxUnits;
            return feeUnits > 0L ? feeUnits : 1L;
        }

        private static long CardTransferFeeUnits(Dictionary<string, object> root, string cardId)
        {
            NativeCardInfo definition = LocalCardDefinition(cardId);
            decimal parsedPrice;
            decimal referenceValue = definition != null && decimal.TryParse(definition.OfficialPriceGold, NumberStyles.Number, CultureInfo.InvariantCulture, out parsedPrice) && parsedPrice > 0m
                ? parsedPrice
                : CardTransferFeeFallbackGold;
            return CardFeeUnitsForReference(root, GoldToUnits(referenceValue));
        }

        private static void AddPendingTransferFee(Dictionary<string, object> root, long feeUnits)
        {
            if (feeUnits <= 0L) return;
            long pending = GoldToUnits(DecimalValue(root, "pendingTransferFeeGold", 0m));
            root["pendingTransferFeeGold"] = UnitsToGoldText(pending + feeUnits);
        }

        private static string UnitsToGoldText(long units)
        {
            if (units <= 0L) return "0";
            decimal value = units / (decimal)GoldUnitScale;
            return DecimalText(value);
        }

        private static List<NativeMinerInfo> UserMiners(Dictionary<string, object> user)
        {
            List<NativeMinerInfo> result = new List<NativeMinerInfo>();
            List<object> miners = List(user, "miners");
            for (int i = 0; i < miners.Count; i++)
            {
                Dictionary<string, object> miner = miners[i] as Dictionary<string, object>;
                if (miner == null) continue;
                result.Add(new NativeMinerInfo
                {
                    MinerId = StringValue(miner, "minerId", ""),
                    InstanceId = StringValue(miner, "instanceId", ""),
                    Name = StringValue(miner, "name", "Miner"),
                    Rarity = StringValue(miner, "rarity", "Common"),
                    MiningPower = DoubleValue(miner, "miningPower", 0.0),
                    PriceGold = StringValue(miner, "priceGold", ""),
                    PriceScorePoints = IntValue(miner, "priceScorePoints", 0),
                    Listed = BoolValue(miner, "listed", false),
                    ListingId = StringValue(miner, "listingId", "")
                });
            }
            return result;
        }

        private static List<NativeMinerInfo> Catalog()
        {
            return new List<NativeMinerInfo>
            {
                new NativeMinerInfo { MinerId = "hand_crank_miner", Name = "Hand-Crank Miner", Rarity = "Common", MiningPower = 1.0, PriceGold = "500", PriceScorePoints = 2500 },
                new NativeMinerInfo { MinerId = "vacuum_tube_rig", Name = "Vacuum Tube Rig", Rarity = "Rare", MiningPower = 4.5, PriceGold = "2400", PriceScorePoints = 12000 },
                new NativeMinerInfo { MinerId = "neon_hash_array", Name = "Neon Hash Array", Rarity = "Epic", MiningPower = 15.0, PriceGold = "7200", PriceScorePoints = 45000 },
                new NativeMinerInfo { MinerId = "cold_core_tower", Name = "Cold Core Tower", Rarity = "Legendary", MiningPower = 45.0, PriceGold = "21000", PriceScorePoints = 140000 },
                new NativeMinerInfo { MinerId = "quantum_relay_farm", Name = "Quantum Relay Farm", Rarity = "Mythic", MiningPower = 120.0, PriceGold = "60000", PriceScorePoints = 420000 }
            };
        }

        private static List<NativeCardInfo> CardCatalog(Dictionary<string, object> root)
        {
            List<NativeCardInfo> cards = new List<NativeCardInfo>();
            NativeCardInfo pink = LocalCardDefinition("pink_pistol");
            NativeCardInfo red = LocalCardDefinition("red_pistol");
            foreach (NativeCardInfo card in new[] { pink, red })
            {
                if (card == null) continue;
                int minted = MintedCardCount(root, card.CardId);
                card.Minted = minted;
                card.Remaining = Math.Max(0, card.TotalSupply - minted);
                decimal price;
                if (!decimal.TryParse(card.OfficialPriceGold, NumberStyles.Number, CultureInfo.InvariantCulture, out price)) price = 0m;
                long feeUnits = CardFeeUnitsForReference(root, GoldToUnits(price));
                card.FeeGold = UnitsToGoldText(feeUnits);
                card.TotalPriceGold = UnitsToGoldText(GoldToUnits(price) + feeUnits);
                cards.Add(card);
            }
            return cards;
        }

        private static List<NativeCardInfo> UserCards(Dictionary<string, object> user)
        {
            List<NativeCardInfo> result = new List<NativeCardInfo>();
            List<object> cards = List(user, "cards");
            for (int i = 0; i < cards.Count; i++)
            {
                Dictionary<string, object> card = cards[i] as Dictionary<string, object>;
                if (card == null) continue;
                string cardId = StringValue(card, "cardId", "");
                NativeCardInfo info = LocalCardDefinition(cardId);
                if (info == null) continue;
                info.InstanceId = StringValue(card, "instanceId", "");
                info.SerialNumber = IntValue(card, "serialNumber", 0);
                info.Equipped = BoolValue(card, "equipped", false);
                info.Listed = BoolValue(card, "listed", false);
                info.ListingId = StringValue(card, "listingId", "");
                result.Add(info);
            }
            return result;
        }

        private static List<NativeCardInfo> CardListings(Dictionary<string, object> root)
        {
            List<NativeCardInfo> result = new List<NativeCardInfo>();
            Dictionary<string, object> users = Object(root, "users");
            List<object> listings = List(root, "cardListings");
            for (int i = 0; i < listings.Count; i++)
            {
                Dictionary<string, object> listing = listings[i] as Dictionary<string, object>;
                if (listing == null || !string.Equals(StringValue(listing, "status", "active"), "active", StringComparison.OrdinalIgnoreCase)) continue;
                string sellerKey = StringValue(listing, "sellerKey", "");
                object sellerObj;
                Dictionary<string, object> seller = users.TryGetValue(sellerKey, out sellerObj) ? sellerObj as Dictionary<string, object> : null;
                if (seller == null) continue;
                string cardInstanceId = StringValue(listing, "cardInstanceId", "");
                Dictionary<string, object> rawCard = FindCard(seller, cardInstanceId);
                if (rawCard == null) continue;
                NativeCardInfo card = LocalCardDefinition(StringValue(rawCard, "cardId", ""));
                if (card == null) continue;
                card.InstanceId = "";
                card.SerialNumber = IntValue(rawCard, "serialNumber", 0);
                card.Listed = true;
                card.ListingId = StringValue(listing, "listingId", "");
                card.PriceGold = StringValue(listing, "priceGold", "0");
                long feeUnits = CardFeeUnitsForReference(root, GoldToUnits(DecimalValue(listing, "priceGold", 0m)));
                card.FeeGold = UnitsToGoldText(feeUnits);
                card.TotalPriceGold = UnitsToGoldText(GoldToUnits(DecimalValue(listing, "priceGold", 0m)) + feeUnits);
                card.Seller = StringValue(seller, "username", "Player");
                result.Add(card);
            }
            return result;
        }

        private static string CanonicalCardId(string cardId)
        {
            if (string.Equals(cardId, "red_pistol", StringComparison.OrdinalIgnoreCase)) return "red_pistol";
            if (string.Equals(cardId, "pink_pistol", StringComparison.OrdinalIgnoreCase)) return "pink_pistol";
            return string.IsNullOrWhiteSpace(cardId) ? "" : cardId.Trim();
        }

        private static NativeCardInfo LocalCardDefinition(string cardId)
        {
            cardId = CanonicalCardId(cardId);
            if (string.Equals(cardId, "pink_pistol", StringComparison.OrdinalIgnoreCase))
            {
                return new NativeCardInfo
                {
                    CardId = "pink_pistol",
                    Name = "Pink Pistol",
                    Rarity = "legendary",
                    EffectType = "weapon_skin",
                    EffectSlot = "pistol_skin",
                    EffectWeapon = "Pistol",
                    Description = "Applies a pink first-person and third-person skin to the bunker Pistol.",
                    Tint = "#ff6fd8",
                    BulletTrail = "#ff9ee7",
                    Sprite = "assets/economy/cards/pink_pistol_card.png",
                    OfficialPriceGold = DecimalText(PinkPistolPriceGold),
                    TotalSupply = PinkPistolSupply
                };
            }
            if (string.Equals(cardId, "red_pistol", StringComparison.OrdinalIgnoreCase))
            {
                return new NativeCardInfo
                {
                    CardId = "red_pistol",
                    Name = "Red Pistol",
                    Rarity = "rare",
                    EffectType = "weapon_skin",
                    EffectSlot = "pistol_skin",
                    EffectWeapon = "Pistol",
                    Description = "Applies a red first-person and third-person skin to the bunker Pistol.",
                    Tint = "#d71920",
                    BulletTrail = "#ff4a3d",
                    Sprite = "assets/economy/cards/red_pistol_card.png",
                    OfficialPriceGold = DecimalText(RedPistolPriceGold),
                    TotalSupply = RedPistolSupply
                };
            }
            return null;
        }

        private static List<NativeMinerInfo> MinerListings(Dictionary<string, object> root)
        {
            List<NativeMinerInfo> result = new List<NativeMinerInfo>();
            Dictionary<string, object> users = Object(root, "users");
            List<object> listings = List(root, "minerListings");
            for (int i = 0; i < listings.Count; i++)
            {
                Dictionary<string, object> listing = listings[i] as Dictionary<string, object>;
                if (listing == null || !string.Equals(StringValue(listing, "status", "active"), "active", StringComparison.OrdinalIgnoreCase)) continue;
                string sellerKey = StringValue(listing, "sellerKey", "");
                object sellerObj;
                Dictionary<string, object> seller = users.TryGetValue(sellerKey, out sellerObj) ? sellerObj as Dictionary<string, object> : null;
                if (seller == null) continue;
                Dictionary<string, object> rawMiner = FindMiner(seller, StringValue(listing, "minerInstanceId", ""));
                if (rawMiner == null) continue;
                result.Add(new NativeMinerInfo
                {
                    MinerId = StringValue(rawMiner, "minerId", ""),
                    InstanceId = StringValue(rawMiner, "instanceId", ""),
                    Name = StringValue(rawMiner, "name", "Miner"),
                    Rarity = StringValue(rawMiner, "rarity", "Common"),
                    MiningPower = DoubleValue(rawMiner, "miningPower", 0.0),
                    PriceGold = StringValue(listing, "priceGold", "0"),
                    PriceScorePoints = IntValue(rawMiner, "priceScorePoints", 0),
                    Listed = true,
                    ListingId = StringValue(listing, "listingId", ""),
                    Seller = StringValue(seller, "username", "Player")
                });
            }
            return result;
        }

        private static Dictionary<string, NativeCardInfo> EquippedCards(Dictionary<string, object> user)
        {
            Dictionary<string, NativeCardInfo> result = new Dictionary<string, NativeCardInfo>(StringComparer.OrdinalIgnoreCase);
            List<NativeCardInfo> cards = UserCards(user);
            for (int i = 0; i < cards.Count; i++)
            {
                if (cards[i].Equipped) result[cards[i].EffectSlot] = cards[i];
            }
            return result;
        }

        private static int MintedCardCount(Dictionary<string, object> root, string cardId)
        {
            int count = 0;
            Dictionary<string, object> users = Object(root, "users");
            foreach (object value in users.Values)
            {
                Dictionary<string, object> user = value as Dictionary<string, object>;
                if (user == null) continue;
                List<object> cards = List(user, "cards");
                for (int i = 0; i < cards.Count; i++)
                {
                    Dictionary<string, object> card = cards[i] as Dictionary<string, object>;
                    if (card != null && string.Equals(StringValue(card, "cardId", ""), cardId, StringComparison.OrdinalIgnoreCase)) count++;
                }
            }
            return count;
        }

        private static NativeMinerInfo FindCatalogMiner(string minerId)
        {
            List<NativeMinerInfo> catalog = Catalog();
            for (int i = 0; i < catalog.Count; i++)
            {
                if (string.Equals(catalog[i].MinerId, minerId, StringComparison.OrdinalIgnoreCase)) return catalog[i];
            }
            return null;
        }

        private static Dictionary<string, object> FindMiner(Dictionary<string, object> user, string minerInstanceId)
        {
            List<object> miners = List(user, "miners");
            for (int i = 0; i < miners.Count; i++)
            {
                Dictionary<string, object> miner = miners[i] as Dictionary<string, object>;
                if (miner != null && string.Equals(StringValue(miner, "instanceId", ""), minerInstanceId, StringComparison.OrdinalIgnoreCase)) return miner;
            }
            return null;
        }

        private static Dictionary<string, object> FindMinerListing(Dictionary<string, object> root, string listingId)
        {
            List<object> listings = List(root, "minerListings");
            for (int i = 0; i < listings.Count; i++)
            {
                Dictionary<string, object> listing = listings[i] as Dictionary<string, object>;
                if (listing != null && string.Equals(StringValue(listing, "listingId", ""), listingId, StringComparison.OrdinalIgnoreCase)) return listing;
            }
            return null;
        }

        private static decimal MinerPriceGold(NativeMinerInfo miner)
        {
            decimal price;
            if (miner != null && decimal.TryParse(miner.PriceGold, NumberStyles.Number, CultureInfo.InvariantCulture, out price) && price > 0m) return price;
            return Math.Max(0m, miner == null ? 0m : miner.PriceScorePoints);
        }

        private static Dictionary<string, object> FindRun(List<object> runs, string runId)
        {
            for (int i = 0; i < runs.Count; i++)
            {
                Dictionary<string, object> run = runs[i] as Dictionary<string, object>;
                if (run != null && string.Equals(StringValue(run, "runId", ""), runId, StringComparison.OrdinalIgnoreCase)) return run;
            }
            return null;
        }

        private static Dictionary<string, object> EnsureUser(Dictionary<string, object> root, Profile profile)
        {
            EnsureRoot(root);
            Dictionary<string, object> users = Object(root, "users");
            string key = UserKey(profile.Username);
            Dictionary<string, object> user;
            object existing;
            if (users.TryGetValue(key, out existing)) user = existing as Dictionary<string, object>;
            else user = null;
            if (user == null)
            {
                string createdAt = DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture);
                user = new Dictionary<string, object>();
                user["username"] = profile.Username;
                user["createdAt"] = createdAt;
                user["scorePoints"] = 0;
                user["gold"] = "0";
                user["miners"] = new List<object>();
                user["cards"] = new List<object>();
                user["runIds"] = new List<object>();
                user["prestigeRank"] = 0;
                user["character"] = profile.Character;
                user["mapsPlayed"] = new Dictionary<string, object>();
                user["mapStats"] = new Dictionary<string, object>();
                user["handleHistory"] = new List<object> { new Dictionary<string, object> { { "handle", profile.Username }, { "reason", "created" }, { "firstSeenAt", createdAt }, { "lastSeenAt", createdAt } } };
                user["settingsSnapshots"] = new List<object>();
                user["levelHistory"] = new List<object>();
                user["prestigeHistory"] = new List<object>();
                user["miningBlocksMined"] = 0;
                user["miningGoldEarned"] = "0";
                users[key] = user;
            }
            user["username"] = profile.Username;
            if (!user.ContainsKey("createdAt")) user["createdAt"] = DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture);
            if (!user.ContainsKey("miners")) user["miners"] = new List<object>();
            if (!user.ContainsKey("cards")) user["cards"] = new List<object>();
            if (!user.ContainsKey("runIds")) user["runIds"] = new List<object>();
            if (!user.ContainsKey("mapsPlayed")) user["mapsPlayed"] = new Dictionary<string, object>();
            if (!user.ContainsKey("mapStats")) user["mapStats"] = new Dictionary<string, object>();
            if (!user.ContainsKey("settingsSnapshots")) user["settingsSnapshots"] = new List<object>();
            if (!user.ContainsKey("levelHistory")) user["levelHistory"] = new List<object>();
            if (!user.ContainsKey("prestigeHistory")) user["prestigeHistory"] = new List<object>();
            if (!user.ContainsKey("prestigeRank")) user["prestigeRank"] = 0;
            if (!user.ContainsKey("miningBlocksMined")) user["miningBlocksMined"] = 0;
            if (!user.ContainsKey("miningGoldEarned")) user["miningGoldEarned"] = "0";
            List<object> handleHistory = List(user, "handleHistory");
            bool handleFound = false;
            string now = DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture);
            for (int i = 0; i < handleHistory.Count; i++)
            {
                Dictionary<string, object> handle = handleHistory[i] as Dictionary<string, object>;
                if (handle == null) continue;
                if (!string.Equals(StringValue(handle, "handle", ""), profile.Username, StringComparison.OrdinalIgnoreCase)) continue;
                handle["lastSeenAt"] = now;
                handleFound = true;
                break;
            }
            if (!handleFound) handleHistory.Add(new Dictionary<string, object> { { "handle", profile.Username }, { "reason", "login" }, { "firstSeenAt", now }, { "lastSeenAt", now } });
            if (!user.ContainsKey("xp")) user["xp"] = 0;
            if (!user.ContainsKey("level")) user["level"] = 1;
            if (!user.ContainsKey("highScore")) user["highScore"] = 0;
            if (!user.ContainsKey("bestWave")) user["bestWave"] = 0;
            if (!user.ContainsKey("careerKills")) user["careerKills"] = 0;
            if (!user.ContainsKey("careerDeaths")) user["careerDeaths"] = 0;
            if (!user.ContainsKey("careerRevives")) user["careerRevives"] = 0;
            if (!user.ContainsKey("careerHeals")) user["careerHeals"] = 0;
            if (!user.ContainsKey("careerHeadshots")) user["careerHeadshots"] = 0;
            if (!user.ContainsKey("careerWavesSurvived")) user["careerWavesSurvived"] = 0;
            if (!user.ContainsKey("gamesPlayed")) user["gamesPlayed"] = 0;
            user["character"] = Math.Max(0, profile.Character);
            return user;
        }

        private static void ReconcileUserRunTotals(Dictionary<string, object> root, Dictionary<string, object> user, Profile profile)
        {
            string username = profile == null ? StringValue(user, "username", "") : profile.Username;
            int totalKills = 0;
            int totalDeaths = 0;
            int totalRevives = 0;
            int totalHeals = 0;
            int totalHeadshots = 0;
            int totalWavesSurvived = 0;
            int games = 0;
            int bestScore = 0;
            int bestWave = 0;
            List<object> runs = List(root, "runs");
            for (int i = 0; i < runs.Count; i++)
            {
                Dictionary<string, object> run = runs[i] as Dictionary<string, object>;
                if (run == null) continue;
                if (!string.Equals(StringValue(run, "username", ""), username, StringComparison.OrdinalIgnoreCase)) continue;
                if (!string.Equals(StringValue(run, "status", ""), "finished", StringComparison.OrdinalIgnoreCase)) continue;
                if (!BoolValue(run, "rewardCredited", true)) continue;
                games++;
                totalKills += Math.Max(0, IntValue(run, "kills", 0));
                totalDeaths += Math.Max(0, IntValue(run, "deaths", 0));
                totalRevives += Math.Max(0, IntValue(run, "revives", 0));
                totalHeals += Math.Max(0, IntValue(run, "heals", 0));
                totalHeadshots += Math.Max(0, IntValue(run, "headshots", 0));
                totalWavesSurvived += Math.Max(0, IntValue(run, "wavesSurvived", IntValue(run, "wave", 0)));
                bestScore = Math.Max(bestScore, Math.Max(0, IntValue(run, "score", 0)));
                bestWave = Math.Max(bestWave, Math.Max(0, IntValue(run, "wave", 0)));
            }
            user["careerKills"] = totalKills;
            user["careerDeaths"] = totalDeaths;
            user["careerRevives"] = totalRevives;
            user["careerHeals"] = totalHeals;
            user["careerHeadshots"] = totalHeadshots;
            user["careerWavesSurvived"] = totalWavesSurvived;
            user["gamesPlayed"] = games;
            user["highScore"] = bestScore;
            user["bestWave"] = bestWave;
        }

        private static void AppendSettingsSnapshot(Dictionary<string, object> user, string runId, string source, int character, Dictionary<string, object> settings)
        {
            if (user == null || settings == null || settings.Count == 0) return;
            user["lastSettingsSnapshot"] = settings;
            List<object> snapshots = List(user, "settingsSnapshots");
            snapshots.Add(new Dictionary<string, object>
            {
                { "at", DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture) },
                { "runId", runId ?? "" },
                { "source", source ?? "client" },
                { "character", Math.Max(0, character) },
                { "settings", settings }
            });
            if (snapshots.Count > 100) snapshots.RemoveRange(0, snapshots.Count - 100);
        }

        private static void AppendLevelHistory(Dictionary<string, object> user, string runId, int oldLevel, int newLevel, int xp, string reason)
        {
            if (user == null) return;
            int previous = Math.Max(1, oldLevel);
            int next = Math.Max(1, newLevel);
            if (next == previous) return;
            List<object> history = List(user, "levelHistory");
            history.Add(new Dictionary<string, object>
            {
                { "at", DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture) },
                { "runId", runId ?? "" },
                { "oldLevel", previous },
                { "newLevel", next },
                { "oldPrestige", IntValue(user, "prestigeRank", 0) },
                { "newPrestige", IntValue(user, "prestigeRank", 0) },
                { "xp", Math.Max(0, xp) },
                { "reason", reason ?? "xp_award" }
            });
            if (history.Count > 200) history.RemoveRange(0, history.Count - 200);
        }

        private static void RecordRunRollup(Dictionary<string, object> user, Dictionary<string, object> run)
        {
            if (user == null || run == null) return;
            string mapId = StringValue(run, "mapId", "bunker");
            string gameMode = CleanGameMode(StringValue(run, "gameMode", "horde_survival"));
            string key = mapId + ":" + gameMode;
            Dictionary<string, object> mapsPlayed = Object(user, "mapsPlayed");
            mapsPlayed[mapId] = IntValue(mapsPlayed, mapId, 0) + 1;
            Dictionary<string, object> mapStats = Object(user, "mapStats");
            object rowObj;
            Dictionary<string, object> row = mapStats.TryGetValue(key, out rowObj) ? rowObj as Dictionary<string, object> : null;
            if (row == null)
            {
                row = new Dictionary<string, object>();
                row["mapId"] = mapId;
                row["gameMode"] = gameMode;
                row["runs"] = 0;
                row["score"] = 0;
                row["xp"] = 0;
                row["kills"] = 0;
                row["deaths"] = 0;
                row["revives"] = 0;
                row["heals"] = 0;
                row["headshots"] = 0;
                row["wavesSurvived"] = 0;
                row["bestScore"] = 0;
                row["bestWave"] = 0;
                mapStats[key] = row;
            }
            int score = Math.Max(0, IntValue(run, "score", 0));
            int wave = Math.Max(0, IntValue(run, "wave", 0));
            row["runs"] = IntValue(row, "runs", 0) + 1;
            row["score"] = IntValue(row, "score", 0) + score;
            row["xp"] = IntValue(row, "xp", 0) + Math.Max(0, IntValue(run, "xp", 0));
            row["kills"] = IntValue(row, "kills", 0) + Math.Max(0, IntValue(run, "kills", 0));
            row["deaths"] = IntValue(row, "deaths", 0) + Math.Max(0, IntValue(run, "deaths", 0));
            row["revives"] = IntValue(row, "revives", 0) + Math.Max(0, IntValue(run, "revives", 0));
            row["heals"] = IntValue(row, "heals", 0) + Math.Max(0, IntValue(run, "heals", 0));
            row["headshots"] = IntValue(row, "headshots", 0) + Math.Max(0, IntValue(run, "headshots", 0));
            row["wavesSurvived"] = IntValue(row, "wavesSurvived", 0) + Math.Max(0, IntValue(run, "wavesSurvived", wave));
            row["bestScore"] = Math.Max(IntValue(row, "bestScore", 0), score);
            row["bestWave"] = Math.Max(IntValue(row, "bestWave", 0), wave);
            row["lastPlayedAt"] = DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture);
        }

        private static void AssertGoldInvariant(Dictionary<string, object> root, string context)
        {
            long walletUnits = 0L;
            Dictionary<string, object> users = Object(root, "users");
            foreach (object value in users.Values)
            {
                Dictionary<string, object> user = value as Dictionary<string, object>;
                if (user == null) continue;
                long units = GoldToUnits(DecimalValue(user, "gold", 0m));
                if (units < 0L) throw new InvalidOperationException("Negative local GOLD balance detected.");
                walletUnits += units;
            }
            long minedUnits = GoldToUnits(DecimalValue(root, "totalMinedGold", 0m));
            long capUnits = GoldToUnits(GoldCap);
            long officialMarketCollected = OfficialMarketCollectedUnits(root);
            long officialMarketPaid = GoldToUnits(DecimalValue(root, "officialMarketRewardedGold", 0m));
            if (walletUnits <= capUnits && minedUnits <= capUnits && walletUnits <= minedUnits && officialMarketPaid <= officialMarketCollected) return;
            Dictionary<string, object> payload = new Dictionary<string, object>();
            payload["context"] = context ?? "economy";
            payload["walletGold"] = UnitsToGoldText(walletUnits);
            payload["minedGold"] = UnitsToGoldText(minedUnits);
            payload["officialMarketCollectedGold"] = UnitsToGoldText(officialMarketCollected);
            payload["officialMarketPaidGold"] = UnitsToGoldText(officialMarketPaid);
            payload["capGold"] = DecimalText(GoldCap);
            AddAudit(root, "system", "GOLD_INVARIANT_FAILED", "Local offline GOLD ledger invariant failed", payload);
            throw new InvalidOperationException("Local offline GOLD ledger invariant failed; state was not saved.");
        }

        private static Dictionary<string, object> FindExistingUser(Dictionary<string, object> root, string username)
        {
            EnsureRoot(root);
            if (string.IsNullOrWhiteSpace(username)) return null;
            Dictionary<string, object> users = Object(root, "users");
            object existing;
            Dictionary<string, object> user = users.TryGetValue(UserKey(username), out existing) ? existing as Dictionary<string, object> : null;
            if (user != null)
            {
                if (!user.ContainsKey("cards")) user["cards"] = new List<object>();
                if (!user.ContainsKey("miners")) user["miners"] = new List<object>();
                if (!user.ContainsKey("gold")) user["gold"] = "0";
                return user;
            }
            foreach (object value in users.Values)
            {
                user = value as Dictionary<string, object>;
                if (user == null) continue;
                if (string.Equals(StringValue(user, "username", ""), username.Trim(), StringComparison.OrdinalIgnoreCase))
                {
                    if (!user.ContainsKey("cards")) user["cards"] = new List<object>();
                    if (!user.ContainsKey("miners")) user["miners"] = new List<object>();
                    if (!user.ContainsKey("gold")) user["gold"] = "0";
                    return user;
                }
            }
            return null;
        }

        private static Dictionary<string, object> FindCard(Dictionary<string, object> user, string cardInstanceId)
        {
            if (user == null || string.IsNullOrWhiteSpace(cardInstanceId)) return null;
            List<object> cards = List(user, "cards");
            for (int i = 0; i < cards.Count; i++)
            {
                Dictionary<string, object> card = cards[i] as Dictionary<string, object>;
                if (card != null && string.Equals(StringValue(card, "instanceId", ""), cardInstanceId, StringComparison.OrdinalIgnoreCase)) return card;
            }
            return null;
        }

        private static Dictionary<string, object> FindListing(Dictionary<string, object> root, string listingId)
        {
            if (string.IsNullOrWhiteSpace(listingId)) return null;
            List<object> listings = List(root, "cardListings");
            for (int i = 0; i < listings.Count; i++)
            {
                Dictionary<string, object> listing = listings[i] as Dictionary<string, object>;
                if (listing != null && string.Equals(StringValue(listing, "listingId", ""), listingId, StringComparison.OrdinalIgnoreCase)) return listing;
            }
            return null;
        }

        private static void EnsureRoot(Dictionary<string, object> root)
        {
            if (!root.ContainsKey("createdAt")) root["createdAt"] = DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture);
            if (!root.ContainsKey("users")) root["users"] = new Dictionary<string, object>();
            if (!root.ContainsKey("runs")) root["runs"] = new List<object>();
            if (!root.ContainsKey("transactions")) root["transactions"] = new List<object>();
            if (!root.ContainsKey("cardListings")) root["cardListings"] = new List<object>();
            if (!root.ContainsKey("minerListings")) root["minerListings"] = new List<object>();
            if (!root.ContainsKey("totalMinedGold")) root["totalMinedGold"] = "0";
            if (!root.ContainsKey("pendingTransferFeeGold")) root["pendingTransferFeeGold"] = "0";
            if (!root.ContainsKey("officialMarketRewardedGold")) root["officialMarketRewardedGold"] = "0";
            if (!root.ContainsKey("blockHeight")) root["blockHeight"] = 0;
            if (!root.ContainsKey("lastMiningAt")) root["lastMiningAt"] = DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture);
            root["offlineProgressionPolicy"] = "private_unranked";
            root["offlineRankedImportAllowed"] = false;
            root["offlineEconomyImportAllowed"] = false;
            root["signedLedger"] = new Dictionary<string, object>
            {
                { "format", "hmac-sha256-jsonl" },
                { "file", "offline_private_ledger.jsonl" },
                { "secret", "per-install-local-secret" },
                { "securityNote", "tamper-evident only; not server-grade anti-cheat" }
            };
            NormalizeOfflinePrivateProgression(root);
        }

        private static void NormalizeOfflinePrivateProgression(Dictionary<string, object> root)
        {
            if (BoolValue(root, "offlinePrivateMigration066", false)) return;
            int runsMarked = 0;
            List<object> runs = List(root, "runs");
            for (int i = 0; i < runs.Count; i++)
            {
                Dictionary<string, object> run = runs[i] as Dictionary<string, object>;
                if (run == null) continue;
                if (string.Equals(StringValue(run, "validationStatus", ""), "validated", StringComparison.OrdinalIgnoreCase)) continue;
                MarkOfflinePrivateRun(run, "migrated to private offline policy in 0.066");
                runsMarked++;
            }

            int usersQuarantined = 0;
            Dictionary<string, object> users = Object(root, "users");
            foreach (object value in users.Values)
            {
                Dictionary<string, object> user = value as Dictionary<string, object>;
                if (user == null) continue;
                int oldScorePoints = IntValue(user, "scorePoints", 0);
                if (oldScorePoints > 0)
                {
                    user["quarantinedOfflineScorePoints"] = IntValue(user, "quarantinedOfflineScorePoints", 0) + oldScorePoints;
                    user["scorePoints"] = 0;
                    usersQuarantined++;
                }
                ReconcileUserRunTotals(root, user, null);
                user["xp"] = 0;
                user["level"] = 1;
            }

            root["offlinePrivateMigration066"] = true;
            root["offlinePrivateMigrationAt"] = DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture);
            if (runsMarked > 0 || usersQuarantined > 0)
            {
                Dictionary<string, object> payload = new Dictionary<string, object>();
                payload["runsMarkedPrivate"] = runsMarked;
                payload["usersWithScorePointsQuarantined"] = usersQuarantined;
                AddAudit(root, "system", "OFFLINE_PRIVATE_MIGRATION", "Existing offline JSON progression was marked private/unranked and old score points were quarantined", payload);
            }
        }

        private static void AddAudit(Dictionary<string, object> root, string username, string type, string detail, object payload)
        {
            List<object> tx = List(root, "transactions");
            Dictionary<string, object> entry = new Dictionary<string, object>();
            entry["id"] = "tx-" + Guid.NewGuid().ToString("N");
            entry["at"] = DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture);
            entry["username"] = username ?? "";
            entry["type"] = type ?? "INFO";
            entry["detail"] = detail ?? "";
            if (payload != null) entry["payload"] = payload;
            tx.Add(entry);
            if (tx.Count > 2000) tx.RemoveRange(0, tx.Count - 2000);
            root["lastTransactionAt"] = Convert.ToString(entry["at"], CultureInfo.InvariantCulture);
            try
            {
                AppendSignedLedgerEntry(entry);
            }
            catch (Exception ex)
            {
                root["signedLedgerWarning"] = "Local signed ledger append failed: " + SafeText(ex.Message, 160);
            }
        }

        private static void MarkOfflinePrivateRun(Dictionary<string, object> run, string reason)
        {
            if (run == null) return;
            run["offlinePrivate"] = true;
            run["ranked"] = false;
            run["economyEligible"] = false;
            run["rewardCredited"] = false;
            run["scorePointsAwarded"] = 0;
            run["validationStatus"] = "offline_private";
            run["validationReason"] = string.IsNullOrWhiteSpace(reason) ? "offline private local play" : reason;
        }

        private sealed class LedgerTail
        {
            public long Index = 0;
            public string Signature = "";
            public bool Corrupt;
        }

        private static void AppendSignedLedgerEntry(Dictionary<string, object> auditEntry)
        {
            Directory.CreateDirectory(DataDir);
            JavaScriptSerializer serializer = new JavaScriptSerializer();
            serializer.MaxJsonLength = int.MaxValue;
            LedgerTail tail = ReadLedgerTail(serializer);
            long index = Math.Max(0L, tail.Index) + 1L;
            string at = DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture);
            string username = StringValue(auditEntry, "username", "");
            string type = StringValue(auditEntry, "type", "INFO");
            string detail = StringValue(auditEntry, "detail", "");
            object payload = auditEntry != null && auditEntry.ContainsKey("payload") ? auditEntry["payload"] : null;
            string payloadJson = SerializeForLedgerHash(serializer, payload);
            string payloadHash = Sha256Hex(payloadJson);
            string previous = tail.Corrupt && string.IsNullOrEmpty(tail.Signature) ? "corrupt-ledger-tail" : tail.Signature;
            string runId = LedgerRunId(payload);
            string material = LedgerMaterial(index.ToString(CultureInfo.InvariantCulture), at, username, type, detail, runId, previous, payloadHash);
            string signature = HmacSha256Hex(LoadOrCreateInstallSecret(), material);
            Dictionary<string, object> record = new Dictionary<string, object>();
            record["index"] = index;
            record["at"] = at;
            record["username"] = username;
            record["type"] = type;
            record["detail"] = detail;
            record["runId"] = runId;
            record["previousSignature"] = previous;
            record["payloadHash"] = payloadHash;
            record["payloadSummary"] = LedgerPayloadSummary(payload);
            record["signature"] = signature;
            File.AppendAllText(LedgerPath, serializer.Serialize(record) + Environment.NewLine, Encoding.UTF8);
        }

        private static LedgerTail ReadLedgerTail(JavaScriptSerializer serializer)
        {
            LedgerTail tail = new LedgerTail();
            if (!File.Exists(LedgerPath)) return tail;
            foreach (string raw in File.ReadLines(LedgerPath))
            {
                string line = raw == null ? "" : raw.Trim();
                if (line.Length == 0) continue;
                try
                {
                    Dictionary<string, object> row = serializer.DeserializeObject(line) as Dictionary<string, object>;
                    if (row == null)
                    {
                        tail.Corrupt = true;
                        tail.Index++;
                        tail.Signature = "corrupt-ledger-tail";
                        continue;
                    }
                    tail.Index = Math.Max(tail.Index + 1L, LongValue(row, "index", tail.Index + 1L));
                    tail.Signature = StringValue(row, "signature", tail.Signature);
                    if (string.IsNullOrWhiteSpace(tail.Signature)) tail.Corrupt = true;
                }
                catch
                {
                    tail.Corrupt = true;
                    tail.Index++;
                    tail.Signature = "corrupt-ledger-tail";
                }
            }
            return tail;
        }

        private static string SerializeForLedgerHash(JavaScriptSerializer serializer, object value)
        {
            try
            {
                return serializer.Serialize(value ?? "");
            }
            catch
            {
                return serializer.Serialize(SafeText(value, 2048));
            }
        }

        private static object LedgerPayloadSummary(object payload)
        {
            Dictionary<string, object> source = payload as Dictionary<string, object>;
            if (source == null) return SafeText(payload, 512);
            Dictionary<string, object> summary = new Dictionary<string, object>();
            string[] keys = new[]
            {
                "runId", "mapId", "gameMode", "status", "validationStatus", "validationReason",
                "score", "wave", "kills", "xp", "scorePointsAwarded", "rewardCredited",
                "amount", "priceGold", "cardId", "minerId", "instanceId", "listingId", "type"
            };
            for (int i = 0; i < keys.Length; i++)
            {
                object value;
                if (source.TryGetValue(keys[i], out value)) summary[keys[i]] = value;
            }
            return summary.Count > 0 ? (object)summary : SafeText(payload, 512);
        }

        private static string LedgerRunId(object payload)
        {
            Dictionary<string, object> source = payload as Dictionary<string, object>;
            return source == null ? "" : SafeText(StringValue(source, "runId", ""), 128);
        }

        private static string LedgerMaterial(params string[] parts)
        {
            StringBuilder sb = new StringBuilder();
            for (int i = 0; i < parts.Length; i++)
            {
                string part = parts[i] ?? "";
                sb.Append(part.Length.ToString(CultureInfo.InvariantCulture));
                sb.Append(':');
                sb.Append(part);
                sb.Append('|');
            }
            return sb.ToString();
        }

        private static byte[] LoadOrCreateInstallSecret()
        {
            Directory.CreateDirectory(DataDir);
            if (File.Exists(LedgerSecretPath))
            {
                try
                {
                    byte[] existing = Convert.FromBase64String(File.ReadAllText(LedgerSecretPath).Trim());
                    if (existing.Length >= 32) return existing;
                }
                catch { }
                try { File.Copy(LedgerSecretPath, LedgerSecretPath + "." + DateTime.UtcNow.ToString("yyyyMMddHHmmss", CultureInfo.InvariantCulture) + ".bad", true); } catch { }
            }
            byte[] secret = new byte[32];
            using (RNGCryptoServiceProvider rng = new RNGCryptoServiceProvider())
            {
                rng.GetBytes(secret);
            }
            string tmp = LedgerSecretPath + ".tmp";
            File.WriteAllText(tmp, Convert.ToBase64String(secret), Encoding.UTF8);
            if (File.Exists(LedgerSecretPath)) File.Delete(LedgerSecretPath);
            File.Move(tmp, LedgerSecretPath);
            return secret;
        }

        private static string Sha256Hex(string value)
        {
            using (SHA256 sha = SHA256.Create())
            {
                return Hex(sha.ComputeHash(Encoding.UTF8.GetBytes(value ?? "")));
            }
        }

        private static string HmacSha256Hex(byte[] secret, string value)
        {
            using (HMACSHA256 hmac = new HMACSHA256(secret))
            {
                return Hex(hmac.ComputeHash(Encoding.UTF8.GetBytes(value ?? "")));
            }
        }

        private static string Hex(byte[] bytes)
        {
            StringBuilder sb = new StringBuilder(bytes == null ? 0 : bytes.Length * 2);
            if (bytes == null) return "";
            for (int i = 0; i < bytes.Length; i++) sb.Append(bytes[i].ToString("x2", CultureInfo.InvariantCulture));
            return sb.ToString();
        }

        private static Dictionary<string, object> ReadState(string path)
        {
            if (!File.Exists(path)) return null;
            string json = File.ReadAllText(path);
            if (String.IsNullOrWhiteSpace(json)) return null;
            var serializer = new JavaScriptSerializer { MaxJsonLength = int.MaxValue };
            Dictionary<string, object> root;
            try { root = serializer.DeserializeObject(json) as Dictionary<string, object>; }
            catch (ArgumentException) { return null; }
            catch (InvalidOperationException) { return null; }
            object users, runs;
            if (root == null || !root.TryGetValue("users", out users) || !(users is Dictionary<string, object>)
                || !root.TryGetValue("runs", out runs) || !(runs is IList)) return null;
            foreach (object value in ((Dictionary<string, object>)users).Values)
                if (!(value is Dictionary<string, object>)) return null;
            foreach (object value in (IList)runs)
                if (!(value is Dictionary<string, object>)) return null;
            EnsureRoot(root);
            return root;
        }

        private static Dictionary<string, object> LoadRoot()
        {
            Directory.CreateDirectory(DataDir);
            var root = ReadState(StorePath);
            if (root != null) return root;
            bool existing = File.Exists(StorePath);
            if (!existing && !File.Exists(BackupPath) && !File.Exists(StorePath + ".tmp"))
            {
                var fresh = new Dictionary<string, object>();
                EnsureRoot(fresh);
                return fresh;
            }
            // Rotate the damaged file separately, leaving the known good backup untouched.
            var recovered = ReadState(BackupPath);
            if (recovered == null)
                throw new InvalidDataException("Cannot verify history or backup. Saving stopped. Preserve the offline_json folder and restore a verified export.");
            string broken = StorePath + "." + Guid.NewGuid().ToString("N") + ".broken";
            AddAudit(recovered, "system", "STATE_RECOVERED", "Recovered offline history from backup", existing ? broken : "Primary missing");
            SaveRoot(recovered, broken);
            return recovered;
        }

        private static void SaveRoot(Dictionary<string, object> root, string replacedPath = null)
        {
            EnsureRoot(root);
            Directory.CreateDirectory(DataDir);
            JavaScriptSerializer serializer = new JavaScriptSerializer();
            serializer.MaxJsonLength = int.MaxValue;
            string tmp = StorePath + ".tmp";
            using (FileStream file = new FileStream(tmp, FileMode.Create, FileAccess.Write, FileShare.None))
            using (StreamWriter writer = new StreamWriter(file))
            {
                writer.Write(serializer.Serialize(root));
                writer.Flush();
                file.Flush(true);
            }
            if (File.Exists(StorePath)) File.Replace(tmp, StorePath, replacedPath ?? BackupPath);
            else File.Move(tmp, StorePath);
        }

        private static string DataDir
        {
            get
            {
                string dir = Path.Combine(Profile.DataRoot, "offline_json");
                Directory.CreateDirectory(dir);
                return dir;
            }
        }

        private static string StorePath
        {
            get { return Path.Combine(DataDir, "local_state.json"); }
        }

        private static string BackupPath
        {
            get { return StorePath + ".bak"; }
        }

        private static string LedgerPath
        {
            get { return Path.Combine(DataDir, "offline_private_ledger.jsonl"); }
        }

        private static string LedgerSecretPath
        {
            get { return Path.Combine(DataDir, "offline_install_secret.key"); }
        }

        private static string UserKey(string username)
        {
            string clean = string.IsNullOrWhiteSpace(username) ? "player" : username.Trim().ToLowerInvariant();
            char[] chars = clean.ToCharArray();
            for (int i = 0; i < chars.Length; i++)
            {
                if (!char.IsLetterOrDigit(chars[i]) && chars[i] != '_' && chars[i] != '-') chars[i] = '_';
            }
            return new string(chars);
        }

        internal static bool SameLiteHandle(string a, string b)
        {
            return UserKey(a) == UserKey(b);
        }

        internal static int LiteSum(int a, int b)
        {
            return a + Math.Min(Math.Max(0, b), int.MaxValue - a);
        }

        private static string CleanGameMode(string value)
        {
            string clean = string.IsNullOrWhiteSpace(value) ? "horde_survival" : value.Trim().ToLowerInvariant();
            return string.Equals(clean, "deathmatch", StringComparison.OrdinalIgnoreCase) ? "deathmatch" : "horde_survival";
        }

        private static Dictionary<string, object> CleanSettingsSnapshot(Dictionary<string, object> source, Profile profile, string mapId, string gameMode)
        {
            Dictionary<string, object> snapshot = new Dictionary<string, object>();
            CopySettingNumber(source, snapshot, "sensitivity", 0.01, 10.0);
            CopySettingNumber(source, snapshot, "mouseAcceleration", 0.0, 5.0);
            CopySettingNumber(source, snapshot, "controllerSlot", -1.0, 16.0);
            CopySettingNumber(source, snapshot, "character", 0.0, 999.0);
            CopySettingText(source, snapshot, "aimMode", 24);
            CopySettingText(source, snapshot, "voiceMode", 24);
            CopySettingText(source, snapshot, "textureResolution", 32);
            CopySettingText(source, snapshot, "selectedMapId", 48);
            CopySettingText(source, snapshot, "mapId", 48);
            CopySettingText(source, snapshot, "gameMode", 48);
            CopySettingBool(source, snapshot, "persistentCorpses");
            CopySettingBool(source, snapshot, "controllerEnabled");
            CopySettingBool(source, snapshot, "thirdPerson");
            Dictionary<string, object> keybinds = DictionaryValue(source, "keybinds");
            if (keybinds != null && keybinds.Count > 0)
            {
                Dictionary<string, object> cleanKeybinds = new Dictionary<string, object>();
                int copied = 0;
                foreach (KeyValuePair<string, object> pair in keybinds)
                {
                    if (copied >= 64) break;
                    string key = (pair.Key ?? "").Trim();
                    if (key.Length > 32) key = key.Substring(0, 32);
                    string value = Convert.ToString(pair.Value, CultureInfo.InvariantCulture) ?? "";
                    if (value.Length > 32) value = value.Substring(0, 32);
                    if (key.Length > 0)
                    {
                        cleanKeybinds[key] = value;
                        copied++;
                    }
                }
                snapshot["keybinds"] = cleanKeybinds;
            }
            if (!snapshot.ContainsKey("character")) snapshot["character"] = Math.Max(0, profile == null ? 0 : profile.Character);
            if (!snapshot.ContainsKey("selectedMapId") && profile != null) snapshot["selectedMapId"] = profile.SelectedMapId;
            if (!snapshot.ContainsKey("mapId")) snapshot["mapId"] = string.IsNullOrWhiteSpace(mapId) && profile != null ? profile.SelectedMapId : mapId;
            if (!snapshot.ContainsKey("gameMode")) snapshot["gameMode"] = CleanGameMode(gameMode);
            return snapshot;
        }

        private static void CopySettingNumber(Dictionary<string, object> source, Dictionary<string, object> target, string key, double min, double max)
        {
            if (source == null) return;
            object value;
            if (!source.TryGetValue(key, out value) || value == null) return;
            double parsed = DoubleFromObject(value, double.NaN);
            if (double.IsNaN(parsed)) return;
            target[key] = Math.Max(min, Math.Min(max, parsed));
        }

        private static void CopySettingText(Dictionary<string, object> source, Dictionary<string, object> target, string key, int maxLen)
        {
            if (source == null) return;
            object value;
            if (!source.TryGetValue(key, out value) || value == null) return;
            string text = Convert.ToString(value, CultureInfo.InvariantCulture) ?? "";
            text = text.Trim();
            if (text.Length > maxLen) text = text.Substring(0, maxLen);
            target[key] = text;
        }

        private static void CopySettingBool(Dictionary<string, object> source, Dictionary<string, object> target, string key)
        {
            if (source == null) return;
            object value;
            if (!source.TryGetValue(key, out value) || value == null) return;
            try { target[key] = Convert.ToBoolean(value, CultureInfo.InvariantCulture); }
            catch { }
        }

        private static object ExtraValue(Dictionary<string, object> extra, string key, object fallback)
        {
            object value;
            return extra != null && extra.TryGetValue(key, out value) && value != null ? value : fallback;
        }

        private static Dictionary<string, object> DictionaryValue(Dictionary<string, object> source, string key)
        {
            if (source == null || string.IsNullOrWhiteSpace(key)) return null;
            object value;
            if (!source.TryGetValue(key, out value) || value == null) return null;
            Dictionary<string, object> dict = value as Dictionary<string, object>;
            if (dict != null) return dict;
            return null;
        }

        private static int HistoryCharacter(Dictionary<string, object> extra, Dictionary<string, object> settings, Profile profile)
        {
            object raw = ExtraValue(extra, "character", ExtraValue(extra, "characterIndex", ExtraValue(extra, "character_index", null)));
            if (raw == null && settings != null) raw = ExtraValue(settings, "character", null);
            return BoundedInt(raw, 999, Math.Max(0, profile == null ? 0 : profile.Character));
        }

        private static int BoundedInt(object value, int max, int fallback)
        {
            if (value == null) return fallback;
            try
            {
                double parsed = Convert.ToDouble(value, CultureInfo.InvariantCulture);
                if (double.IsNaN(parsed) || double.IsInfinity(parsed)) return fallback;
                return Math.Max(0, Math.Min(max, (int)Math.Floor(parsed)));
            }
            catch { return fallback; }
        }

        private static double DoubleFromObject(object value, double fallback)
        {
            if (value == null) return fallback;
            try
            {
                double parsed = Convert.ToDouble(value, CultureInfo.InvariantCulture);
                return double.IsNaN(parsed) || double.IsInfinity(parsed) ? fallback : parsed;
            }
            catch { return fallback; }
        }

        private static Dictionary<string, object> CounterMapFromExtra(Dictionary<string, object> extra, params string[] keys)
        {
            Dictionary<string, object> result = new Dictionary<string, object>();
            Dictionary<string, object> source = null;
            if (extra != null && keys != null)
            {
                for (int i = 0; i < keys.Length && source == null; i++)
                {
                    source = DictionaryValue(extra, keys[i]);
                }
            }
            if (source == null) return result;
            int copied = 0;
            foreach (KeyValuePair<string, object> pair in source)
            {
                if (copied >= 80) break;
                string key = (pair.Key ?? "").Trim();
                if (key.Length > 64) key = key.Substring(0, 64);
                if (key.Length == 0) continue;
                result[key] = BoundedInt(pair.Value, 1000000, 0);
                copied++;
            }
            return result;
        }

        private static List<object> PlayersPresentFromExtra(Dictionary<string, object> extra, Profile profile)
        {
            List<object> result = new List<object>();
            HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            Action<Dictionary<string, object>> add = delegate(Dictionary<string, object> player)
            {
                if (player == null) return;
                string username = Convert.ToString(ExtraValue(player, "username", ExtraValue(player, "handle", ExtraValue(player, "name", ""))), CultureInfo.InvariantCulture) ?? "";
                username = username.Trim();
                if (username.Length > 32) username = username.Substring(0, 32);
                string userId = Convert.ToString(ExtraValue(player, "userId", ExtraValue(player, "id", "")), CultureInfo.InvariantCulture) ?? "";
                userId = userId.Trim();
                if (userId.Length > 64) userId = userId.Substring(0, 64);
                string key = (userId.Length > 0 ? userId : username).ToLowerInvariant();
                if (key.Length == 0 || seen.Contains(key)) return;
                seen.Add(key);
                result.Add(new Dictionary<string, object>
                {
                    { "userId", userId },
                    { "username", username.Length == 0 ? "Player" : username },
                    { "localPlayer", BoolFromObject(ExtraValue(player, "localPlayer", false), false) },
                    { "splitScreen", BoolFromObject(ExtraValue(player, "splitScreen", false), false) },
                    { "controllerSlot", BoundedInt(ExtraValue(player, "controllerSlot", 0), 16, 0) }
                });
            };
            object raw = ExtraValue(extra, "playersPresent", ExtraValue(extra, "players", null));
            List<object> list = raw as List<object>;
            if (list != null)
            {
                for (int i = 0; i < list.Count && i < 8; i++)
                {
                    Dictionary<string, object> player = list[i] as Dictionary<string, object>;
                    if (player != null) add(player);
                    else add(new Dictionary<string, object> { { "username", Convert.ToString(list[i], CultureInfo.InvariantCulture) ?? "" } });
                }
            }
            if (profile != null)
            {
                add(new Dictionary<string, object> { { "userId", profile.UserId }, { "username", profile.Username }, { "localPlayer", true }, { "controllerSlot", profile.ControllerSlot } });
            }
            return result;
        }

        private static List<object> ShotEventsFromExtra(Dictionary<string, object> extra)
        {
            List<object> result = new List<object>();
            object raw = ExtraValue(extra, "shotEvents", null);
            IEnumerable enumerable = raw as IEnumerable;
            if (enumerable == null || raw is string) return result;
            int copied = 0;
            foreach (object item in enumerable)
            {
                if (!LiteOffline.Enabled && copied >= 1800) break;
                Dictionary<string, object> shot = item as Dictionary<string, object>;
                if (shot == null) continue;
                Dictionary<string, object> clean = new Dictionary<string, object>();
                clean["shotId"] = BoundedInt(ExtraValue(shot, "shotId", 0), 10000000, 0);
                clean["timestamp"] = SafeText(ExtraValue(shot, "timestamp", ""), 40);
                clean["runTimeMs"] = BoundedInt(ExtraValue(shot, "runTimeMs", 0), 86400000, 0);
                clean["player"] = SafeText(ExtraValue(shot, "player", "Player"), 32);
                clean["weapon"] = SafeText(ExtraValue(shot, "weapon", "Weapon"), 64);
                clean["weaponIndex"] = BoundedInt(ExtraValue(shot, "weaponIndex", 0), 24, 0);
                clean["upgradeLevel"] = BoundedInt(ExtraValue(shot, "upgradeLevel", 0), 10, 0);
                clean["ammoBefore"] = BoundedInt(ExtraValue(shot, "ammoBefore", 0), 9999, 0);
                clean["ammoAfter"] = BoundedInt(ExtraValue(shot, "ammoAfter", 0), 9999, 0);
                clean["x"] = Math.Round(DoubleFromObject(ExtraValue(shot, "x", 0.0), 0.0), 3);
                clean["y"] = Math.Round(DoubleFromObject(ExtraValue(shot, "y", 0.0), 0.0), 3);
                clean["aimYaw"] = Math.Round(DoubleFromObject(ExtraValue(shot, "aimYaw", 0.0), 0.0), 5);
                clean["aimPitch"] = Math.Round(DoubleFromObject(ExtraValue(shot, "aimPitch", 0.0), 0.0), 3);
                clean["aimMode"] = string.Equals(SafeText(ExtraValue(shot, "aimMode", "hip"), 8), "ads", StringComparison.OrdinalIgnoreCase) ? "ads" : "hip";
                clean["hit"] = BoolFromObject(ExtraValue(shot, "hit", false), false);
                clean["targetType"] = SafeText(ExtraValue(shot, "targetType", ""), 32);
                clean["target"] = SafeText(ExtraValue(shot, "target", ""), 96);
                clean["hitZone"] = SafeText(ExtraValue(shot, "hitZone", ""), 32);
                clean["damage"] = Math.Round(Math.Max(0.0, DoubleFromObject(ExtraValue(shot, "damage", 0.0), 0.0)), 2);
                clean["headshot"] = BoolFromObject(ExtraValue(shot, "headshot", false), false);
                result.Add(clean);
                copied++;
            }
            return result;
        }

        private static string SafeText(object value, int max)
        {
            string text = Convert.ToString(value, CultureInfo.InvariantCulture) ?? "";
            text = text.Trim();
            return text.Length > max ? text.Substring(0, max) : text;
        }

        private static bool BoolFromObject(object value, bool fallback)
        {
            if (value == null) return fallback;
            try { return Convert.ToBoolean(value, CultureInfo.InvariantCulture); }
            catch { return fallback; }
        }

        private static string CleanMatchOutcome(string value, string fallback)
        {
            string raw = string.IsNullOrWhiteSpace(value) ? fallback : value.Trim().ToLowerInvariant();
            if (raw == "survived" || raw == "died" || raw == "quit" || raw == "disconnected" || raw == "won") return raw;
            if (raw == "abandoned" || raw == "abandon" || raw == "left" || raw == "main_menu") return "quit";
            if (raw == "victory" || raw == "complete" || raw == "completed") return "won";
            if (raw == "dead" || raw == "wipe" || raw == "wiped" || raw == "game_over" || raw == "gameover") return "died";
            return fallback;
        }

        private static Dictionary<string, object> Object(Dictionary<string, object> source, string key)
        {
            object value;
            Dictionary<string, object> obj = source.TryGetValue(key, out value) ? value as Dictionary<string, object> : null;
            if (obj == null)
            {
                obj = new Dictionary<string, object>();
                source[key] = obj;
            }
            return obj;
        }

        private static List<object> List(Dictionary<string, object> source, string key)
        {
            object value;
            List<object> list = source.TryGetValue(key, out value) ? value as List<object> : null;
            if (list == null)
            {
                object[] arr = value as object[];
                if (arr != null)
                {
                    list = new List<object>(arr);
                    source[key] = list;
                }
            }
            if (list == null)
            {
                list = new List<object>();
                source[key] = list;
            }
            return list;
        }

        private static string StringValue(Dictionary<string, object> source, string key, string fallback)
        {
            object value;
            if (source == null || !source.TryGetValue(key, out value) || value == null) return fallback;
            return Convert.ToString(value, CultureInfo.InvariantCulture) ?? fallback;
        }

        private static string FirstNonEmpty(params string[] values)
        {
            if (values == null) return "";
            for (int i = 0; i < values.Length; i++)
            {
                if (!string.IsNullOrWhiteSpace(values[i])) return values[i];
            }
            return "";
        }

        private static int IntValue(Dictionary<string, object> source, string key, int fallback)
        {
            object value;
            if (source == null || !source.TryGetValue(key, out value) || value == null) return fallback;
            try { return Convert.ToInt32(value, CultureInfo.InvariantCulture); }
            catch { return fallback; }
        }

        private static long LongValue(Dictionary<string, object> source, string key, long fallback)
        {
            object value;
            if (source == null || !source.TryGetValue(key, out value) || value == null) return fallback;
            try { return Convert.ToInt64(value, CultureInfo.InvariantCulture); }
            catch { return fallback; }
        }

        private static double DoubleValue(Dictionary<string, object> source, string key, double fallback)
        {
            object value;
            if (source == null || !source.TryGetValue(key, out value) || value == null) return fallback;
            try { return Convert.ToDouble(value, CultureInfo.InvariantCulture); }
            catch { return fallback; }
        }

        private static decimal DecimalValue(Dictionary<string, object> source, string key, decimal fallback)
        {
            object value;
            if (source == null || !source.TryGetValue(key, out value) || value == null) return fallback;
            decimal parsed;
            return decimal.TryParse(Convert.ToString(value, CultureInfo.InvariantCulture), NumberStyles.Number, CultureInfo.InvariantCulture, out parsed) ? parsed : fallback;
        }

        private static bool BoolValue(Dictionary<string, object> source, string key, bool fallback)
        {
            object value;
            if (source == null || !source.TryGetValue(key, out value) || value == null) return fallback;
            try { return Convert.ToBoolean(value, CultureInfo.InvariantCulture); }
            catch { return fallback; }
        }

        private static DateTime DateValue(Dictionary<string, object> source, string key, DateTime fallback)
        {
            string text = StringValue(source, key, "");
            DateTime parsed;
            return DateTime.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out parsed) ? parsed.ToUniversalTime() : fallback;
        }

        private static bool RunWithinLastDays(Dictionary<string, object> run, int days)
        {
            DateTime finished = DateValue(run, "finishedAt", DateTime.MinValue);
            if (finished == DateTime.MinValue) finished = DateValue(run, "createdAt", DateTime.MinValue);
            if (finished == DateTime.MinValue) return false;
            return (DateTime.UtcNow - finished.ToUniversalTime()).TotalDays <= Math.Max(1, days);
        }

        private static string DecimalText(decimal value)
        {
            decimal clean = value < 0m ? 0m : value;
            return clean.ToString("0.########", CultureInfo.InvariantCulture);
        }
    }
}
