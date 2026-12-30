using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Threading;

namespace DeadSignalNative
{
    // Only this short completion lock is shared with the worker; it never covers I/O.
    internal sealed class PerformanceEconomyPump
    {
        private sealed class Work
        {
            internal int Generation;
            internal bool Mutation;
            internal bool Due;
            internal readonly CancellationTokenSource Cancellation = new CancellationTokenSource();
            internal NativeServerResult Result;
            internal bool Completed;
            internal Action<NativeServerResult> Receive;
        }

        private readonly object completionLock = new object();
        private readonly Func<double> now;
        private readonly Action<Action> dispatch;
        private Work active;
        private int generation;
        private int failures;
        private double nextRefreshAt;
        internal bool NeedsReconciliation { get; private set; }

        internal PerformanceEconomyPump() : this(
            delegate { return (double)Stopwatch.GetTimestamp() / Stopwatch.Frequency; },
            delegate(Action action)
            {
                if (!ThreadPool.QueueUserWorkItem(delegate { action(); }))
                    throw new InvalidOperationException("Could not queue economy request.");
            }) { }

        internal PerformanceEconomyPump(Func<double> clock, Action<Action> queue)
        {
            now = clock;
            dispatch = queue;
        }

        internal bool InFlight { get { return active != null; } }
        internal double RefreshDelay { get { return Math.Max(0.0, nextRefreshAt - now()); } }
        internal bool CanRefresh { get { return !InFlight && RefreshDelay <= 0.0; } }

        internal void Invalidate()
        {
            generation++;
            failures = 0;
            nextRefreshAt = 0.0;
            NeedsReconciliation = false;
            // A started transaction cannot be recalled. Keep its slot until the worker exits.
            if (active != null) active.Cancellation.Cancel();
        }

        internal bool TryStart(Func<NativeServerResult> send, bool mutation, bool due,
            Action<NativeServerResult> receive, bool runPrerequisite)
        {
            if (InFlight || (mutation && NeedsReconciliation)) return false;
            if (!mutation && !runPrerequisite && RefreshDelay > 0.0) return false;
            Work work = new Work { Generation = generation, Mutation = mutation, Due = due, Receive = receive };
            active = work;
            try
            {
                dispatch(delegate
                {
                    NativeServerResult result = null;
                    try
                    {
                        if (!work.Cancellation.IsCancellationRequested) result = send();
                        if (result == null) result = new NativeServerResult { Ok = false, Error = "No economy response received." };
                    }
                    catch (Exception ex)
                    {
                        result = new NativeServerResult { Ok = false, Error = ex.Message };
                    }
                    lock (completionLock)
                    {
                        work.Result = result;
                        work.Completed = true;
                    }
                });
            }
            catch (Exception ex)
            {
                lock (completionLock)
                {
                    work.Result = new NativeServerResult { Ok = false, Error = ex.Message };
                    work.Completed = true;
                }
            }
            return true;
        }

        // Called on the UI thread even after leaving an economy page.
        internal bool Drain()
        {
            Work work;
            lock (completionLock)
            {
                work = active;
                if (work == null || !work.Completed) return false;
                active = null;
            }
            bool current = work.Generation == generation && !work.Cancellation.IsCancellationRequested;
            work.Cancellation.Dispose();
            if (!current) return true;
            bool ok = work.Result != null && work.Result.Ok && work.Result.Economy != null;
            if (!ok && work.Result != null && work.Result.Ok)
                work.Result = new NativeServerResult { Ok = false, Error = "The server returned no economy state." };
            failures = ok ? 0 : Math.Min(6, failures + 1);
            double interval = work.Due ? 1.0 : 8.0;
            // An overdue countdown never overrides a completion-based retry deadline.
            nextRefreshAt = now() + (ok ? interval : Math.Min(30.0, Math.Max(interval, Math.Pow(2.0, failures - 1))));
            if (work.Mutation && !ok) NeedsReconciliation = true;
            if (!work.Mutation && ok) NeedsReconciliation = false;
            if (work.Receive != null) work.Receive(work.Result);
            return true;
        }
    }

    internal sealed class PerformanceEconomyIdentity
    {
        private readonly Profile source;
        private readonly NativeServerClient client;
        private readonly string profileId, userId, username, token, serverUrl, serverCode;

        internal PerformanceEconomyIdentity(Profile profile, NativeServerClient owner)
        {
            source = profile;
            client = owner;
            profileId = profile.ProfileId;
            userId = profile.UserId;
            username = profile.Username;
            token = profile.Token;
            serverUrl = profile.ServerUrl;
            serverCode = profile.ServerCode;
        }

        internal bool Matches(Profile profile, NativeServerClient owner)
        {
            return ReferenceEquals(profile, source) && ReferenceEquals(owner, client) &&
                profile.ProfileId == profileId && profile.UserId == userId &&
                profile.Username == username && profile.Token == token &&
                profile.ServerUrl == serverUrl && profile.ServerCode == serverCode;
        }
    }

