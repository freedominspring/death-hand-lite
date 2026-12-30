using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Reflection;
using System.Runtime.Serialization;
using System.Threading;

namespace DeadSignalNative
{
    internal sealed class SmpFireInput
    {
        internal string WeaponId;
        internal double Yaw, Pitch, Created;
        internal Dictionary<string, object> Payload(long sequence)
        {
            return new Dictionary<string, object> { { "weaponId", WeaponId }, { "action", "fire" },
                { "sequence", sequence }, { "yaw", Yaw }, { "pitch", Pitch } };
        }
    }

    // Prediction is a count of unacknowledged inputs, never a write to server inventory.
    internal sealed class SmpFireInputBuffer
    {
        internal const int Capacity = 4;
        internal const double MaxAge = 0.45;
        private readonly List<SmpFireInput> pending = new List<SmpFireInput>();
        internal int InFlight { get; private set; }
        internal string WeaponId { get; private set; }
        internal int Count { get { return pending.Count + InFlight; } }
        internal bool Add(SmpFireInput input, int available, double now)
        {
            Expire(now);
            if (input == null || Count >= Capacity || Count >= available || (Count > 0 && WeaponId != input.WeaponId)) return false;
            WeaponId = input.WeaponId; pending.Add(input); return true;
        }
        internal void Expire(double now) { pending.RemoveAll(input => now - input.Created > MaxAge); }
        internal List<SmpFireInput> Begin(double now, bool batch)
        {
            Expire(now);
            var result = new List<SmpFireInput>();
            if (InFlight != 0) return result;
            int count = Math.Min(pending.Count, batch ? Capacity : 1);
            result.AddRange(pending.GetRange(0, count)); pending.RemoveRange(0, count);
            InFlight = count; return result;
        }
        internal void Complete(bool keepPending) { InFlight = 0; if (!keepPending) pending.Clear(); }
        internal void DiscardPending() { pending.Clear(); }
        internal void Reset() { pending.Clear(); InFlight = 0; WeaponId = null; }
    }

    internal sealed partial class NativeServerClient
    {
        // Parent endpoint: authenticated POST /api/native/exploration-smp/action-batch.
        internal NativeServerResult ExplorationSmpActionBatch(List<Dictionary<string, object>> actions)
        {
            Dictionary<string, object> payload = IdentityPayload();
            payload["actions"] = actions;
            Dictionary<string, object> response = Post("/api/native/exploration-smp/action-batch", payload);
            NativeServerResult result = ResultFromResponse(response);
            if (result.Ok) ApplyProfileResponse(response); // Worker snapshot only; owner applies on Drain.
            return result;
        }
    }

    internal sealed partial class GameForm
    {
        private readonly SmpFireInputBuffer smpFireInputs = new SmpFireInputBuffer();
        private bool smpActionBatchEnabled, smpWeaponPredictionStopped;
        private string smpPendingWeaponAction = "";
        private int smpWeaponRequestGeneration = -1;
        private long smpWeaponStoppedSnapshot;
        private static double SmpInputNow { get { return Stopwatch.GetTimestamp() / (double)Stopwatch.Frequency; } }

        // Enable only after the server advertises actionBatch: { maxActions: 4, windowMs: 450 }.
        private void SetSmpActionBatchEnabled(bool enabled)
        {
            if (smpActionBatchEnabled == enabled) return;
            smpActionBatchEnabled = enabled;
            smpFireInputs.DiscardPending();
        }

        // Parent invokes this from ApplyExplorationSmpResult after join/full state parsing.
        private void ConfigureSmpNetworkActions(NativeServerResult result)
        {
            SyncSmpWeaponRequestGeneration();
            object value;
            if (result == null || result.SmpProfileResponse == null ||
                !result.SmpProfileResponse.TryGetValue("smpNetworkActions", out value)) return;
            var data = value as Dictionary<string, object>;
            int maxActions, windowMs;
            SetSmpActionBatchEnabled(data != null && data.ContainsKey("batchFire") && data["batchFire"] is bool &&
                (bool)data["batchFire"] && data.ContainsKey("maxActions") && int.TryParse(Convert.ToString(data["maxActions"]), out maxActions) && maxActions == SmpFireInputBuffer.Capacity &&
                data.ContainsKey("windowMs") && int.TryParse(Convert.ToString(data["windowMs"]), out windowMs) && windowMs == (int)(SmpFireInputBuffer.MaxAge * 1000));
        }

