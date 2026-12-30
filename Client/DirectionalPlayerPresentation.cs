using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using Graphics = DeadSignalNative.ShooterCanvas;

namespace DeadSignalNative
{
    internal static class DirectionalPlayerPresentation
    {
        internal static int WeaponGroup(Weapon weapon)
        {
            if (weapon == null) return 0;
            if (weapon.HasRole("thompson")) return 5;
            if (weapon.HasRole("ak") || weapon.HasRole("assault") || weapon.HasRole("lmg")) return 4;
            if (weapon.HasRole("shotgun")) return 1;
            if (weapon.HasRole("smg") || weapon.HasRole("mp40") || weapon.HasRole("sten")) return 2;
            if (weapon.HasRole("rifle") || weapon.HasRole("kar98") || weapon.HasRole("lee")) return 3;
            return 0;
        }

        internal static string ActorKey(int row, Weapon weapon, bool skinApplies, string skin)
        {
            string suffix = skinApplies && skin == "red_pistol" ? "red" :
                skinApplies && skin == "pink_pistol" ? "pink" : WeaponGroup(weapon).ToString(System.Globalization.CultureInfo.InvariantCulture);
            return "player_" + Math.Max(0, Math.Min(2, row)).ToString(System.Globalization.CultureInfo.InvariantCulture) + "_" + suffix;
        }

        internal static string PoseName(string stance, double reloadRemaining, double meleeRemaining, double throwRemaining)
        {
            if (meleeRemaining > 0) return "melee";
            if (throwRemaining > 0) return "throw";
            if (reloadRemaining > 0) return "reload";
            if (stance == "prone") return "prone";
            if (stance == "crouch") return "crouch";
            return "";
        }

        internal static string PoseKey(int row, string pose)
        {
            return "player_" + Math.Max(0, Math.Min(2, row)).ToString(System.Globalization.CultureInfo.InvariantCulture) + "_pose_" + pose;
        }

        internal static string PoseForWeapon(string stance, Weapon active, bool skinApplies, string skin,
            double reloadRemaining, double meleeRemaining, double throwRemaining)
        {
            string pose = PoseName(stance, reloadRemaining, meleeRemaining, throwRemaining);
            if (WeaponGroup(active) != 0) return pose;
            // Pistol crouch/reload retain the actual gun/card artwork, including its black grip.
            if (pose == "crouch" || (pose == "reload" && stance != "prone")) return "";
            if (pose == "reload" && stance == "prone") pose = "prone";
            if (pose == "prone") return skinApplies && skin == "red_pistol" ? "prone_red" :
                skinApplies && skin == "pink_pistol" ? "prone_pink" : "prone_pistol";
            return pose;
        }
    }

    internal sealed partial class GameForm
    {
        private const int DirectionalPlayerHip = 180;

        private struct DirectionalPlayerMotion
        {
            internal double LegScale, UpperAngle, UpperX, UpperY;
            internal bool WholePose;
            internal double PoseShear, PoseScaleY;
        }

        private bool TryDirectionalPlayerFrame(int character, Weapon active, string skin,
            double actorX, double actorY, double facing, out DirectionalActorFrame frame, out int direction, bool ownBody = false)
        {
            return TryDirectionalPlayerFrameFromCamera(renderCameraX, renderCameraY, character, active, skin,
                actorX, actorY, facing, out frame, out direction, ownBody);
        }

        private bool TryDirectionalPlayerFrameFromCamera(double viewerX, double viewerY, int character, Weapon active, string skin,
            double actorX, double actorY, double facing, out DirectionalActorFrame frame, out int direction, bool ownBody = false,
            string pose = "")
        {
            frame = null;
            direction = DirectionalActorSprites.ViewIndex(viewerX, viewerY, actorX, actorY, facing);
            if (ownBody && Math.Abs(viewerX - actorX) <= 1e-9 && Math.Abs(viewerY - actorY) <= 1e-9) direction = 4;
            if (assets == null || assets.Directions == null) return false;
            int row = content.CharacterFor(character).Row;
            string key = pose.Length > 0 ? DirectionalPlayerPresentation.PoseKey(row, pose) :
                DirectionalPlayerPresentation.ActorKey(row, active, PinkPistolSkinAppliesToWeapon(active), skin);
            // Missing authored poses/cards use matching legacy art, never another profile's ready weapon.
            if (!assets.Directions.TryFrame(key, direction, out frame)) return false;
            // Rendering primes the weak bitmap mask cache before any shot uses this view/pose.
            ThirdPersonAimFrameBody(frame.Image);
            return true;
        }