    internal sealed partial class GameForm
    {
        // Parent integration, in each edition's DeadSignalNative.cs:
        // 1. Replace the bodies of RefreshEconomy, SyncMiningBlocks, UpdateEconomyAutoRefresh,
        //    BuySelectedMiner, BuySelectedOfficialCard, EquipSelectedCard, SendGoldToHandle,
        //    SendPendingCardToHandle, ListPendingCardForSale, CancelSelectedCardListing,
        //    BuySelectedMarketListing, SendPendingMinerToHandle, ListPendingMinerForSale,
        //    CancelSelectedMinerListing, BuySelectedMinerMarketListing with calls to the
        //    corresponding Performance-prefixed method, forwarding the unchanged arguments.
        // 2. Keep UpdateEconomyAutoRefresh on every UI tick, including outside economy menus.
        // 3. Invalidate before ActivateLocalProfile's CopyFrom, at entry to TryServerLogin,
        //    before server URL/identity replacement, and at entry to OnFormClosed.
        // 4. Before LoadContentForCurrentMap in StartNewNativeRun (after its lobby branch),
        //    and in BeginLobbySessionRun (after map validation), apply the edition's existing
        //    login/offline policy first, then:
        //      if (!PerformancePrepareRunEconomy(StartNewNativeRun)) return;
        //    or:
        //      if (!PerformancePrepareRunEconomy(delegate { BeginLobbySessionRun(session); })) return;
        //    Native login guard: if (!onlineReady && !TryServerLogin()) return;
        //    Local login guard: if (!onlineReady && CurrentRunRequiresHostedServer() && !TryServerLogin()) return;
        //    Remove ONLY the EconomyState / ApplyOnlineResult(economyResult) pair from
        //    TryStartServerRun. Leave login, StartRunOnline, and Local offline fallback intact.
        // 5. Call PerformanceCancelEconomyRunPreparation at entry to BackMenuAction and
        //    OpenMenuSection (ModernMenus.cs), so away-and-back navigation cannot resume an old start.
        // 6. Test entry points: PerformanceEconomyTests.Run and RunPerformanceEconomyUiSelfTest.
        private readonly PerformanceEconomyPump performanceEconomy = new PerformanceEconomyPump();
        private PerformanceEconomyIdentity performanceEconomyIdentity;
        private bool performanceEconomyWasReady;
        private bool performanceEconomyRunContinuation;
        private Action performanceEconomyPendingRun;
        private int performanceEconomyRunRequestGeneration;

        // Back/tab navigation cancels a deferred start without cancelling a submitted transaction.
        private void PerformanceCancelEconomyRunPreparation()
        {
            CancelBotDeathmatchLaunch();
            performanceEconomyRunRequestGeneration++;
            performanceEconomyPendingRun = null;
        }

        // Call before profile CopyFrom, explicit login/reconnect, server identity changes, and form close.
        private void PerformanceInvalidateEconomySession()
        {
            performanceEconomy.Invalidate();
            performanceEconomyIdentity = null;
            PerformanceCancelEconomyRunPreparation();
            pendingGoldRecipient = "";
            pendingCardTransferInstanceId = pendingCardTransferName = "";
            pendingCardListingInstanceId = pendingCardListingName = "";
            pendingMinerTransferInstanceId = pendingMinerTransferName = "";
            pendingMinerListingInstanceId = pendingMinerListingName = "";
        }

        private void PerformanceCheckEconomySession()
        {
            if (performanceEconomyIdentity != null &&
                (!performanceEconomyIdentity.Matches(profile, serverClient) ||
                 (performanceEconomyWasReady && !onlineReady)))
                PerformanceInvalidateEconomySession();
            if (performanceEconomyIdentity == null && profile != null && serverClient != null)
                performanceEconomyIdentity = new PerformanceEconomyIdentity(profile, serverClient);
            performanceEconomyWasReady = onlineReady;
        }

