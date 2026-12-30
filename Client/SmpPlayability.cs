using System;
using System.Collections.Generic;
using System.Threading;

namespace DeadSignalNative
{
    // Independent read stream; one ordered mutation worker. Only Drain applies replies.
    internal sealed class SmpRequestPump
    {
        private sealed class Work
        {
            internal string Key;
            internal int Generation;
            internal Func<NativeServerResult> Send;
            internal Action<NativeServerResult> Receive;
            internal NativeServerResult Result;
            internal long ReadRevision;
            internal bool ReadOverlappedMutation, Completed;
        }
        private readonly List<Work> pending = new List<Work>();
        private readonly Queue<Work> reads = new Queue<Work>();
        private readonly HashSet<string> keys = new HashSet<string>();
        private readonly object gate = new object();
        private Work active, activeRead;
        private int generation;
        private long readRevision;
        private bool draining;
        private int inputsSincePosition;
        internal int Generation { get { lock (gate) return generation; } }
        internal int Count { get { lock (gate) return pending.Count + reads.Count + (active == null ? 0 : 1) + (activeRead == null ? 0 : 1); } }
        private static bool IsRead(string key) { return key == "chunks"; }
        private static bool InvalidatesTerrain(string key) { return key != "position" && key != "weapon"; }

        internal bool Enqueue(string key, Func<NativeServerResult> send, Action<NativeServerResult> receive)
        {
            lock (gate)
            {
                if (string.IsNullOrEmpty(key) || send == null || receive == null || keys.Contains(key)) return false;
                bool read = IsRead(key);
                if (read ? reads.Count >= 3 : pending.Count >= 6) return false;
                keys.Add(key);
                Work work = new Work { Key = key, Generation = generation, Send = send, Receive = receive };
                if (read) reads.Enqueue(work); else pending.Add(work);
                StartNext();
                return true;
            }
        }

        internal void Cancel()
        {
            lock (gate)
            {
                generation++;
                pending.Clear();
                reads.Clear();
                keys.Clear();
                readRevision++;
                inputsSincePosition = 0;
            }
        }

        // Parent calls this when a position/socket reply applies authoritative terrain edits.
        internal void InvalidateReads() { lock (gate) readRevision++; }

        private void StartNext()
        {
            if (draining) return;
            if (active == null && pending.Count > 0)
            {
                // Input commands stay FIFO relative to each other; obsolete position polls yield.
                int index = pending.FindIndex(work => work.Key != "position");
                int position = pending.FindIndex(work => work.Key == "position");
                if (position >= 0 && inputsSincePosition >= 3) index = position;
                if (index < 0) index = 0;
                active = pending[index]; pending.RemoveAt(index);
                inputsSincePosition = active.Key == "position" ? 0 : Math.Min(3, inputsSincePosition + 1);
                if (InvalidatesTerrain(active.Key)) readRevision++;
                Send(active);
            }
            if (activeRead == null && reads.Count > 0)
            {
                activeRead = reads.Dequeue();
                activeRead.ReadRevision = readRevision;
                activeRead.ReadOverlappedMutation = active != null && InvalidatesTerrain(active.Key);
                Send(activeRead);
            }
        }

        private void Send(Work work)
        {
            ThreadPool.QueueUserWorkItem(delegate
            {
                NativeServerResult result;
                try { result = work.Send(); }
                catch (Exception ex) { result = new NativeServerResult { Ok = false, Error = ex.Message }; }
                lock (gate) { work.Result = result ?? new NativeServerResult { Error = "No server reply." }; work.Completed = true; }
            });
        }

        private Work TakeCompleted(bool read)
        {
            lock (gate)
            {
                Work work = read ? activeRead : active;
                if (work == null || !work.Completed) return null;
                if (read) activeRead = null; else active = null;
                if (work.Generation != generation) return null;
                keys.Remove(work.Key);
                if (read && (work.ReadOverlappedMutation || work.ReadRevision != readRevision)) return null;
                return work;
            }
        }

        private static NativeServerResult ReadProjection(NativeServerResult source)
        {
            // Never feed a read snapshot's old inventory/profile/player state into main callbacks.
            var result = new NativeServerResult { Ok = source.Ok, Error = source.Error, Version = source.Version,
                RequiredVersion = source.RequiredVersion, QuickplayMessage = source.QuickplayMessage,
                SmpGeneratorVersion = source.SmpGeneratorVersion, SmpServerMesh = source.SmpServerMesh,
                SmpAssignedShard = source.SmpAssignedShard, SmpChunk = source.SmpChunk };
            result.SmpChunks.AddRange(source.SmpChunks);
            return result;
        }

        internal void Drain()
        {
            lock (gate) { if (draining) return; draining = true; }
            // Corrections and cancellation callbacks precede the next mutation, even on exceptions.
            try
            {
                Work work = TakeCompleted(false);
                if (work != null) work.Receive(work.Result);
                work = TakeCompleted(true);
                if (work != null) work.Receive(ReadProjection(work.Result));
            }
            finally { lock (gate) { draining = false; StartNext(); } }
        }
    }

