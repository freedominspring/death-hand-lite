using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Runtime.CompilerServices;

// Isolated camera regression fixtures used by both installed client self-tests.
// No live profile persistence, server connection or timer starts.
// Standalone runner: define THIRD_PERSON_CAMERA_TEST_EXE and select
// /main:DeadSignalNative.ThirdPersonCameraRegressionRunner. Without that define,
// this file can join Client's normal test switch without another entry point.
// Packaged PNGs are read only. No profile persistence, server connection, audio,
// timer starts, or file writes.
namespace DeadSignalNative
{
    internal sealed partial class GameForm
    {
        private sealed class ThirdPersonTestWorld
        {
            internal NativeContent Content;
        }

        private GameForm(ThirdPersonTestWorld test)
        {
            content = test.Content;
            profile = new Profile();
            online = new NativeOnlineState();
            zombies = new List<Zombie>();
            deathmatchBots = new List<DeathmatchBot>();
            worldProps = new List<WorldProp>();
            worldDoors = new List<WorldDoor>();
            roomUnlockCache = new Dictionary<string, bool>();
            splitPlayerScratch = new SplitScreenPlayerState();
            weapons = Weapon.CreateLoadout(content);
            foreach (DoorDef door in content.Doors) worldDoors.Add(new WorldDoor(door));
            foreach (PropDef prop in content.Props) worldProps.Add(new WorldProp(prop, prop.MaxHp));
            thirdPerson = true;
            playerX = playerY = 8.0;
            activeRenderWidth = BaseRenderWidth;
            activeRenderHeight = BaseRenderHeight;
        }

        private static NativeContent ThirdPersonOpenTestMap()
        {
            return new NativeContent { MapW = 32, MapH = 32, BaseMap = new int[32, 32] };
        }

        private static void RequireThirdPerson(bool pass, string message)
        {
            if (!pass) throw new InvalidOperationException("Third-person regression: " + message);
        }

        private static void NearThirdPerson(double actual, double expected, string message)
        {
            RequireThirdPerson(Math.Abs(actual - expected) < 1e-6, message + ": " + actual + " != " + expected);
        }

        internal static void RunThirdPersonCameraRegressionTests()
        {
            NearThirdPerson(ThirdPersonBoxFraction(0, 0, 2, 0, 0.49999, -1, 0.50001, 1),
                0.249995, "thin box is swept, not sampled");
            NearThirdPerson(ThirdPersonBoxFraction(0, 0, 0, 2, -1, 0.5, 1, 0.6), 0.25, "axis parallel");
            NearThirdPerson(ThirdPersonCircleFraction(0, 0, 2, 0, 1, 0, 0.1), 0.45, "prop sweep entry");
            NearThirdPerson(ThirdPersonCircleFraction(0, 0, 2, 0, 1, 0.1, 0.1), 0.5, "prop tangent");
            NearThirdPerson(ThirdPersonCircleFraction(1, 0, 2, 0, 1, 0, 0.1), 0, "embedded origin");
            foreach (string map in new[] { "bunker", "colditz" })
            {
                NativeContent fixture = NativeContent.Load(map);
                RequireThirdPerson(fixture.MapId == map && fixture.MapW > 40, "load real " + map + " content");
                using (var form = new GameForm(new ThirdPersonTestWorld { Content = fixture }))
                {
                    form.playerX = map == "bunker" ? 19.8 : 34.2;
                    form.playerY = map == "bunker" ? 15.8 : 27.8;
                    form.playerAngle = Math.PI * 1.25;
                    double oldX = form.playerX + 0.466690476, oldY = form.playerY + 0.834386002;
                    RequireThirdPerson(form.ThirdPersonWorldFraction(form.playerX, form.playerY,
                        oldX, oldY, 0.12, false) < 0.4375, map + " audit corner reproduced");
                    form.TryUpdateThirdPersonCamera();
                    RequireThirdPerson(form.ThirdPersonWorldFraction(form.playerX, form.playerY,
                        form.renderCameraX, form.renderCameraY, 0.12, false) == 1, map + " full boom clear");
                    RequireThirdPerson(Distance(form.playerX, form.playerY, form.renderCameraX, form.renderCameraY)
                        < Distance(form.playerX, form.playerY, oldX, oldY), map + " corner retracts");
                    for (int i = 0; i <= 1000; i++)
                    {
                        double t = i / 1000.0;
                        RequireThirdPerson(form.ThirdPersonWorldFraction(
                            form.playerX + (form.renderCameraX - form.playerX) * t,
                            form.playerY + (form.renderCameraY - form.playerY) * t,
                            form.playerX + (form.renderCameraX - form.playerX) * t,
                            form.playerY + (form.renderCameraY - form.playerY) * t, 0.12, false) == 1,
                            map + " no interior collision at " + t);
                    }
                }
            }
            using (var form = new GameForm(new ThirdPersonTestWorld { Content = ThirdPersonOpenTestMap() }))
            {
                ThirdPersonDoorAndPropTests(form);
                ThirdPersonConvergenceTests(form);
                ThirdPersonPaddedAimTests(form);
                ThirdPersonPackagedPoseAimTests(form);
                ThirdPersonAimBroadphaseTests(form);
                ThirdPersonFirstPersonMappingTests(form);
                ThirdPersonSplitAndRecoilTests(form);
            }
            Console.WriteLine("Camera regressions PASS: audit maps, swept geometry, doors/props, padded poses, FIRST/THIRD-person player aim, recoil, split, payload, weak cache and broadphase.");
        }