        private bool PerformanceQueueEconomy(Func<NativeServerClient, NativeServerResult> send,
            string success, NativeMenuPage destination, bool mutation, bool due, bool automatic)
        {
            PerformanceCheckEconomySession();
            if (IsDisposed || Disposing || (!onlineReady && !LiteOffline.Enabled) || serverClient == null)
            {
                if (!automatic) menuStatus = "Connect to the server before using the mining farm.";
                return false;
            }
            if (performanceEconomy.InFlight || (mutation && performanceEconomy.NeedsReconciliation) ||
                (!mutation && !performanceEconomy.CanRefresh))
            {
                if (!automatic) menuStatus = performanceEconomy.InFlight ? "Economy request in progress." :
                    performanceEconomy.NeedsReconciliation ? "Refresh the mining farm to confirm the last transaction before submitting another." :
                    "Mining refresh is waiting for its retry timer.";
                return false;
            }
            if (mutation && online.Economy != null && !online.Economy.Available) {
                menuStatus = "Economy paused: " + online.Economy.AvailabilityError;
                return false;
            }

            PerformanceEconomyIdentity identity = performanceEconomyIdentity;
            // Existing factory snapshots all identity/settings and suppresses profile writes.
            // No SMP endpoint or SMP state is involved.
            NativeServerClient worker = serverClient.CreateSmpWorkerClient();
            if (!automatic) menuPage = destination;
            NativeMenuPage statusPage = menuPage;
            string waiting = mutation ? "Submitting economy transaction..." : "Refreshing mining farm...";
            menuStatus = waiting;
            return performanceEconomy.TryStart(delegate { return send(worker); }, mutation, due,
                delegate(NativeServerResult result)
                {
                    if (IsDisposed || Disposing || !identity.Matches(profile, serverClient)) return;
                    // Economy replies own the wallet/inventory, not a concurrent run's XP or login.
                    // ApplyOnlineResult also persists profile data and is not needed for this result.
                    if (result.Ok)
                    {
                        online.Economy = result.Economy;
                        if (result.Economy != null && result.Economy.LiteMinedGold)
                            LiteUnlock(profile, "first-gold");
                    }
                    bool showStatus = IsMenuVisible() && menuPage == statusPage && textEntryMode == TextEntryMode.None;
                    if (showStatus && (!automatic || !result.Ok || due || menuStatus == waiting))
                        menuStatus = result.Ok ? (result.Economy != null && !result.Economy.Available ?
                            "Economy paused: " + result.Economy.AvailabilityError : success) :
                            (string.IsNullOrWhiteSpace(result.Error) ? "Economy request failed." : result.Error) +
                            (mutation ? " Transaction outcome may be unknown; refresh before trying again." : "");
                }, false);
        }

        private void PerformanceRefreshEconomy()
        {
            PerformanceQueueEconomy(delegate(NativeServerClient client) { return client.EconomyState(); },
                "Mining farm refreshed.", IsEconomyMenuPage(menuPage) ? menuPage : NativeMenuPage.Economy,
                false, false, false);
        }

        private void PerformanceSyncMiningBlocks()
        {
            PerformanceQueueEconomy(delegate(NativeServerClient client) { return client.SyncMining(); },
                "Local mining ledger updated.", IsEconomyMenuPage(menuPage) ? menuPage : NativeMenuPage.Economy,
                false, true, false);
        }

        private void PerformanceUpdateEconomyAutoRefresh(double dt)
        {
            PerformanceCheckEconomySession();
            bool drained = performanceEconomy.Drain();
            if (!performanceEconomy.InFlight && performanceEconomyPendingRun != null)
            {
                Action resume = performanceEconomyPendingRun;
                performanceEconomyPendingRun = null;
                resume();
                drained = true;
            }
            economyRefreshTimer = performanceEconomy.RefreshDelay;
            if (drained || IsDisposed || Disposing || !IsMenuVisible() || !IsEconomyMenuPage(menuPage) ||
                (!onlineReady && !LiteOffline.Enabled) || textEntryMode != TextEntryMode.None || !performanceEconomy.CanRefresh) return;
            bool due = online.Economy.Available && EconomyCountdownSeconds(online.Economy) <= 0;
            PerformanceQueueEconomy(delegate(NativeServerClient client)
                { return due ? client.SyncMining() : client.EconomyState(); },
                due ? "Mining block awarded and synced." : "Mining farm refreshed.",
                menuPage, false, due, true);
        }

