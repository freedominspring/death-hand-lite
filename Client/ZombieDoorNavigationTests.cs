using System;
using System.Drawing;
using System.IO;

namespace DeadSignalNative
{
    internal sealed partial class GameForm
    {
        internal static void RunZombieDoorNavigationSelfTest()
        {
            string previous = Profile.TestDataDirectory;
            Profile.TestDataDirectory = Path.Combine(Path.GetTempPath(), "dead-signal-enemy-doors-" + Guid.NewGuid().ToString("N"));
            try
            {
                RunAuthorityFixture(TestZombieDoorRecovery);
                RunAuthorityFixture(TestZombieLiveDoorCollision);
                foreach (string map in new[] { "bunker", "colditz" })
                {
                    RunAuthorityFixture(delegate(GameForm form) { TestZombieOpenDetour(form, map); });
                    RunAuthorityFixture(delegate(GameForm form) { TestPackagedZombieDoors(form, map); });
                }
                Console.WriteLine(ClientEdition + " enemy doors PASS: live collision, knockback, recovery, open detours, sealed rooms and reopening");
            }
            finally { Profile.TestDataDirectory = previous; }
        }

        private static Zombie PrepareZombieDoorFixture(GameForm form, string map)
        {
            PrepareDeathmatchPolishFixture(form);
            form.content.MapId = map;
            form.activeGameMode = HordeGameMode; form.deathmatchActive = false;
            form.deathmatchMode = ""; form.online.InLobby = false;
            form.splitScreenActive = false; form.hordeBots.Clear(); form.zombies.Clear();
            form.playerX = 13.5; form.playerY = 10.5; form.playerHp = 100;
            form.wave = 1; form.hordeRushTimer = 0;
            for (int y = 1; y < 19; y++) form.content.BaseMap[10, y] = 1;
            form.content.BaseMap[10, 3] = form.content.BaseMap[10, 10] = 0;
            form.worldDoors.Add(new WorldDoor(new DoorDef { Name = "Test locked door", X = 10, Y = 10, W = 1, H = 1 }));
            form.pathDistances = new int[400]; form.pathWalkableCache = new bool[400];
            form.pathQueueX = new int[400]; form.pathQueueY = new int[400];
            form.ResetPathFieldInvalidation("door fixture"); form.RebuildPathField();
            Zombie enemy = new Zombie { X = 8.5, Y = 10.5, Radius = 0.25, Size = 0.9, Speed = 1.0,
                Hp = 100, MaxHp = 100, Damage = 0, TacticRole = "pressure", TacticSide = 1, UnstickSide = 1,
                Category = new ZombieCategoryDef { Key = "colditz_zombie_test", Avoid = 1 } };
            form.zombies.Add(enemy); form.RebuildCrowdSpatialIndexes();
            return enemy;
        }

        private static void TestZombieDoorRecovery(GameForm form)
        {
            Zombie enemy = PrepareZombieDoorFixture(form, "bunker");
            // This diagonal avoids the door itself but crosses its supporting wall.
            AuthorityCheck(!form.TrySetZombieRescuePosition(enemy, new PointF(11.5f, 8.5f)),
                "stuck recovery teleported through the wall beside a locked door");
            AuthorityCheck(enemy.X == 8.5 && enemy.Y == 10.5, "rejected recovery changed position");
            AuthorityCheck(!form.RescueZombieToPath(enemy, 22), "a valid standing enemy was teleported instead of routed");
            form.content.PropVisuals["door-test-prop"] = new PropVisualDef { SolidRadius = 0.15 };
            form.worldProps.Add(new WorldProp(new PropDef { Key = "door-test-prop", X = enemy.X - 0.1,
                Y = enemy.Y, Scale = 1, Room = "" }, 10));
            form.InvalidatePerformanceNavigationWorld(); form.RebuildPathField();
            AuthorityCheck(form.RescueZombieToPath(enemy, 22), "local recovery could not escape an overlapping prop");
            AuthorityCheck(form.CanZombieStandAt(enemy.X, enemy.Y, enemy.Radius) &&
                Distance(8.5, 10.5, enemy.X, enemy.Y) <= 0.75, "local recovery exceeded its safe neighborhood");
        }

        private static void TestZombieLiveDoorCollision(GameForm form)
        {
            Zombie enemy = PrepareZombieDoorFixture(form, "bunker");
            WorldDoor door = form.worldDoors[0];
            door.Open = true; form.InvalidatePerformanceNavigationWorld();
            AuthorityCheck(!form.IsBlocked(10.5, 10.5, enemy.Radius, false), "open fixture doorway blocked");
            // Deliberately close after the cache was read, without a tick/invalidation.
            door.Open = false; enemy.X = 9.5;
            form.TryMoveZombie(enemy, 3.0, 0);
            AuthorityCheck(enemy.X <= 10.0 - enemy.Radius, "live closed door allowed movement/knockback across stale cache");
            enemy.X = 10.0 - enemy.Radius; enemy.Y = 10.5;
            form.TryMoveZombie(enemy, -0.5, 0);
            AuthorityCheck(enemy.X < 9.6, "door contact trapped an enemy trying to retreat");
            enemy.X = 9.5; enemy.Y = 9.5;
            form.TryMoveZombie(enemy, 3, 3);
            AuthorityCheck(enemy.X < 10, "diagonal movement cut through locked doorway corner");
            door.Open = true; form.InvalidateRoomUnlockCache(); form.ForceRebuildPathField("opened test door");
            enemy.X = 9.5; enemy.Y = 10.5; form.TryMoveZombie(enemy, 3, 0);
            AuthorityCheck(enemy.X > 11.5, "opened doorway remained blocked");
        }

