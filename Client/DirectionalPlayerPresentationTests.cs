using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;

namespace DeadSignalNative
{
    internal sealed partial class GameForm
    {
        private static void CheckDirectionalPlayer(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException("Directional player presentation: " + message);
        }

        private static Weapon DirectionalTestWeapon(string role)
        {
            return new Weapon("test_" + role, role, role, role, 10, 10, 10, 1, 1, 1, 0, 1, 1, 1, true, 0, 0);
        }

        internal static void RunDirectionalPlayerPresentationSelfTests()
        {
            string[] roles = { "pistol", "shotgun", "smg", "rifle", "assault", "thompson" };
            for (int group = 0; group < roles.Length; group++)
            {
                Weapon weapon = DirectionalTestWeapon(roles[group]);
                CheckDirectionalPlayer(DirectionalPlayerPresentation.WeaponGroup(weapon) == group, "weapon group " + roles[group]);
                for (int row = 0; row < 3; row++)
                    CheckDirectionalPlayer(DirectionalPlayerPresentation.ActorKey(row, weapon, false, "pink_pistol") ==
                        "player_" + row + "_" + group, "card leaked into an ineligible weapon");
            }
            foreach (string role in new[] { "sten", "mp40" })
                CheckDirectionalPlayer(DirectionalPlayerPresentation.WeaponGroup(DirectionalTestWeapon(role)) == 2, "alternate SMG identity");
            foreach (string role in new[] { "lee", "kar98" })
                CheckDirectionalPlayer(DirectionalPlayerPresentation.WeaponGroup(DirectionalTestWeapon(role)) == 3, "alternate rifle identity");
            foreach (string role in new[] { "ak", "lmg" })
                CheckDirectionalPlayer(DirectionalPlayerPresentation.WeaponGroup(DirectionalTestWeapon(role)) == 4, "alternate assault identity");
            CheckDirectionalPlayer(DirectionalPlayerPresentation.ActorKey(2, DirectionalTestWeapon("pistol"), true, "red_pistol") ==
                "player_2_red", "red profile key");
            CheckDirectionalPlayer(DirectionalPlayerPresentation.ActorKey(1, DirectionalTestWeapon("pistol"), true, "pink_pistol") ==
                "player_1_pink", "pink profile key");
            CheckDirectionalPlayer(DirectionalPlayerPresentation.PoseName("stand", 0, 0, 0) == "", "ready return");
            CheckDirectionalPlayer(DirectionalPlayerPresentation.PoseName("crouch", 0, 0, 0) == "crouch" &&
                DirectionalPlayerPresentation.PoseName("prone", 0, 0, 0) == "prone", "stance pose selection");
            CheckDirectionalPlayer(DirectionalPlayerPresentation.PoseName("prone", 1, .1, .1) == "melee" &&
                DirectionalPlayerPresentation.PoseName("prone", 1, 0, .1) == "throw" &&
                DirectionalPlayerPresentation.PoseName("prone", 1, 0, 0) == "reload", "authored action priority");
            foreach (string pose in new[] { "crouch", "prone", "reload", "melee", "throw" })
            for (int row = 0; row < 3; row++)
                CheckDirectionalPlayer(DirectionalPlayerPresentation.PoseKey(row, pose) == "player_" + row + "_pose_" + pose,
                    "source pose row key");
            Weapon testPistol = DirectionalTestWeapon("pistol"), testRifle = DirectionalTestWeapon("rifle");
            CheckDirectionalPlayer(DirectionalPlayerPresentation.PoseForWeapon("crouch", testPistol, true, "pink_pistol", 0, 0, 0) == "" &&
                DirectionalPlayerPresentation.PoseForWeapon("stand", testPistol, true, "red_pistol", 1, 0, 0) == "",
                "pistol crouch/reload selected a generic rifle");
            CheckDirectionalPlayer(DirectionalPlayerPresentation.PoseForWeapon("prone", testPistol, true, "pink_pistol", 0, 0, 0) == "prone_pink" &&
                DirectionalPlayerPresentation.PoseForWeapon("prone", testPistol, true, "red_pistol", 1, 0, 0) == "prone_red" &&
                DirectionalPlayerPresentation.PoseForWeapon("prone", testPistol, false, "red_pistol", 0, 0, 0) == "prone_pistol",
                "prone pistol/card selection or ineligible skin isolation");
            CheckDirectionalPlayer(DirectionalPlayerPresentation.PoseForWeapon("prone", testRifle, false, "", 0, 0, 0) == "prone" &&
                DirectionalPlayerPresentation.PoseForWeapon("crouch", testRifle, false, "", 1, 0, 0) == "reload",
                "shared long-weapon pose selection");
            SmpCamera rightView = new SmpCamera(0, 0, 1, -Math.PI * .5, 0, 1, 960, 540);
            CheckDirectionalPlayer(DirectionalActorSprites.ViewIndex(0, 1, 0, 0, 0) == 2 &&
                rightView.Transform(1, 0, 0).X > rightView.Transform(0, 0, 0).X,
                "engine basis requires runtime d2 screen-right, not raw anatomical prompt order");
            CheckDirectionalPlayer(DirectionalPlayerMotionFor(2, "stand", false, 0, 1, 0, 0, testPistol).UpperX < 0 &&
                DirectionalPlayerMotionFor(6, "stand", false, 0, 1, 0, 0, testPistol).UpperX > 0,
                "recoil must oppose the normalized muzzle direction");
            foreach (string pose in new[] { "reload", "melee", "throw" })
            {
                double total = pose == "reload" ? 2 : pose == "melee" ? MeleeAnimationSeconds : .8;
                DirectionalPlayerMotion early = DirectionalPlayerMotionFor(2, "stand", false, 0, 0,
                    pose == "reload" ? total * .85 : 0, total, DirectionalTestWeapon("rifle"), pose,
                    pose == "melee" ? total * .85 : 0, pose == "throw" ? total * .85 : 0, total);
                DirectionalPlayerMotion late = DirectionalPlayerMotionFor(2, "stand", false, 0, 0,
                    pose == "reload" ? total * .40 : 0, total, DirectionalTestWeapon("rifle"), pose,
                    pose == "melee" ? total * .40 : 0, pose == "throw" ? total * .40 : 0, total);
                CheckDirectionalPlayer(early.WholePose && late.WholePose &&
                    (Math.Abs(early.PoseShear - late.PoseShear) > .0001 ||
                    Math.Abs(early.PoseScaleY - late.PoseScaleY) > .0001), pose + " lost phase staging");
            }
            double facing = .37;
            for (int direction = 0; direction < 8; direction++)
            {
                double bearing = facing + direction * Math.PI / 4;
                CheckDirectionalPlayer(DirectionalActorSprites.ViewIndex(2 + Math.Cos(bearing), 3 + Math.Sin(bearing), 2, 3, facing) ==
                    direction, "geometric view index " + direction);
                SmpCamera camera = new SmpCamera(2 + Math.Cos(bearing), 0, 3 + Math.Sin(bearing),
                    bearing + Math.PI, 0, 1, 960, 540);
                double screenForward = Math.Cos(facing) * camera.Right.X + Math.Sin(facing) * camera.Right.Z;
                CheckDirectionalPlayer(Math.Abs(screenForward - Math.Sin(direction * Math.PI / 4)) < 1e-9 &&
                    Math.Abs(DirectionalPlayerMotionFor(direction, "stand", false, 0, 1, 0, 0, testPistol).UpperX +
                        screenForward * 1.4) < 1e-9, "camera basis/recoil winding at direction " + direction);
            }
            int checkedFrames = 0;
            string output = Path.Combine(Environment.CurrentDirectory, "third_person_presentation");
            Directory.CreateDirectory(output);
            foreach (string map in new[] { "bunker", "colditz" })
            using (GameForm form = new GameForm(true, new Profile { Username = "DirectionTest", ProfileId = "direction-test" }, false))
            {
                form.selectedMapIndex = map == "bunker" ? 0 : 1;
                form.LoadContentForCurrentMap();
                form.ResetRun();
                CheckDirectionalPlayer(form.assets.Directions != null, "parent has not integrated NativeAssets.Directions");
                form.WarmDirectionalPlayerAimBodies();
                int warmedScans = form.thirdPersonAimBoundsScans;
                form.WarmDirectionalPlayerAimBodies();
                CheckDirectionalPlayer(form.thirdPersonAimBoundsScans == warmedScans, "prewarming rescanned bitmap masks");
                if (map == "bunker")
                {
                    for (int actor = 0; actor < 3; actor++)
                    foreach (string suffix in new[] { "0", "1", "2", "3", "4", "5", "pink", "red",
                        "pose_crouch", "pose_prone", "pose_reload", "pose_melee", "pose_throw",
                        "pose_prone_pistol", "pose_prone_pink", "pose_prone_red" })
                    for (int direction = 0; direction < 8; direction++)
                    {
                        DirectionalActorFrame frame;
                        CheckDirectionalPlayer(form.assets.Directions.TryFrame("player_" + actor + "_" + suffix, direction, out frame),
                            "missing imported row/direction: player_" + actor + "_" + suffix + "/" + direction);
                        CheckDirectionalPlayer(frame.Image.Size == new Size(256, 320) && frame.Source == new Rectangle(0, 0, 256, 320) &&
                            frame.FootFraction == .9375, "isolated canvas/foot contract");
                        ThirdPersonAimBody warmedBody;
                        CheckDirectionalPlayer(form.thirdPersonAimBodies.TryGetValue(frame.Image, out warmedBody),
                            "first shot would scan an unprimed player mask");
                        CheckDirectionalPlayer(ThirdPersonOpaquePixels(frame.Image) > 2000, "empty or unpadded directional character");
                        Rectangle opaque = OpaqueBounds(frame.Image, 0);
                        CheckDirectionalPlayer(opaque.Bottom >= 296 && opaque.Bottom <= 302, "imported footline must be near 300");
                        checkedFrames++;
                    }
                }
                form.activeRenderWidth = 960;
                form.activeRenderHeight = 540;
                form.renderCameraX=form.playerX;form.renderCameraY=form.playerY;
                var fallen=new FallenCombatant{X=form.playerX+Math.Cos(form.playerAngle)*2.5,Y=form.playerY+Math.Sin(form.playerAngle)*2.5,
                    Facing=form.playerAngle+Math.PI,Angle=form.playerAngle+.65,Born=0,Reach=.94,Height=.96,Character=1,Weapon=form.weapons[0],Skin=""};
                int previousHeight=Int32.MaxValue;
                form.profile.ReduceMotion=false;
                foreach(double age in new[]{0.0,.30,.49}) using(var image=new Bitmap(960,540)) {
                    form.combatTime=age;
                    using(var canvas=ShooterCanvas.FromImage(image)) form.DrawFallenCombatant(canvas,new SpriteProjection{Fallen=fallen});
                    Rectangle box=OpaqueBounds(image,24);
                    CheckDirectionalPlayer(box.Width>=5 && box.Height>=3 && box.Height<previousHeight,
                        "upright, falling and grounded must be visible and progressively lower: "+map+" "+age+" "+box);
                    previousHeight=box.Height;
                    image.Save(Path.Combine(output,map+"_combatant_fall_"+((int)(age*100))+".png"),ImageFormat.Png);
                }
                Weapon pistol = form.weapons[0];
                double actorYaw = form.playerAngle;
                for (int direction = 0; direction < 8; direction++)
                {
                    double bearing = form.playerAngle + direction * Math.PI / 4;
                    form.renderCameraX = form.playerX + Math.Cos(bearing);
                    form.renderCameraY = form.playerY + Math.Sin(bearing);
                    DirectionalActorFrame frame;
                    int selected;
                    CheckDirectionalPlayer(form.TryDirectionalPlayerFrame(0, pistol, "", form.playerX, form.playerY,
                        form.playerAngle, out frame, out selected) && selected == direction, "render camera/yaw selection");
                    using (Bitmap before = frame.Image.Clone(frame.Source, PixelFormat.Format32bppArgb))
                    {
                        int standTop = 0;
                        foreach (string pose in new[] { "stand", "walk", "fire", "reload_out", "reload_in", "reload_rack", "crouch",
                            "prone", "melee_windup", "melee_strike", "melee_recover", "throw_windup", "throw_release",
                            "throw_recover", "crouch_reload", "prone_reload" })
                        using (Bitmap capture = new Bitmap(448, 360))
                        {
                            bool moving = pose == "walk";
                            string stanceName = pose.StartsWith("crouch", StringComparison.Ordinal) ? "crouch" :
                                pose.StartsWith("prone", StringComparison.Ordinal) ? "prone" : "stand";
                            double reloadRemaining = pose == "reload_out" ? 1.7 : pose == "reload_in" ? 1 :
                                pose == "reload_rack" ? .3 : pose.EndsWith("_reload", StringComparison.Ordinal) ? 1 : 0;
                            double meleeRemaining = pose == "melee_windup" ? MeleeAnimationSeconds * .85 :
                                pose == "melee_strike" ? MeleeAnimationSeconds * .5 :
                                pose == "melee_recover" ? MeleeAnimationSeconds * .15 : 0;
                            double throwTotal = .8;
                            double throwRemaining = pose == "throw_windup" ? throwTotal * .85 :
                                pose == "throw_release" ? throwTotal * (1 - GrenadeThrowReleaseProgress) :
                                pose == "throw_recover" ? throwTotal * .15 : 0;
                            DirectionalActorFrame poseFrame;
                            int poseView;
                            string selectedPose;
                            CheckDirectionalPlayer(form.TryDirectionalPlayerPoseFrame(form.renderCameraX, form.renderCameraY,
                                0, pistol, "", form.playerX, form.playerY, form.playerAngle, stanceName, reloadRemaining,
                                meleeRemaining, throwRemaining, out poseFrame, out poseView, out selectedPose) &&
                                poseView == direction, "pose frame missing its authored angle: " + pose);
                            DirectionalActorFrame expectedPose;
                            string key = selectedPose.Length == 0 ? DirectionalPlayerPresentation.ActorKey(
                                form.content.CharacterFor(0).Row, pistol, false, "") :
                                DirectionalPlayerPresentation.PoseKey(form.content.CharacterFor(0).Row, selectedPose);
                            CheckDirectionalPlayer(form.assets.Directions.TryFrame(key, direction, out expectedPose) &&
                                ReferenceEquals(expectedPose, poseFrame), "pose fell back to a ready/front-back frame: " + pose);
                            int top;
                            using (Bitmap poseBefore = poseFrame.Image.Clone(poseFrame.Source, PixelFormat.Format32bppArgb))
                            {
                                using (ShooterCanvas g = ShooterCanvas.FromImage(capture))
                                    CheckDirectionalPlayer(form.TryDrawDirectionalPlayer(g, 0, pistol, "", form.playerX, form.playerY,
                                        form.playerAngle, 224, 340, 320, stanceName, moving, Math.PI * .5, pose == "fire" ? 1 : 0,
                                        reloadRemaining, 2, meleeRemaining, throwRemaining, false, 1f, out top, false, throwTotal),
                                        "direction lost during " + pose);
                                Rectangle bounds = OpaqueBounds(capture, 0);
                                CheckDirectionalPlayer(!bounds.IsEmpty && Math.Abs(bounds.Bottom - (frame.FootFraction * 320 + 40)) <= 3,
                                    "lifted/sliding floor baseline during " + pose);
                                DirectionalPlayerMotion motion = DirectionalPlayerMotionFor(direction, stanceName, moving, Math.PI * .5,
                                    pose == "fire" ? 1 : 0, reloadRemaining, 2, pistol, selectedPose, meleeRemaining, throwRemaining, throwTotal);
                                ThirdPersonAimBody visual = form.DirectionalPlayerAimBodyFor(poseFrame, motion);
                                double mappedTop = 340 - 320 * visual.FootFraction + 320 * visual.Top;
                                double mappedBottom = 340 - 320 * visual.FootFraction + 320 * visual.Bottom;
                                bool mappedSilhouette = Math.Abs(mappedTop - bounds.Top) <= 7 &&
                                    Math.Abs(mappedBottom - bounds.Bottom) <= 3;
                                if (!mappedSilhouette) capture.Save(Path.Combine(output,
                                    map + "_d" + direction + "_" + pose + "_aim_mismatch.png"), ImageFormat.Png);
                                CheckDirectionalPlayer(mappedSilhouette,
                                    "camera mapping does not cover rendered " + pose + " d" + direction +
                                    ": expected top/bottom " + mappedTop + "/" + mappedBottom +
                                    ", pixels " + bounds.Top + "/" + bounds.Bottom);
                                if (direction == 2 && pose == "reload_out")
                                    CheckDirectionalPlayer(Math.Abs(mappedTop - bounds.Top) <= 2,
                                        "rotated reload bound still includes empty head/weapon rectangle corners");
                                ThirdPersonAimBody actionAim;
                                CheckDirectionalPlayer(form.TryThirdPersonDirectionalAimBody(
                                    new ThirdPersonShot { CameraX = form.renderCameraX, CameraY = form.renderCameraY },
                                    0, pistol, "", form.playerX, form.playerY, form.playerAngle, stanceName, moving, Math.PI * .5,
                                    pose == "fire" ? 1 : 0, reloadRemaining, 2, meleeRemaining, throwRemaining,
                                    out actionAim, throwTotal) && actionAim.Top == visual.Top && actionAim.Bottom == visual.Bottom,
                                    "action aim selected different art/phase from rendering: " + pose);
                                double mappedHeight, mappedCenter;
                                int mappedRecoil;
                                form.ThirdPersonPlayerAimProjection(2, 2, visual, 1, out mappedHeight, out mappedCenter, out mappedRecoil);
                                int projectedCanvas = form.ProjectedPlayerSpriteHeight(new SpriteProjection { Depth = 2, ForwardDepth = 2 }, "stand");
                                CheckDirectionalPlayer(mappedRecoil == 0 &&
                                    Math.Abs(mappedHeight - projectedCanvas * (visual.Bottom - visual.Top)) < 1e-6 &&
                                    Math.Abs(mappedCenter - (form.WorldSpriteFeet(new SpriteProjection { Depth = 2, ForwardDepth = 2 }) -
                                        form.ViewCenterY() - projectedCanvas * visual.FootFraction +
                                        projectedCanvas * (visual.Top + visual.Bottom) * .5)) < 1e-6,
                                    "directional foot/recoil visual-to-legacy projection");
                                if (pose == "stand") standTop = top;
                                if (pose == "crouch") CheckDirectionalPlayer(top > standTop, "crouch has no body lowering");
                                if (pose == "prone") CheckDirectionalPlayer(bounds.Height < 180 && top > standTop,
                                    "prone was normalized into an upright body");
                                if (direction == 2)
                                    capture.Save(Path.Combine(output, map + "_directional_right_" + pose + ".png"), ImageFormat.Png);
                                CheckDirectionalPlayer(ThirdPersonPixelsEqual(poseBefore, poseFrame.Image), "pose animation modified borrowed pixels");
                            }
                        }
                        CheckDirectionalPlayer(ThirdPersonPixelsEqual(before, frame.Image), "animation modified borrowed art pixels");
                    }
                    double viewerX = form.renderCameraX, viewerY = form.renderCameraY;
                    form.renderCameraX = form.playerX - Math.Cos(bearing);
                    form.renderCameraY = form.playerY - Math.Sin(bearing);
                    DirectionalActorFrame frozen;
                    int frozenView;
                    CheckDirectionalPlayer(form.TryDirectionalPlayerFrameFromCamera(viewerX, viewerY, 0, pistol, "",
                        form.playerX, form.playerY, form.playerAngle, out frozen, out frozenView) &&
                        frozenView == direction && ReferenceEquals(frozen, frame), "aim borrowed the last split viewport's camera");
                    ThirdPersonAimBody expected = form.DirectionalPlayerAimBodyFor(frame,
                        DirectionalPlayerMotionFor(direction, "stand", false, 0, 0, 0, 0, pistol));
                    ThirdPersonAimBody aimed;
                    int scans = form.thirdPersonAimBoundsScans;
                    CheckDirectionalPlayer(form.TryThirdPersonDirectionalAimBody(
                        new ThirdPersonShot { CameraX = viewerX, CameraY = viewerY }, 0, pistol, "",
                        form.playerX, form.playerY, form.playerAngle, "stand", false, 0, 0, 0, 0, 0, 0, out aimed) &&
                        aimed.Top == expected.Top && aimed.Bottom == expected.Bottom &&
                        form.thirdPersonAimBoundsScans == scans, "frozen aim frame/cache mapping");
                    form.renderCameraX = viewerX; form.renderCameraY = viewerY;
                }
                form.renderCameraX = form.playerX;
                form.renderCameraY = form.playerY;
                DirectionalActorFrame own;
                int rear;
                CheckDirectionalPlayer(form.TryDirectionalPlayerFrame(0, pistol, "", form.playerX, form.playerY,
                    form.playerAngle, out own, out rear, true) && rear == 4, "collapsed own camera exposes front view");
                CheckDirectionalPlayer(form.playerAngle == actorYaw, "rendering changed authoritative yaw");
                Weapon rifle = DirectionalTestWeapon("rifle");
                CheckDirectionalPlayer(!form.PinkPistolSkinAppliesToWeapon(rifle), "non-pistol card eligibility changed");
                CheckDirectionalPlayerPoseCoverage(form, map, output);
            }
            CheckDirectionalPlayer(checkedFrames == 384, "all 48 player keys must have eight imported views");
            Console.WriteLine("Directional player presentation PASS: " + checkedFrames +
                " isolated imported frames; eight-view ready/stance/action grounding, phase transforms, camera basis, pistol/card isolation and ready return.");
        }

