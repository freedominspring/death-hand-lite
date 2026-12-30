using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

namespace DeadSignalNative
{
    internal sealed class NativeAudio : IDisposable
    {
        [DllImport("winmm.dll", CharSet = CharSet.Unicode, EntryPoint = "mciSendStringW")]
        private static extern int mciSendString(string command, StringBuilder returnValue, int returnLength, IntPtr winHandle);

        private const int MaxLiveAliases = 36;
        private const int QueueSoftLimit = 18;
        private const int QueueHardLimit = 30;
        private const int OptionalLayerRepeatFloorMs = 45;
        private const int DefaultSoundMs = 1800;
        private const int NoisySoundMs = 900;
        private const int VariantScanLimit = 12;

        private readonly List<ActiveAlias> aliases = new List<ActiveAlias>();
        private readonly Dictionary<string, List<string>> pathCache = new Dictionary<string, List<string>>();
        private readonly Dictionary<string, int> durationCache = new Dictionary<string, int>();
        private readonly Dictionary<string, DateTime> optionalLayerQueuedUtc = new Dictionary<string, DateTime>();
        private readonly object queueLock = new object();
        private readonly object deviceLock = new object();
        private readonly Queue<AudioRequest> queue = new Queue<AudioRequest>();
        private readonly AutoResetEvent queueSignal = new AutoResetEvent(false);
        private readonly Thread audioThread;
        private readonly string soundDir;
        private readonly string[] fallbackDirs;
        private readonly Random random = new Random();
        private readonly HashSet<string> soundFiles = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private readonly Func<string, StringBuilder, int, int> commandOverride;
        private int sequence;
        private readonly System.Diagnostics.Stopwatch clock = System.Diagnostics.Stopwatch.StartNew();
        private long nextReportMs;
        private volatile bool disposed;
        private int packedMix = 1000 | (1000 << 10) | (1000 << 20);
        private int appliedMix = 1000 | (1000 << 10) | (1000 << 20);

        public volatile bool Enabled = true;
        public volatile int Volume = 850;
        public event Action<string> SoundCue;

        public void SetMix(int master, int effects, int voice)
        {
            int next = ReleaseAudioMix.Pack(master, effects, voice);
            lock (queueLock)
            {
                if (disposed || packedMix == next) return;
                Interlocked.Exchange(ref packedMix, next);
                queueSignal.Set();
            }
        }

        public NativeAudio() : this(null, null) { }

        internal NativeAudio(Func<string, StringBuilder, int, int> commandOverride, string directoryOverride)
        {
            this.commandOverride = commandOverride;
            string baseDir = AppDomain.CurrentDomain.BaseDirectory;
            soundDir = directoryOverride ?? Path.Combine(baseDir, "assets", "sounds");
            Directory.CreateDirectory(soundDir);
            // File discovery is startup work, never a hit/voice-trigger filesystem scan.
            foreach (string file in Directory.GetFiles(soundDir)) soundFiles.Add(file);
            fallbackDirs = new[]
            {
                Path.Combine(soundDir, "_generated")
            };
            audioThread = new Thread(AudioLoop);
            audioThread.IsBackground = true;
            audioThread.Name = "DeadSignalAudio";
            try { audioThread.SetApartmentState(ApartmentState.STA); }
            catch { }
            audioThread.Start();
        }

        public void Play(string sound)
        {
            Play(sound, Volume);
        }

        public void PlayBoosted(string sound, int boost)
        {
            Play(sound, Math.Max(0, Math.Min(1000, Volume + boost)));
        }

        public void PlayAtVolume(string sound, int volume)
        {
            Play(sound, Math.Max(0, Math.Min(1000, volume)));
        }

        public bool HasSoundFile(string sound)
        {
            return !string.IsNullOrEmpty(FindExistingSoundFile(sound));
        }

        public int PrewarmSounds(IEnumerable<string> sounds, bool allowFallback)
        {
            if (sounds == null) return 0;
            int count = 0;
            foreach (string sound in sounds)
            {
                if (string.IsNullOrWhiteSpace(sound)) continue;
                List<string> variants = FindSoundVariants(sound, allowFallback);
                count += variants.Count;
            }
            return count;
        }