        // Wrap the pre-run continuation, after login/offline policy and before resetting gameplay.
        // Remove only the synchronous EconomyState pair from TryStartServerRun.
        private bool PerformancePrepareRunEconomy(Action continueRun)
        {
            if (IsDisposed || Disposing) return false;
            if (performanceEconomyRunContinuation) return true;
            PerformanceCheckEconomySession();
            if (!onlineReady) return true; // Preserve the Local offline and existing login policies.
            PerformanceEconomyIdentity identity = performanceEconomyIdentity;
            NativeMenuPage page = menuPage;
            string map = CurrentMap().Id, mode = pendingGameMode, lobby = online.LobbyCode, nonce = online.StartNonce;
            bool wasRunning = running;
            int requestGeneration = performanceEconomyRunRequestGeneration;
            Func<bool> stillRequested = delegate
            {
                return !IsDisposed && !Disposing && requestGeneration == performanceEconomyRunRequestGeneration &&
                    identity.Matches(profile, serverClient) &&
                    menuPage == page && CurrentMap().Id == map && pendingGameMode == mode &&
                    online.LobbyCode == lobby && online.StartNonce == nonce && running == wasRunning;
            };
            if (performanceEconomy.InFlight)
            {
                if (performanceEconomyPendingRun == null)
                    performanceEconomyPendingRun = delegate { if (stillRequested()) continueRun(); };
                menuStatus = "Waiting for the economy request before starting the run.";
                return false;
            }
            NativeServerClient worker = serverClient.CreateSmpWorkerClient();
            menuStatus = "Refreshing equipped cards before starting...";
            performanceEconomy.TryStart(delegate { return worker.EconomyState(); }, false, false,
                delegate(NativeServerResult result)
                {
                    if (IsDisposed || Disposing || !identity.Matches(profile, serverClient)) return;
                    if (result.Ok) online.Economy = result.Economy;
                    if (!stillRequested()) return;
                    // The previous preflight used the last confirmed state on a refresh failure.
                    if (!result.Ok) menuStatus = result.Error;
                    performanceEconomyRunContinuation = true;
                    try { continueRun(); }
                    finally { performanceEconomyRunContinuation = false; }
                }, true);
            return false;
        }

        internal static void RunPerformanceEconomyUiSelfTest()
        {
            // No constructor, handles, assets, server, saves, or production data in this UI-state fixture.
            GameForm form = (GameForm)System.Runtime.Serialization.FormatterServices.GetUninitializedObject(typeof(GameForm));
            GC.SuppressFinalize(form);
            double now = 0.0;
            Queue<Action> queued = new Queue<Action>();
            PerformanceEconomyPump pump = new PerformanceEconomyPump(delegate { return now; }, queued.Enqueue);
            Profile value = new Profile { ProfileId = "economy-ui-fixture", Username = "Fixture", UserId = "fixture",
                Token = "fixture", ServerUrl = "http://127.0.0.1:1" };
            System.Reflection.BindingFlags fields = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance;
            typeof(GameForm).GetField("profile", fields).SetValue(form, value);
            typeof(GameForm).GetField("serverClient", fields).SetValue(form, new NativeServerClient(value));
            typeof(GameForm).GetField("online", fields).SetValue(form, new NativeOnlineState());
            typeof(GameForm).GetField("performanceEconomy", fields).SetValue(form, pump);
            form.onlineReady = true;
            form.menuPage = NativeMenuPage.EconomyCardShop;
            form.online.Economy.Gold = "12";
            int requests = 0;
            Func<NativeServerClient, NativeServerResult> send = delegate
            {
                requests++;
                return new NativeServerResult { Ok = true, Economy = new NativeEconomyState { Gold = "17" } };
            };
            if (!form.PerformanceQueueEconomy(send, "Bought fixture.", NativeMenuPage.EconomyCardShop, true, false, false))
                throw new InvalidOperationException("UI fixture request was not queued.");
            if (requests != 0 || form.online.Economy.Gold != "12")
                throw new InvalidOperationException("UI performed I/O or optimistically credited GOLD.");
            if (form.PerformanceQueueEconomy(send, "Duplicate.", NativeMenuPage.EconomyCardShop, true, false, false))
                throw new InvalidOperationException("UI duplicate action accepted.");
            form.PerformanceCancelEconomyRunPreparation();
            form.menuPage = NativeMenuPage.Main;
            form.menuStatus = "Back remained usable.";
            queued.Dequeue()();
            if (form.online.Economy.Gold != "12") throw new InvalidOperationException("Worker touched UI state.");
            form.PerformanceUpdateEconomyAutoRefresh(0.03);
            if (requests != 1 || form.menuPage != NativeMenuPage.Main || form.menuStatus != "Back remained usable." ||
                form.online.Economy.Gold != "17")
                throw new InvalidOperationException("Completion changed page/status after Back or lost authoritative wallet.");

            form.menuPage = NativeMenuPage.Economy;
            form.PerformanceQueueEconomy(send, "Old profile.", NativeMenuPage.Economy, true, false, false);
            queued.Dequeue()(); // Response arrived, but has not yet reached the UI.
            form.PerformanceInvalidateEconomySession();
            value.CopyFrom(new Profile { ProfileId = "new", UserId = "new", Username = "New",
                Token = "new", ServerUrl = "http://127.0.0.1:2" });
            form.online.Economy = new NativeEconomyState { Gold = "99" };
            form.menuStatus = "New profile.";
            form.PerformanceUpdateEconomyAutoRefresh(0.03);
            if (form.online.Economy.Gold != "99" || form.menuStatus != "New profile.")
                throw new InvalidOperationException("Old completion overwrote the new profile.");

            form.PerformanceQueueEconomy(delegate { return new NativeServerResult { Ok = false, Error = "fixture failure" }; },
                "Unexpected.", NativeMenuPage.Economy, true, false, false);
            queued.Dequeue()();
            form.PerformanceUpdateEconomyAutoRefresh(0.03);
            if (!form.menuStatus.Contains("fixture failure") || form.online.Economy.Gold != "99" ||
                !pump.NeedsReconciliation)
                throw new InvalidOperationException("Mutation failure lost the error or confirmed balance.");
            form.menuPage = NativeMenuPage.Main;
            now = 100.0;
            form.PerformanceUpdateEconomyAutoRefresh(0.03);
            if (queued.Count != 0) throw new InvalidOperationException("Mutation was retried outside economy menus.");
            Console.WriteLine("Performance economy UI PASS: no optimistic credit, duplicate guard, Back stays usable, stale profile result discarded, error and confirmed balance retained.");
        }

