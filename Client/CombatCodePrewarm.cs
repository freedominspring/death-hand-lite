using System;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.CompilerServices;

namespace DeadSignalNative
{
    internal sealed partial class GameForm
    {
        private static bool combatCodePrepared;

        private static void PrepareCombatCode()
        {
            if (combatCodePrepared) return;
            var names = new HashSet<string>(new[] {
                "FireWeapon", "ApplyZombieHitReaction", "SpawnImpact", "SpawnWallImpact",
                "RecordShotTelemetry", "RecordRunDamageDealt", "AddMuzzleFlash",
                "AddWeaponScreenShake", "AddRecoilRecovery", "PlayGuardVoice",
                "TryPlayGuardVoiceCandidate", "SendWorldEventAsync", "AwardExperience", "AddFloater"
            }, StringComparer.Ordinal);
            // Compile without firing fake shots or mutating run/profile/economy state.
            foreach (MethodInfo method in typeof(GameForm).GetMethods(BindingFlags.Instance | BindingFlags.Static | BindingFlags.NonPublic))
                if (names.Contains(method.Name) && !method.ContainsGenericParameters)
                {
                    try { RuntimeHelpers.PrepareMethod(method.MethodHandle); }
                    catch (NotSupportedException) { }
                }
            combatCodePrepared = true;
        }
    }
}