        internal int VerifySoundDecoding(IEnumerable<string> sounds)
        {
            HashSet<string> files = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (string sound in sounds)
                foreach (string path in FindSoundVariants(sound, false)) files.Add(path);
            lock (deviceLock)
            foreach (string path in files)
            {
                string alias = "ds_probe_" + (++sequence);
                string type = string.Equals(Path.GetExtension(path), ".wav", StringComparison.OrdinalIgnoreCase) ? "waveaudio" : "mpegvideo";
                if (Send("open \"" + path.Replace("\"", "") + "\" type " + type + " alias " + alias) != 0)
                    throw new InvalidOperationException("Cannot decode sound: " + Path.GetFileName(path));
                try
                {
                    Send("set " + alias + " time format milliseconds");
                    StringBuilder length = new StringBuilder(32);
                    int duration;
                    if (Send("status " + alias + " length", length, length.Capacity) != 0 || !int.TryParse(length.ToString(), out duration) || duration <= 0)
                        throw new InvalidOperationException("Invalid sound duration: " + Path.GetFileName(path));
                }
                finally { Send("close " + alias); }
            }
            return files.Count;
        }

        public void PlayOptional(string sound)
        {
            if (HasSoundFile(sound)) Play(sound);
        }

        public void PlayOptionalBoosted(string sound, int boost)
        {
            if (HasSoundFile(sound)) PlayBoosted(sound, boost);
        }

        private void Play(string sound, int volume)
        {
            if (!Enabled || disposed) return;
            string normalized = NormalizeSoundName(sound);
            if (normalized.Length == 0) return;
            lock (queueLock)
            {
                if (disposed) return;
                if (queue.Count >= QueueHardLimit)
                {
                    while (queue.Count > QueueSoftLimit) queue.Dequeue();
                }
                queue.Enqueue(new AudioRequest(normalized, Math.Max(0, Math.Min(1000, volume))));
                queueSignal.Set();
            }
        }

        private List<AudioCommand> BuildAudioCommands(string sound, int volume)
        {
            List<AudioCommand> commands = new List<AudioCommand>(4);
            string normalized = NormalizeSoundName(sound);
            AddSoundCommand(commands, normalized, volume, true);
            if (commands.Count == 0) return commands;

            int layerVolume = Math.Max(0, Math.Min(1000, volume - 90));
            if (normalized == "pistol") { AddLayer(commands, "pistol_mech", layerVolume, 0.58); AddLayer(commands, "pistol_tail", volume - 120, 0.48); }
            else if (normalized == "shotgun") { AddLayer(commands, "shotgun_pump", layerVolume, 0.82); AddLayer(commands, "shotgun_tail", volume - 70, 0.72); }
            else if (normalized == "smg") { AddLayer(commands, "smg_mech", layerVolume, 0.42); AddLayer(commands, "smg_tail", volume - 130, 0.34); }
            else if (normalized == "rifle") { AddLayer(commands, "rifle_bolt", layerVolume, 0.54); AddLayer(commands, "rifle_tail", volume - 95, 0.62); }
            else if (normalized == "reload") { AddLayer(commands, "reload_mag", layerVolume, 0.72); AddLayer(commands, "reload_rack", layerVolume, 0.45); }
            else if (normalized == "door") { AddLayer(commands, "door_latch", layerVolume, 0.56); AddLayer(commands, "door_creak", volume - 110, 0.48); }
            else if (normalized == "hit") { AddRandomLayer(commands, new[] { "impact_blood", "impact_dust", "impact_spark", "impact_glass" }, layerVolume, 0.62); }
            else if (normalized == "headshot") { AddLayer(commands, "headshot_crack", volume, 0.9); AddLayer(commands, "impact_blood", layerVolume, 0.72); }
            else if (normalized == "kill") { AddLayer(commands, "kill_marker", volume, 0.78); }
            else if (normalized == "playerhit") { AddLayer(commands, "player_breath", volume - 120, 0.46); AddLayer(commands, "cloth_hit", layerVolume, 0.52); }
            else if (normalized == "armorhit") { AddLayer(commands, "armor_ping", volume - 30, 0.74); }
            else if (normalized == "powerup") { AddLayer(commands, "pickup_spark", volume - 70, 0.64); }
            else if (normalized == "wave") { AddLayer(commands, "wave_stinger", volume - 20, 0.78); AddLayer(commands, "wave_tension", volume - 130, 0.42); }
            else if (normalized == "rush") { AddLayer(commands, "rush_surge", volume - 30, 0.75); AddRandomLayer(commands, new[] { "zombie_growl", "guard_alert" }, volume - 120, 0.34); }
            else if (normalized == "trap" || normalized == "explosion" || normalized == "grenade" || normalized.EndsWith("_explode", StringComparison.OrdinalIgnoreCase)) { AddLayer(commands, "explosion_tail", volume - 30, 0.94); AddLayer(commands, "explosion_debris", layerVolume, 0.82); AddLayer(commands, "explosion_fire", volume - 110, 0.58); }
            else if (normalized == "melee") { AddLayer(commands, "knife_swing", layerVolume, 0.8); }
            return commands;
        }