        private void PerformanceSendGoldToHandle(string recipient, string amount)
        {
            PerformanceCheckEconomySession();
            recipient = (recipient ?? "").Trim();
            amount = (amount ?? "").Trim();
            if (string.IsNullOrWhiteSpace(recipient))
            {
                menuStatus = "Enter a player handle first.";
                return;
            }
            decimal parsed;
            if (!decimal.TryParse(amount, NumberStyles.Number, CultureInfo.InvariantCulture, out parsed) || parsed <= 0m)
            {
                menuStatus = "Enter a valid GOLD amount.";
                return;
            }
            if (!PerformanceQueueEconomy(delegate(NativeServerClient client) { return client.SendGold(recipient, parsed.ToString("0.########", CultureInfo.InvariantCulture)); },
                "Sent " + parsed.ToString("0.########", CultureInfo.InvariantCulture) + " GOLD to " + recipient + ".", NativeMenuPage.Economy, true, false, false)) return;
        }

        private void PerformanceCancelSelectedCardListing(int cardIndex)
        {
            PerformanceCheckEconomySession();
            NativeEconomyState economy = online.Economy ?? new NativeEconomyState();
            if (cardIndex < 0 || cardIndex >= economy.Cards.Count)
            {
                menuStatus = "Card is not in your inventory.";
                return;
            }
            NativeCardInfo card = economy.Cards[cardIndex];
            if (string.IsNullOrWhiteSpace(card.ListingId))
            {
                menuStatus = "That card is not listed.";
                return;
            }
            string requestId0 = card.ListingId;
            if (!PerformanceQueueEconomy(delegate(NativeServerClient client) { return client.CancelCardListing(requestId0); },
                "Cancelled listing for " + card.Name + ".", NativeMenuPage.EconomyCards, true, false, false)) return;
        }

        private void PerformanceBuySelectedOfficialCard(int catalogIndex)
        {
            PerformanceCheckEconomySession();
            NativeEconomyState economy = online.Economy ?? new NativeEconomyState();
            if (catalogIndex < 0 || catalogIndex >= economy.CardCatalog.Count)
            {
                menuStatus = "Card is not available.";
                return;
            }
            NativeCardInfo card = economy.CardCatalog[catalogIndex];
            if (card.Remaining <= 0 && card.TotalSupply > 0)
            {
                menuStatus = card.Name + " is sold out.";
                return;
            }
            string requestId0 = card.CardId;
            if (!PerformanceQueueEconomy(delegate(NativeServerClient client) { return client.BuyOfficialCard(requestId0); },
                "Bought " + card.Name + ".", NativeMenuPage.EconomyCardShop, true, false, false)) return;
        }

        private void PerformanceBuySelectedMarketListing(int listingIndex)
        {
            PerformanceCheckEconomySession();
            NativeEconomyState economy = online.Economy ?? new NativeEconomyState();
            if (listingIndex < 0 || listingIndex >= economy.CardListings.Count)
            {
                menuStatus = "Marketplace listing is not available.";
                return;
            }
            NativeCardInfo listing = economy.CardListings[listingIndex];
            string requestId0 = listing.ListingId;
            if (!PerformanceQueueEconomy(delegate(NativeServerClient client) { return client.BuyCardListing(requestId0); },
                "Bought " + listing.Name + " from " + listing.Seller + " for " + CardBuyerTotalGold(listing) + " GOLD total.", NativeMenuPage.EconomyMarketplace, true, false, false)) return;
        }

        private void PerformanceSendPendingCardToHandle(string recipient)
        {
            PerformanceCheckEconomySession();
            recipient = (recipient ?? "").Trim();
            if (string.IsNullOrWhiteSpace(recipient))
            {
                menuStatus = "Enter a player handle first.";
                return;
            }
            if (string.IsNullOrWhiteSpace(pendingCardTransferInstanceId))
            {
                menuStatus = "Choose a card to send first.";
                return;
            }
            string cardName = string.IsNullOrWhiteSpace(pendingCardTransferName) ? "card" : pendingCardTransferName;
            string requestId0 = pendingCardTransferInstanceId;
            if (!PerformanceQueueEconomy(delegate(NativeServerClient client) { return client.SendCard(recipient, requestId0); },
                "Sent " + cardName + " to " + recipient + ".", NativeMenuPage.Economy, true, false, false)) return;
            pendingCardTransferInstanceId = "";
            pendingCardTransferName = "";
        }

