using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;

namespace DeadSignalNative
{
    internal sealed partial class GameForm
    {
        internal static void RunDeathmatchPolishSelfTest()
        {
            string previous = Profile.TestDataDirectory;
            Profile.TestDataDirectory = Path.Combine(Path.GetTempPath(), "dead-signal-dm-polish-" + Guid.NewGuid().ToString("N"));
            try
            {
                RunAuthorityFixture(TestDeathmatchPickupControls);
                RunAuthorityFixture(TestDeathmatchBotCombat);
                RunAuthorityFixture(TestDeathmatchBotNavigation);
                foreach (string map in new[] { "bunker", "colditz" })
                    RunAuthorityFixture(delegate(GameForm form) { TestDeathmatchArenaSimulation(form, map); });
                Console.WriteLine(ClientEdition + " deathmatch manual swaps/partial ammo/P2/LOS/bot ammo/reloads/routes/respawn PASS");
            }
            finally { Profile.TestDataDirectory = previous; }
        }

        private static void PrepareDeathmatchPolishFixture(GameForm form)
        {
            form.online.InLobby = false;
            form.audio.Enabled = false;
            form.deathmatchMode = "bots";
            form.content = NativeContent.Load("bunker");
            form.weapons = Weapon.CreateLoadout(form.content);
            form.worldProps.Clear(); form.worldDoors.Clear(); form.pickups.Clear(); form.deathmatchBots.Clear();
            form.content.MapW = form.content.MapH = 20;
            form.content.BaseMap = new int[20, 20];
            for (int n = 0; n < 20; n++)
            { form.content.BaseMap[n, 0] = form.content.BaseMap[n, 19] = form.content.BaseMap[0, n] = form.content.BaseMap[19, n] = 1; }
            form.playerX = 5.5; form.playerY = 5.5; form.playerHp = 100;
            form.playerRespawnTimer = 0; form.playerDownAnnounced = false;
            form.deathmatchSpawnPoints.Clear();
            form.deathmatchSpawnPoints.Add(new PointF(3.5f, 3.5f));
            form.deathmatchSpawnPoints.Add(new PointF(14.5f, 14.5f));
            form.deathmatchNavigationContent = null;
            form.InvalidatePerformanceNavigationWorld(); form.MarkDynamicSpatialIndexesDirty();
        }