        private void WarmDirectionalPlayerAimBodies()
        {
            if (assets == null || assets.Directions == null) return;
            foreach (string key in assets.Directions.Keys)
            {
                if (!key.StartsWith("player_", StringComparison.Ordinal)) continue;
                for (int direction = 0; direction < 8; direction++)
                {
                    DirectionalActorFrame frame;
                    if (assets.Directions.TryFrame(key, direction, out frame)) ThirdPersonAimFrameBody(frame.Image);
                }
            }
        }

        private bool TryDirectionalPlayerPoseFrame(double viewerX, double viewerY, int character, Weapon active, string skin,
            double actorX, double actorY, double facing, string stanceName, double reloadRemaining,
            double meleeRemaining, double throwRemaining, out DirectionalActorFrame frame, out int direction,
            out string pose, bool ownBody = false)
        {
            pose = DirectionalPlayerPresentation.PoseForWeapon(stanceName, active,
                PinkPistolSkinAppliesToWeapon(active), skin, reloadRemaining, meleeRemaining, throwRemaining);
            return TryDirectionalPlayerFrameFromCamera(viewerX, viewerY, character, active, skin,
                actorX, actorY, facing, out frame, out direction, ownBody, pose);
        }

        private static double DirectionalReloadCommit(Weapon active)
        {
            return active != null && !double.IsNaN(active.ReloadCommit) && !double.IsInfinity(active.ReloadCommit)
                ? Clamp(active.ReloadCommit, .35, .88) : active != null && active.IsShotgun ? .70 : .64;
        }

        private static DirectionalPlayerMotion DirectionalPlayerMotionFor(int direction, string stanceName,
            bool moving, double walkPhase, double kick, double reloadRemaining, double reloadTotal, Weapon active,
            string pose = "", double meleeRemaining = 0, double throwRemaining = 0, double throwTotal = GrenadeThrowAnimationSeconds)
        {
            // Engine screen-right basis is (-sin(cameraYaw), cos(cameraYaw)): runtime d2 faces screen-right.
            double side = Math.Sin(direction * Math.PI / 4.0);
            double walk = moving && !double.IsNaN(walkPhase) && !double.IsInfinity(walkPhase) ? Math.Sin(walkPhase) : 0;
            double recoil = Clamp(kick, 0, 1);
            DirectionalPlayerMotion motion = new DirectionalPlayerMotion {
                LegScale = pose.Length == 0 && stanceName == "crouch" ? .58 : 1,
                UpperAngle = walk * .8 - recoil * side * 3,
                UpperX = walk * .7 - recoil * side * 1.4,
                UpperY = recoil * .7,
                WholePose = pose.Length > 0, PoseScaleY = 1
            };
            if (reloadRemaining > 0 && (pose.Length == 0 || pose == "reload" || pose.StartsWith("prone_", StringComparison.Ordinal)))
            {
                double progress = Clamp(1.0 - reloadRemaining / Math.Max(.01, reloadTotal), 0, 1);
                double commit = DirectionalReloadCommit(active);
                double magOut = StagePulse(progress, .04, .36);
                double magIn = StagePulse(progress, .34, commit + .08);
                double seat = StagePulse(progress, commit - .08, commit + .18);
                double rack = StagePulse(progress, commit + .03, .96);
                double settle = StagePulse(progress, .78, .99);
                bool shotgun = active != null && active.IsShotgun;
                // Use the existing reload pulses/commit timing on the selected authored view.
                motion.UpperAngle += side * 7 * (-magOut * .68 + magIn * .44 - seat * .24 + rack * (shotgun ? -.36 : .48) + settle * .12);
                motion.UpperX += side * .035 * (-magOut * 74 + magIn * 46 - seat * 26 + rack * (shotgun ? 34 : -24) + settle * 12);
                motion.UpperY += 4 * (magOut * .68 + magIn * 1.15 + seat * .42 + rack * .34);
            }
            if (!motion.WholePose) return motion;
            // Shear and vertical scale are anchored at the footline: one actor, no cut-through of a prone body.
            bool pronePose = pose == "prone" || pose.StartsWith("prone_", StringComparison.Ordinal);
            motion.PoseScaleY = stanceName == "prone" && !pronePose ? .38 :
                stanceName == "crouch" && pose != "crouch" ? .72 : 1;
            motion.PoseShear = -motion.UpperAngle * Math.PI / 180.0 * .55;
            motion.PoseScaleY *= 1 - motion.UpperY / 180.0;
            if (pronePose)
            {
                motion.PoseShear += side * (walk * .012 - recoil * .018);
                motion.PoseScaleY *= 1 - Math.Abs(walk) * .007 - recoil * .012;
            }
            else if (pose == "melee")
            {
                double phase = Clamp(1 - meleeRemaining / MeleeAnimationSeconds, 0, 1);
                double windup = StagePulse(phase, 0, .38), strike = StagePulse(phase, .22, .72);
                double recovery = StagePulse(phase, .62, 1);
                motion.PoseShear += side * (.035 * windup - .085 * strike + .018 * recovery);
                motion.PoseScaleY *= 1 + .025 * windup - .065 * strike;
            }
            else if (pose == "throw")
            {
                double duration = throwTotal > 0 && !double.IsNaN(throwTotal) && !double.IsInfinity(throwTotal) ?
                    throwTotal : GrenadeThrowAnimationSeconds;
                double phase = Clamp(1 - throwRemaining / duration, 0, 1);
                double windup = StagePulse(phase, .02, GrenadeThrowReleaseProgress);
                double release = StagePulse(phase, GrenadeThrowReleaseProgress - .08, .70);
                double recovery = StagePulse(phase, .62, .99);
                motion.PoseShear += side * (.04 * windup - .09 * release + .025 * recovery);
                motion.PoseScaleY *= 1 + .035 * windup - .045 * release;
            }
            return motion;
        }