        private static void ThirdPersonDoorAndPropTests(GameForm form)
        {
            var door = new WorldDoor(new DoorDef { X = 7, Y = 7, W = 1, H = 1 });
            form.worldDoors.Add(door);
            RequireThirdPerson(form.ThirdPersonWorldFraction(8.5, 7.5, 6.5, 7.5, 0.12, false) < 1,
                "closed door blocks boom");
            door.Open = true;
            NearThirdPerson(form.ThirdPersonWorldFraction(8.5, 7.5, 6.5, 7.5, 0.12, false), 1, "open door live");
            door.Open = false;
            RequireThirdPerson(form.ThirdPersonWorldFraction(8.5, 7.5, 6.5, 7.5, 0.04, true) < 1,
                "closed door blocks shots without cache invalidation");
            form.worldDoors.Clear();
            var visual = new PropVisualDef { SolidRadius = 0.2, HitRadius = 0.2, MaxHp = 10 };
            form.content.PropVisuals["test"] = visual;
            var prop = new WorldProp(new PropDef { Key = "test", X = 7.5, Y = 8, Scale = 1, Room = "core" }, 10);
            form.worldProps.Add(prop);
            NearThirdPerson(form.ThirdPersonWorldFraction(8, 8, 7, 8, 0.12, false), 0.18, "solid prop camera");
            visual.ShootThrough = true;
            NearThirdPerson(form.ThirdPersonWorldFraction(8, 8, 7, 8, 0.12, false), 0.18,
                "shoot-through prop still blocks camera");
            NearThirdPerson(form.ThirdPersonWorldFraction(8, 8, 7, 8, 0.04, true), 1, "shot-through preserved");
            visual.ShootThrough = false;
            prop.X = 9;
            ThirdPersonShot shot = form.CaptureThirdPersonShot();
            ThirdPersonPellet pellet = form.CaptureThirdPersonPellet(shot, 0);
            RequireThirdPerson(!form.ThirdPersonPelletCanReach(pellet, 10, 8), "weapon cover blocks camera-visible target");
            RequireThirdPerson(form.ThirdPersonHitProp(pellet, 0, null) == prop, "nearest destructible prop hit");
            prop.Destroyed = true;
            RequireThirdPerson(!form.ThirdPersonPelletCanReach(pellet, 10, 8), "same pellet retains destroyed cover");
            RequireThirdPerson(form.ThirdPersonPelletCanReach(form.CaptureThirdPersonPellet(shot, 0), 10, 8),
                "next pellet sees destroyed prop");
            form.worldProps.Clear();
            form.playerX = 8.2; form.playerY = 8; form.playerAngle = 0;
            form.content.BaseMap[7, 7] = 1;
            double previous = -1;
            for (int i = 0; i < 40; i++)
            {
                form.playerX = 8.2 + i * 0.01;
                form.TryUpdateThirdPersonCamera();
                double length = Distance(form.playerX, form.playerY, form.renderCameraX, form.renderCameraY);
                if (previous >= 0) RequireThirdPerson(Math.Abs(length - previous) < 0.03, "continuous wall recovery");
                previous = length;
            }
            form.content.BaseMap[7, 7] = 0;
            form.playerX = form.playerY = 8;
        }

