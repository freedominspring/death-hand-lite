using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;

namespace DeadSignalNative
{
    internal sealed partial class GameForm
    {
        private const double DeathmatchSoundEstimateSeconds = 2.4;
        private const double DeathmatchSoundEstimateMaxRadius = 1.65;
        private const int DeathmatchSoundEstimateProbes = 8;
        private readonly ConditionalWeakTable<DeathmatchBot, DeathmatchPerceptionState> deathmatchPerception =
            new ConditionalWeakTable<DeathmatchBot, DeathmatchPerceptionState>();

        private sealed class DeathmatchPerceptionState
        {
            internal DeathmatchBrain Life;
            internal NativeContent World;
            internal int Deaths, PreferenceSeed;
            internal DeathmatchSoundEstimate Investigation;
            internal readonly List<DeathmatchSoundEstimate> Sounds = new List<DeathmatchSoundEstimate>(EnemyFirePingMax);
        }

        private sealed class DeathmatchSoundEstimate
        {
            internal EnemyFirePing Ping;
            internal string SourceId;
            internal double X, Y;
            internal DateTime ExpiresAt;
            internal bool Valid;
        }

        private DeathmatchPerceptionState DeathmatchPerceptionFor(DeathmatchBot bot)
        {
            DeathmatchPerceptionState state;
            if (deathmatchPerception.TryGetValue(bot, out state) && ReferenceEquals(state.Life, bot.DeathmatchBrain) &&
                ReferenceEquals(state.World, content) && state.Deaths == bot.Deaths) return state;
            deathmatchPerception.Remove(bot);
            state = new DeathmatchPerceptionState { Life = bot.DeathmatchBrain, World = content,
                Deaths = bot.Deaths, PreferenceSeed = random.Next(1, int.MaxValue) };
            deathmatchPerception.Add(bot, state);
            return state;
        }

        private void PruneDeathmatchSoundEstimates(DeathmatchPerceptionState state, DateTime now)
        {
            for (int i = state.Sounds.Count - 1; i >= 0; i--)
            {
                DeathmatchSoundEstimate estimate = state.Sounds[i];
                if (estimate.ExpiresAt > now && estimate.Ping.ExpiresAt > now &&
                    string.Equals(estimate.SourceId, estimate.Ping.SourceId, StringComparison.OrdinalIgnoreCase) &&
                    enemyFirePings.Contains(estimate.Ping)) continue;
                if (ReferenceEquals(state.Investigation, estimate)) state.Investigation = null;
                state.Sounds.RemoveAt(i);
            }
        }

        private DeathmatchSoundEstimate DeathmatchEstimateGunfire(DeathmatchBot bot, DeathmatchPerceptionState state,
            EnemyFirePing ping, double distance, DateTime now)
        {
            foreach (DeathmatchSoundEstimate known in state.Sounds)
                if (ReferenceEquals(known.Ping, ping)) return known;

            // Snapshot once: coalesced shots cannot turn an estimate into hidden live tracking.
            DateTime expires = now.AddSeconds(DeathmatchSoundEstimateSeconds);
            DeathmatchSoundEstimate estimate = new DeathmatchSoundEstimate { Ping = ping, SourceId = ping.SourceId,
                ExpiresAt = ping.ExpiresAt < expires ? ping.ExpiresAt : expires };
            double radius = Clamp(0.5 + distance * 0.055 + (1.0 - bot.MovementSkill) * 0.3 +
                bot.MistakeRate * 0.4, 0.55, DeathmatchSoundEstimateMaxRadius);
            for (int probe = 0; probe < DeathmatchSoundEstimateProbes; probe++)
            {
                double angle = random.NextDouble() * Math.PI * 2.0;
                double offset = radius * Lerp(0.7, 1.0, random.NextDouble());
                double x = ping.X + Math.Cos(angle) * offset, y = ping.Y + Math.Sin(angle) * offset;
                if (IsBlocked(x, y, PlayerBodyRadius, true)) continue;
                estimate.X = x; estimate.Y = y; estimate.Valid = true;
                break;
            }
            // Failed probes are cached too; no per-refresh rerolls or exact-position fallback.
            if (state.Sounds.Count >= EnemyFirePingMax)
            {
                if (ReferenceEquals(state.Investigation, state.Sounds[0])) state.Investigation = null;
                state.Sounds.RemoveAt(0);
            }
            state.Sounds.Add(estimate);
            return estimate;
        }

        private static double DeathmatchPerceptionPreferenceNoise(DeathmatchPerceptionState state, int candidateKey)
        {
            unchecked
            {
                uint value = (uint)state.PreferenceSeed ^ ((uint)candidateKey * 2654435761U);
                value ^= value >> 16; value *= 2246822519U; value ^= value >> 13;
                return (value & 0xFFFFFFU) / 16777216.0;
            }
        }
    }
}