        private void AddSoundCommand(List<AudioCommand> commands, string sound, int volume, bool allowFallback)
        {
            string path = FindSound(sound, allowFallback);
            if (string.IsNullOrEmpty(path)) return;
            commands.Add(new AudioCommand(sound, path, Math.Max(0, Math.Min(1000, volume))));
        }

        private void AddLayer(List<AudioCommand> commands, string sound, int volume, double chance)
        {
            if (chance < 1.0 && NextRandomDouble() > chance) return;
            if (ShouldSkipOptionalLayer(sound)) return;
            AddSoundCommand(commands, sound, volume, false);
        }

        private void AddRandomLayer(List<AudioCommand> commands, string[] sounds, int volume, double chance)
        {
            if (sounds == null || sounds.Length == 0) return;
            if (chance < 1.0 && NextRandomDouble() > chance) return;
            int index = NextRandomInt(sounds.Length);
            for (int i = 0; i < sounds.Length; i++)
            {
                string sound = sounds[(index + i) % sounds.Length];
                if (HasSoundFile(sound))
                {
                    if (ShouldSkipOptionalLayer(sound)) return;
                    AddSoundCommand(commands, sound, volume, false);
                    return;
                }
            }
        }

        private bool ShouldSkipOptionalLayer(string sound)
        {
            string normalized = NormalizeSoundName(sound);
            if (string.IsNullOrEmpty(normalized)) return true;
            DateTime now = DateTime.UtcNow;
            lock (queueLock)
            {
                if (queue.Count > QueueSoftLimit) return true;
            }
            lock (optionalLayerQueuedUtc)
            {
                DateTime last;
                if (optionalLayerQueuedUtc.TryGetValue(normalized, out last) && (now - last).TotalMilliseconds < OptionalLayerRepeatFloorMs) return true;
                optionalLayerQueuedUtc[normalized] = now;
            }
            return false;
        }

        private double NextRandomDouble()
        {
            lock (random) return random.NextDouble();
        }

        private int NextRandomInt(int max)
        {
            if (max <= 1) return 0;
            lock (random) return random.Next(max);
        }

        private void AudioLoop()
        {
            try
            {
                while (!disposed)
                {
                    queueSignal.WaitOne(80);
                    lock (deviceLock)
                    {
                        if (disposed) return;
                        CleanupAliases(false);
                        RefreshActiveMix();
                    }
                    while (!disposed)
                    {
                        AudioRequest request;
                        lock (queueLock)
                        {
                            if (disposed) return;
                            if (queue.Count == 0) break;
                            request = queue.Dequeue();
                        }
                        if (!Enabled) continue;
                        // Resolution, fallback synthesis, layers and slow MCI calls belong here.
                        List<AudioCommand> commands;
                        try { commands = BuildAudioCommands(request.Sound, request.Volume); }
                        catch (IOException) { continue; }
                        catch (UnauthorizedAccessException) { continue; }
                        catch (ArgumentException) { continue; }
                        foreach (AudioCommand command in commands)
                        {
                            if (disposed) return;
                            PlayNow(command.Sound, command.Path, command.Volume);
                        }
                    }
                }
            }
            finally
            {
                lock (queueLock) { disposed = true; queue.Clear(); }
                lock (deviceLock) CleanupAliases(true);
                queueSignal.Dispose();
            }
        }