        private static void ThirdPersonConvergenceTests(GameForm form)
        {
            form.playerAngle = 0;
            form.TryUpdateThirdPersonCamera();
            var enemy = new Zombie { X = form.renderCameraX + 2, Y = form.renderCameraY, Size = 0.9, Hp = 100 };
            form.zombies.Add(enemy);
            ThirdPersonShot shot = form.CaptureThirdPersonShot();
            NearThirdPerson(shot.TargetX, enemy.X, "camera ray stops at nearby enemy plane");
            NearThirdPerson(shot.TargetY, enemy.Y, "camera ray retained without snapping");
            NearThirdPerson(shot.Yaw, Math.Atan2(enemy.Y - form.playerY, enemy.X - form.playerX), "player-origin yaw");
            RequireThirdPerson(Math.Abs(shot.Yaw - form.playerAngle) > 0.20, "audit close-range offset corrected");
            NearThirdPerson(shot.OriginX, 8, "origin never camera X");
            NearThirdPerson(shot.OriginY, 8, "origin never camera Y");
            RequireThirdPerson(form.ThirdPersonPelletCanReach(form.CaptureThirdPersonPellet(shot, shot.Yaw),
                enemy.X, enemy.Y), "converged ray reaches enemy");

            double renderSize = BaseRenderHeight / 2.0 * enemy.Size;
            double renderFloor = BaseRenderHeight * .52 / 2.0 - renderSize * .42;
            form.pitch = Math.Round(renderSize * .34 - renderFloor);
            shot = form.CaptureThirdPersonShot();
            double hitDepth = enemy.X - form.playerX;
            double hitSize = form.ProjectedZombieSize(enemy, hitDepth);
            double hitFloor = BaseRenderHeight * .52 / hitDepth - hitSize * .42;
            NearThirdPerson(shot.Pitch / hitSize, (form.pitch + renderFloor) / renderSize - hitFloor / hitSize,
                "ground-anchored head converges from camera to player hit volume");
            form.zombies.Clear();
            form.pitch = 0;
            form.deathmatchActive = true;
            var bot = new DeathmatchBot { X = enemy.X, Y = enemy.Y };
            form.deathmatchBots.Add(bot);
            shot = form.CaptureThirdPersonShot();
            NearThirdPerson(shot.TargetX, bot.X, "bot aim plane");
            form.deathmatchBots.Clear();

            form.running = true; form.online.InLobby = true;
            var remote = new RemotePlayer { X = enemy.X, Y = enemy.Y, Hp = 100, LastSeen = DateTime.UtcNow, Stance = "stand" };
            form.online.RemotePlayers["test"] = remote;
            form.pitch = 73;
            shot = form.CaptureThirdPersonShot();
            form.QueueNetworkFire(shot.Yaw, shot.Pitch);
            var payload = form.networkMatchCommands[form.networkMatchCommands.Count - 1];
            NearThirdPerson((double)payload["angle"], shot.Yaw, "authoritative payload uses converged yaw");
            NearThirdPerson((double)payload["pitch"], shot.Pitch / BaseRenderHeight, "pitch normalized exactly once");
            RequireThirdPerson(Math.Abs((double)payload["pitch"]) <= 0.25, "server pitch bounds");
            RequireThirdPerson(!payload.ContainsKey("x") && !payload.ContainsKey("y"), "no client-supplied camera muzzle");
            form.online.InLobby = false; form.running = false; form.online.RemotePlayers.Clear();
            form.networkMatchCommands.Clear(); form.deathmatchActive = false; form.pitch = 0;
        }