        private static void TestDeathmatchPickupControls(GameForm form)
        {
            PrepareDeathmatchPolishFixture(form);
            ApplyDeathmatchLoadoutCore(form.weapons, 1, 0);
            form.weaponIndex = 1; form.weapons[1].Ammo = 3; form.weapons[1].Reserve = 17;
            form.AddDeathmatchWeaponDrop(6.2, 5.5, 2, 7, 23, 2, "enemy", false, true);
            Pickup incoming = form.pickups[0];
            AuthorityCheck(form.HasNearbyInteraction(), "controller Use must detect a nearby dropped weapon");
            string title, detail; Color accent;
            AuthorityCheck(form.TryInteractionPrompt(out title, out detail, out accent) && detail.Contains(form.weapons[1].Name), "active-weapon swap prompt");
            form.UpdateDeathmatchWeaponPickups(0.01);
            AuthorityCheck(form.pickups.Contains(incoming) && incoming.WeaponAmmo == 7 && !form.weapons[2].Owned, "walk-over consumed an incompatible weapon");
            form.fireCooldown = 0.7; form.meleeCooldown = 0.6;
            form.Interact();
            AuthorityCheck(form.fireCooldown >= 0.7 && form.meleeCooldown >= 0.6, "weapon pickup reset global attack cooldowns");
            AuthorityCheck(form.weaponIndex == 2 && form.weapons[2].Owned && !form.weapons[1].Owned && form.weapons[0].Owned &&
                CountCarriedDeathmatchWeapons(form.weapons) == 2, "manual Use failed to replace the held weapon");
            AuthorityCheck(form.weapons[2].Ammo == 7 && form.weapons[2].Reserve == 23 && form.weapons[2].DamageUpgradeLevel == 2, "acquired ammo/upgrade lost");
            AuthorityCheck(!form.pickups.Contains(incoming) && form.pickups.Count == 1 && form.pickups[0].WeaponIndex == 1 &&
                form.pickups[0].WeaponAmmo == 3 && form.pickups[0].WeaponReserve == 17, "displaced weapon was not preserved");
            form.pickups.Clear(); form.pickupSpatialDirty = true;
            int capacity = Math.Max(form.weapons[2].StartReserve, form.weapons[2].MagSize * 8);
            form.weapons[2].Reserve = capacity - 2;
            form.AddDeathmatchWeaponDrop(5.7, 5.5, 2, 5, 8, 0, "enemy", false, true);
            Pickup partial = form.pickups[0];
            form.UpdateDeathmatchWeaponPickups(0.01);
            AuthorityCheck(form.weapons[2].Reserve == capacity && partial.WeaponAmmo + partial.WeaponReserve == 11, "partial ammo conservation/cap");
            AuthorityCheck(form.pickups.Contains(partial), "leftover ammunition disappeared");
            form.UpdateDeathmatchWeaponPickups(0.01);
            AuthorityCheck(partial.WeaponAmmo + partial.WeaponReserve == 11, "full inventory consumed leftover ammo twice");
            AuthorityCheck(!form.HasNearbyInteraction(), "full-ammo ground gun blocked controller reload");
            form.content.BaseMap[6, 5] = 1; form.InvalidatePerformanceNavigationWorld();
            form.pickups.Clear(); form.pickupSpatialDirty = true;
            form.AddDeathmatchWeaponDrop(6.9, 5.5, 3, 1, 2, 0, "enemy", false, true);
            AuthorityCheck(form.NearestDeathmatchDrop(5.5, 5.5, 1.65) == null, "pickup reached through cover");
            form.content.BaseMap[6, 5] = 0; form.InvalidatePerformanceNavigationWorld();
            form.pickups.Clear(); form.pickupSpatialDirty = true;
            form.splitScreenActive = true;
            form.splitSecondPlayer = new SplitScreenPlayerState { Username = "Two", ProfileId = "two", X = 9.5, Y = 9.5,
                Hp = 100, Weapons = Weapon.CreateLoadout(form.content), WeaponIndex = 1 };
            ApplyDeathmatchLoadoutCore(form.splitSecondPlayer.Weapons, 1, 0);
            form.AddDeathmatchWeaponDrop(9.8, 9.5, 3, 4, 9, 0, "enemy", false, true);
            form.SaveActivePlayerTo(form.splitPlayerScratch);
            form.ApplyPlayerState(form.splitSecondPlayer); form.splitScreenUpdatingSecondPlayer = true;
            AuthorityCheck(form.HasNearbyInteraction(), "P2 controller Use missing");
            form.Interact(); form.SaveActivePlayerTo(form.splitSecondPlayer);
            form.splitScreenUpdatingSecondPlayer = false; form.ApplyPlayerState(form.splitPlayerScratch);
            AuthorityCheck(form.weaponIndex == 2 && form.weapons[2].Owned && form.splitSecondPlayer.WeaponIndex == 3 &&
                form.splitSecondPlayer.Weapons[3].Owned && !form.splitSecondPlayer.Weapons[1].Owned, "P2 swap altered P1 inventory");
            form.BeginDeathmatchRespawnForState(form.splitSecondPlayer, "Two");
            int drops = form.pickups.Count;
            form.BeginDeathmatchRespawnForState(form.splitSecondPlayer, "Two");
            AuthorityCheck(form.pickups.Count == drops && form.splitSecondPlayer.RespawnTimer > 0, "P2 duplicate death/drop");
        }

        private static DeathmatchBot PolishTestBot(GameForm form, int weapon, double x, double y)
        {
            DeathmatchBot bot = new DeathmatchBot { Id = "test-bot-" + form.deathmatchBots.Count, Username = "Test " + form.deathmatchBots.Count,
                WeaponIndex = weapon, SidearmIndex = 0, X = x, Y = y, Angle = 0 };
            form.ConfigureDeathmatchBotSkill(bot, "Average");
            form.InitializeDeathmatchBotLife(bot, true);
            form.deathmatchBots.Add(bot); form.MarkDynamicSpatialIndexesDirty();
            return bot;
        }