        private void PlayNow(string sound, string path, int volume)
        {
            lock (deviceLock)
            {
                if (disposed || !Enabled) return;
                bool isVoice = ReleaseGuardSubtitles.IsVoice(sound);
                int mixedVolume = ReleaseAudioMix.Mix(volume, Thread.VolatileRead(ref packedMix), isVoice);
                // Muted real clips still supply accessibility cues, never generated fallback tones.
                if (mixedVolume == 0) { NotifySoundCue(sound, path); return; }
                CleanupAliases(false);
                RefreshActiveMix();
                if (!ReserveChannel()) return;
                string escaped = path.Replace("\"", "");
                string mciType = string.Equals(Path.GetExtension(path), ".wav", StringComparison.OrdinalIgnoreCase) ? "waveaudio" : "mpegvideo";
                for (int attempt = 0; attempt < 2 && !disposed; attempt++)
                {
                    string alias = "ds_" + sound.Replace("-", "_") + "_" + (++sequence).ToString(System.Globalization.CultureInfo.InvariantCulture);
                    string stage = "open";
                    int error = Send("open \"" + escaped + "\" type " + mciType + " alias " + alias);
                    if (error == 0)
                    {
                        var active = new ActiveAlias(alias, volume, isVoice);
                        aliases.Add(active);
                        if (disposed) return; // AudioLoop finally owns this handle.
                        Send("set " + alias + " time format milliseconds");
                        Send("setaudio " + alias + " volume to " + mixedVolume.ToString(System.Globalization.CultureInfo.InvariantCulture));
                        int durationMs = DurationMs(sound, path, alias);
                        stage = "play";
                        error = Send("play " + alias + " from 0");
                        if (error == 0)
                        {
                            active.DeadlineMs = clock.ElapsedMilliseconds + durationMs + 180;
                            NotifySoundCue(sound, path);
                            return;
                        }
                        CloseChannel(aliases.Count - 1, false);
                    }
                    ReportFailure(stage, error);
                    if (attempt != 0 || !Recoverable(error)) return;
                    // One retry only. Never close another application's or another mixer's devices.
                    EvictOldest();
                    if (aliases.Count >= MaxLiveAliases) return;
                }
            }
        }

        private void NotifySoundCue(string sound, string path)
        {
            Action<string> handler = SoundCue;
            if (handler == null || !soundFiles.Contains(path) || ReleaseGuardSubtitles.Caption(sound).Length == 0) return;
            try { handler(sound); }
            catch { } // A caption consumer must not terminate audio-device ownership.
        }

        private void RefreshActiveMix()
        {
            int snapshot = Thread.VolatileRead(ref packedMix);
            if (snapshot == appliedMix) return;
            appliedMix = snapshot;
            for (int i = 0; i < aliases.Count; i++)
            {
                ActiveAlias active = aliases[i];
                if (active.Closing) continue;
                Send("setaudio " + active.Name + " volume to " +
                    ReleaseAudioMix.Mix(active.Volume, snapshot, active.IsVoice).ToString(System.Globalization.CultureInfo.InvariantCulture));
            }
        }

        private int DurationMs(string sound, string path, string alias)
        {
            int cached;
            if (durationCache.TryGetValue(path, out cached)) return cached;

            int duration = IsNoisy(sound) ? NoisySoundMs : DefaultSoundMs;
            StringBuilder value = new StringBuilder(32);
            if (Send("status " + alias + " length", value, value.Capacity) == 0)
            {
                int parsed;
                if (int.TryParse(value.ToString(), out parsed))
                {
                    duration = Math.Max(80, Math.Min(15000, parsed));
                }
            }
            durationCache[path] = duration;
            return duration;
        }

