using System;
using System.Collections.Generic;
using System.Threading;

namespace DeadSignalNative
{
    internal sealed partial class GameForm
    {
        private NativeWorldEvent deathmatchPlacementEvent;
        private readonly Queue<Action> deathmatchLedgerWork = new Queue<Action>();
        private bool deathmatchLedgerWorker;

        // Keep the final kill, placement event and finish request in submission order.
        private void QueueDeathmatchLedgerWork(Action action)
        {
            lock (deathmatchLedgerWork)
            {
                deathmatchLedgerWork.Enqueue(action);
                if (deathmatchLedgerWorker) return;
                deathmatchLedgerWorker = true;
            }
            ThreadPool.QueueUserWorkItem(delegate
            {
                for (;;)
                {
                    Action next;
                    lock (deathmatchLedgerWork)
                    {
                        if (deathmatchLedgerWork.Count == 0) { deathmatchLedgerWorker = false; return; }
                        next = deathmatchLedgerWork.Dequeue();
                    }
                    try { next(); }
                    catch (Exception ex) { RunOnUi(delegate { menuStatus = "Deathmatch sync: " + ex.Message; }); }
                }
            });
        }

        private void QueueDeathmatchRunFinish(PendingRunFinish finish)
        {
            if (finish.HordeCommands == null) finish.PlacementEvent = deathmatchPlacementEvent;
            deathmatchPlacementEvent = null;
            currentRunId = "";
            currentRunUsesSocket = false;
            pendingRunFinish = finish;
            pendingRunFinishInFlight = false;
            pendingRunFinishTimer = 0;
            SavePendingRunFinish(finish);
            onlineMessage = menuStatus = "Run complete. Saving results in the background...";
            UpdatePendingRunFinish(0);
        }

        private void CompletePendingRunFinish(PendingRunFinish finish, NativeServerResult result, bool deathmatchFinish)
        {
            if (!ReferenceEquals(pendingRunFinish, finish) || IsDisposed) return;
            if (deathmatchFinish && result.Ok && !serverClient.TryApplyFinishedProfile(result.ProfileResponse))
            {
                // A concurrent HTTP poll may own the profile gate; never wait for it on the UI thread.
                ThreadPool.QueueUserWorkItem(delegate
                {
                    Thread.Sleep(25);
                    RunOnUi(delegate { CompletePendingRunFinish(finish, result, deathmatchFinish); });
                });
                return;
            }
            pendingRunFinishInFlight = false;
            if (result.Ok)
            {
                if (deathmatchFinish) profile.EndExperiencePreview(finish.RunId);
                if (finish.HordeCommands != null) lock (hordePendingCommands) hordePendingCommands.Clear();
                pendingRunFinish = null;
                DeletePendingRunFinish();
                lastFinishedRunId = string.IsNullOrEmpty(result.RunId) ? finish.RunId : result.RunId;
                onlineReady = true;
                onlineMessage = result.Accepted ? "Pending run saved online" : "Pending run rejected by server";
                menuStatus = onlineMessage;
                SetMessage(onlineMessage, 2.0);
                profile.Save();
                if (!socketClient.IsLive) StartSocketConnection();
                return;
            }
            if (!IsTransientServerError(result.Error))
            {
                pendingRunFinish = null;
                DeletePendingRunFinish();
                onlineReady = false;
                onlineMessage = "Run save failed: " + result.Error;
                menuStatus = onlineMessage;
                SetMessage("Run save failed", 2.4);
                return;
            }
            pendingRunFinishTimer = NextPendingRunRetrySeconds(finish.Attempts);
            onlineReady = false;
            onlineMessage = "Run save pending; retry " + (finish.Attempts + 1).ToString(System.Globalization.CultureInfo.InvariantCulture) + " soon.";
            menuStatus = "Run save pending: " + result.Error;
            if (!socketClient.IsLive) StartSocketConnection();
        }

        private static NativeServerResult SubmitDeathmatchRunFinish(PendingRunFinish finish, NativeServerClient worker)
        {
            if (finish.PlacementEvent != null)
            {
                NativeServerResult placement = worker.SendRunEvent(finish.PlacementEvent);
                if (!placement.Ok && IsTransientServerError(placement.Error)) return placement;
                // The target/sequence is stable across retries; the server owns award deduplication.
            }
            return worker.FinishRun(finish.RunId, finish.Score, finish.Wave, finish.Kills,
                finish.DurationSeconds, finish.Message, finish.MapId, finish.GameMode, finish.Metadata);
        }
    }
}

