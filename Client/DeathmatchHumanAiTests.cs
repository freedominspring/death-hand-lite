using System;
using System.IO;

namespace DeadSignalNative
{
    internal sealed partial class GameForm
    {
        internal static void RunDeathmatchHumanAiSelfTest()
        {
            string previous = Profile.TestDataDirectory;
            Profile.TestDataDirectory = Path.Combine(Path.GetTempPath(), "dead-signal-human-ai-" + Guid.NewGuid().ToString("N"));
            try
            {
                RunAuthorityFixture(TestHumanBotShotGeometry);
                RunAuthorityFixture(TestHumanBotTrackingAndPlans);
                RunAuthorityFixture(TestHumanBotMovement);
                RunAuthorityFixture(TestHumanBotScavenging);
                Console.WriteLine(ClientEdition + " human bot rays/headshots/occlusion/stances/P2/tracking/plans/scavenging/classes PASS");
            }
            finally { Profile.TestDataDirectory = previous; }
        }

        private static void TestHumanBotShotGeometry(GameForm f)
        {
            PrepareDeathmatchPolishFixture(f);
            f.playerZ = 0; f.stance = Stance.Stand;
            DeathmatchBot b = PolishTestBot(f, 2, 3.5, 5.5);
            AuthorityCheck(f.TraceDeathmatchBotShot(b, 0, 0).Player == 1, "aligned torso ray missed");
            AuthorityCheck(!f.TraceDeathmatchBotShot(b, Math.PI / 2, 0).Hit, "off-axis ray damaged player");
            AuthorityCheck(!f.TraceDeathmatchBotShot(b, 0, 0).Head, "torso ray became random headshot");
            AuthorityCheck(f.TraceDeathmatchBotShot(b, 0, Math.Atan2(0.82 - 0.52, 2)).Head, "head ray not classified geometrically");
            DeathmatchBot blocker = PolishTestBot(f, 0, 4.3, 5.5);
            AuthorityCheck(f.TraceDeathmatchBotShot(b, 0, 0).Bot == blocker, "ray skipped intervening living opponent");
            blocker.Hp = 0;
            AuthorityCheck(f.TraceDeathmatchBotShot(b, 0, 0).Player == 1, "dead bot blocked ray");
            f.content.BaseMap[4, 5] = 1; f.InvalidatePerformanceNavigationWorld();
            AuthorityCheck(!f.TraceDeathmatchBotShot(b, 0, 0).Hit, "bot shot through wall");
            f.content.BaseMap[4, 5] = 0; f.InvalidatePerformanceNavigationWorld();
            f.stance = Stance.Prone;
            AuthorityCheck(!f.TraceDeathmatchBotShot(b, 0, 0).Hit, "standing-height shot hit prone target");
            AuthorityCheck(f.TraceDeathmatchBotShot(b, 0, Math.Atan2(0.13 - 0.52, 2)).Player == 1, "lowered shot missed prone target");
            f.playerZ = 1; f.stance = Stance.Stand;
            AuthorityCheck(!f.TraceDeathmatchBotShot(b, 0, 0).Hit, "ground ray hit jumping target");
            f.playerZ = 0; f.stance = Stance.Prone; f.playerX = 6.5;
            blocker.X = 7.5; blocker.Hp = 100;
            DeathmatchBotTrace grazing = f.TraceDeathmatchBotShot(b, 0, Math.Atan(-0.09));
            AuthorityCheck(grazing.Player == 1 && grazing.Height >= -1e-9 && grazing.Height <= 0.24 + 1e-9 &&
                grazing.Distance > 3 && grazing.Distance < 3.34, "sloped ray skipped intervening prone body");
            AuthorityCheck(f.TraceDeathmatchBotShot(b, 0, 0).Bot == blocker, "ray above prone body failed to continue");
            blocker.Hp = 0;
            f.stance = Stance.Stand; f.playerX = 5.5; f.playerY = 8;
            f.splitScreenActive = true;
            f.splitSecondPlayer = new SplitScreenPlayerState { Hp = 100, X = 5.5, Y = 5.5 };
            AuthorityCheck(f.TraceDeathmatchBotShot(b, 0, 0).Player == 2, "P2 ray selected P1");
            b.DeathmatchBrain.Human.AimPitch = 0; b.MagazineAmmo = 2;
            double p1 = f.playerHp, p2 = f.splitSecondPlayer.Hp;
            f.weapons[2].Spread = 0; f.FireHumanDeathmatchBot(b, f.weapons[2]);
            AuthorityCheck(f.playerHp == p1 && f.splitSecondPlayer.Hp < p2 && b.ShotsFired == 1 &&
                b.ShotsHit == 1 && b.MagazineAmmo == 1, "P2 hit affected P1 or ammo accounting");
            f.splitSecondPlayer.Hp = 100; b.Angle = Math.PI / 2; b.DeathmatchBrain.Human.AimPitch = 0;
            f.FireHumanDeathmatchBot(b, f.weapons[2]);
            AuthorityCheck(f.playerHp == p1 && f.splitSecondPlayer.Hp == 100 && b.ShotsHit == 1, "miss used hidden accuracy roll");
        }