        private void PerformanceListPendingMinerForSale(string price)
        {
            PerformanceCheckEconomySession();
            decimal parsed;
            if (!decimal.TryParse((price ?? "").Trim(), NumberStyles.Number, CultureInfo.InvariantCulture, out parsed) || parsed <= 0m)
            {
                menuStatus = "Enter a valid GOLD sale price.";
                return;
            }
            if (string.IsNullOrWhiteSpace(pendingMinerListingInstanceId))
            {
                menuStatus = "Choose a miner to list first.";
                return;
            }
            string cleanPrice = parsed.ToString("0.########", CultureInfo.InvariantCulture);
            string minerName = string.IsNullOrWhiteSpace(pendingMinerListingName) ? "miner" : pendingMinerListingName;
            string requestId0 = pendingMinerListingInstanceId;
            if (!PerformanceQueueEconomy(delegate(NativeServerClient client) { return client.ListMiner(requestId0, cleanPrice); },
                "Listed " + minerName + " for " + cleanPrice + " GOLD.", NativeMenuPage.Economy, true, false, false)) return;
            pendingMinerListingInstanceId = "";
            pendingMinerListingName = "";
        }

        private void PerformanceSendPendingMinerToHandle(string recipient)
        {
            PerformanceCheckEconomySession();
            recipient = (recipient ?? "").Trim();
            if (string.IsNullOrWhiteSpace(recipient))
            {
                menuStatus = "Enter a player handle first.";
                return;
            }
            if (string.IsNullOrWhiteSpace(pendingMinerTransferInstanceId))
            {
                menuStatus = "Choose a miner to send first.";
                return;
            }
            string minerName = string.IsNullOrWhiteSpace(pendingMinerTransferName) ? "miner" : pendingMinerTransferName;
            string requestId0 = pendingMinerTransferInstanceId;
            if (!PerformanceQueueEconomy(delegate(NativeServerClient client) { return client.SendMiner(recipient, requestId0); },
                "Sent " + minerName + " to " + recipient + ".", NativeMenuPage.Economy, true, false, false)) return;
            pendingMinerTransferInstanceId = "";
            pendingMinerTransferName = "";
        }

        private void PerformanceEquipSelectedCard(int cardIndex)
        {
            PerformanceCheckEconomySession();
            NativeEconomyState economy = online.Economy ?? new NativeEconomyState();
            if (cardIndex < 0 || cardIndex >= economy.Cards.Count)
            {
                menuStatus = "Card is not in your inventory.";
                return;
            }
            NativeCardInfo card = economy.Cards[cardIndex];
            string requestId0 = card.InstanceId;
            if (!PerformanceQueueEconomy(delegate(NativeServerClient client) { return client.EquipCard(requestId0); },
                "Equipped " + card.Name + ".", NativeMenuPage.EconomyCards, true, false, false)) return;
        }

        private void PerformanceBuySelectedMinerMarketListing(int listingIndex)
        {
            PerformanceCheckEconomySession();
            NativeEconomyState economy = online.Economy ?? new NativeEconomyState();
            if (listingIndex < 0 || listingIndex >= economy.MinerListings.Count)
            {
                menuStatus = "Miner marketplace listing is not available.";
                return;
            }
            NativeMinerInfo listing = economy.MinerListings[listingIndex];
            string requestId0 = listing.ListingId;
            if (!PerformanceQueueEconomy(delegate(NativeServerClient client) { return client.BuyMinerListing(requestId0); },
                "Bought " + MinerLabel(listing) + " from " + listing.Seller + " for " + listing.PriceGold + " GOLD.", NativeMenuPage.Economy, true, false, false)) return;
        }

        private void PerformanceCancelSelectedMinerListing(int minerIndex)
        {
            PerformanceCheckEconomySession();
            NativeEconomyState economy = online.Economy ?? new NativeEconomyState();
            if (minerIndex < 0 || minerIndex >= economy.Miners.Count)
            {
                menuStatus = "Miner is not in your farm.";
                return;
            }
            NativeMinerInfo miner = economy.Miners[minerIndex];
            if (string.IsNullOrWhiteSpace(miner.ListingId))
            {
                menuStatus = "That miner is not listed.";
                return;
            }
            string requestId0 = miner.ListingId;
            if (!PerformanceQueueEconomy(delegate(NativeServerClient client) { return client.CancelMinerListing(requestId0); },
                "Cancelled listing for " + MinerLabel(miner) + ".", NativeMenuPage.Economy, true, false, false)) return;
        }