        private static void ThirdPersonPaddedAimTests(GameForm form)
        {
            form.playerAngle = 0; form.pitch = 0;
            form.TryUpdateThirdPersonCamera();
            ThirdPersonShot shot = new ThirdPersonShot { Enabled = true, OriginX = form.playerX, OriginY = form.playerY,
                CameraX = form.renderCameraX, CameraY = form.renderCameraY };
            // Synthetic padded frames exercise actual OpaqueBounds/cache code without
            // loading assets or requiring unverified anatomical metadata for AI art.
            foreach (Rectangle silhouette in new[] { new Rectangle(64, 38, 64, 268),
                new Rectangle(64, 126, 90, 180), new Rectangle(16, 242, 288, 64) })
            using (Bitmap frame = new Bitmap(320, 320, System.Drawing.Imaging.PixelFormat.Format32bppPArgb))
            {
                using (System.Drawing.Graphics g = System.Drawing.Graphics.FromImage(frame))
                    g.FillRectangle(Brushes.White, silhouette);
                ThirdPersonAimBody body = form.ThirdPersonAimFrameBody(frame);
                NearThirdPerson(body.Top, silhouette.Top / 320.0, "pose top measured inside padded canvas");
                NearThirdPerson(body.Bottom, 306.0 / 320.0, "shared authored feet");
                RequireThirdPerson(ReferenceEquals(body, form.ThirdPersonAimFrameBody(frame)), "bounds cache reused");
                foreach (bool split in new[] { false, true })
                foreach (double depth in new[] { 1.2, 2.0, 8.0, 24.0, 48.0 })
                foreach (double kick in new[] { 0.0, 1.0 })
                foreach (double zone in new[] { -0.40, 0.05, 0.34 })
                {
                    form.splitScreenActive = split;
                    form.activeRenderWidth = split ? SplitViewportWidth : BaseRenderWidth;
                    form.pitch = 0;
                    double bodyHeight, centerOffset;
                    int recoil;
                    form.ThirdPersonPlayerAimProjection(depth, depth, body, kick, out bodyHeight, out centerOffset, out recoil);
                    int canvas = (int)Clamp(BaseRenderHeight / Math.Max(0.1, depth) * 0.9, 1, BaseRenderHeight * 9.0);
                    NearThirdPerson(bodyHeight, Math.Max(1, canvas * silhouette.Height / 320.0), "no stance canvas scaling");
                    NearThirdPerson(centerOffset + bodyHeight * 0.5,
                        Math.Round(BaseRenderHeight / 2.0 + BaseRenderHeight * 0.52 / depth - canvas * 306.0 / 320.0)
                        - BaseRenderHeight / 2.0 + recoil / 2 + canvas * 306.0 / 320.0, "new feet projection");
                    form.pitch = Math.Round(zone * bodyHeight - centerOffset);
                    double viewOffset = (form.ViewCenterY() - BaseRenderHeight / 2.0) / BaseRenderHeight;
                    // Integer horizon/top rounding is part of the render contract.
                    form.ThirdPersonPlayerAimProjection(depth, depth, body, kick, out bodyHeight, out centerOffset, out recoil);
                    double expectedZone = (viewOffset * BaseRenderHeight + centerOffset) / bodyHeight;
                    double nearest = MaxDepth, actorPitch = double.NaN;
                    double targetX = shot.CameraX + depth, targetY = shot.CameraY;
                    form.ThirdPersonConsiderPlayerAim(shot, targetX, targetY, body, kick, 1, 0, 1, viewOffset,
                        BaseRenderHeight, ref nearest, ref actorPitch);
                    double hitSize = (int)Clamp(BaseRenderHeight / Distance(shot.OriginX, shot.OriginY, targetX, targetY) * 0.92, 34, 240);
                    NearThirdPerson(nearest, depth, "reticle intersects authored pose plane");
                    NearThirdPerson(actorPitch / hitSize, expectedZone, "feet/torso/head remap at actual render position");
                    if (zone == 0.34 && bodyHeight > 10)
                        RequireThirdPerson(Math.Abs(actorPitch - hitSize * 0.34) < hitSize * 0.16,
                            "visible head stays inside legacy head tolerance");
                    double ignored = MaxDepth, paddingPitch = double.NaN;
                    form.ThirdPersonConsiderPlayerAim(shot, targetX, targetY, body, kick, 1, 0, 1,
                        (bodyHeight * 0.75 - centerOffset) / BaseRenderHeight, BaseRenderHeight, ref ignored, ref paddingPitch);
                    RequireThirdPerson(double.IsNaN(paddingPitch), "transparent upper padding is not an aim-plane hit");
                }
            }
            foreach (double depth in new[] { 0.01, 0.1, 1.0, 20.0, 70.0 })
            {
                var projection = new SpriteProjection { ForwardDepth = depth, Depth = depth };
                int standing = form.ProjectedPlayerSpriteHeight(projection, "stand");
                NearThirdPerson(form.ProjectedPlayerSpriteHeight(projection, "prone"), standing, "same fixed canvas for prone");
                NearThirdPerson(standing, (int)Clamp(BaseRenderHeight / Math.Max(0.1, depth) * 0.9, 1, BaseRenderHeight * 9.0),
                    "near cap and far scaling match renderer");
            }
            form.pitch = 0; form.splitScreenActive = false; form.activeRenderWidth = BaseRenderWidth;
        }