        private static void TestHumanBotTrackingAndPlans(GameForm f)
        {
            PrepareDeathmatchPolishFixture(f);
            DeathmatchBot b = PolishTestBot(f, 2, 3.5, 5.5);
            b.Angle = Math.PI;
            DeathmatchHumanBrain h = b.DeathmatchBrain.Human;
            f.TrackDeathmatchBotAim(b, 5.5, 5.5, 0.50, 0.016, true);
            AuthorityCheck(Math.Abs(WrapAngle(b.Angle - Math.PI)) < 0.02 && !h.AimReady, "aim snapped or fired backwards");
            for (int i = 0; i < 240; i++) f.TrackDeathmatchBotAim(b, 5.5, 5.5, 0.50, 1.0 / 60, true);
            AuthorityCheck(Math.Abs(WrapAngle(b.Angle)) < 0.12 && h.AimReady, "tracking never settled");
            double patience = h.Patience, phase = h.Phase;
            f.InitializeDeathmatchBotLife(b, false);
            AuthorityCheck(b.DeathmatchBrain.Human.Patience == patience && b.DeathmatchBrain.Human.Phase == phase &&
                b.DeathmatchBrain.Human.Recoil == 0, "respawn lost habits or retained recoil");
            b.MagazineAmmo = 1; b.ReserveAmmo = 7; b.ReloadTimer = 2; b.FireCooldown = 0.9;
            int beforeSidearm = b.DeathmatchBrain.SidearmAmmo;
            f.SwitchDeathmatchBotSidearm(b);
            AuthorityCheck(b.FireCooldown >= 0.9 && b.ReloadTimer == 0 && b.MagazineAmmo == beforeSidearm &&
                b.DeathmatchBrain.SidearmAmmo == 1 && b.DeathmatchBrain.SidearmReserve == 7,
                "sidearm switch shortened cadence or committed cancelled reload");
            f.SwitchDeathmatchBotSidearm(b);
            h = b.DeathmatchBrain.Human; b.Hp = 20; h.Courage = 0.3;
            b.DeathmatchBrain.CoverFound = true; b.DeathmatchBrain.CoverTimer = 1;
            b.DeathmatchBrain.CoverX = 2.5; b.DeathmatchBrain.CoverY = 5.5;
            f.PlanDeathmatchBotTactics(b, f.weapons[2], 5.5, 5.5, true);
            AuthorityCheck(h.Plan == DeathmatchBotPlan.Withdraw && h.GoalX == 2.5, "wounded bot ignored cover");
            b.X = 2.5; h.PlanRemaining = 0.5;
            f.PlanDeathmatchBotTactics(b, f.weapons[2], 5.5, 5.5, false);
            AuthorityCheck(h.Plan == DeathmatchBotPlan.Recover, "cover arrival failed to enter recovery");
            b.Hp = 100; b.DeathmatchBrain.LastSeenX = 5.5; b.DeathmatchBrain.LastSeenY = 5.5;
            f.PlanDeathmatchBotTactics(b, f.weapons[2], 5.5, 5.5, false);
            AuthorityCheck(h.Plan == DeathmatchBotPlan.Peek, "recovered bot never attempted peek");
            double gx = h.GoalX, gy = h.GoalY;
            f.PlanDeathmatchBotTactics(b, f.weapons[2], 9, 9, true);
            AuthorityCheck(h.Plan == DeathmatchBotPlan.Peek && h.GoalX == gx && h.GoalY == gy, "short plan thrashed on new target");
        }

        private static void TestHumanBotMovement(GameForm f)
        {
            PrepareDeathmatchPolishFixture(f);
            DeathmatchBot b = PolishTestBot(f, 2, 3.5, 5.5);
            b.DesiredRange = 2 + (f.weapons[2].IsShotgun ? 1 : f.weapons[2].IsRifle ? -1 : 0);
            b.StrafeSkill = 0.05;
            DeathmatchHumanBrain h = b.DeathmatchBrain.Human;
            h.Plan = DeathmatchBotPlan.Duel; h.GoalX = 5.5; h.GoalY = 5.5;
            h.LaneBias = 1; h.Phase = Math.PI / 2; f.combatTime = 0;
            double before = b.Y;
            f.MoveHumanDeathmatchBot(b, 5.5, 5.5, true, 0.1);
            double expected = (0.88 + b.MovementSkill * 0.78) * 0.1 * 0.05;
            AuthorityCheck(Math.Abs((b.Y - before) - expected) < 1e-8 &&
                Math.Abs(b.X - 3.5) < 1e-8, "small duel strafe normalized to full speed");
        }