        private void SyncSmpWeaponRequestGeneration()
        {
            int current = explorationSmpRequests.Generation;
            if (smpWeaponRequestGeneration == current) return;
            smpWeaponRequestGeneration = current;
            smpFireInputs.Reset(); smpWeaponPending = false; smpPendingWeaponAction = ""; smpWeaponPredictionStopped = false;
            smpReloadRequestedWeapon = "";
            smpActionBatchEnabled = false;
            smpMuzzle = 0;
        }

        private void StopSmpWeaponPredictions()
        {
            smpFireInputs.Complete(false); smpMuzzle = 0;
            if (explorationSmpHeldActionKind == "ak" || explorationSmpHeldActionKind == "plasma" || explorationSmpHeldActionKind == "frontier")
                explorationSmpHeldActionTimer = 0;
            smpWeaponPredictionStopped = true;
            NativeSmpInventoryItem item = SmpEquippedItem();
            smpWeaponStoppedSnapshot = item == null || item.Weapon == null ? 0 : item.Weapon.Received;
        }

        private void UpdateSmpNetworkActions(bool acceptsInput)
        {
            SyncSmpWeaponRequestGeneration();
            NativeSmpInventoryItem item = SmpEquippedItem();
            if (smpWeaponPredictionStopped && item != null && item.Weapon != null &&
                item.Weapon.Received > smpWeaponStoppedSnapshot && !item.Jammed && item.Durability > 0)
                smpWeaponPredictionStopped = false;
            if (!acceptsInput || !explorationSmpCombatMode || item == null || item.Jammed || item.Durability <= 0)
                smpFireInputs.DiscardPending();
            if (!smpWeaponPending && !smpWeaponPredictionStopped) DispatchSmpFireInputs();
        }

        private bool BufferSmpFire(NativeSmpInventoryItem item, double yaw, double pitch)
        {
            bool canBatch = smpActionBatchEnabled && item.Weapon.Capacity > 0;
            if (smpWeaponPredictionStopped || (smpWeaponPending && (!canBatch || smpPendingWeaponAction != "fire"))) return false;
            int available = item.Weapon.Capacity > 0 ? item.Weapon.Magazine : SmpFireInputBuffer.Capacity;
            if (!smpFireInputs.Add(new SmpFireInput { WeaponId = item.ItemId, Yaw = yaw, Pitch = pitch, Created = SmpInputNow },
                available, SmpInputNow)) return false;
            if (smpWeaponPending) return true;
            if (DispatchSmpFireInputs()) return true;
            smpFireInputs.Reset(); return false;
        }