        private static bool Recoverable(int error)
        {
            // MCIERR_HARDWARE, OUT_OF_MEMORY, DEVICE_OPEN, DEVICE_NOT_READY,
            // DEVICE_LOCKED, MUST_USE_SHAREABLE and WAVE_OUTPUTSINUSE.
            switch (error & 0xffff)
            {
                case 262: case 264: case 265: case 276: case 288: case 291: case 320: return true;
                default: return false;
            }
        }

        private void ReportFailure(string stage, int error)
        {
            if (commandOverride != null || clock.ElapsedMilliseconds < nextReportMs) return;
            nextReportMs = clock.ElapsedMilliseconds + 30000;
            try
            {
                string dir = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "diagnostics");
                Directory.CreateDirectory(dir);
                string file = Path.Combine(dir, "audio-recovery.txt");
                string line = DateTime.UtcNow.ToString("o") + " MCI " + stage + " error=" + error +
                    " owned=" + aliases.Count + " queued=" + PendingRequests + Environment.NewLine;
                if (File.Exists(file) && new FileInfo(file).Length > 32768) File.WriteAllText(file, line);
                else File.AppendAllText(file, line);
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            catch (System.Security.SecurityException) { }
        }

        private void CloseChannel(int index, bool shutdown)
        {
            ActiveAlias active = aliases[index];
            if (!active.Closing) Send("stop " + active.Name);
            active.Closing = true;
            // A failed close does not release a device. Retain ownership and
            // retry after a short delay, not once per sound in a busy match.
            for (int attempt = 0; attempt < (shutdown ? 3 : 2); attempt++)
            {
                int error = Send("close " + active.Name);
                int code = error & 0xffff;
                if (error == 0 || code == 257 || code == 263) // invalid device ID or name: already gone
                {
                    aliases.RemoveAt(index);
                    return;
                }
                ReportFailure("close", error);
            }
            active.DeadlineMs = clock.ElapsedMilliseconds + 250;
        }

        private void CleanupAliases(bool force)
        {
            long now = clock.ElapsedMilliseconds;
            for (int i = aliases.Count - 1; i >= 0; i--)
                if (force || aliases[i].DeadlineMs <= now) CloseChannel(i, force);
        }

        private void EvictOldest()
        {
            for (int i = 0; i < aliases.Count; i++)
            {
                if (aliases[i].Closing) continue;
                CloseChannel(i, false);
                return;
            }
        }

        private bool ReserveChannel()
        {
            if (aliases.Count >= MaxLiveAliases) EvictOldest();
            return aliases.Count < MaxLiveAliases;
        }

        private string FindSound(string sound, bool allowFallback)
        {
            if (string.IsNullOrWhiteSpace(sound)) return "";
            List<string> variants = FindSoundVariants(sound, allowFallback);
            if (variants.Count == 0) return "";
            return variants[NextRandomInt(variants.Count)];
        }

        private List<string> FindSoundVariants(string sound, bool allowFallback)
        {
            string normalized = NormalizeSoundName(sound);
            if (string.IsNullOrEmpty(normalized)) return new List<string>(0);
            if (ReleaseGuardSubtitles.IsVoice(normalized)) allowFallback = false;
            string cacheKey = normalized + "|" + (allowFallback ? "fallback" : "existing");
            lock (pathCache)
            {
                List<string> cached;
                if (pathCache.TryGetValue(cacheKey, out cached)) return cached;
            }
            List<string> paths = new List<string>();
            AddIfExists(paths, Path.Combine(soundDir, normalized + ".wav"));
            AddIfExists(paths, Path.Combine(soundDir, normalized + ".mp3"));
            for (int i = 1; i <= VariantScanLimit; i++)
            {
                string suffix = "_" + i.ToString("00", System.Globalization.CultureInfo.InvariantCulture);
                AddIfExists(paths, Path.Combine(soundDir, normalized + suffix + ".wav"));
                AddIfExists(paths, Path.Combine(soundDir, normalized + suffix + ".mp3"));
            }
            if (paths.Count == 0 && allowFallback)
            {
                string fallback = FindFallbackSound(normalized);
                if (!string.IsNullOrEmpty(fallback)) paths.Add(fallback);
            }
            lock (pathCache) pathCache[cacheKey] = paths;
            return paths;
        }