        private static void ThirdPersonPackagedPoseAimTests(GameForm form)
        {
            NativeContent packaged = NativeContent.Load("bunker");
            foreach (string key in new[] { "playerWeaponSheet", "thirdPersonActionsGuard", "thirdPersonActionsMedic",
                "thirdPersonActionsScavenger", "thirdPersonPistolPoses", "thirdPersonPistolPosesPink", "thirdPersonPistolPosesRed" })
            {
                RequireThirdPerson(packaged.Assets.ContainsKey(key), "missing packaged pose " + key);
                using (Bitmap sheet = new Bitmap(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, packaged.Assets[key])))
                {
                    int cellWidth = key == "playerWeaponSheet" ? 192 : 320;
                    RequireThirdPerson(sheet.Width % cellWidth == 0 && sheet.Height % 320 == 0, "padded sheet dimensions " + key);
                    for (int y = 0; y < sheet.Height; y += 320)
                    for (int x = 0; x < sheet.Width; x += cellWidth)
                    using (Bitmap frame = sheet.Clone(new Rectangle(x, y, cellWidth, 320), System.Drawing.Imaging.PixelFormat.Format32bppPArgb))
                    {
                        Rectangle bounds = OpaqueBounds(frame, 0);
                        RequireThirdPerson(bounds.Height > 8 && bounds.Width > 8, "complete authored pose " + key);
                        ThirdPersonAimBody body = form.ThirdPersonAimFrameBody(frame);
                        NearThirdPerson(body.Top, bounds.Top / 320.0, "packaged pose top " + key);
                        NearThirdPerson(body.Bottom, bounds.Bottom / 320.0, "packaged pose bottom " + key);
                        foreach (double depth in new[] { 2.0, 8.0, 24.0 })
                        {
                            double height, center;
                            int recoil;
                            form.ThirdPersonPlayerAimProjection(depth, depth, body, 0, out height, out center, out recoil);
                            var projection = new SpriteProjection { ForwardDepth = depth, Depth = depth };
                            int canvas = form.ProjectedPlayerSpriteHeight(projection, "stand");
                            double renderedHead = form.ThirdPersonSpriteTop(projection, canvas) +
                                canvas * (body.Top + (body.Bottom - body.Top) * 0.16);
                            double aimOffset = form.ViewCenterY() - renderedHead;
                            NearThirdPerson((aimOffset + center) / height, 0.34, "packaged projected head-zone conversion " + key);
                        }
                    }
                }
            }
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static WeakReference ThirdPersonCacheWeakFixture(GameForm form)
        {
            using (Bitmap frame = new Bitmap(16, 16))
            {
                int scans = form.thirdPersonAimBoundsScans;
                form.ThirdPersonAimFrameBody(frame);
                form.ThirdPersonAimFrameBody(frame);
                RequireThirdPerson(form.thirdPersonAimBoundsScans == scans + 1, "cached frames scanned once");
                return new WeakReference(frame);
            }
        }

        private static void ThirdPersonAimBroadphaseTests(GameForm form)
        {
            WeakReference discarded = ThirdPersonCacheWeakFixture(form);
            GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect();
            RequireThirdPerson(!discarded.IsAlive, "weak cache must not retain discarded bitmap");
            form.deathmatchActive = true; form.playerAngle = form.pitch = 0;
            form.TryUpdateThirdPersonCamera();
            for (int i = 0; i < 200; i++)
                form.deathmatchBots.Add(new DeathmatchBot { X = 10 + i % 10, Y = 12 + i % 12 });
            form.deathmatchBots.Add(new DeathmatchBot { X = 6, Y = form.renderCameraY });
            form.content.BaseMap[9, 7] = 1;
            form.deathmatchBots.Add(new DeathmatchBot { X = 12, Y = form.renderCameraY });
            int lookups = form.thirdPersonAimPoseLookups, scans = form.thirdPersonAimBoundsScans;
            form.CaptureThirdPersonShot();
            RequireThirdPerson(form.thirdPersonAimPoseLookups == lookups && form.thirdPersonAimBoundsScans == scans,
                "off-reticle/behind/occluded actors must not select poses or scan pixels");
            form.content.BaseMap[9, 7] = 0; form.deathmatchBots.Clear();
            form.deathmatchBots.Add(new DeathmatchBot { X = form.renderCameraX + 2, Y = form.renderCameraY });
            form.CaptureThirdPersonShot();
            RequireThirdPerson(form.thirdPersonAimPoseLookups == lookups + 1, "reticle actor gets one pose lookup");
            form.deathmatchBots.Clear(); form.deathmatchActive = false;
            Console.WriteLine("Aim perf PASS: 202 rejected actors, zero pose lookups/scans; weak bitmap key collected.");
        }