        private void PerformanceListPendingCardForSale(string price)
        {
            PerformanceCheckEconomySession();
            decimal parsed;
            if (!decimal.TryParse((price ?? "").Trim(), NumberStyles.Number, CultureInfo.InvariantCulture, out parsed) || parsed <= 0m)
            {
                menuStatus = "Enter a valid GOLD sale price.";
                return;
            }
            if (string.IsNullOrWhiteSpace(pendingCardListingInstanceId))
            {
                menuStatus = "Choose a card to list first.";
                return;
            }
            string cleanPrice = parsed.ToString("0.########", CultureInfo.InvariantCulture);
            string cardName = string.IsNullOrWhiteSpace(pendingCardListingName) ? "card" : pendingCardListingName;
            string requestId0 = pendingCardListingInstanceId;
            if (!PerformanceQueueEconomy(delegate(NativeServerClient client) { return client.ListCard(requestId0, cleanPrice); },
                "Listed " + cardName + " for " + cleanPrice + " GOLD.", NativeMenuPage.Economy, true, false, false)) return;
            pendingCardListingInstanceId = "";
            pendingCardListingName = "";
        }

        private void PerformanceBuySelectedMiner(int catalogIndex)
        {
            PerformanceCheckEconomySession();
            NativeEconomyState economy = online.Economy ?? new NativeEconomyState();
            if (catalogIndex < 0 || catalogIndex >= economy.MinerCatalog.Count)
            {
                menuStatus = "Miner is not available.";
                return;
            }
            NativeMinerInfo miner = economy.MinerCatalog[catalogIndex];
            string requestId0 = miner.MinerId;
            if (!PerformanceQueueEconomy(delegate(NativeServerClient client) { return client.BuyMiner(requestId0); },
                "Bought " + miner.Name + " for " + miner.PriceScorePoints.ToString(CultureInfo.InvariantCulture) + " Score Points.", NativeMenuPage.Economy, true, false, false)) return;
        }

    }

    internal static class PerformanceEconomyTests
    {
        private static void Check(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
        }

        private static NativeServerResult Success()
        {
            return new NativeServerResult { Ok = true, Economy = new NativeEconomyState { Gold = "17" } };
        }