        private static void TestDeathmatchBotCombat(GameForm form)
        {
            PrepareDeathmatchPolishFixture(form);
            DeathmatchBot bot = PolishTestBot(form, 2, 3.5, 5.5);
            bot.Aggression = 0; bot.StrafeSkill = 0;
            bot.MagazineAmmo = 0; bot.ReserveAmmo = 7;
            form.StartDeathmatchBotReload(bot, form.weapons[2]);
            double duration = bot.ReloadTimer;
            form.UpdateDeathmatchBotReload(bot, duration - 0.01);
            AuthorityCheck(bot.MagazineAmmo == 0 && bot.ReserveAmmo == 7, "bot reload committed early");
            form.UpdateDeathmatchBotReload(bot, 0.02);
            AuthorityCheck(bot.MagazineAmmo == 7 && bot.ReserveAmmo == 0 && bot.ReloadTimer == 0, "bot reload created/lost ammo");
            bot.MagazineAmmo = 1; bot.FireCooldown = bot.ReactionTimer = 0;
            bot.HasLineOfSight = true; bot.DeathmatchBrain.SeenTarget = 1;
            bot.Angle = Math.PI;
            form.UpdateDeathmatchBot(bot, 0.016);
            AuthorityCheck(bot.MagazineAmmo == 1 && Math.Abs(WrapAngle(bot.Angle - Math.PI)) < 0.1, "bot snapped/fired backwards");
            bot.Angle = 0; bot.FireCooldown = bot.ReactionTimer = 0;
            bot.HasLineOfSight = true; bot.DeathmatchBrain.SeenTarget = 1;
            form.UpdateDeathmatchBot(bot, 0.016);
            AuthorityCheck(bot.MagazineAmmo == 0 && bot.ShotsFired == 1, "bot shot did not consume ammunition");
            bot.MagazineAmmo = bot.ReserveAmmo = 0;
            int pistolAmmo = bot.DeathmatchBrain.SidearmAmmo;
            form.UpdateDeathmatchBot(bot, 0.016);
            AuthorityCheck(bot.WeaponIndex == 0 && bot.MagazineAmmo == pistolAmmo, "empty bot failed to switch sidearm");
            bot.MagazineAmmo = 3; bot.ReserveAmmo = 4;
            form.BeginDeathmatchBotRespawn(bot);
            int count = form.pickups.Count;
            form.BeginDeathmatchBotRespawn(bot);
            AuthorityCheck(count == 2 && form.pickups.Count == count, "duplicate bot death/drop");
            AuthorityCheck(form.fallenCombatants.Count == 1 && form.fallenCombatants[0].Character == bot.Character
                && form.fallenCombatants[0].X == bot.X && form.fallenCombatants[0].Y == bot.Y,"missing or duplicate fallen bot");
            CombatantHit impact=new CombatantHit();impact.Start(1,.7);
            AuthorityCheck(impact.Pulse(1.05)>.9 && impact.Pulse(1.15)<.3 && impact.Pulse(1.25)==0,"hit impulse did not recover");
            AuthorityCheck(form.pickups[0].WeaponAmmo == 3 && form.pickups[0].WeaponReserve == 4, "bot drops manufactured ammo");
            int shots = bot.ShotsFired;
            for (int i = 0; i < 20; i++) form.UpdateDeathmatchBot(bot, 0.05);
            AuthorityCheck(bot.Hp == 0 && bot.ShotsFired == shots, "dead bot fired");
            for (int i = 0; i < 45; i++) form.UpdateDeathmatchBot(bot, 0.05);
            AuthorityCheck(bot.Hp == 100 && bot.WeaponIndex == 2 && bot.MagazineAmmo == form.weapons[2].MagSize, "bot spawn class not restored");
            form.content.BaseMap[4, 5] = 1; form.InvalidatePerformanceNavigationWorld();
            bot.X = 3.5; bot.Y = 5.5; bot.CachedTargetValid = false; bot.AiTargetRefreshTimer = 0;
            double tx, ty; int index; DeathmatchBot target;
            AuthorityCheck(!form.TrySelectDeathmatchBotTarget(bot, out tx, out ty, out index, out target), "bot acquired hidden player through a wall");
        }