        private static void ThirdPersonFirstPersonMappingTests(GameForm form)
        {
            form.deathmatchActive = true; form.lean = form.adsAmount = 0;
            form.playerX = form.playerY = 8; form.playerAngle = 0;
            foreach (bool third in new[] { false, true })
            foreach (double depth in new[] { 1.2, 2.0, 8.0, 16.0 })
            {
                form.thirdPerson = third; form.pitch = 0;
                double cx = form.playerX, cy = form.playerY;
                if (third) form.ResolveThirdPersonCamera(out cx, out cy);
                var bot = new DeathmatchBot { X = cx + depth, Y = cy };
                form.deathmatchBots.Add(bot);
                double bodyHeight, center;
                int recoil;
                form.ThirdPersonPlayerAimProjection(depth, depth, new ThirdPersonAimBody(), 0,
                    out bodyHeight, out center, out recoil);
                form.pitch = Math.Round(bodyHeight * 0.34 - center);
                ThirdPersonShot shot = form.CaptureThirdPersonShot();
                RequireThirdPerson(shot.MappedPitch && shot.Enabled == third, "both modes map player/bot height only");
                double hitSize = (int)Clamp(BaseRenderHeight / Distance(form.playerX, form.playerY, bot.X, bot.Y) * 0.92, 34, 240);
                RequireThirdPerson(Math.Abs(shot.Pitch - hitSize * 0.34) < hitSize * 0.16,
                    "new rendered head maps inside local/server legacy head zone in both views");
                if (!third)
                {
                    NearThirdPerson(shot.Yaw, form.playerAngle, "mapped first-person yaw unchanged");
                    NearThirdPerson(shot.OriginX, form.playerX, "mapped first-person weapon origin unchanged");
                    RequireThirdPerson(!form.CaptureThirdPersonPellet(shot, shot.Yaw).Enabled, "first-person cover unchanged");
                }
                form.pitch += 10;
                NearThirdPerson(form.ViewCenterY() - form.ThirdPersonShotScreenY(shot), shot.Pitch,
                    "mapped first-person and third-person aim frozen before recoil");
                form.deathmatchBots.Clear();
            }
            form.thirdPerson = false; form.pitch = 19;
            form.zombies.Add(new Zombie { X = 10, Y = 8, Hp = 100, Size = 0.9 });
            ThirdPersonShot legacy = form.CaptureThirdPersonShot();
            RequireThirdPerson(!legacy.MappedPitch, "first-person zombies do not opt into actor mapping");
            NearThirdPerson(legacy.Pitch, 19, "no-player-actor first-person pitch preserved");
            NearThirdPerson(form.ThirdPersonShotScreenY(legacy), ShotScreenCenterY(), "legacy first-person timing preserved");
            form.zombies.Clear(); form.deathmatchActive = false; form.thirdPerson = true; form.pitch = 0;
        }