        private bool TryDrawDirectionalPlayer(Graphics g, int character, Weapon active, string skin,
            double actorX, double actorY, double facing, double centerX, double feet, int height,
            string stanceName, bool moving, double walkPhase, double kick, double reloadRemaining, double reloadTotal,
            double meleeRemaining, double throwRemaining, bool redDot, float alpha, out int top, bool ownBody = false,
            double throwTotal = GrenadeThrowAnimationSeconds, CombatantHit impact = default(CombatantHit))
        {
            top = (int)Math.Round(feet - height * ThirdPersonFootFraction);
            DirectionalActorFrame frame;
            int direction;
            string pose;
            if (!TryDirectionalPlayerPoseFrame(renderCameraX, renderCameraY, character, active, skin, actorX, actorY, facing,
                stanceName, reloadRemaining, meleeRemaining, throwRemaining, out frame, out direction, out pose, ownBody)) return false;
            DirectionalPlayerMotion motion = DirectionalPlayerMotionFor(direction, stanceName, moving, walkPhase,
                kick, reloadRemaining, reloadTotal, active, pose, meleeRemaining, throwRemaining, throwTotal);
            double pulse=profile.ReduceMotion?0:impact.Pulse(combatTime);
            if(pulse>0) {
                double lateral=Math.Sin(impact.Angle-playerAngle)*pulse;
                if(motion.WholePose) { motion.PoseShear-=.10*lateral; motion.PoseScaleY*=1-.08*pulse; }
                else { motion.UpperAngle+=10*lateral; motion.UpperY+=7*pulse; motion.LegScale*=1-.08*pulse; }
            }
            double hip = frame.Source.Height * frame.FootFraction - DirectionalPlayerHip;
            top = (int)Math.Round(feet - height / (double)frame.Source.Height * (hip * motion.LegScale + DirectionalPlayerHip));
            if (motion.WholePose)
            {
                ThirdPersonAimBody body = DirectionalPlayerAimBodyFor(frame, motion);
                top = (int)Math.Round(feet - height * (frame.FootFraction - body.Top));
            }
            DrawDirectionalPlayerFrame(g, frame, direction, centerX, feet, height, motion,
                redDot && pose != "melee" && pose != "throw", alpha);
            return true;
        }

        private bool TryThirdPersonDirectionalAimBody(ThirdPersonShot shot, int character, Weapon active, string skin,
            double actorX, double actorY, double facing, string stanceName, bool moving, double walkPhase,
            double kick, double reloadRemaining, double reloadTotal, double meleeRemaining, double throwRemaining,
            out ThirdPersonAimBody body, double throwTotal = GrenadeThrowAnimationSeconds)
        {
            body = null;
            DirectionalActorFrame frame;
            int direction;
            string pose;
            if (!TryDirectionalPlayerPoseFrame(shot.CameraX, shot.CameraY, character, active, skin, actorX, actorY, facing,
                stanceName, reloadRemaining, meleeRemaining, throwRemaining, out frame, out direction, out pose)) return false;
            thirdPersonAimPoseLookups++;
            DirectionalPlayerMotion motion = DirectionalPlayerMotionFor(direction, stanceName, moving, walkPhase,
                kick, reloadRemaining, reloadTotal, active, pose, meleeRemaining, throwRemaining, throwTotal);
            body = DirectionalPlayerAimBodyFor(frame, motion);
            return true;
        }

