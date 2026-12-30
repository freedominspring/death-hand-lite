using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Threading;

namespace DeadSignalNative
{
    internal static class NativeAudioTests
    {
        internal static void Run()
        {
            string directory = Path.Combine(Path.GetTempPath(), "dead-signal-audio-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(directory);
            // The fake driver exercises scheduling/ownership; real decoding is tested separately.
            File.WriteAllBytes(Path.Combine(directory, "hit.wav"), new byte[] { 0 });
            File.WriteAllBytes(Path.Combine(directory, "headshot.wav"), new byte[] { 0 });
            try
            {
                CheckChannelRecovery(directory);
                using (var entered = new ManualResetEvent(false))
                using (var release = new ManualResetEvent(false))
                using (var queued = new ManualResetEvent(false))
                {
                    int plays = 0, closes = 0, queueSize = 0;
                    Exception producerFailure = null; double latency = 0;
                    var audio = new NativeAudio(delegate(string command, StringBuilder result, int size)
                    {
                        if (command.StartsWith("open ")) { entered.Set(); release.WaitOne(3000); }
                        if (command.StartsWith("play ")) Interlocked.Increment(ref plays);
                        if (command.StartsWith("close ")) Interlocked.Increment(ref closes);
                        return 0;
                    }, directory);
                    try
                    {
                        audio.Play("hit"); Require(entered.WaitOne(2000), "Audio worker never entered fake driver.");
                        var producer = new Thread(delegate()
                        {
                            try
                            {
                                var watch = Stopwatch.StartNew();
                                for (int i = 0; i < 1000; i++)
                                {
                                    Require(audio.HasSoundFile("hit"), "Catalog lost an existing sound.");
                                    audio.PlayOptionalBoosted("hit", 100);
                                }
                                queueSize = audio.PendingRequests;
                                audio.Dispose(); audio.Play("headshot");
                                latency = watch.Elapsed.TotalMilliseconds;
                            }
                            catch (Exception ex) { producerFailure = ex; }
                            finally { queued.Set(); }
                        });
                        producer.IsBackground = true; producer.Start();
                        bool nonBlocking = queued.WaitOne(250);
                        bool stoppedWhileBlocked = audio.WaitForShutdown(10);
                        release.Set(); Require(producer.Join(2000), "Audio producer did not stop.");
                        Require(audio.WaitForShutdown(2000), "Audio worker did not clean up after driver returned.");
                        Require(nonBlocking && producerFailure == null, "Gameplay enqueue/disposal blocked on driver: " + producerFailure);
                        Require(!stoppedWhileBlocked && plays == 0 && closes == 1, "Disposed audio played or leaked an in-flight alias.");
                        Require(queueSize <= 30, "Audio requests exceeded queue bound.");
                        Console.WriteLine("Audio blocked-driver PASS: 1000 optional sound requests + catalog lookups + dispose in " + latency.ToString("F2") + "ms; bounded queue, no driver lock on caller, eventual worker cleanup.");
                    }
                    finally { release.Set(); audio.Dispose(); audio.WaitForShutdown(3000); }
                }

                using (var done = new ManualResetEvent(false))
                {
                    var commands = new List<string>(); int played = 0, opened = 0, closed = 0;
                    int caller = Thread.CurrentThread.ManagedThreadId; bool wrongThread = false;
                    var audio = new NativeAudio(delegate(string command, StringBuilder result, int size)
                    {
                        lock (commands) commands.Add(command);
                        if (Thread.CurrentThread.ManagedThreadId == caller) wrongThread = true;
                        if (command.StartsWith("open ")) Interlocked.Increment(ref opened);
                        if (command.StartsWith("status ") && result != null) result.Append("10000");
                        if (command.StartsWith("close ")) Interlocked.Increment(ref closed);
                        if (command.StartsWith("play ") && Interlocked.Increment(ref played) == 3) done.Set();
                        return 0;
                    }, directory);
                    try
                    {
                        audio.PlayAtVolume("hit", 123); audio.PlayAtVolume("headshot", 456);
                        audio.PlayAtVolume("missing_test_sound", 789);
                        Require(done.WaitOne(3000), "Queued sounds did not play.");
                        Require(closed == 0, "New shots interrupted existing tails.");
                        audio.Dispose(); Require(audio.WaitForShutdown(3000), "Overlap worker failed to stop.");
                        Require(opened == 3 && closed == 3 && !wrongThread, "Alias ownership or cleanup failed.");
                        lock (commands)
                        {
                            Require(commands.Exists(c => c.EndsWith("volume to 123")) && commands.Exists(c => c.EndsWith("volume to 456")), "Volumes lost.");
                            Require(commands.FindAll(c => c.StartsWith("play ")).Count == 3, "Playback duplicated.");
                        }
                        Require(File.Exists(Path.Combine(directory, "_generated", "missing_test_sound.wav")), "Missing sound fallback was removed.");
                        Console.WriteLine("Audio overlap/fallback PASS: independent aliases, volumes, worker-only synthesis/device calls and complete shutdown cleanup.");
                    }
                    finally { audio.Dispose(); audio.WaitForShutdown(3000); }
                }
            }
            finally
            {
                string resolved = Path.GetFullPath(directory);
                if (resolved.StartsWith(Path.GetFullPath(Path.GetTempPath()), StringComparison.OrdinalIgnoreCase)
                    && Path.GetFileName(resolved).StartsWith("dead-signal-audio-", StringComparison.Ordinal))
                    Directory.Delete(resolved, true);
            }
        }
        private static void CheckChannelRecovery(string directory)
        {
            // Emulate a device with fewer channels than our budget. Also hold one
            // alias busy beyond the immediate retry and fail a play after open.
            var owned = new HashSet<string>();
            var attempted = new HashSet<string>();
            int opened = 0, played = 0, closed = 0, pressure = 0, delayed = 0;
            bool failedPlay = false;
            using (var cue = new AutoResetEvent(false))
            {
                var audio = new NativeAudio(delegate(string command, StringBuilder result, int size)
                {
                    string[] parts = command.Split(' ');
                    if (parts[0] == "open")
                    {
                        if (owned.Count >= 12) { pressure++; return 264; }
                        owned.Add(parts[parts.Length - 1]); opened++;
                    }
                    if (parts[0] == "status") result.Append("15000");
                    if (parts[0] == "play")
                    {
                        if (played == 4 && !failedPlay) { failedPlay = true; return 276; }
                        played++; cue.Set();
                    }
                    if (parts[0] == "close")
                    {
                        if (parts[1].EndsWith("_5") && ++delayed < 3) return 276;
                        if (attempted.Add(parts[1])) return 288;
                        if (owned.Remove(parts[1])) closed++;
                    }
                    return 0;
                }, directory);
                try
                {
                    for (int i = 0; i < 144; i++)
                    {
                        audio.Play("hit");
                        Require(cue.WaitOne(2000), "Audio stopped after " + i + " plays.");
                    }
                }
                finally { audio.Dispose(); audio.WaitForShutdown(3000); }
                Require(audio.WaitForShutdown(0) && played == 144 && failedPlay && delayed >= 3 &&
                        pressure > 0 && opened == closed && owned.Count == 0, "Channel ownership leaked or playback duplicated.");
                Console.WriteLine("Audio recovery PASS: 144 plays through transient play/close failures and a 12-channel device limit.");
            }
        }

        private static void Require(bool condition, string message) { if (!condition) throw new InvalidOperationException(message); }
    }
}