        private void AddIfExists(List<string> paths, string path)
        {
            if (soundFiles.Contains(path)) paths.Add(path);
        }

        private string FindExistingSoundFile(string sound)
        {
            List<string> variants = FindSoundVariants(sound, false);
            return variants.Count > 0 ? variants[0] : "";
        }

        private string FindFallbackSound(string sound)
        {
            string normalized = NormalizeSoundName(sound);
            if (string.IsNullOrEmpty(normalized)) return "";
            for (int i = 0; i < fallbackDirs.Length; i++)
            {
                try
                {
                    Directory.CreateDirectory(fallbackDirs[i]);
                    string path = Path.Combine(fallbackDirs[i], normalized + ".wav");
                    if (!File.Exists(path)) WriteFallbackWave(path, normalized);
                    if (File.Exists(path)) return path;
                }
                catch
                {
                }
            }
            return "";
        }

        private static string NormalizeSoundName(string sound)
        {
            if (string.IsNullOrWhiteSpace(sound)) return "";
            string normalized = sound.Trim().ToLowerInvariant();
            StringBuilder safe = new StringBuilder(normalized.Length);
            for (int i = 0; i < normalized.Length; i++)
            {
                char c = normalized[i];
                if ((c >= 'a' && c <= 'z') || (c >= '0' && c <= '9') || c == '-' || c == '_') safe.Append(c);
            }
            return safe.ToString();
        }

        private static void WriteFallbackWave(string path, string sound)
        {
            const int sampleRate = 44100;
            double duration = FallbackDuration(sound);
            int sampleCount = Math.Max(1, (int)(sampleRate * duration));
            short[] samples = new short[sampleCount];
            Random random = new Random(sound.GetHashCode() & 0x7fffffff);

            AddFallbackLayers(samples, sampleRate, random, sound);
            WritePcm16(path, samples, sampleRate);
        }