        public static void Run()
        {
            double time = 0.0;
            Queue<Action> work = new Queue<Action>();
            PerformanceEconomyPump pump = new PerformanceEconomyPump(delegate { return time; }, work.Enqueue);
            int sends = 0, applies = 0;
            Func<NativeServerResult> success = delegate { sends++; return Success(); };
            Action<NativeServerResult> apply = delegate(NativeServerResult result) { Check(result.Ok, "Unexpected failure."); applies++; };
            Check(pump.TryStart(success, true, false, apply, false), "Mutation was not queued.");
            Check(sends == 0 && pump.InFlight, "Caller performed synchronous I/O.");
            Check(!pump.TryStart(success, true, false, apply, false), "Duplicate action accepted.");
            Check(!pump.TryStart(success, false, true, apply, false), "Refresh overlapped mutation.");
            time = 50.0;
            work.Dequeue()();
            Check(applies == 0 && pump.InFlight, "Worker applied a UI result.");
            Check(pump.Drain() && applies == 1 && sends == 1, "Delayed mutation was not applied once.");
            Check(!pump.Drain() && applies == 1, "Completion was replayed.");
            Check(pump.RefreshDelay == 8.0, "Deadline ran down during delayed request.");

            time = 58.0;
            Check(pump.TryStart(success, false, true, apply, false), "Due refresh was not queued.");
            work.Dequeue()(); pump.Drain();
            for (int tick = 0; tick < 29; tick++)
            {
                time += 1.0 / 30.0;
                Check(!pump.TryStart(success, false, true, apply, false), "Overdue countdown bypassed retry timer.");
            }
            time = 59.1;
            Func<NativeServerResult> failure = delegate { sends++; return new NativeServerResult { Error = "fixture timeout" }; };
            for (int retry = 0; retry < 8; retry++)
            {
                Check(pump.TryStart(failure, false, true, null, false), "Retry was not admitted at its deadline.");
                work.Dequeue()(); pump.Drain();
                double expected = Math.Min(30.0, Math.Pow(2.0, Math.Min(6, retry + 1) - 1));
                Check(Math.Abs(pump.RefreshDelay - expected) < 0.0001, "Failure backoff incorrect.");
                Check(!pump.TryStart(failure, false, true, null, false), "Failure retried immediately.");
                time += expected;
            }

            Check(pump.TryStart(failure, true, false, null, false), "Mutation failure fixture did not start.");
            work.Dequeue()(); pump.Drain();
            Check(pump.NeedsReconciliation, "Uncertain mutation was not guarded.");
            Check(!pump.TryStart(success, true, false, null, false), "Uncertain mutation was blindly resubmitted.");
            time += 30.0;
            Check(pump.TryStart(success, false, false, null, false), "Reconciliation was not queued.");
            work.Dequeue()(); pump.Drain();
            Check(!pump.NeedsReconciliation, "Confirmed state did not release mutation guard.");

            Check(pump.TryStart(success, true, false, apply, false), "Cancellation fixture did not start.");
            int beforeSends = sends, beforeApplies = applies;
            pump.Invalidate(); pump.Invalidate(); // A -> B -> A is a different session.
            Check(!pump.TryStart(success, true, false, apply, false), "Invalidation released an active request slot.");
            work.Dequeue()(); pump.Drain();
            Check(sends == beforeSends && applies == beforeApplies, "Cancelled queued work sent or applied.");
            Check(pump.CanRefresh, "New session remained on an old retry timer.");

            Profile profile = new Profile { ProfileId = "a", UserId = "user-a", Username = "A",
                Token = "token-a", ServerUrl = "http://127.0.0.1:1", ServerCode = "A" };
            NativeServerClient client = new NativeServerClient(profile);
            PerformanceEconomyIdentity identity = new PerformanceEconomyIdentity(profile, client);
            Check(identity.Matches(profile, client), "Initial session mismatch.");
            string[] fields = { "ProfileId", "UserId", "Username", "Token", "ServerUrl", "ServerCode" };
            foreach (string field in fields)
            {
                System.Reflection.FieldInfo info = typeof(Profile).GetField(field);
                object old = info.GetValue(profile);
                info.SetValue(profile, "changed");
                Check(!identity.Matches(profile, client), "Missed identity change: " + field);
                info.SetValue(profile, old);
            }
            Check(!identity.Matches(new Profile(), client), "Profile replacement accepted.");
            Check(!identity.Matches(profile, new NativeServerClient(profile)), "Client replacement accepted.");
            // The shared factory performs no request, suppresses profile writes, and owns a frozen identity.
            NativeServerClient worker = client.CreateSmpWorkerClient();
            profile.Token = "new-token";
            System.Reflection.MethodInfo payloadMethod = typeof(NativeServerClient).GetMethod("IdentityPayload",
                System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
            Dictionary<string, object> payload = (Dictionary<string, object>)payloadMethod.Invoke(worker, null);
            Check((string)payload["token"] == "token-a", "Worker identity followed a later login.");
            System.Reflection.MethodInfo applyProfile = typeof(NativeServerClient).GetMethod("ApplyProfileResponse",
                System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
            applyProfile.Invoke(worker, new object[] { new Dictionary<string, object> {
                { "token", "stale" }, { "profile", new Dictionary<string, object> { { "xp", 500 } } } } });
            Check(profile.Token == "new-token" && profile.TotalXp == 0, "Worker touched live profile.");

            VerifyDelayedThread();
            GameForm.RunPerformanceEconomyUiSelfTest();
            Console.WriteLine("Performance economy PASS: deferred I/O, single inflight, duplicate actions, due deadlines, capped backoff, reconciliation, cancellation, delayed stale results, profile/token/server changes.");
        }

        private static void VerifyDelayedThread()
        {
            using (ManualResetEvent entered = new ManualResetEvent(false))
            using (ManualResetEvent release = new ManualResetEvent(false))
            using (ManualResetEvent finished = new ManualResetEvent(false))
            {
                int uiThread = Thread.CurrentThread.ManagedThreadId;
                int workerThread = uiThread, applied = 0;
                Thread background = null;
                PerformanceEconomyPump pump = new PerformanceEconomyPump(delegate { return 0.0; },
                    delegate(Action action)
                    {
                        background = new Thread(delegate() { try { action(); } finally { finished.Set(); } });
                        background.IsBackground = true;
                        background.Start();
                    });
                try
                {
                    Check(pump.TryStart(delegate
                    {
                        workerThread = Thread.CurrentThread.ManagedThreadId;
                        entered.Set();
                        if (!release.WaitOne(5000)) throw new InvalidOperationException("Fixture release timed out.");
                        return Success();
                    }, true, false, delegate { applied++; }, false), "Delayed worker rejected.");
                    Check(entered.WaitOne(5000), "Delayed worker did not enter.");
                    Check(workerThread != uiThread && !pump.Drain(), "UI blocked or completion appeared early.");
                    pump.Invalidate();
                    Check(pump.InFlight, "Active request lost its slot on a profile switch.");
                    release.Set();
                    Check(finished.WaitOne(5000), "Delayed worker did not finish.");
                    Check(pump.Drain() && applied == 0, "Late result crossed session generation.");
                }
                finally
                {
                    release.Set();
                    if (background != null) background.Join();
                }
            }
        }
    }
}