        private static void TestHumanBotScavenging(GameForm f)
        {
            PrepareDeathmatchPolishFixture(f);
            DeathmatchBot b = PolishTestBot(f, 2, 3.5, 5.5);
            b.MagazineAmmo = 1; b.ReserveAmmo = 2; b.DeathmatchBrain.Human.PrimaryUpgrade = 2;
            int original = b.WeaponIndex, sidearm = b.SidearmIndex, sideAmmo = b.DeathmatchBrain.SidearmAmmo;
            f.AddDeathmatchWeaponDrop(3.7, 5.5, 3, 4, 9, 3, "enemy", false, true);
            Pickup incoming = f.pickups[0]; f.ChooseDeathmatchBotDrop(b);
            AuthorityCheck(b.WeaponIndex == 3 && b.SidearmIndex == sidearm && b.MagazineAmmo == 4 && b.ReserveAmmo == 9 &&
                b.DeathmatchBrain.Human.PrimaryUpgrade == 3 && b.DeathmatchBrain.SidearmAmmo == sideAmmo, "bot swap lost two-slot inventory/ammo");
            AuthorityCheck(!f.pickups.Contains(incoming) && f.pickups.Count == 1 && f.pickups[0].WeaponIndex == original &&
                f.pickups[0].WeaponAmmo == 1 && f.pickups[0].WeaponReserve == 2 && f.pickups[0].WeaponUpgradeLevel == 2,
                "bot swap destroyed outgoing gun/ammo/upgrade");
            int count = f.pickups.Count; f.ChooseDeathmatchBotDrop(b);
            AuthorityCheck(f.pickups.Count == count && b.WeaponIndex == 3, "bot immediately swapped back");
            f.BeginDeathmatchBotRespawn(b);
            bool found = false;
            foreach (Pickup drop in f.pickups) if (drop.WeaponIndex == 3 && drop.WeaponUpgradeLevel == 3) found = true;
            AuthorityCheck(found, "death lost scavenged upgrade");
            f.RespawnDeathmatchBot(b);
            AuthorityCheck(b.WeaponIndex == original && b.DeathmatchBrain.Human.PrimaryUpgrade == 0, "respawn retained scavenged gun/upgrade");
            f.pickups.Clear(); f.pickupSpatialDirty = true;
            b.X = 3.5; b.Y = 5.5; b.MagazineAmmo = 1; b.ReserveAmmo = 2;
            b.DeathmatchBrain.Human.PrimaryUpgrade = 2;
            f.SwitchDeathmatchBotSidearm(b);
            int heldPistolAmmo = b.MagazineAmmo;
            f.AddDeathmatchWeaponDrop(3.7, 5.5, 3, 4, 9, 3, "enemy", false, true);
            f.ChooseDeathmatchBotDrop(b);
            AuthorityCheck(b.WeaponIndex == 3 && b.SidearmIndex == sidearm &&
                b.DeathmatchBrain.SidearmAmmo == heldPistolAmmo && b.DeathmatchBrain.Human.PrimaryUpgrade == 3 &&
                f.pickups.Count == 1 && f.pickups[0].WeaponIndex == original &&
                f.pickups[0].WeaponAmmo == 1 && f.pickups[0].WeaponReserve == 2 &&
                f.pickups[0].WeaponUpgradeLevel == 2, "held-pistol swap lost the stowed primary or sidearm");
            f.RespawnDeathmatchBot(b);
            f.pickups.Clear(); f.pickupSpatialDirty = true;
            b.X = 3.5; b.Y = 5.5; b.DeathmatchBrain.Human.Patience = 1;
            f.AddDeathmatchWeaponDrop(3.7, 5.5, 3, 1, 0, 0, "enemy", false, true);
            f.ChooseDeathmatchBotDrop(b);
            AuthorityCheck(b.WeaponIndex == original && f.pickups.Count == 1 &&
                b.DeathmatchBrain.Human.Plan != DeathmatchBotPlan.Scavenge, "loaded primary traded for a nearly empty preferred gun");
            f.pickups.Clear(); f.pickupSpatialDirty = true;
            b.X = 3.5; b.Y = 5.5; b.MagazineAmmo = b.ReserveAmmo = 0;
            f.AddDeathmatchWeaponDrop(5.5, 5.5, 3, 4, 9, 0, "enemy", false, true);
            f.content.BaseMap[4, 5] = 1; f.InvalidatePerformanceNavigationWorld();
            f.ChooseDeathmatchBotDrop(b);
            AuthorityCheck(b.DeathmatchBrain.Human.Plan != DeathmatchBotPlan.Scavenge && b.WeaponIndex == original,
                "bot scavenged or chased hidden gun through cover");
        }
    }
}