        private static void TestZombieOpenDetour(GameForm form, string map)
        {
            Zombie enemy = PrepareZombieDoorFixture(form, map);
            bool crossedOpenPassage = false;
            for (int tick = 0; tick < 2400 && Distance(enemy.X, enemy.Y, form.playerX, form.playerY) > 1.0; tick++)
            {
                double x = enemy.X, y = enemy.Y;
                form.BeginPerformanceNavigationTick(1.0 / 60.0);
                form.UpdatePathField(1.0 / 60.0); form.RebuildCrowdSpatialIndexes();
                form.UpdateZombies(1.0 / 60.0);
                AuthorityCheck(Distance(x, y, enemy.X, enemy.Y) < 0.075, map + " enemy teleported during detour");
                AuthorityCheck(!form.TileBlockedAt(enemy.X, enemy.Y, enemy.Radius), map + " enemy entered door/wall");
                if (x < 10 && enemy.X >= 10)
                { crossedOpenPassage = true; AuthorityCheck(enemy.Y > 3 && enemy.Y < 4, map + " crossed the locked route"); }
            }
            AuthorityCheck(crossedOpenPassage && Distance(enemy.X, enemy.Y, form.playerX, form.playerY) <= 1,
                map + " enemy did not follow long open route");
            enemy.X = 8.5; enemy.Y = 10.5;
            form.content.BaseMap[10, 3] = 1;
            form.ResetPathFieldInvalidation("sealed"); form.RebuildPathField();
            for (int tick = 0; tick < 240; tick++)
            {
                form.BeginPerformanceNavigationTick(1.0 / 60.0);
                form.RebuildCrowdSpatialIndexes(); form.UpdateZombies(1.0 / 60.0);
                AuthorityCheck(enemy.X < 10 && !form.TileBlockedAt(enemy.X, enemy.Y, enemy.Radius),
                    map + " sealed enemy bypassed door");
            }
            form.worldDoors[0].Open = true;
            form.InvalidateRoomUnlockCache(); form.ForceRebuildPathField("reopened");
            for (int tick = 0; tick < 900 && enemy.X < 11.5; tick++)
            {
                form.BeginPerformanceNavigationTick(1.0 / 60.0);
                form.RebuildCrowdSpatialIndexes(); form.UpdateZombies(1.0 / 60.0);
            }
            AuthorityCheck(enemy.X >= 11.5, map + " enemy failed to use newly opened door");
        }

        private static void TestPackagedZombieDoors(GameForm form, string map)
        {
            form.content = NativeContent.Load(map);
            form.activeGameMode = HordeGameMode; form.deathmatchActive = false;
            form.online.InLobby = false; form.RebuildWorldState();
            foreach (WorldDoor door in form.worldDoors) door.Open = true;
            form.InvalidateRoomUnlockCache();
            foreach (WorldDoor door in form.worldDoors)
            {
                double cx = door.X + door.W * 0.5, cy = door.Y + door.H * 0.5;
                door.Open = false; form.InvalidateRoomUnlockCache();
                AuthorityCheck(form.IsBlocked(cx, cy, 0.25, false), map + " packaged closed door " + door.Name);
                AuthorityCheck(form.ZombieDoorBlocksSweep(door.X - 1, cy, door.X + door.W + 1, cy, 0.25),
                    map + " packaged horizontal door sweep " + door.Name);
                AuthorityCheck(form.ZombieDoorBlocksSweep(cx, door.Y - 1, cx, door.Y + door.H + 1, 0.25),
                    map + " packaged vertical door sweep " + door.Name);
                door.Open = true; form.InvalidateRoomUnlockCache();
                AuthorityCheck(!form.ZombieDoorBlocksSweep(door.X - 1, cy, door.X + door.W + 1, cy, 0.25),
                    map + " packaged open door sweep " + door.Name);
            }
            Console.WriteLine(map + " packaged door anchors checked: " + form.worldDoors.Count);
            form.playerX=form.content.PlayerStartX;form.playerY=form.content.PlayerStartY;form.playerHp=100;
            int cells=form.content.MapW*form.content.MapH;
            form.pathDistances=new int[cells];form.pathWalkableCache=new bool[cells];form.pathQueueX=new int[cells];form.pathQueueY=new int[cells];
            foreach(bool open in new[]{false,true}) {
                foreach(var d in form.worldDoors) d.Open=open;
                form.InvalidateRoomUnlockCache();form.RebuildPathField();
                var rooms=new System.Collections.Generic.HashSet<string>();
                int starter=0;
                for(int n=0;n<40;n++){
                    form.zombies.Clear();
                    AuthorityCheck(form.SpawnZombie(),map+" no reachable entrance, doors open="+open);
                    SpawnDef chosen=null;
                    foreach(var entry in form.waveEntranceLast) if(entry.Value==form.waveEntranceTurn) chosen=entry.Key;
                    AuthorityCheck(chosen!=null && form.IsRoomUnlocked(chosen.Room),"spawn in locked room");
                    rooms.Add(chosen.Room);if(chosen.Room==form.content.StartRoomId)starter++;
                }
                AuthorityCheck(open?rooms.Count>=3 && starter<20:starter==40,map+" spawn distribution, doors open="+open);
                Console.WriteLine(map+" open="+open+" spawned from "+rooms.Count+" room(s), "+starter+"/40 from start");
            }
        }
    }
}
