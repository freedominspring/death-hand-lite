using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace DeadSignalNative
{
    /*
     * INTEGRATION CONTRACT (apply to BOTH installs; this file does not patch callers).
     *
     * 1. First line of UpdateRenderCamera:
     *        if (TryUpdateThirdPersonCamera()) return;
     *    Leave the first-person/lean path unchanged. The old third-person endpoint
     *    loop is now unreachable and can be removed by the integrating owner.
     *
     * 2. In WantsAds remove only "thirdPerson ||" from the early return.
     *    First line of CurrentFov:
     *        if (thirdPerson) return ThirdPersonShoulderFov();
     *    Keep DrawWeapon's thirdPerson -> DrawThirdPersonPlayer early return.
     *    Do not toggle thirdPerson to implement aim. Existing AdsAmount is already
     *    saved/restored by SaveActivePlayerTo/ApplyPlayerState, including P2.
     *
     * 3. FireWeapon, after the empty-ammo guard and BEFORE QueueNetworkFire/recoil:
     *        ThirdPersonShot triggerShot = CaptureThirdPersonShot();
     *        double shotYawAtTrigger = triggerShot.Yaw;
     *        double shotPitchAtTrigger = triggerShot.Pitch;
     *    Replace the two original yaw/pitch declarations, not the queue call.
     *    QueueNetworkFire(shotYawAtTrigger, shotPitchAtTrigger) MUST remain before
     *    recoil. MultiplayerMatchClient already divides pitch by RenderHeight;
     *    do not divide twice, transmit camera yaw, or substitute camera X/Y for
     *    player X/Y in UpdateNetworkMatch. The server owns the weapon origin.
     *
     * 4. In each pellet, replace only ShotScreenCenterY() in the shotY expression:
     *        double shotY = ThirdPersonShotScreenY(triggerShot)
     *            + (random.NextDouble() * 2.0 - 1.0) * totalSpread * 620.0;
     *    Immediately before HitWindowAlongRay/HitPropAlongRay/DamageProp:
     *        ThirdPersonPellet pelletTrace = CaptureThirdPersonPellet(triggerShot, shotAngle);
     *    This freezes cover BEFORE a destructible prop is damaged by this pellet.
     *    Replace the two surface lookups (keep the damage blocks):
     *        WallWindowState hitWindow = ThirdPersonHitWindow(pelletTrace, shotAngle);
     *        WorldProp hitProp = ThirdPersonHitProp(pelletTrace, shotAngle, weapon);
     *
     * 5. Append "ThirdPersonPellet pelletTrace" to TryApplyDeathmatchShot's
     *    parameter list (AFTER out double damageDealt), and append pelletTrace
     *    to its one FireWeapon call (after out deathmatchDamage).
     *    Append it to ConsiderDeathmatchTarget after Action select, and to all
     *    three calls in TryApplyDeathmatchShot:
     *        ConsiderDeathmatchTarget(..., delegate { ... }, pelletTrace);
     *    In ConsiderDeathmatchTarget, AFTER the diff/verticalGap rejection, insert:
     *        if (!ThirdPersonPelletCanReach(pelletTrace, targetX, targetY)) return;
     *    In FireWeapon's zombie loop, add this AND term to the existing hit test,
     *    just before HasShotLineOfSightToZombie(z):
     *        && ThirdPersonPelletCanReach(pelletTrace, z.X, z.Y)
     *    KEEP the existing HasShotLineOfSight checks and all damage/authority rules.
     *
     * CastRay(angle), HitPropAlongRay, local target tests and network snapshots
     * already use playerX/Y. Keep those origins; the camera is never a muzzle.
     *
     * Optional own-body draw integration: after computing the final authored-pose
     * destination width w, center it at ThirdPersonBodyCenterX(w). This keeps the
     * full pose canvas left of the reticle in narrow split views. Keep the parent's
     * bottom/HUD anchor and stable pose height; the camera does not select frames.
     *
     * No new shared shot/camera state or render-order reset hooks are required.
     * Both build.ps1 scripts discover C# files recursively under Client. Optional
     * tools/ThirdPersonCameraTests.cs can be included in a later isolated test
     * assembly and GameForm.RunThirdPersonCameraRegressionTests() invoked there.
     *
     * This deliberately uses the permitted stateless continuous safe boom.
     * Retraction/recovery has no discrete distance tiers and never interpolates
     * through cover, but sudden topology changes are not temporally damped.
     * Player/bot pitch uses ProjectedPlayerSpriteHeight and ThirdPersonSpriteTop,
     * plus the selected authored frame's opaque vertical bounds inside its padded
     * canvas. No stance-dependent canvas scaling or old min/max sprite plateaus.
     * Bounds define a proportional head zone, not anatomical head landmarks.
     * DrawZombie still has a separate legacy projection and keeps that conversion.
     * This revision changes no integration signatures or additional callsites.
     * MappedPitch also corrects first-person player/bot aiming after the shared
     * renderer height change. No actor: retain legacy first-person pitch/timing.
     * First-person yaw, weapon origin, zombie aiming and cover rules stay intact.
     * Network pitch remains in the server's supported +/-0.25 normalized range.
     */
    internal sealed partial class GameForm
    {
        private const double ThirdPersonCameraRadius = 0.12;
        private const double ThirdPersonCameraSkin = 0.002;
        private const double ThirdPersonShotRadius = 0.04;

        private sealed class ThirdPersonAimBody
        {
            internal double Top = 306.0 / 320.0 - 0.84;
            internal double Bottom = 306.0 / 320.0;
            internal double FootFraction = 306.0 / 320.0, Left, Right = 1;
            internal bool Directional;
            internal Rectangle[] UpperOpaqueRows;
        }

        // Geometry only: shared across view owners, weakly tied to immutable cached
        // frames so map changes/cache eviction do not retain image resources.
        private readonly ConditionalWeakTable<Bitmap, ThirdPersonAimBody> thirdPersonAimBodies =
            new ConditionalWeakTable<Bitmap, ThirdPersonAimBody>();
        private int thirdPersonAimPoseLookups, thirdPersonAimBoundsScans;

        private struct ThirdPersonShot
        {
            internal bool Enabled, MappedPitch;
            internal double OriginX, OriginY, CameraX, CameraY;
            internal double Yaw, Pitch, GeometricPitch;
            internal double TargetX, TargetY, TargetZ;
        }

        private struct ThirdPersonPellet
        {
            internal bool Enabled;
            internal double OriginX, OriginY, DirX, DirY, ClearDistance, SurfaceDistance;
        }

        private double ThirdPersonShoulderFov()
        {
            return Lerp(Fov, Math.PI / 4.0, Clamp(adsAmount, 0.0, 1.0));
        }

        private double ThirdPersonBodyCenterX(double canvasWidth)
        {
            double center = RenderWidth / 2.0;
            return Math.Min(center - RenderWidth * 0.12, center - canvasWidth * 0.5 - 32.0);
        }

        private bool TryUpdateThirdPersonCamera()
        {
            if (!thirdPerson) return false;
            ResolveThirdPersonCamera(out renderCameraX, out renderCameraY);
            return true;
        }

        private void ResolveThirdPersonCamera(out double x, out double y)
        {
            double aim = Clamp(adsAmount, 0.0, 1.0);
            double back = Lerp(0.92, 0.64, aim);
            double side = Lerp(0.26, 0.30, aim) - lean * 0.08;
            double dx = -Math.Cos(playerAngle) * back + Math.Sin(playerAngle) * side;
            double dy = -Math.Sin(playerAngle) * back - Math.Cos(playerAngle) * side;
            double length = Math.Sqrt(dx * dx + dy * dy);
            double fraction = ThirdPersonWorldFraction(playerX, playerY, playerX + dx, playerY + dy,
                ThirdPersonCameraRadius, false);
            if (fraction < 1.0) fraction = Math.Max(0.0, fraction - ThirdPersonCameraSkin / length);
            x = playerX + dx * fraction;
            y = playerY + dy * fraction;
        }

        // Exact slab intersection with expanded tiles/doors is a conservative square
        // camera volume. It also contains the radius-.12 circle at tile corners.
        private static double ThirdPersonBoxFraction(double x, double y, double dx, double dy,
            double minX, double minY, double maxX, double maxY)
        {
            double enter = 0.0, leave = 1.0;
            if (!ThirdPersonClipAxis(x, dx, minX, maxX, ref enter, ref leave) ||
                !ThirdPersonClipAxis(y, dy, minY, maxY, ref enter, ref leave)) return 1.0;
            return enter;
        }

        private static bool ThirdPersonClipAxis(double origin, double delta, double min, double max,
            ref double enter, ref double leave)
        {
            if (Math.Abs(delta) < 1e-12) return origin >= min && origin <= max;
            double a = (min - origin) / delta, b = (max - origin) / delta;
            if (a > b) { double swap = a; a = b; b = swap; }
            enter = Math.Max(enter, a);
            leave = Math.Min(leave, b);
            return enter <= leave;
        }

        private static double ThirdPersonCircleFraction(double x, double y, double dx, double dy,
            double centerX, double centerY, double radius)
        {
            double ox = x - centerX, oy = y - centerY;
            double c = ox * ox + oy * oy - radius * radius;
            if (c <= 0.0) return 0.0;
            double a = dx * dx + dy * dy;
            if (a < 1e-20) return 1.0;
            double b = ox * dx + oy * dy;
            if (b >= 0.0) return 1.0;
            double discriminant = b * b - a * c;
            if (discriminant < 0.0) return 1.0;
            // This form avoids cancellation for a start very near the surface.
            double t = c / (-b + Math.Sqrt(discriminant));
            return t >= 0.0 && t <= 1.0 ? t : 1.0;
        }

        private double ThirdPersonWorldFraction(double x, double y, double endX, double endY,
            double radius, bool shot)
        {
            if (content == null || BadNumber(x) || BadNumber(y) || BadNumber(endX) || BadNumber(endY))
                return 0.0;
            double dx = endX - x, dy = endY - y, first = 1.0;
            if (!content.IsInside(FastFloor(x), FastFloor(y))) return 0.0;
            // Scan only the swept AABB. The out-of-map border is solid too.
            int left = Math.Max(-1, FastFloor(Math.Min(x, endX) - radius));
            int right = Math.Min(content.MapW, FastFloor(Math.Max(x, endX) + radius));
            int top = Math.Max(-1, FastFloor(Math.Min(y, endY) - radius));
            int bottom = Math.Min(content.MapH, FastFloor(Math.Max(y, endY) + radius));
            for (int yy = top; yy <= bottom; yy++)
            for (int xx = left; xx <= right; xx++)
            {
                if (content.IsInside(xx, yy) && content.BaseMap[xx, yy] <= 0) continue;
                first = Math.Min(first, ThirdPersonBoxFraction(x, y, dx, dy,
                    xx - radius, yy - radius, xx + 1.0 + radius, yy + 1.0 + radius));
            }
            // Read live doors rather than a possibly stale render/navigation cache.
            foreach (WorldDoor door in worldDoors)
            {
                if (door == null || door.Open || door.W <= 0 || door.H <= 0) continue;
                first = Math.Min(first, ThirdPersonBoxFraction(x, y, dx, dy,
                    door.X - radius, door.Y - radius, door.X + (double)door.W + radius,
                    door.Y + (double)door.H + radius));
            }
            foreach (WorldProp prop in worldProps)
            {
                if (prop.Destroyed || !ThirdPersonRoomUnlocked(prop.Room)) continue;
                PropVisualDef visual = VisualFor(prop.Key);
                if (visual.SolidRadius <= 0.0 || (shot && visual.ShootThrough)) continue;
                first = Math.Min(first, ThirdPersonCircleFraction(x, y, dx, dy, prop.X, prop.Y,
                    radius + visual.SolidRadius * Math.Max(0.0, prop.Scale)));
            }
            return first;
        }

        private bool ThirdPersonRoomUnlocked(string room)
        {
            if (IsDeathmatch() || string.IsNullOrEmpty(room) ||
                string.Equals(room, content.StartRoomId, StringComparison.OrdinalIgnoreCase)) return true;
            foreach (WorldDoor door in worldDoors)
                if (door != null && door.Open && door.Unlocks == room) return true;
            return false;
        }

        private PointF ThirdPersonReticleSample(int width, int height)
        {
            PointF[] sample = { new PointF(width / 2.0f, height / 2.0f) };
            // Invert the exact world transform used by RenderSingleGameplayView.
            // HUD reticles are drawn after g.Restore, including in split panels.
            using (Matrix world = new Matrix())
            {
                if (running && !paused && !gameOver &&
                    (Math.Abs(screenShakeX) > 0.01 || Math.Abs(screenShakeY) > 0.01 ||
                     Math.Abs(screenShakeRoll) > 0.0001))
                {
                    world.Translate((float)screenShakeX, (float)screenShakeY);
                    if (Math.Abs(screenShakeRoll) > 0.0001)
                    {
                        world.Translate(width / 2.0f, height / 2.0f);
                        world.Rotate((float)(screenShakeRoll * 180.0 / Math.PI));
                        world.Translate(-width / 2.0f, -height / 2.0f);
                    }
                }
                if (Math.Abs(lean) > 0.01)
                {
                    world.Translate(width / 2.0f, height / 2.0f);
                    world.Rotate((float)(lean * 0.045 * 180.0 / Math.PI));
                    world.Translate(-width / 2.0f, -height / 2.0f);
                }
                world.Invert();
                world.TransformPoints(sample);
            }
            return sample[0];
        }

        private ThirdPersonShot CaptureThirdPersonShot()
        {
            ThirdPersonShot shot = new ThirdPersonShot { Enabled = thirdPerson, MappedPitch = thirdPerson,
                OriginX = playerX, OriginY = playerY, Yaw = playerAngle, Pitch = pitch };
            if (!shot.Enabled && !deathmatchActive) return shot;
            if (shot.Enabled) ResolveThirdPersonCamera(out shot.CameraX, out shot.CameraY);
            else
            {
                // Match the unchanged first-person render lean without assigning a
                // shared renderCamera or changing the actual weapon origin/yaw.
                shot.CameraX = playerX; shot.CameraY = playerY;
                double leanSide = lean * 0.16;
                double lx = playerX - Math.Sin(playerAngle) * leanSide;
                double ly = playerY + Math.Cos(playerAngle) * leanSide;
                if (Math.Abs(leanSide) > 0.01 && !IsBlocked(lx, ly, 0.12, false))
                { shot.CameraX = lx; shot.CameraY = ly; }
            }
            int width = splitScreenActive ? SplitViewportWidth : RenderWidth;
            int height = splitScreenActive ? BaseRenderHeight : RenderHeight;
            PointF sample = ThirdPersonReticleSample(width, height);
            double cosine = Math.Cos(playerAngle), sine = Math.Sin(playerAngle);
            double side = (sample.X - width / 2.0) / (width / 2.0) * Math.Tan(CurrentFov() / 2.0);
            double forwardScale = 1.0 / Math.Sqrt(1.0 + side * side);
            double rayX = (cosine - sine * side) * forwardScale;
            double rayY = (sine + cosine * side) * forwardScale;
            double horizon = (int)(height / 2.0 + pitch + stanceDropAmount + viewDrop - playerZ * 72.0);
            double viewOffset = (horizon - sample.Y) / height;
            double distance = MaxDepth * ThirdPersonWorldFraction(shot.CameraX, shot.CameraY,
                shot.CameraX + rayX * MaxDepth, shot.CameraY + rayY * MaxDepth, 0.0, true);
            double actorPitch = double.NaN;
            // A wall-only ray converges behind nearby actors. Intersect the visible
            // billboard plane first, retaining the ray's X/Y (never snap to a center).
            if (shot.Enabled) foreach (Zombie z in zombies)
            {
                if (z.Hp <= 0.0) continue;
                double depth = (z.X - shot.CameraX) * cosine + (z.Y - shot.CameraY) * sine;
                if (depth <= .05) continue;
                double visualSize = Clamp(height / Math.Max(0.1, depth) * z.Size, 1.0, height * 9.0);
                double hitDepth = (z.X - playerX) * cosine + (z.Y - playerY) * sine;
                double hitSize = ProjectedZombieSize(z, hitDepth);
                double groundOffset = height * .52 / depth - visualSize * .42;
                double previousDistance = distance;
                double crawlerHead;
                bool insideCrawler;
                if (TryDirectionalCrawlerShot(z, shot.CameraX, shot.CameraY, sample.Y,
                    horizon + height * .52 / depth, visualSize, out crawlerHead, out insideCrawler) && !insideCrawler) continue;
                ThirdPersonConsiderAim(shot, z.X, z.Y, 0.36, visualSize, hitSize,
                    -0.42, 0.58, rayX, rayY, forwardScale, viewOffset + groundOffset / height, height, ref distance, ref actorPitch);
                if (distance < previousDistance) actorPitch -= ZombieGroundOffset(hitSize, hitDepth);
            }
            if (deathmatchActive)
            {
                foreach (DeathmatchBot bot in deathmatchBots)
                {
                    if (bot.Hp <= 0.0 || bot.RespawnTimer > 0.0) continue;
                    if (!ThirdPersonPlayerAimBroadphase(shot, bot.X, bot.Y, rayX, rayY,
                        forwardScale, viewOffset, height, distance)) continue;
                    Bitmap sheet = assets != null && assets.Has("playerWeaponSheet") ? assets["playerWeaponSheet"] : null;
                    int frame = bot.ReloadTimer > 0 ? 1 : (int)((combatTime * 6.0 + bot.StrafePhase) % 3.0);
                    Weapon active = WeaponForIndex(bot.WeaponIndex);
                    DeathmatchHumanBrain human = bot.DeathmatchBrain == null ? null : bot.DeathmatchBrain.Human;
                    ThirdPersonAimBody body;
                    if (!TryThirdPersonDirectionalAimBody(shot, bot.Character, active, "", bot.X, bot.Y, bot.Angle,
                        "stand", human != null && human.Motion > .12,
                        human == null ? combatTime * 6.0 + bot.StrafePhase : human.Locomotion * Math.PI * 2.0 / 3.0,
                        bot.DeathmatchBrain == null ? 0 : bot.DeathmatchBrain.FireRemaining / .18,
                        bot.ReloadTimer, active == null ? 0 : active.ReloadTime, 0, 0, out body))
                        body = ThirdPersonAimPose(sheet, bot.Character, bot.WeaponIndex, frame,
                            ThirdPersonAimFacing(shot, bot.X, bot.Y, bot.Angle), "stand", bot.ReloadTimer,
                            active == null ? 0 : active.ReloadTime, 0, 0, 0);
                    ThirdPersonConsiderPlayerAim(shot, bot.X, bot.Y, body, 0, rayX, rayY,
                        forwardScale, viewOffset, height, ref distance, ref actorPitch);
                }
                SplitScreenPlayerState other = splitScreenUpdatingSecondPlayer ? splitPlayerScratch : splitSecondPlayer;
                if (splitScreenActive && other != null && other.Hp > 0.0 &&
                    ThirdPersonPlayerAimBroadphase(shot, other.X, other.Y, rayX, rayY,
                        forwardScale, viewOffset, height, distance))
                {
                    bool moving = other.VelX * other.VelX + other.VelY * other.VelY > 0.0144 ||
                        other.SlideTimer > 0.0 || other.VaultTimer > 0.0;
                    int frame = moving ? Math.Abs((int)(other.Bob * 0.36)) % 3 : 1;
                    Weapon active = other.Weapons != null && other.WeaponIndex >= 0 && other.WeaponIndex < other.Weapons.Length
                        ? other.Weapons[other.WeaponIndex] : null;
                    string skin = SplitScreenPlayerHasRedPistolSkin(other, active) ? "red_pistol" :
                        SplitScreenPlayerHasPinkPistolSkin(other, active) ? "pink_pistol" : "";
                    string stanceName = other.Stance.ToString().ToLowerInvariant();
                    ThirdPersonAimBody body;
                    if (!TryThirdPersonDirectionalAimBody(shot, other.Character, active, skin, other.X, other.Y, other.Angle,
                        stanceName, moving, other.Bob, other.WeaponKick, other.ReloadTimer, other.ReloadDuration,
                        other.MeleeTimer, other.ThrowTimer, out body, other.ThrowDuration))
                        body = ThirdPersonAimPose(assets != null ? SplitScreenPlayerSheet(other) : null,
                            other.Character, other.WeaponIndex, frame, ThirdPersonAimFacing(shot, other.X, other.Y, other.Angle),
                            stanceName, other.ReloadTimer, other.ReloadDuration,
                            other.MeleeTimer, other.ThrowTimer, other.ThrowDuration);
                    ThirdPersonConsiderPlayerAim(shot, other.X, other.Y, body, other.WeaponKick, rayX, rayY,
                        forwardScale, viewOffset, height, ref distance, ref actorPitch);
                }
                lock (onlineLock)
                {
                    foreach (RemotePlayer remote in online.RemotePlayers.Values)
                    {
                        if (remote == null || remote.Hp <= 0.0 ||
                            DateTime.UtcNow.Subtract(remote.LastSeen).TotalSeconds > 6.0) continue;
                        if (!ThirdPersonPlayerAimBroadphase(shot, remote.X, remote.Y, rayX, rayY,
                            forwardScale, viewOffset, height, distance)) continue;
                        RemoteThirdPersonDrawState draw = GetRemoteThirdPersonDrawState(remote);
                        ThirdPersonAimBody body;
                        if (!TryThirdPersonDirectionalAimBody(shot, remote.Character, RemoteThirdPersonWeapon(remote), draw.PistolSkin,
                            remote.X, remote.Y, remote.Angle, draw.Stance, draw.Moving, draw.LocomotionSeconds * 7.0,
                            draw.FireRemaining / .18, draw.ReloadRemaining, draw.ReloadTotal,
                            draw.MeleeRemaining, draw.ThrowRemaining, out body, draw.ThrowTotal))
                            body = ThirdPersonAimPose(assets != null ? RemotePlayerSheet(remote, draw) : null,
                                remote.Character, remote.WeaponIndex, draw.LocomotionFrame,
                                ThirdPersonAimFacing(shot, remote.X, remote.Y, remote.Angle), draw.Stance,
                                draw.ReloadRemaining, draw.ReloadTotal, draw.MeleeRemaining, draw.ThrowRemaining, draw.ThrowTotal);
                        ThirdPersonConsiderPlayerAim(shot, remote.X, remote.Y, body, draw.FireRemaining / 0.18, rayX, rayY,
                            forwardScale, viewOffset, height, ref distance, ref actorPitch);
                    }
                }
            }
            if (!shot.Enabled)
            {
                if (!double.IsNaN(actorPitch))
                {
                    shot.MappedPitch = true;
                    shot.Pitch = Clamp(actorPitch, -RenderHeight * 0.25, RenderHeight * 0.25);
                }
                return shot;
            }
            shot.TargetX = shot.CameraX + rayX * distance;
            shot.TargetY = shot.CameraY + rayY * distance;
            shot.TargetZ = 0.52 + viewOffset * forwardScale * distance;
            double dx = shot.TargetX - shot.OriginX, dy = shot.TargetY - shot.OriginY;
            double range = Math.Sqrt(dx * dx + dy * dy);
            // If cover is behind the weapon plane, do not fire backwards toward it.
            if (dx * cosine + dy * sine <= 0.01 || range < 0.01)
            {
                shot.Yaw = playerAngle;
                shot.Pitch = Clamp(viewOffset, -0.25, 0.25) * RenderHeight;
                shot.GeometricPitch = shot.Pitch;
                return shot;
            }
            shot.Yaw = Math.Atan2(dy, dx);
            shot.GeometricPitch = (shot.TargetZ - 0.52) / range * RenderHeight;
            shot.Pitch = Clamp(double.IsNaN(actorPitch) ? shot.GeometricPitch : actorPitch,
                -RenderHeight * 0.25, RenderHeight * 0.25);
            return shot;
        }

        private static bool ThirdPersonAimFacing(ThirdPersonShot shot, double x, double y, double angle)
        {
            return Math.Abs(WrapAngle(Math.Atan2(shot.CameraY - y, shot.CameraX - x) - angle)) < Math.PI * 0.5;
        }

        private bool ThirdPersonPlayerAimBroadphase(ThirdPersonShot shot, double x, double y,
            double rayX, double rayY, double forwardScale, double viewOffset, int height, double nearest)
        {
            double cosine = Math.Cos(playerAngle), sine = Math.Sin(playerAngle);
            double forward = (x - shot.CameraX) * cosine + (y - shot.CameraY) * sine;
            double distance = forward / forwardScale;
            // nearest already includes camera-ray world cover and nearer actors.
            if (forward <= 0.05 || distance >= nearest) return false;
            double lateral = -(x - shot.CameraX - rayX * distance) * sine +
                (y - shot.CameraY - rayY * distance) * cosine;
            int width = splitScreenActive ? SplitViewportWidth : RenderWidth;
            double recoilMargin = 8.0 / width * Math.Tan(CurrentFov() / 2.0) * forward;
            if (Math.Abs(lateral) > 0.34 + recoilMargin) return false;
            SpriteProjection projection = new SpriteProjection { ForwardDepth = forward, Depth = distance };
            int canvas = ProjectedPlayerSpriteHeight(projection, "stand");
            double top = ThirdPersonSpriteTop(projection, canvas) - ViewCenterY();
            double sampleY = -viewOffset * height;
            return sampleY >= top && sampleY <= top + canvas + 2.0;
        }

        private ThirdPersonAimBody ThirdPersonAimPose(Bitmap sheet, int character, int weapon, int frame,
            bool front, string pose, double reload, double reloadTotal, double melee, double throwing, double throwTotal)
        {
            thirdPersonAimPoseLookups++;
            if (sheet == null || assets == null) return new ThirdPersonAimBody();
            Rectangle source = PlayerWeaponSheetSource(sheet, character, weapon, frame, front);
            SelectThirdPersonPose(ref sheet, ref source, character, front, pose, reload, reloadTotal, melee, throwing, throwTotal);
            return ThirdPersonAimFrameBody(PlayerSheetFrameBitmap(sheet, source));
        }

        private ThirdPersonAimBody ThirdPersonAimFrameBody(Bitmap frame)
        {
            if (frame == null) return new ThirdPersonAimBody();
            ThirdPersonAimBody body;
            if (thirdPersonAimBodies.TryGetValue(frame, out body)) return body;
            thirdPersonAimBoundsScans++;
            body = new ThirdPersonAimBody();
            Rectangle bounds = frame.Width == 256 && frame.Height == 320 ?
                ThirdPersonDirectionalFrameBounds(frame, out body.UpperOpaqueRows) : OpaqueBounds(frame, 0);
            if (bounds.Height > 0)
            {
                body.Top = bounds.Top / (double)frame.Height;
                body.Bottom = bounds.Bottom / (double)frame.Height;
                body.Left = bounds.Left / (double)frame.Width;
                body.Right = bounds.Right / (double)frame.Width;
            }
            thirdPersonAimBodies.Add(frame, body);
            return body;
        }

        private static Rectangle ThirdPersonDirectionalFrameBounds(Bitmap frame, out Rectangle[] upperRows)
        {
            upperRows = new Rectangle[DirectionalPlayerHip];
            int left = frame.Width, top = frame.Height, right = -1, bottom = -1;
            int[] pixels = new int[frame.Width];
            BitmapData data = frame.LockBits(new Rectangle(0, 0, frame.Width, frame.Height),
                ImageLockMode.ReadOnly, PixelFormat.Format32bppPArgb);
            try
            {
                for (int y = 0; y < frame.Height; y++)
                {
                    Marshal.Copy(IntPtr.Add(data.Scan0, PixelIndex(0, y, data.Stride, frame.Height) * 4),
                        pixels, 0, pixels.Length);
                    int rowLeft = frame.Width, rowRight = -1;
                    for (int x = 0; x < pixels.Length; x++)
                    {
                        if (!PlayerFrameOpaque(pixels[x])) continue;
                        rowLeft = Math.Min(rowLeft, x);
                        rowRight = x;
                    }
                    if (rowRight < 0) continue;
                    left = Math.Min(left, rowLeft); right = Math.Max(right, rowRight);
                    top = Math.Min(top, y); bottom = y;
                    if (y < upperRows.Length) upperRows[y] = new Rectangle(rowLeft, y, rowRight - rowLeft + 1, 1);
                }
            }
            finally { frame.UnlockBits(data); }
            return right < left ? Rectangle.Empty : Rectangle.FromLTRB(left, top, right + 1, bottom + 1);
        }

        private void ThirdPersonPlayerAimProjection(double forward, double range, ThirdPersonAimBody body,
            double kick, out double bodyHeight, out double centerOffset, out int recoilPixels)
        {
            SpriteProjection projection = new SpriteProjection { ForwardDepth = forward, Depth = range };
            int canvas = ProjectedPlayerSpriteHeight(projection, "stand");
            if (body.Directional)
            {
                // New art changes only the visual-to-legacy-zone remap, not HP, hit size or collision radius.
                recoilPixels = 0; // Upper-body recoil is already included; directional feet never translate.
                bodyHeight = Math.Max(1.0, canvas * (body.Bottom - body.Top));
                centerOffset = WorldSpriteFeet(projection) - ViewCenterY() - canvas * body.FootFraction +
                    canvas * (body.Top + body.Bottom) * .5;
                return;
            }
            recoilPixels = (int)Math.Round(Clamp(kick, 0, 1) * Math.Min(4, canvas * 0.012));
            bodyHeight = Math.Max(1.0, canvas * (body.Bottom - body.Top));
            centerOffset = ThirdPersonSpriteTop(projection, canvas) - ViewCenterY() +
                recoilPixels / 2 + canvas * (body.Top + body.Bottom) * 0.5;
        }

        private void ThirdPersonConsiderPlayerAim(ThirdPersonShot shot, double x, double y, ThirdPersonAimBody body, double kick,
            double rayX, double rayY, double forwardScale, double viewOffset, int height,
            ref double nearest, ref double actorPitch)
        {
            double forward = (x - shot.CameraX) * Math.Cos(playerAngle) + (y - shot.CameraY) * Math.Sin(playerAngle);
            if (forward <= 0.05) return;
            double bodyHeight, centerOffset;
            int recoilPixels;
            ThirdPersonPlayerAimProjection(forward, Distance(shot.CameraX, shot.CameraY, x, y), body, kick,
                out bodyHeight, out centerOffset, out recoilPixels);
            double range = Distance(shot.OriginX, shot.OriginY, x, y);
            double hitSize = NetworkDeathmatchActive
                ? Clamp(0.92 / Math.Max(0.1, range), 34.0 / 540.0, 240.0 / 540.0) * RenderHeight
                : (int)Clamp(RenderHeight / Math.Max(0.1, range) * 0.92, 34.0, 240.0);
            int width = splitScreenActive ? SplitViewportWidth : RenderWidth;
            double recoilSide = -recoilPixels * 2.0 / width * Math.Tan(CurrentFov() / 2.0) * forward;
            ThirdPersonConsiderAim(shot, x - Math.Sin(playerAngle) * recoilSide, y + Math.Cos(playerAngle) * recoilSide,
                0.34, bodyHeight, hitSize, -0.5, 0.5, rayX, rayY, forwardScale,
                viewOffset + centerOffset / height, height, ref nearest, ref actorPitch);
        }

        private void ThirdPersonConsiderAim(ThirdPersonShot shot, double x, double y, double radius,
            double visualSize, double hitSize, double low, double high, double rayX, double rayY,
            double forwardScale, double viewOffset, int height, ref double nearest, ref double actorPitch)
        {
            double cosine = Math.Cos(playerAngle), sine = Math.Sin(playerAngle);
            double depth = ((x - shot.CameraX) * cosine + (y - shot.CameraY) * sine) / forwardScale;
            if (depth <= 0.05 || depth >= nearest) return;
            double targetX = shot.CameraX + rayX * depth, targetY = shot.CameraY + rayY * depth;
            double lateral = -(x - targetX) * sine + (y - targetY) * cosine;
            double vertical = viewOffset * height / Math.Max(1.0, visualSize);
            if (Math.Abs(lateral) > radius || vertical < low || vertical > high) return;
            nearest = depth;
            actorPitch = vertical * hitSize;
        }

        private double ThirdPersonShotScreenY(ThirdPersonShot shot)
        {
            // Legacy hit tests subtract ViewCenterY AFTER recoil. Cancel that live
            // horizon for third person or a mapped first-person actor only.
            return shot.MappedPitch ? ViewCenterY() - shot.Pitch : ShotScreenCenterY();
        }

        private ThirdPersonPellet CaptureThirdPersonPellet(ThirdPersonShot shot, double yaw)
        {
            ThirdPersonPellet pellet = new ThirdPersonPellet { Enabled = shot.Enabled,
                OriginX = shot.OriginX, OriginY = shot.OriginY, DirX = Math.Cos(yaw), DirY = Math.Sin(yaw),
                ClearDistance = MaxDepth, SurfaceDistance = MaxDepth };
            if (shot.Enabled)
            {
                pellet.ClearDistance = MaxDepth * ThirdPersonWorldFraction(shot.OriginX, shot.OriginY,
                    shot.OriginX + pellet.DirX * MaxDepth, shot.OriginY + pellet.DirY * MaxDepth,
                    ThirdPersonShotRadius, true);
                pellet.SurfaceDistance = MaxDepth * ThirdPersonWorldFraction(shot.OriginX, shot.OriginY,
                    shot.OriginX + pellet.DirX * MaxDepth, shot.OriginY + pellet.DirY * MaxDepth, 0.0, true);
            }
            return pellet;
        }

        private WallWindowState ThirdPersonHitWindow(ThirdPersonPellet pellet, double yaw)
        {
            if (!pellet.Enabled) return HitWindowAlongRay(yaw);
            RayHit wall = CastRay(yaw, pellet.OriginX, pellet.OriginY);
            return wall.Distance <= pellet.SurfaceDistance + 1e-7 ? WindowForHit(wall) : null;
        }

        private WorldProp ThirdPersonHitProp(ThirdPersonPellet pellet, double yaw, Weapon weapon)
        {
            if (!pellet.Enabled) return HitPropAlongRay(yaw, weapon);
            WorldProp best = null;
            double nearest = Math.Min(MaxDepth, pellet.SurfaceDistance + 1e-7);
            foreach (WorldProp prop in worldProps)
            {
                if (prop.Destroyed || !ThirdPersonRoomUnlocked(prop.Room)) continue;
                PropVisualDef visual = VisualFor(prop.Key);
                if (visual.MaxHp <= 0 && prop.MaxHp <= 0) continue;
                double radius = Math.Max(0.14, Math.Max(visual.HitRadius, visual.SolidRadius)) * prop.Scale;
                double distance = MaxDepth * ThirdPersonCircleFraction(pellet.OriginX, pellet.OriginY,
                    pellet.DirX * MaxDepth, pellet.DirY * MaxDepth, prop.X, prop.Y, radius);
                if (distance >= nearest) continue;
                // The hit volume may exceed the solid volume. Do not let it reach
                // around a wall simply because the enlarged circle is visible.
                if (ThirdPersonWorldFraction(pellet.OriginX, pellet.OriginY,
                    pellet.OriginX + pellet.DirX * distance, pellet.OriginY + pellet.DirY * distance,
                    0.0, true) < 1.0 - 1e-7) continue;
                nearest = distance;
                best = prop;
            }
            return best;
        }

        private bool ThirdPersonPelletCanReach(ThirdPersonPellet pellet, double x, double y)
        {
            if (!pellet.Enabled) return true;
            double along = (x - pellet.OriginX) * pellet.DirX + (y - pellet.OriginY) * pellet.DirY;
            if (along <= 0.01 || along > pellet.ClearDistance + 1e-7) return false;
            // Also protect tolerance-based target selection at wall/prop edges.
            // No near-target exemption: a camera-visible actor behind weapon cover
            // must remain blocked, even within the legacy body-hit tolerance.
            return ThirdPersonWorldFraction(pellet.OriginX, pellet.OriginY, x, y,
                ThirdPersonShotRadius, true) >= 1.0;
        }
    }
}
