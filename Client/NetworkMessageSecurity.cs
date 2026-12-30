using System;
using System.Collections.Generic;
using System.Globalization;

namespace DeadSignalNative
{
    internal static class NetworkMessageLimits
    {
        internal const int MaxSocketEventCharacters = 16 * 1024;
        internal const int MaxVoicePcmBytes = 16000;
        internal const int MaxVoiceChunks = 80;

        internal static double FiniteNumber(object raw, double fallback)
        {
            try
            {
                double value = Convert.ToDouble(raw, CultureInfo.InvariantCulture);
                return double.IsNaN(value) || double.IsInfinity(value) ? fallback : value;
            }
            catch (FormatException) { return fallback; }
            catch (InvalidCastException) { return fallback; }
            catch (OverflowException) { return fallback; }
        }

        internal static bool IsVoicePcm(byte[] pcm)
        {
            return pcm != null && pcm.Length > 0 && pcm.Length <= MaxVoicePcmBytes && (pcm.Length & 1) == 0;
        }

        internal static bool TryDecodeVoice(string audio, out byte[] pcm)
        {
            pcm = null;
            if (string.IsNullOrEmpty(audio) || audio.Length > ((MaxVoicePcmBytes + 2) / 3) * 4) return false;
            byte[] decoded;
            try { decoded = Convert.FromBase64String(audio); }
            catch (FormatException) { return false; }
            if (!IsVoicePcm(decoded)) return false;
            pcm = decoded;
            return true;
        }
    }

    internal sealed class NetworkMessageInbox
    {
        internal const int Capacity = 128;
        private sealed class Entry
        {
            internal string Key;
            internal Action Action;
        }
        private readonly object sync = new object();
        private readonly Queue<Entry> pending = new Queue<Entry>();
        private readonly Dictionary<string, Entry> latest = new Dictionary<string, Entry>(StringComparer.Ordinal);

        internal int Count { get { lock (sync) return pending.Count; } }

        internal bool Post(Action action, string key)
        {
            if (action == null) return false;
            lock (sync)
            {
                Entry entry;
                if (key != null && latest.TryGetValue(key, out entry))
                {
                    entry.Action = action;
                    return true;
                }
                // Polling recovers dropped events/session state without an unbounded UI message queue.
                if (pending.Count >= Capacity) return false;
                entry = new Entry { Key = key, Action = action };
                pending.Enqueue(entry);
                if (key != null) latest.Add(key, entry);
                return true;
            }
        }

        internal void Drain(int budget)
        {
            for (int i = 0; i < budget; i++)
            {
                Entry entry;
                lock (sync)
                {
                    if (pending.Count == 0) return;
                    entry = pending.Dequeue();
                    if (entry.Key != null) latest.Remove(entry.Key);
                }
                entry.Action();
            }
        }
    }

    internal sealed partial class GameForm
    {
        private readonly NetworkMessageInbox socketInbox = new NetworkMessageInbox();
    }
}