        private bool DispatchSmpFireInputs()
        {
            if (smpWeaponPending) return false;
            var inputs = smpFireInputs.Begin(SmpInputNow, smpActionBatchEnabled);
            if (inputs.Count == 0) return false;
            NativeSmpInventoryItem item = explorationSmpInventory == null ? null : explorationSmpInventory.Find(inputs[0].WeaponId);
            if (item == null || item.Weapon == null || item.Jammed || item.Durability <= 0) { StopSmpWeaponPredictions(); return false; }
            long sequence = item.Weapon.Sequence;
            var payloads = new List<Dictionary<string, object>>();
            for (int i = 0; i < inputs.Count; i++) payloads.Add(inputs[i].Payload(sequence + i + 1));
            bool batch = smpActionBatchEnabled && item.Weapon.Capacity > 0;
            bool queued = QueueExplorationSmpRequest("weapon", delegate(NativeServerClient client) {
                if (SmpInputNow - inputs[0].Created > SmpFireInputBuffer.MaxAge)
                    return new NativeServerResult { Error = "Fire input expired while waiting for an earlier action." };
                return batch ? client.ExplorationSmpActionBatch(payloads) :
                    client.ExplorationSmpAttack("", inputs[0].Yaw, inputs[0].Pitch, inputs[0].WeaponId, "fire", sequence + 1);
            }, delegate(NativeServerResult result) {
                smpWeaponPending = false; smpPendingWeaponAction = "";
                if (result.Ok) {
                    ApplyOnlineResult(result); ApplyExplorationSmpResult(result);
                    NativeSmpInventoryItem corrected = explorationSmpInventory.Find(inputs[0].WeaponId);
                    bool accepted = corrected != null && corrected.Weapon != null && corrected.Weapon.Sequence == sequence + inputs.Count;
                    if (batch) {
                        object value;
                        var summary = result.SmpProfileResponse != null && result.SmpProfileResponse.TryGetValue("actionBatch", out value)
                            ? value as Dictionary<string, object> : null;
                        accepted = accepted && summary != null && summary.ContainsKey("stopped") && summary["stopped"] is bool && !(bool)summary["stopped"];
                    }
                    bool healthy = corrected != null && !corrected.Jammed && corrected.Durability > 0;
                    smpFireInputs.Complete(accepted && healthy && smpEquippedWeapon == inputs[0].WeaponId);
                    if (!accepted || !healthy) {
                        StopSmpWeaponPredictions(); smpWeaponRetry = 0.5;
                        explorationSmpFullSyncTimer = 0; explorationSmpSyncTimer = 0;
                    }
                    if (!string.IsNullOrWhiteSpace(result.QuickplayMessage) && result.QuickplayMessage != "Miss.") SetMessage(result.QuickplayMessage, 1);
                } else {
                    StopSmpWeaponPredictions(); smpWeaponRetry = 0.5;
                    SetMessage(result.Error, 1.5);
                    explorationSmpFullSyncTimer = 0; explorationSmpSyncTimer = 0;
                }
            });
            smpWeaponPending = queued;
            smpPendingWeaponAction = queued ? "fire" : "";
            if (!queued) smpFireInputs.Complete(false);
            return queued;
        }

        private int SmpPredictedMagazine(NativeSmpInventoryItem item)
        {
            return Math.Max(0, item.Weapon.Magazine - (smpFireInputs.WeaponId == item.ItemId ? smpFireInputs.Count : 0));
        }
    }