        private ThirdPersonAimBody DirectionalPlayerAimBodyFor(DirectionalActorFrame frame, DirectionalPlayerMotion motion)
        {
            ThirdPersonAimBody raw = ThirdPersonAimFrameBody(frame.Image);
            double baseline = frame.Source.Height * frame.FootFraction;
            if (motion.WholePose)
                return new ThirdPersonAimBody {
                    Directional = true, FootFraction = frame.FootFraction,
                    Top = frame.FootFraction + (raw.Top - frame.FootFraction) * motion.PoseScaleY,
                    Bottom = frame.FootFraction + (raw.Bottom - frame.FootFraction) * motion.PoseScaleY,
                    Left = raw.Left, Right = raw.Right
                };
            double hip = (baseline - DirectionalPlayerHip) * motion.LegScale;
            double angle = motion.UpperAngle * Math.PI / 180.0;
            double left = raw.Left * frame.Source.Width - frame.Source.Width * .5;
            double right = raw.Right * frame.Source.Width - frame.Source.Width * .5;
            double upperTop = -hip + motion.UpperY + Math.Cos(angle) * (raw.Top * frame.Source.Height - DirectionalPlayerHip) +
                Math.Min(Math.Sin(angle) * left, Math.Sin(angle) * right);
            if (raw.UpperOpaqueRows != null)
            {
                double outlineTop = double.PositiveInfinity;
                double sine = Math.Sin(angle), cosine = Math.Cos(angle);
                // Rotating a global bounding rectangle invents opaque head/weapon corners.
                // Row endpoints give the exact linear-transform extremum without another alpha scan.
                foreach (Rectangle row in raw.UpperOpaqueRows)
                {
                    if (row.IsEmpty) continue;
                    double x = (sine >= 0 ? row.Left : row.Right) - frame.Source.Width * .5;
                    double y = (cosine >= 0 ? row.Top : row.Bottom) - DirectionalPlayerHip;
                    outlineTop = Math.Min(outlineTop, -hip + motion.UpperY + sine * x + cosine * y);
                }
                if (!double.IsPositiveInfinity(outlineTop)) upperTop = outlineTop;
            }
            int legHeight = frame.Source.Height - DirectionalPlayerHip;
            double lowerBottom = -Math.Round(hip) + (raw.Bottom * frame.Source.Height - DirectionalPlayerHip) *
                Math.Round(legHeight * motion.LegScale) / legHeight;
            return new ThirdPersonAimBody {
                Directional = true, FootFraction = frame.FootFraction,
                Top = (baseline + upperTop) / frame.Source.Height,
                Bottom = (baseline + lowerBottom) / frame.Source.Height,
                Left = raw.Left, Right = raw.Right
            };
        }

