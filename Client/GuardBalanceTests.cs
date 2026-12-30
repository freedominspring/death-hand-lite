using System;
using System.Collections.Generic;
using System.Runtime.Serialization;

namespace DeadSignalNative
{
    internal sealed partial class GameForm
    {
        internal static void RunGuardBalanceSelfTest()
        {
            // These calculations need no window, audio, profile, network or mutable game state.
            GameForm form = (GameForm)FormatterServices.GetUninitializedObject(typeof(GameForm));
            List<string> failures = new List<string>();
            Action<bool, string> check = delegate(bool ok, string message)
            {
                if (!ok && failures.Count < 20) failures.Add(message);
            };
            Dictionary<string, string> expectedRoles = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                { "guard_pistol", "pistol" }, { "rifleman_kar98k", "rifle" },
                { "smg_mp40", "smg" }, { "officer_command", "officer" },
                { "heavy_mg", "mg" }, { "courtyard_watchman", "rifle" },
                { "alarm_runner", "pistol" }, { "gatehouse_sergeant", "officer" },
                { "baton_guard", "baton" }, { "patrol_mp40", "smg" },
                { "sentry_rifleman", "rifle" }, { "veteran_marksman", "rifle" },
                { "fast_patrol_guard", "smg" }, { "winter_rifle_sentry", "rifle" },
                { "staff_command_guard", "officer" }, { "ammo_belt_heavy_guard", "mg" }
            };
            NativeContent castle = NativeContent.Load("colditz");
            int guards = 0;
            foreach (ZombieCategoryDef category in castle.Zombies)
            {
                if ((category.Key ?? "").StartsWith("colditz_zombie_", StringComparison.OrdinalIgnoreCase)) continue;
                string expected;
                bool known = expectedRoles.TryGetValue(category.Key ?? "", out expected);
                string actual = form.GuardWeaponRole(new Zombie { Category = category });
                check(known && actual == expected, "Role " + category.Key + ": expected " + expected + ", got " + actual);
                guards++;
            }
            check(guards == expectedRoles.Count, "Missing or unexpected packaged soldier categories.");
            check(form.GuardWeaponRole(null) == "pistol", "Null guard fallback changed.");
            check(form.GuardWeaponRole(new Zombie()) == "pistol", "Missing category fallback changed.");
            check(form.GuardWeaponRole(new Zombie { Category = new ZombieCategoryDef { Key = "SMG_MP40", Name = null } }) == "smg", "Uppercase SMG key misclassified.");
            check(form.GuardWeaponRole(new Zombie { Category = new ZombieCategoryDef { Key = "", Name = "SMG Guard" } }) == "smg", "SMG display name misclassified.");
            check(form.GuardWeaponRole(new Zombie { Category = new ZombieCategoryDef { Key = "", Name = "MG42 Gunner" } }) == "mg", "Real MG display name misclassified.");
            check(Math.Abs(GuardWeaponRange("smg") - 8.8) < 1e-9 && Math.Abs(GuardFireInterval("smg") - 0.4) < 1e-9, "SMG constants changed.");
            check(Math.Abs(GuardWeaponRange("mg") - 15.5) < 1e-9 && Math.Abs(GuardFireInterval("mg") - 0.28) < 1e-9, "MG constants changed.");

            form.splitScreenActive = true;
            form.splitSecondPlayer = new SplitScreenPlayerState();
            int samples = 0, wrongChances = 0, wrongOrdering = 0;
            foreach (string role in new[] { "pistol", "rifle", "smg", "mg", "officer" })
            foreach (int player in new[] { 1, 2 })
            foreach (int waveNumber in new[] { 1, 8, 20 })
            foreach (double distance in new[] { 0.0, 2.0, 6.0, 13.5, 20.0 })
            foreach (double speed in new[] { 0.0, 2.0, 5.2 })
            {
                form.wave = waveNumber;
                form.playerVelX = player == 1 ? speed : 0.9;
                form.playerVelY = 0;
                form.splitSecondPlayer.VelX = player == 2 ? speed : 4.1;
                form.splitSecondPlayer.VelY = 0;
                double[] chances = new double[3];
                int index = 0;
                foreach (Stance posture in new[] { Stance.Stand, Stance.Crouch, Stance.Prone })
                {
                    form.stance = player == 1 ? posture : Stance.Prone;
                    form.splitSecondPlayer.Stance = player == 2 ? posture : Stance.Crouch;
                    double actual = form.GuardHitChance(role, distance, player);
                    double expected = GuardBalanceExpectedChance(role, distance, speed, waveNumber, posture);
                    if (Math.Abs(actual - expected) > 1e-9) wrongChances++;
                    chances[index++] = actual;
                    samples++;
                }
                if (chances[1] > chances[0] + 1e-9 || chances[2] > chances[1] + 1e-9) wrongOrdering++;
            }
            check(wrongChances == 0, "Stance formula: " + wrongChances + "/" + samples + " probabilities differ; standing, distance, movement, wave bonus and clamps must remain unchanged.");
            check(wrongOrdering == 0, "Defensive stances increased hit chance in " + wrongOrdering + " cases.");
            form.wave = 1;
            form.playerVelX = form.playerVelY = 0;
            form.stance = Stance.Stand;
            double stand = form.GuardHitChance("pistol", 2.0, 1);
            form.stance = Stance.Crouch;
            check(Math.Abs(stand - form.GuardHitChance("pistol", 2.0, 1) - 0.04) < 1e-9, "Crouch must subtract four percentage points away from clamp.");
            form.stance = Stance.Prone;
            check(Math.Abs(stand - form.GuardHitChance("pistol", 2.0, 1) - 0.10) < 1e-9, "Prone must subtract ten percentage points away from clamp.");
            if (failures.Count > 0) throw new InvalidOperationException("Guard balance regression:\n" + string.Join("\n", failures));
            Console.WriteLine("Guard balance PASS: " + guards + " packaged soldier roles, SMG/MG names and constants; " + samples +
                " exact probabilities across roles, waves, ranges, speeds and both split-player stances; defensive ordering and existing clamps.");
        }

        private static double GuardBalanceExpectedChance(string role, double distance, double speed, int waveNumber, Stance posture)
        {
            double range = role == "rifle" ? 13.5 : role == "mg" ? 15.5 : role == "smg" ? 8.8 : role == "officer" ? 7.2 : 6.4;
            double basis = role == "rifle" ? 0.53 : role == "mg" ? 0.37 : role == "smg" ? 0.31 : role == "officer" ? 0.42 : 0.36;
            double distancePenalty = Math.Min(1, Math.Max(0, distance / range)) * (role == "rifle" ? 0.26 : 0.34);
            double movementPenalty = Math.Min(1, Math.Max(0, speed / 5.2)) * 0.16;
            double stancePenalty = posture == Stance.Prone ? 0.10 : posture == Stance.Crouch ? 0.04 : 0;
            double waveBonus = Math.Min(0.11, Math.Max(0, waveNumber - 3) * 0.011);
            return Math.Max(0.07, Math.Min(0.68, basis - distancePenalty - movementPenalty - stancePenalty + waveBonus));
        }
    }
}