    internal static class SmpNetworkActionTests
    {
        private static void Check(bool passed, string message) { if (!passed) throw new Exception("SMP networking: " + message); }
        private static void DrainUntil(SmpRequestPump pump, Func<bool> done)
        {
            var watch = Stopwatch.StartNew();
            while (!done() && watch.ElapsedMilliseconds < 3000) { pump.Drain(); Thread.Sleep(1); }
            Check(done(), "fixture timed out");
        }
        internal static void Run()
        {
            SmpWeaponActionTests.Run();
            RejectedEffects();
            var reply = new NativeServerResult { Ok = true };
            int ui = Thread.CurrentThread.ManagedThreadId;
            var pump = new SmpRequestPump();
            using (var readRelease = new ManualResetEvent(false))
            using (var readStarted = new ManualResetEvent(false))
            using (var mutationRelease = new ManualResetEvent(false))
            {
                var order = new List<string>(); int running = 0, maxRunning = 0, staleReads = 0;
                pump.Enqueue("chunks", delegate { readStarted.Set(); readRelease.WaitOne(); return reply; }, delegate { staleReads++; });
                Check(readStarted.WaitOne(3000), "read did not start");
                pump.Enqueue("command", delegate { int count = Interlocked.Increment(ref running); maxRunning = Math.Max(maxRunning, count);
                    mutationRelease.WaitOne(); Interlocked.Decrement(ref running); return reply; }, delegate { Check(Thread.CurrentThread.ManagedThreadId == ui, "background UI callback"); order.Add("first"); });
                pump.Enqueue("position", delegate { Check(order.Count == 2, "position overtook input"); return reply; }, delegate { order.Add("position"); });
                pump.Enqueue("weapon", delegate { Check(order.Count == 1, "next mutation started before correction");
                    int count = Interlocked.Increment(ref running); maxRunning = Math.Max(maxRunning, count); Interlocked.Decrement(ref running); return reply; }, delegate { order.Add("shot"); });
                Check(!pump.Enqueue("weapon", delegate { return reply; }, delegate { }), "duplicate mutation admitted");
                mutationRelease.Set(); DrainUntil(pump, () => order.Count == 3);
                Check(staleReads == 0 && maxRunning == 1, "reads blocked shots or mutations overlapped");
                readRelease.Set(); DrainUntil(pump, () => pump.Count == 0);
                Check(staleReads == 0, "stale read replaced an edit");
            }
            pump.Enqueue("chunks", delegate { return new NativeServerResult { Ok = true, SmpHasPlayerState = true,
                SmpInventory = new NativeSmpInventory(), SmpProfileResponse = new Dictionary<string, object>(), ProfileResponse = new Dictionary<string, object>() }; },
                delegate(NativeServerResult result) { Check(!result.SmpHasPlayerState && result.SmpInventory == null &&
                    result.SmpProfileResponse == null && result.ProfileResponse == null, "read-only full state escaped projection"); });
            DrainUntil(pump, () => pump.Count == 0);
            using (var release = new ManualResetEvent(false))
            {
                int reads = 0;
                pump.Enqueue("weapon", delegate { release.WaitOne(); return reply; }, delegate { });
                pump.Enqueue("chunks", delegate { return reply; }, delegate { reads++; });
                try { DrainUntil(pump, () => reads == 1); }
                finally { release.Set(); DrainUntil(pump, () => pump.Count == 0); }
                Check(reads == 1, "sustained fire starved independent terrain streaming");
            }
            using (var release = new ManualResetEvent(false))
            {
                int callbacks = 0;
                pump.Enqueue("weapon", delegate { release.WaitOne(); return reply; }, delegate { throw new Exception("Cancelled callback delivered"); });
                pump.Cancel();
                Check(pump.Enqueue("weapon", delegate { return reply; }, delegate { callbacks++; }), "old generation owns new key");
                release.Set(); DrainUntil(pump, () => pump.Count == 0);
                Check(callbacks == 1, "cancelled completion removed new key");
            }
            using (var release = new ManualResetEvent(false))
            {
                int calls = 0, positionAt = -1;
                pump.Enqueue("first", delegate { release.WaitOne(); return reply; }, delegate { calls++; });
                pump.Enqueue("position", delegate { return reply; }, delegate { positionAt = calls; });
                for (int i = 0; i < 5; i++) pump.Enqueue("fair" + i, delegate { return reply; }, delegate { calls++; });
                release.Set(); DrainUntil(pump, () => pump.Count == 0);
                Check(positionAt <= 3, "continuous input starved position delivery");
            }
            using (var release = new ManualResetEvent(false))
            {
                pump.Enqueue("command", delegate { release.WaitOne(); return reply; }, delegate { });
                for (int i = 0; i < 6; i++) Check(pump.Enqueue("input" + i, delegate { return reply; }, delegate { }), "bounded queue capacity");
                int effects = 0;
                if (pump.Enqueue("overflow", delegate { return reply; }, delegate { })) effects++;
                Check(effects == 0, "rejected enqueue played prediction");
                release.Set(); DrainUntil(pump, () => pump.Count == 0);
            }
            var buffer = new SmpFireInputBuffer();
            for (int i = 0; i < 4; i++) Check(buffer.Add(new SmpFireInput { WeaponId = "weapon_ak47", Created = i * .12 }, 30, i * .12), "buffer rejected paced shot");
            Check(!buffer.Add(new SmpFireInput { WeaponId = "weapon_ak47", Created = .36 }, 30, .36), "unbounded prediction buffer");
            var batch = buffer.Begin(.36, true); Check(batch.Count == 4 && buffer.Count == 4, "batch lost active predictions");
            buffer.Complete(false); Check(buffer.Count == 0, "jam/error retained pending predictions");
            Check(buffer.Add(new SmpFireInput { WeaponId = "weapon_ak47", Created = 1 }, 1, 1), "one available round rejected");
            Check(!buffer.Add(new SmpFireInput { WeaponId = "weapon_ak47", Created = 1 }, 1, 1), "prediction exceeded authoritative ammo");
            Check(buffer.Begin(1.5, true).Count == 0, "expired input fired");
            Console.WriteLine("SMP networking: read latency, FIFO input priority, single mutation, UI delivery, cancellation, read projection, bounds/expiry/prediction rejection PASS");
        }