        private void DrawDirectionalPlayerFrame(Graphics g, DirectionalActorFrame frame, int direction,
            double centerX, double feet, int height, DirectionalPlayerMotion motion, bool redDot, float alpha)
        {
            if (g == null || frame == null || frame.Image == null || height <= 0 || alpha <= 0) return;
            GraphicsState state = g.Save();
            InterpolationMode oldInterpolation = g.InterpolationMode;
            PixelOffsetMode oldPixels = g.PixelOffsetMode;
            try
            {
                g.InterpolationMode = InterpolationMode.NearestNeighbor;
                g.PixelOffsetMode = PixelOffsetMode.Half;
                g.TranslateTransform((float)centerX, (float)feet);
                float scale = height / (float)frame.Source.Height;
                g.ScaleTransform(scale, scale);
                int width = frame.Source.Width, halfWidth = width / 2;
                double baseline = frame.Source.Height * frame.FootFraction;
                if (motion.WholePose)
                {
                    using (Matrix transform = g.Transform)
                    using (Matrix poseTransform = new Matrix(1, 0, (float)motion.PoseShear, (float)motion.PoseScaleY, 0, 0))
                    {
                        transform.Multiply(poseTransform, MatrixOrder.Prepend);
                        g.Transform = transform;
                    }
                    Rectangle dest = new Rectangle(-halfWidth, -(int)baseline, width, frame.Source.Height);
                    DrawProfiledImageAlpha(g, frame.Image, dest, frame.Source.X, frame.Source.Y,
                        frame.Source.Width, frame.Source.Height, alpha, "drawimage_sprites", true);
                    if (redDot) DrawDirectionalPlayerOptic(g, frame, direction, dest, alpha);
                    return;
                }
                if (motion.LegScale == 1 && motion.UpperAngle == 0 && motion.UpperX == 0 && motion.UpperY == 0)
                {
                    Rectangle dest = new Rectangle(-halfWidth, -(int)baseline, width, frame.Source.Height);
                    DrawProfiledImageAlpha(g, frame.Image, dest, frame.Source.X, frame.Source.Y,
                        frame.Source.Width, frame.Source.Height, alpha, "drawimage_sprites", true);
                    if (redDot) DrawDirectionalPlayerOptic(g, frame, direction, dest, alpha);
                    return;
                }
                // Legs stay planted. No frame clone, whole-actor crossfade, yaw mutation or lifted foot anchor.
                double hip = (baseline - DirectionalPlayerHip) * motion.LegScale;
                int legHeight = frame.Source.Height - DirectionalPlayerHip;
                Rectangle legs = new Rectangle(-halfWidth, -(int)Math.Round(hip), width,
                    Math.Max(1, (int)Math.Round(legHeight * motion.LegScale)));
                DrawProfiledImageAlpha(g, frame.Image, legs, frame.Source.X, frame.Source.Y + DirectionalPlayerHip,
                    width, legHeight, alpha, "drawimage_sprites", true);
                GraphicsState upper = g.Save();
                try
                {
                    g.TranslateTransform((float)motion.UpperX, (float)(-hip + motion.UpperY));
                    g.RotateTransform((float)motion.UpperAngle);
                    Rectangle body = new Rectangle(-halfWidth, -DirectionalPlayerHip, width, DirectionalPlayerHip);
                    DrawProfiledImageAlpha(g, frame.Image, body, frame.Source.X, frame.Source.Y,
                        width, DirectionalPlayerHip, alpha, "drawimage_sprites", true);
                    if (redDot) DrawDirectionalPlayerOptic(g, frame, direction,
                        new Rectangle(-halfWidth, -DirectionalPlayerHip, width, frame.Source.Height), alpha);
                }
                finally { g.Restore(upper); }
            }
            finally
            {
                g.Restore(state);
                g.InterpolationMode = oldInterpolation;
                g.PixelOffsetMode = oldPixels;
            }
        }

        private void DrawDirectionalPlayerOptic(Graphics g, DirectionalActorFrame frame, int direction, Rectangle dest, float alpha)
        {
            // Receiver positions are normalized to the fixed directional canvas; rear hardware is occluded by the body.
            if (direction == 4 || !EnsureOpticHardware()) return;
            double x = direction == 0 ? .50 : direction <= 3 ? .70 : .30;
            OpticMount mount = new OpticMount(x, .26, direction == 0 ? .04 : .06, direction == 0 ? 4 : 2);
            mount = SeatOpticOnWeapon(frame.Image, frame.Source, mount, .025, .045);
            DrawMountedOptic(g, dest, mount, alpha);
        }

        // FillPolygon records independent vertices; this UI-thread scratch never escapes a draw.
        private readonly PointF[] directionalPlayerShadowPoints = new PointF[12];

        private void DrawDirectionalPlayerContactShadow(Graphics g, double x, double y, double facing, string stanceName)
        {
            double width = stanceName == "prone" ? .48 : .50;
            double length = stanceName == "prone" ? 1.0 : .34;
            for (int layer = 0; layer < 3; layer++)
            {
                double scale = 1.0 - layer * .22;
                PointF[] quad;
                double depth;
                if (!BuildFloorQuad(x, y, width * scale, length * scale, facing, out quad, out depth)) continue;
                PointF[] ellipse = directionalPlayerShadowPoints;
                for (int point = 0; point < ellipse.Length; point++)
                {
                    double angle = point * Math.PI * 2 / ellipse.Length;
                    double u = (1 + Math.Cos(angle)) * .5, v = (1 + Math.Sin(angle)) * .5;
                    ellipse[point] = new PointF(
                        (float)((1-v)*((1-u)*quad[0].X+u*quad[1].X)+v*((1-u)*quad[3].X+u*quad[2].X)),
                        (float)((1-v)*((1-u)*quad[0].Y+u*quad[1].Y)+v*((1-u)*quad[3].Y+u*quad[2].Y)));
                }
                DrawFloorShadow(g, ellipse, layer == 0 ? .055f : layer == 1 ? .09f : .15f);
            }
        }
    }
}