        private static void CheckDirectionalPlayerPoseCoverage(GameForm form, string map, string output)
        {
            Weapon rifle = DirectionalTestWeapon("rifle"), pistol = form.weapons[0];
            for (int character = 0; character < Math.Min(3, form.content.CharacterCount); character++)
            foreach (Weapon active in new[] { rifle, pistol })
            foreach (string skin in new[] { "", "pink_pistol", "red_pistol" })
            for (int direction = 0; direction < 8; direction++)
            {
                double bearing = form.playerAngle + direction * Math.PI / 4;
                double viewerX = form.playerX + Math.Cos(bearing), viewerY = form.playerY + Math.Sin(bearing);
                form.renderCameraX = viewerX; form.renderCameraY = viewerY;
                int row = form.content.CharacterFor(character).Row;
                bool isPistol = ReferenceEquals(active, pistol), eligible = form.PinkPistolSkinAppliesToWeapon(active);
                string readyKey = DirectionalPlayerPresentation.ActorKey(row, active, eligible, skin);
                DirectionalActorFrame expectedReady;
                CheckDirectionalPlayer(form.assets.Directions.TryFrame(readyKey, direction, out expectedReady), "missing profile ready key");
                foreach (string action in new[] { "crouch", "prone", "reload", "melee", "throw" })
                {
                    string stanceName = action == "crouch" || action == "prone" ? action : "stand";
                    double reload = action == "reload" ? 1 : 0, melee = action == "melee" ? .18 : 0;
                    double throwing = action == "throw" ? .3 : 0;
                    string suffix = isPistol && action == "prone" ? eligible && skin == "pink_pistol" ? "prone_pink" :
                        eligible && skin == "red_pistol" ? "prone_red" : "prone_pistol" : action;
                    string expectedKey = isPistol && (action == "crouch" || action == "reload") ? readyKey :
                        DirectionalPlayerPresentation.PoseKey(row, suffix);
                    DirectionalActorFrame expected, selected;
                    int view;
                    string pose = "";
                    CheckDirectionalPlayer(form.assets.Directions.TryFrame(expectedKey, direction, out expected) &&
                        form.TryDirectionalPlayerPoseFrame(viewerX, viewerY, character, active, skin, form.playerX, form.playerY,
                            form.playerAngle, stanceName, reload, melee, throwing, out selected, out view, out pose) &&
                        view == direction && ReferenceEquals(expected, selected), "profile/action angle mismatch: " + expectedKey);
                    if (character == 0 && ((!isPistol && skin.Length == 0) || (isPistol && action == "prone")))
                    using (Bitmap capture = new Bitmap(448, 360))
                    using (Bitmap opticCapture = new Bitmap(448, 360))
                    {
                        int top;
                        using (ShooterCanvas g = ShooterCanvas.FromImage(capture))
                            CheckDirectionalPlayer(form.TryDrawDirectionalPlayer(g, character, active, skin, form.playerX,
                                form.playerY, form.playerAngle, 224, 340, 320, stanceName, false, 0, 0, reload, 2,
                                melee, throwing, false, 1f, out top, false, .8), "authored pose reverted to two facings");
                        Rectangle bounds = OpaqueBounds(capture, 0);
                        CheckDirectionalPlayer(!bounds.IsEmpty && Math.Abs(bounds.Bottom - 340) <= 3,
                            "authored pose lost contact baseline: " + expectedKey);
                        DirectionalPlayerMotion motion = DirectionalPlayerMotionFor(direction, stanceName, false, 0, 0,
                            reload, 2, active, pose, melee, throwing, .8);
                        ThirdPersonAimBody body = form.DirectionalPlayerAimBodyFor(expected, motion);
                        CheckDirectionalPlayer(Math.Abs(40 + 320 * body.Top - bounds.Top) <= 7 &&
                            Math.Abs(40 + 320 * body.Bottom - bounds.Bottom) <= 3, "authored action visual/aim mismatch");
                        if (action == "melee" || action == "throw")
                        {
                            using (ShooterCanvas g = ShooterCanvas.FromImage(opticCapture))
                                form.TryDrawDirectionalPlayer(g, character, active, skin, form.playerX, form.playerY,
                                    form.playerAngle, 224, 340, 320, stanceName, false, 0, 0, reload, 2,
                                    melee, throwing, true, 1f, out top, false, .8);
                            CheckDirectionalPlayer(ThirdPersonPixelsEqual(capture, opticCapture), "gun optic appeared on knife/grenade");
                        }
                        if (direction == 2) capture.Save(Path.Combine(output, map + "_directional_pose_" +
                            action + (isPistol ? "_pistol_" + skin : "_rifle") + ".png"), ImageFormat.Png);
                    }
                    DirectionalActorFrame returned;
                    int returnedView;
                    string returnedPose;
                    CheckDirectionalPlayer(form.TryDirectionalPlayerPoseFrame(viewerX, viewerY, character, active, skin,
                        form.playerX, form.playerY, form.playerAngle, "stand", 0, 0, 0, out returned, out returnedView,
                        out returnedPose) && returnedView == direction && returnedPose.Length == 0 &&
                        ReferenceEquals(returned, expectedReady), "action did not return to actual weapon/card");
                }
            }
        }
    }
}