        private static void AddFallbackLayers(short[] samples, int sampleRate, Random random, string sound)
        {
            if (sound == "pistol") { AddTone(samples, sampleRate, 185, 0.07, 0.28, "sawtooth", 0.55, 0.0); AddNoise(samples, sampleRate, random, 0.08, 0.18, 0.36, 0.0); return; }
            if (sound == "shotgun") { AddTone(samples, sampleRate, 110, 0.12, 0.35, "sawtooth", 0.35, 0.0); AddNoise(samples, sampleRate, random, 0.18, 0.32, 0.50, 0.0); return; }
            if (sound == "smg") { AddTone(samples, sampleRate, 220, 0.045, 0.18, "sawtooth", 0.62, 0.0); AddNoise(samples, sampleRate, random, 0.055, 0.14, 0.32, 0.0); return; }
            if (sound == "rifle") { AddTone(samples, sampleRate, 150, 0.09, 0.28, "sawtooth", 0.50, 0.0); AddNoise(samples, sampleRate, random, 0.10, 0.20, 0.42, 0.0); return; }
            if (sound == "dry") { AddTone(samples, sampleRate, 520, 0.045, 0.16, "square", 0.90, 0.0); return; }
            if (sound == "reload") { AddTone(samples, sampleRate, 380, 0.05, 0.12, "triangle", 1.15, 0.0); AddTone(samples, sampleRate, 520, 0.045, 0.12, "square", 0.72, 0.12); return; }
            if (sound == "hit") { AddTone(samples, sampleRate, 300, 0.045, 0.15, "triangle", 0.75, 0.0); AddTone(samples, sampleRate, 620, 0.035, 0.09, "square", 0.85, 0.018); AddNoise(samples, sampleRate, random, 0.045, 0.07, 0.18, 0.0); return; }
            if (sound == "melee") { AddTone(samples, sampleRate, 230, 0.055, 0.16, "triangle", 1.45, 0.0); AddNoise(samples, sampleRate, random, 0.07, 0.12, 0.46, 0.0); return; }
            if (sound == "playerhit") { AddTone(samples, sampleRate, 150, 0.08, 0.16, "sawtooth", 0.62, 0.0); AddNoise(samples, sampleRate, random, 0.07, 0.10, 0.25, 0.0); return; }
            if (sound == "headshot") { AddTone(samples, sampleRate, 760, 0.055, 0.14, "triangle", 1.28, 0.0); AddTone(samples, sampleRate, 420, 0.08, 0.10, "square", 0.80, 0.04); AddNoise(samples, sampleRate, random, 0.04, 0.05, 0.16, 0.0); return; }
            if (sound == "kill") { AddTone(samples, sampleRate, 175, 0.12, 0.22, "sawtooth", 0.45, 0.0); AddTone(samples, sampleRate, 520, 0.08, 0.11, "triangle", 1.20, 0.03); AddNoise(samples, sampleRate, random, 0.08, 0.08, 0.24, 0.0); return; }
            if (sound == "door") { AddTone(samples, sampleRate, 90, 0.22, 0.22, "sawtooth", 0.70, 0.0); AddNoise(samples, sampleRate, random, 0.18, 0.16, 0.28, 0.0); return; }
            if (sound == "wave") { AddTone(samples, sampleRate, 220, 0.18, 0.12, "triangle", 1.70, 0.0); AddTone(samples, sampleRate, 330, 0.22, 0.10, "triangle", 1.35, 0.11); return; }
            if (sound == "rush") { AddTone(samples, sampleRate, 120, 0.16, 0.16, "sawtooth", 0.70, 0.0); AddTone(samples, sampleRate, 250, 0.12, 0.12, "triangle", 1.35, 0.06); AddNoise(samples, sampleRate, random, 0.16, 0.12, 0.24, 0.0); return; }
            if (sound == "powerup") { AddTone(samples, sampleRate, 420, 0.10, 0.16, "triangle", 1.50, 0.0); AddTone(samples, sampleRate, 720, 0.14, 0.12, "square", 1.20, 0.08); return; }
            if (sound == "armor") { AddTone(samples, sampleRate, 360, 0.08, 0.14, "triangle", 1.25, 0.0); AddTone(samples, sampleRate, 680, 0.10, 0.10, "sine", 1.10, 0.06); return; }
            if (sound == "armorhit") { AddTone(samples, sampleRate, 160, 0.07, 0.16, "square", 0.60, 0.0); AddNoise(samples, sampleRate, random, 0.06, 0.07, 0.20, 0.0); return; }
            if (sound == "trap") { AddTone(samples, sampleRate, 70, 0.35, 0.20, "sawtooth", 0.45, 0.0); AddNoise(samples, sampleRate, random, 0.22, 0.20, 0.32, 0.0); return; }

            AddTone(samples, sampleRate, 300, 0.08, 0.12, "triangle", 0.8, 0.0);
        }

        private static double FallbackDuration(string sound)
        {
            if (sound == "door" || sound == "trap") return 0.72;
            if (sound == "reload") return 0.42;
            if (sound == "melee") return 0.28;
            if (sound == "wave" || sound == "rush" || sound == "powerup" || sound == "kill") return 0.52;
            if (sound == "shotgun") return 0.40;
            return 0.32;
        }

        private static void AddTone(short[] samples, int sampleRate, double frequency, double toneDuration, double volume, string wave, double pitchSweep, double offset)
        {
            int start = Math.Max(0, (int)(offset * sampleRate));
            int count = Math.Min(samples.Length - start, Math.Max(1, (int)(toneDuration * sampleRate)));
            for (int i = 0; i < count; i++)
            {
                double t = i / (double)sampleRate;
                double progress = i / (double)Math.Max(1, count - 1);
                double freq = frequency * (1.0 + (pitchSweep - 1.0) * progress);
                double phase = (t * freq) % 1.0;
                double value;
                if (wave == "square") value = phase < 0.5 ? 1.0 : -1.0;
                else if (wave == "sawtooth") value = phase * 2.0 - 1.0;
                else if (wave == "triangle") value = 1.0 - 4.0 * Math.Abs(phase - 0.5);
                else value = Math.Sin(Math.PI * 2.0 * phase);
                double envelope = Math.Pow(1.0 - progress, 1.8);
                MixSample(samples, start + i, value * envelope * volume);
            }
        }