        private static void ThirdPersonSplitAndRecoilTests(GameForm form)
        {
            form.splitScreenActive = true;
            form.splitSecondPlayer = new SplitScreenPlayerState { X = 16, Y = 16, Angle = 1.2,
                ThirdPerson = true, AdsAmount = 1, Pitch = 30, StanceDropAmount = 74, PlayerZ = 0.2 };
            form.splitPlayerScratch.X = 8; form.splitPlayerScratch.Y = 8;
            form.splitPlayerScratch.ThirdPerson = true;
            form.ApplyPlayerState(form.splitPlayerScratch);
            ThirdPersonShot p1 = form.CaptureThirdPersonShot();
            form.TryUpdateThirdPersonCamera();
            double p1x = form.renderCameraX, p1y = form.renderCameraY;
            form.splitScreenUpdatingSecondPlayer = true;
            form.ApplyPlayerState(form.splitSecondPlayer);
            ThirdPersonShot p2 = form.CaptureThirdPersonShot();
            form.TryUpdateThirdPersonCamera();
            RequireThirdPerson(Distance(p1x, p1y, form.renderCameraX, form.renderCameraY) > 5, "independent P2 origin");
            RequireThirdPerson(form.ThirdPersonShoulderFov() < Fov, "shoulder aim zoom");
            double captured = p2.Pitch;
            form.pitch += 40; form.playerAngle += 0.1;
            double shotY = form.ThirdPersonShotScreenY(p2);
            NearThirdPerson(form.ViewCenterY() - shotY, captured, "post-trigger recoil cannot move captured aim");
            form.splitScreenUpdatingSecondPlayer = false;
            form.ApplyPlayerState(form.splitPlayerScratch);
            ThirdPersonShot again = form.CaptureThirdPersonShot();
            NearThirdPerson(again.CameraX, p1.CameraX, "P1 unaffected by P2 render/aim");
            NearThirdPerson(again.CameraY, p1.CameraY, "P1 camera restore");
            NearThirdPerson(again.Yaw, p1.Yaw, "P1 aim restore");
            NearThirdPerson(form.ThirdPersonShoulderFov(), Fov, "P2 zoom does not leak");
            form.deathmatchActive = true;
            form.splitSecondPlayer.X = p1.CameraX + 2; form.splitSecondPlayer.Y = p1.CameraY;
            form.splitSecondPlayer.Hp = 100;
            ThirdPersonShot splitTarget = form.CaptureThirdPersonShot();
            NearThirdPerson(splitTarget.TargetX, form.splitSecondPlayer.X, "local split opponent plane");
            form.deathmatchActive = false;
            foreach (int width in new[] { BaseRenderWidth, SplitViewportWidth })
            foreach (double canvasHeight in new[] { BaseRenderHeight * 0.43, BaseRenderHeight * 0.54 })
            foreach (int sourceWidth in new[] { 192, 320 })
            {
                form.activeRenderWidth = width;
                double bodyWidth = canvasHeight * sourceWidth / 320.0;
                RequireThirdPerson(form.ThirdPersonBodyCenterX(bodyWidth) + bodyWidth * 0.5 <= width / 2.0 - 32,
                    "authored own-body canvas leaves reticle clear at width " + width);
            }
            form.thirdPerson = false; form.renderCameraX = 123; form.renderCameraY = 456;
            form.pitch = 17; form.playerAngle = 0.4;
            RequireThirdPerson(!form.TryUpdateThirdPersonCamera(), "first-person camera untouched");
            NearThirdPerson(form.renderCameraX, 123, "first-person X unchanged");
            ThirdPersonShot fp = form.CaptureThirdPersonShot();
            NearThirdPerson(fp.Yaw, 0.4, "first-person yaw preserved");
            NearThirdPerson(fp.Pitch, 17, "first-person pitch preserved");
            NearThirdPerson(form.ThirdPersonShotScreenY(fp), ShotScreenCenterY(), "first-person shot behavior preserved");
            RequireThirdPerson(form.ThirdPersonPelletCanReach(form.CaptureThirdPersonPellet(fp, 0.4), -99, -99),
                "first-person exact-cover gate disabled");
        }
    }

#if THIRD_PERSON_CAMERA_TEST_EXE
    public sealed class ThirdPersonCameraRegressionRunner : MarshalByRefObject
    {
        public void Run() { GameForm.RunThirdPersonCameraRegressionTests(); }

        [STAThread]
        public static int Main(string[] args)
        {
            if (args.Length != 1) throw new ArgumentException("Pass this edition's Client directory.");
            AppDomain domain = AppDomain.CreateDomain("IsolatedThirdPersonCameraTests", null,
                new AppDomainSetup { ApplicationBase = Path.GetFullPath(args[0]) });
            try
            {
                var runner = (ThirdPersonCameraRegressionRunner)domain.CreateInstanceFromAndUnwrap(
                    Assembly.GetExecutingAssembly().Location, typeof(ThirdPersonCameraRegressionRunner).FullName);
                runner.Run();
                return 0;
            }
            finally { AppDomain.Unload(domain); }
        }
    }
#endif
}