    internal static class SmpPlayability
    {
        internal const double ContactEpsilon = 0.0000001;

        // Sweep one body axis to the actual voxel boundary, not the last coarse sample.
        internal static double ClipAxis(Func<int, int, int, int> block, double x, double y, double z,
            double radius, int axis, double delta)
        {
            if (delta == 0) return 0;
            double minX=x-radius, maxX=x+radius, minY=y-1, maxY=y+.65, minZ=z-radius, maxZ=z+radius;
            double min=axis==0?minX:axis==1?minY:minZ, max=axis==0?maxX:axis==1?maxY:maxZ;
            int x0=(int)Math.Floor(minX+(axis==0?Math.Min(0,delta):0)+ContactEpsilon);
            int x1=(int)Math.Floor(maxX+(axis==0?Math.Max(0,delta):0)-ContactEpsilon);
            int y0=(int)Math.Floor(minY+(axis==1?Math.Min(0,delta):0)+ContactEpsilon);
            int y1=(int)Math.Floor(maxY+(axis==1?Math.Max(0,delta):0)-ContactEpsilon);
            int z0=(int)Math.Floor(minZ+(axis==2?Math.Min(0,delta):0)+ContactEpsilon);
            int z1=(int)Math.Floor(maxZ+(axis==2?Math.Max(0,delta):0)-ContactEpsilon);
            double allowed=delta;
            for(int wx=x0;wx<=x1;wx++) for(int wy=y0;wy<=y1;wy++) for(int wz=z0;wz<=z1;wz++)
            {
                if(block(wx,wy,wz)==ExplorationSmpBlocks.Air) continue;
                double plane=axis==0?wx:axis==1?wy:wz;
                double gap=delta>0?plane-max:plane+1-min;
                if(delta>0 && gap>=-ContactEpsilon) allowed=Math.Min(allowed,Math.Max(0,gap));
                else if(delta<0 && gap<=ContactEpsilon) allowed=Math.Max(allowed,Math.Min(0,gap));
            }
            return allowed;
        }

        internal static bool ShouldCorrectPosition(double requestedX, double requestedY, double requestedZ, NativeServerResult reply)
        {
            return reply.SmpMovementRejected || reply.SmpForcePosition ||
                Math.Abs(requestedX - reply.SmpX) > 0.005 || Math.Abs(requestedY - reply.SmpY) > 0.005 || Math.Abs(requestedZ - reply.SmpZ) > 0.005;
        }

        internal static bool CanStand(Func<int, int, int, int> block, double x, double z,
            double standingY, double radius, double step, out double supportY)
        {
            supportY = SupportBelow(block, x, z, standingY + step, radius, 40);
            // A clear airborne body is valid even when there is no nearby floor.
            return BodyClear(block, x, z, Math.Max(standingY, supportY), radius);
        }

        internal static bool BodyClear(Func<int, int, int, int> block, double x, double z, double standingY, double radius)
        {
            if (double.IsNaN(standingY) || double.IsInfinity(standingY)) return false;
            int minX = (int)Math.Floor(x - radius + 0.00001), maxX = (int)Math.Floor(x + radius - 0.00001);
            int minZ = (int)Math.Floor(z - radius + 0.00001), maxZ = (int)Math.Floor(z + radius - 0.00001);
            int feet = (int)Math.Floor(standingY - 1.0 + 0.00001);
            int head = (int)Math.Floor(standingY + 0.65 - 0.00001);
            for (int wx = minX; wx <= maxX; wx++)
            for (int wz = minZ; wz <= maxZ; wz++)
            for (int y = feet; y <= head; y++)
                if (block(wx, y, wz) != ExplorationSmpBlocks.Air) return false;
            return true;
        }

        internal static double SupportBelow(Func<int, int, int, int> block, double x, double z, double standingY, double radius, int depth)
        {
            double support = double.MinValue;
            int top = (int)Math.Floor(standingY - 2.0 + 0.00001);
            int minX = (int)Math.Floor(x - radius + 0.00001), maxX = (int)Math.Floor(x + radius - 0.00001);
            int minZ = (int)Math.Floor(z - radius + 0.00001), maxZ = (int)Math.Floor(z + radius - 0.00001);
            for (int wx = minX; wx <= maxX; wx++)
            for (int wz = minZ; wz <= maxZ; wz++)
            for (int y = top; y >= top - depth; y--)
                if (block(wx, y, wz) != ExplorationSmpBlocks.Air)
                {
                    support = Math.Max(support, y + 2.0);
                    break;
                }
            return support;
        }