        private static void TestDeathmatchBotNavigation(GameForm form)
        {
            PrepareDeathmatchPolishFixture(form);
            for (int y = 1; y < 14; y++) form.content.BaseMap[8, y] = 1;
            form.InvalidatePerformanceNavigationWorld();
            DeathmatchBot bot = PolishTestBot(form, 2, 5.5, 4.5);
            double goalX = 11.5, goalY = 4.5;
            for (int tick = 0; tick < 2400; tick++)
            {
                double dx = goalX - bot.X, dy = goalY - bot.Y;
                bot.DeathmatchBrain.RouteTimer -= 0.02;
                form.DeathmatchRouteDirection(bot, goalX, goalY, ref dx, ref dy);
                double length = Math.Sqrt(dx * dx + dy * dy);
                if (length > 0.01) form.TryMoveDeathmatchBot(bot, dx / length * 0.035, dy / length * 0.035);
                AuthorityCheck(!form.IsBlocked(bot.X, bot.Y, PlayerBodyRadius, true), "bot walked through a wall");
                if (DistanceSquared(bot.X, bot.Y, goalX, goalY) < 0.2) break;
            }
            AuthorityCheck(DistanceSquared(bot.X, bot.Y, goalX, goalY) < 0.3, "bot failed to route around a long blocking wall");
        }

        private static void TestDeathmatchArenaSimulation(GameForm form, string map)
        {
            PrepareDeathmatchPolishFixture(form);
            form.content = NativeContent.Load(map); form.weapons = Weapon.CreateLoadout(form.content);
            form.worldDoors.Clear(); form.worldProps.Clear();
            foreach (DoorDef door in form.content.Doors) form.worldDoors.Add(new WorldDoor(door) { Open = true });
            foreach (PropDef prop in form.content.Props) form.worldProps.Add(new WorldProp(prop, prop.MaxHp));
            form.InvalidatePerformanceNavigationWorld();
            form.deathmatchSpawnPoints = DeathmatchArena.BuildSpawns(form.content, PlayerBodyRadius);
            PointF p = form.deathmatchSpawnPoints[0]; form.playerX = p.X; form.playerY = p.Y;
            for (int i = 0; i < 11; i++)
            {
                PointF spawn = form.DeathmatchSpawnPoint(i + 1, false, null);
                DeathmatchBot bot = PolishTestBot(form, 1 + i % (form.weapons.Length - 1), spawn.X, spawn.Y);
                form.ConfigureDeathmatchBotSkill(bot, new[] { "New Player", "Beginner", "Casual", "Average", "Strong", "Sweaty" }[i % 6]);
            }
            Stopwatch elapsed = Stopwatch.StartNew();
            int shots = 0, deaths = 0;
            for (int tick = 0; tick < 1800; tick++)
            {
                form.combatTime += 1.0 / 30.0;
                form.RebuildCrowdSpatialIndexes();
                foreach (DeathmatchBot bot in form.deathmatchBots)
                {
                    form.UpdateDeathmatchBot(bot, 1.0 / 30.0);
                    AuthorityCheck(bot.MagazineAmmo >= 0 && bot.ReserveAmmo >= 0 && !BadNumber(bot.X) && !BadNumber(bot.Y), "invalid bot state");
                    AuthorityCheck(!form.IsBlocked(bot.X, bot.Y, PlayerBodyRadius, true), map + " bot entered solid geometry");
                }
                form.UpdateDeathmatchWeaponPickups(1.0 / 30.0);
                form.playerHp = 100; form.playerRespawnTimer = 0; form.playerDownAnnounced = false;
                form.ClearPooledEffects();
            }
            foreach (DeathmatchBot bot in form.deathmatchBots) { shots += bot.ShotsFired; deaths += bot.Deaths; }
            AuthorityCheck(shots > 20 && deaths > 0, map + " bots did not find/fight opponents");
            Console.WriteLine(map + " 11-bot/60s simulation: " + shots + " shots, " + deaths + " deaths, CPU " +
                elapsed.Elapsed.TotalMilliseconds.ToString("F1") + " ms (not rendered FPS)");
        }
    }
}