        private static void AddNoise(short[] samples, int sampleRate, Random random, double noiseDuration, double volume, double brightness, double offset)
        {
            int start = Math.Max(0, (int)(offset * sampleRate));
            int count = Math.Min(samples.Length - start, Math.Max(1, (int)(noiseDuration * sampleRate)));
            double last = 0.0;
            double keep = Math.Max(0.0, Math.Min(0.92, 1.0 - brightness));
            for (int i = 0; i < count; i++)
            {
                double progress = i / (double)Math.Max(1, count - 1);
                double raw = random.NextDouble() * 2.0 - 1.0;
                last = last * keep + raw * (1.0 - keep);
                double envelope = Math.Pow(1.0 - progress, 2.2);
                MixSample(samples, start + i, last * envelope * volume);
            }
        }

        private static void MixSample(short[] samples, int index, double value)
        {
            if (index < 0 || index >= samples.Length) return;
            int next = samples[index] + (int)(value * 26000.0);
            if (next > short.MaxValue) next = short.MaxValue;
            if (next < short.MinValue) next = short.MinValue;
            samples[index] = (short)next;
        }

        private static void WritePcm16(string path, short[] samples, int sampleRate)
        {
            int dataBytes = samples.Length * 2;
            using (FileStream stream = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.Read))
            using (BinaryWriter writer = new BinaryWriter(stream))
            {
                writer.Write(Encoding.ASCII.GetBytes("RIFF"));
                writer.Write(36 + dataBytes);
                writer.Write(Encoding.ASCII.GetBytes("WAVE"));
                writer.Write(Encoding.ASCII.GetBytes("fmt "));
                writer.Write(16);
                writer.Write((short)1);
                writer.Write((short)1);
                writer.Write(sampleRate);
                writer.Write(sampleRate * 2);
                writer.Write((short)2);
                writer.Write((short)16);
                writer.Write(Encoding.ASCII.GetBytes("data"));
                writer.Write(dataBytes);
                for (int i = 0; i < samples.Length; i++) writer.Write(samples[i]);
            }
        }

        private static bool IsNoisy(string sound)
        {
            return sound == "pistol" || sound == "smg" || sound == "rifle" || sound == "shotgun" || sound == "hit";
        }

        private int Send(string command)
        {
            try { return commandOverride != null ? commandOverride(command, null, 0) : mciSendString(command, null, 0, IntPtr.Zero); }
            catch { return -1; }
        }

        private int Send(string command, StringBuilder returnValue, int returnLength)
        {
            try { return commandOverride != null ? commandOverride(command, returnValue, returnLength) : mciSendString(command, returnValue, returnLength, IntPtr.Zero); }
            catch { return -1; }
        }

        public void Dispose()
        {
            lock (queueLock)
            {
                if (disposed) return;
                disposed = true;
                queue.Clear();
                queueSignal.Set();
            }
            // The worker closes its own device aliases and signal after any in-flight MCI call.
            // Never stall the UI waiting for an audio driver while leaving a game/map.
        }

        internal bool WaitForShutdown(int milliseconds) { return audioThread.Join(milliseconds); }
        internal int PendingRequests { get { lock (queueLock) return queue.Count; } }

        private struct AudioRequest
        {
            internal readonly string Sound;
            internal readonly int Volume;
            internal AudioRequest(string sound, int volume) { Sound = sound; Volume = volume; }
        }

        private struct AudioCommand
        {
            public readonly string Sound;
            public readonly string Path;
            public readonly int Volume;

            public AudioCommand(string sound, string path, int volume)
            {
                Sound = sound;
                Path = path;
                Volume = volume;
            }
        }

        private sealed class ActiveAlias
        {
            public readonly string Name;
            public long DeadlineMs;
            public bool Closing;
            public readonly int Volume;
            public readonly bool IsVoice;

            public ActiveAlias(string name, int volume, bool isVoice)
            {
                Name = name;
                Volume = volume;
                IsVoice = isVoice;
            }
        }
    }
}