        internal static bool FullSupport(Func<int, int, int, int> block, double x, double z, double standingY, double radius)
        {
            int y = (int)Math.Floor(standingY - 2.0 + 0.00001);
            if (Math.Abs(standingY - (y + 2.0)) > 0.02 || !BodyClear(block, x, z, standingY, radius)) return false;
            for (int wx = (int)Math.Floor(x - radius + 0.00001); wx <= (int)Math.Floor(x + radius - 0.00001); wx++)
            for (int wz = (int)Math.Floor(z - radius + 0.00001); wz <= (int)Math.Floor(z + radius - 0.00001); wz++)
                if (block(wx, y, wz) == ExplorationSmpBlocks.Air) return false;
            return true;
        }

        internal static void SelfTest()
        {
            SmpNetworkActionTests.Run();
            NativeAssets.SmpFrameCacheSelfTest();
            SmpBiomeCache.SelfTest();
            SmpLocomotionTests.Run();
            SmpSurvivalFeedback.SelfTest();
            SmpNpcMotion.SelfTest();
            Func<int, int, int, int> floor = delegate(int x, int y, int z) { return y <= 0 ? 3 : 0; };
            double support;
            if (!CanStand(floor, 0.5, 0.5, 2.0, 0.34, 1.25, out support) || support != 2)
                throw new InvalidOperationException("SMP floor support failed.");
            Func<int, int, int, int> tunnel = delegate(int x, int y, int z) { return y <= 0 || y >= 4 ? 3 : 0; };
            if (!CanStand(tunnel, 0.5, 0.5, 2.0, 0.34, 1.25, out support) || support != 2)
                throw new InvalidOperationException("SMP ceiling mistaken for support.");
            Func<int, int, int, int> wall = delegate(int x, int y, int z) { return y <= 0 || x == 1 ? 3 : 0; };
            if (CanStand(wall, 0.9, 0.5, 2, 0.34, 1.25, out support))
                throw new InvalidOperationException("SMP body clipped through wall.");
            Func<int, int, int, int> ledge = delegate(int x, int y, int z) { return y <= -5 ? 3 : 0; };
            if (!CanStand(ledge, 0.5, 0.5, 2, 0.34, 1.25, out support) || support != -3)
                throw new InvalidOperationException("SMP ledge support failed.");
            var reply = new NativeServerResult { Ok = true, SmpX = 3, SmpY = 2, SmpZ = -2 };
            if (ShouldCorrectPosition(3, 2, -2, reply)) throw new InvalidOperationException("Accepted SMP movement was snapped.");
            reply.SmpMovementRejected = true;
            if (!ShouldCorrectPosition(3, 2, -2, reply)) throw new InvalidOperationException("Rejected SMP movement ignored.");

            foreach (string source in new[] { "combat", "spellResult", "survival" })
            {
                var payload = new Dictionary<string, object>
                {
                    { source, new Dictionary<string, object> { { "defeated", true } } },
                    { "playerState", new Dictionary<string, object> { { "x", 12 }, { "y", 30 }, { "z", -8 }, { "health", 100 } } }
                };
                var respawn = new NativeServerResult();
                NativeServerClient.ApplyExplorationSmpPayload(payload, respawn);
                if (!respawn.SmpForcePosition || !respawn.SmpHasPlayerState || respawn.SmpX != 12 || respawn.SmpHealth != 100)
                    throw new InvalidOperationException("SMP " + source + " respawn correction was lost.");
            }

            SmpRequestPump pump = new SmpRequestPump();
            using (ManualResetEvent release = new ManualResetEvent(false))
            {
                int callbacks = 0, ui = Thread.CurrentThread.ManagedThreadId, calls = 0;
                pump.Enqueue("position", delegate { Interlocked.Increment(ref calls); release.WaitOne(); return reply; },
                    delegate { if (Thread.CurrentThread.ManagedThreadId != ui) throw new Exception("Non-UI completion"); callbacks++; });
                if (pump.Enqueue("position", delegate { return reply; }, delegate { }))
                    throw new InvalidOperationException("SMP duplicated an in-flight request.");
                pump.Enqueue("edit", delegate { Interlocked.Increment(ref calls); return reply; }, delegate { callbacks++; });
                if (callbacks != 0) throw new InvalidOperationException("SMP dispatch blocked/applied early.");
                release.Set();
                DateTime deadline = DateTime.UtcNow.AddSeconds(3);
                while (pump.Count > 0 && DateTime.UtcNow < deadline) { pump.Drain(); Thread.Sleep(1); }
                if (callbacks != 2 || calls != 2) throw new InvalidOperationException("SMP queue lost/repeated requests.");
                pump.Enqueue("old-world", delegate { return reply; }, delegate { throw new Exception("Stale world reply applied"); });
                pump.Cancel();
                deadline = DateTime.UtcNow.AddSeconds(3);
                while (pump.Count > 0 && DateTime.UtcNow < deadline) { pump.Drain(); Thread.Sleep(1); }
                if (pump.Count != 0) throw new Exception("SMP cancellation stranded worker.");
            }
            Console.WriteLine("SMP playability: independent reads, ordered mutations, cancellation, reconciliation, support/ceiling/wall/ledge checks PASS");
        }
    }
}
