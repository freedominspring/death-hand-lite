using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Threading;

namespace DeadSignalNative
{
    internal static class ReleaseAudioMixTests
    {
#if RELEASE_EXPERIENCE_AUDIO_FIXTURES
        private static void Main()
        {
            ReleaseExperienceTests.Run();
            NativeAudioTests.Run();
            Run();
        }
#endif
        internal static void Run()
        {
            string directory = Path.Combine(Path.GetTempPath(), "dead-signal-release-audio-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(directory);
            File.WriteAllBytes(Path.Combine(directory, "hit.wav"), new byte[] { 0 });
            File.WriteAllBytes(Path.Combine(directory, "guard_alert_01.mp3"), new byte[] { 0 });
            try
            {
                using (ManualResetEvent played = new ManualResetEvent(false))
                using (ManualResetEvent muted = new ManualResetEvent(false))
                using (ManualResetEvent silentCue = new ManualResetEvent(false))
                {
                    List<string> commands = new List<string>();
                    int playCount = 0, zeroCount = 0, cueCount = 0;
                    int caller = Thread.CurrentThread.ManagedThreadId;
                    bool wrongThread = false;
                    NativeAudio audio = new NativeAudio(delegate(string command, StringBuilder result, int size)
                    {
                        if (Thread.CurrentThread.ManagedThreadId == caller) wrongThread = true;
                        lock (commands) commands.Add(command);
                        if (command.StartsWith("status ", StringComparison.Ordinal) && result != null) result.Append("10000");
                        if (command.StartsWith("play ", StringComparison.Ordinal) && Interlocked.Increment(ref playCount) == 2) played.Set();
                        if (command.EndsWith("volume to 0", StringComparison.Ordinal) && Interlocked.Increment(ref zeroCount) == 2) muted.Set();
                        return 0;
                    }, directory);
                    audio.SoundCue += delegate(string sound)
                    {
                        Require(sound == "guard_alert", "Incorrect caption event.");
                        if (Interlocked.Increment(ref cueCount) == 2) silentCue.Set();
                    };
                    try
                    {
                        audio.SetMix(500, 200, 800);
                        audio.PlayAtVolume("hit", 1000);
                        audio.PlayAtVolume("guard_alert", 1000);
                        Require(played.WaitOne(3000), "Mixed clips did not play.");
                        lock (commands)
                        {
                            Require(commands.Exists(c => c.EndsWith("volume to 100", StringComparison.Ordinal)), "Effect mix lost.");
                            Require(commands.Exists(c => c.EndsWith("volume to 400", StringComparison.Ordinal)), "Guard voice used effect gain.");
                        }
                        audio.SetMix(1000, 0, 0);
                        Require(muted.WaitOne(3000), "Active clips did not adopt muted channels.");
                        for (int i = 0; i < 1000; i++) audio.SetMix(1000, 0, 0);
                        audio.PlayAtVolume("guard_alert", 1000);
                        Require(silentCue.WaitOne(3000), "Muted real guard clip lost its caption.");
                        Require(playCount == 2, "Muted clip opened or played a device alias.");
                        Require(audio.PrewarmSounds(new[] { "voice_guard_halt" }, true) == 0, "Missing voice synthesized in prewarm.");
                        Require(!File.Exists(Path.Combine(directory, "_generated", "voice_guard_halt.wav")), "Invented guard audio created.");
                        audio.Dispose();
                        Require(audio.WaitForShutdown(3000), "Mixed worker did not finish.");
                        Require(!wrongThread && zeroCount == 2, "Device calls escaped worker or unchanged mix repeated commands.");
                        Console.WriteLine("Release audio mix PASS: independent gains, active-alias mute, no repeated mix commands, muted real-clip captions and no synthesized guard voices.");
                    }
                    finally { audio.Dispose(); audio.WaitForShutdown(3000); }
                }
            }
            finally
            {
                string resolved = Path.GetFullPath(directory);
                string temp = Path.GetFullPath(Path.GetTempPath()).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
                if (resolved.StartsWith(temp, StringComparison.OrdinalIgnoreCase) &&
                    Path.GetFileName(resolved).StartsWith("dead-signal-release-audio-", StringComparison.Ordinal))
                    Directory.Delete(resolved, true);
            }
        }
        private static void Require(bool condition, string message) { if (!condition) throw new InvalidOperationException(message); }
    }
}