        private static void RejectedEffects()
        {
            const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
            var form = (GameForm)FormatterServices.GetUninitializedObject(typeof(GameForm));
            Action<string, object> set = (name, value) => typeof(GameForm).GetField(name, flags).SetValue(form, value);
            var profile = new Profile { ServerUrl = "http://127.0.0.1:1", UserId = "fixture", ProfileId = "fixture" };
            var pump = new SmpRequestPump();
            var inventory = new NativeSmpInventory();
            var item = new NativeSmpInventoryItem { ItemId = "weapon_ak47", Quantity = 1, Durability = 100, MaxDurability = 100,
                Weapon = new SmpWeaponSnapshot { Magazine = 30, Capacity = 30, IntervalMs = 120 } };
            inventory.Items.Add(item);
            set("profile", profile); set("serverClient", new NativeServerClient(profile));
            set("explorationSmpRequests", pump); set("smpFireInputs", new SmpFireInputBuffer());
            set("explorationSmpInventory", inventory); set("smpEquippedWeapon", "weapon_ak47");
            set("explorationSmpActive", true); set("explorationSmpCombatMode", true); set("explorationSmpHealth", 100);
            using (var release = new ManualResetEvent(false))
            {
                var reply = new NativeServerResult { Ok = true };
                pump.Enqueue("command", delegate { release.WaitOne(); return reply; }, delegate { });
                for (int i = 0; i < 6; i++) pump.Enqueue("input" + i, delegate { return reply; }, delegate { });
                try {
                    foreach (string action in new[] { "fire", "melee" }) {
                        set("smpWeaponRetry", 0.0);
                        typeof(GameForm).GetMethod("SubmitSmpWeapon", flags).Invoke(form, new object[] { action });
                        Check((double)typeof(GameForm).GetField("smpMuzzle", flags).GetValue(form) == 0 &&
                            (double)typeof(GameForm).GetField("explorationSmpHeldActionTimer", flags).GetValue(form) == 0,
                            "actual rejected " + action + " triggered animation/muzzle");
                        Check(!(bool)typeof(GameForm).GetField("smpWeaponPending", flags).GetValue(form), "rejected shot stranded pending flag");
                        Check(item.Weapon.Magazine == 30 && item.Weapon.Sequence == 0, "prediction mutated authoritative ammo/sequence");
                    }
                    item.Durability = 0;
                    string label = (string)typeof(GameForm).GetMethod("SmpWeaponLabel", flags).Invoke(form, new object[] { "AK47" });
                    Check(label.Contains("Broken 0 / 100") && label.Contains("Repair"), "broken condition/repair hint missing");
                    item.Durability = 100;
                    set("smpWeaponPending", true); set("smpPendingWeaponAction", "reload"); set("smpActionBatchEnabled", true);
                    Check(!(bool)typeof(GameForm).GetMethod("BufferSmpFire", flags).Invoke(form, new object[] { item, 0.0, 0.0 }),
                        "fire predicted behind a pending reload");
                    var fireBuffer = (SmpFireInputBuffer)typeof(GameForm).GetField("smpFireInputs", flags).GetValue(form);
                    fireBuffer.Add(new SmpFireInput { WeaponId = item.ItemId, Created = 0 }, 30, 0);
                    var capabilities = new NativeServerResult { SmpProfileResponse = new Dictionary<string, object> {
                        { "smpNetworkActions", new Dictionary<string, object> { { "batchFire", true }, { "maxActions", 4 }, { "windowMs", 450 } } } } };
                    typeof(GameForm).GetMethod("ConfigureSmpNetworkActions", flags).Invoke(form, new object[] { capabilities });
                    typeof(GameForm).GetMethod("ConfigureSmpNetworkActions", flags).Invoke(form, new object[] { capabilities });
                    Check(fireBuffer.Count == 1, "repeated unchanged capability erased buffered shots");
                    typeof(GameForm).GetMethod("ConfigureSmpNetworkActions", flags).Invoke(form, new object[] { new NativeServerResult {
                        SmpProfileResponse = new Dictionary<string, object> { { "smpNetworkActions", new Dictionary<string, object> {
                            { "batchFire", true }, { "maxActions", "invalid" }, { "windowMs", 450 } } } } } });
                    Check(!(bool)typeof(GameForm).GetField("smpActionBatchEnabled", flags).GetValue(form), "malformed capability enabled prediction");
                } finally { pump.Cancel(); release.Set(); DrainUntil(pump, () => pump.Count == 0); }
            }
        }
    }
}
