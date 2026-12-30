using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;

namespace DeadSignalNative
{
    internal sealed partial class GameForm
    {
        private static void CheckThirdPersonArt(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException("Third-person presentation: " + message);
        }

        private static int ThirdPersonOpaquePixels(Bitmap b)
        {
            int count = 0;
            for (int y = 0; y < b.Height; y++) for (int x = 0; x < b.Width; x++)
            {
                int alpha = b.GetPixel(x, y).A;
                if (alpha > 30) count++;
                if (x < 3 || x >= b.Width - 3 || y < 3 || y >= b.Height - 3)
                    CheckThirdPersonArt(alpha < 30, "Artwork touches its cell edge");
            }
            return count;
        }

        private static bool ThirdPersonPixelsEqual(Bitmap a, Bitmap b)
        {
            if (a.Size != b.Size) return false;
            for (int y = 0; y < a.Height; y++) for (int x = 0; x < a.Width; x++)
                if (a.GetPixel(x, y) != b.GetPixel(x, y)) return false;
            return true;
        }

        private static void CheckActionFragments(Bitmap image)
        {
            int width = image.Width, height = image.Height, largest = 0, second = 0;
            var solid = new bool[width * height];
            var queue = new int[solid.Length];
            for (int y = 0; y < height; y++) for (int x = 0; x < width; x++)
                solid[y * width + x] = image.GetPixel(x, y).A > 80;
            for (int start = 0; start < solid.Length; start++)
            {
                if (!solid[start]) continue;
                int read = 0, count = 1; queue[0] = start; solid[start] = false;
                while (read < count)
                {
                    int pixel = queue[read++], x = pixel % width, y = pixel / width;
                    for (int dy = -1; dy <= 1; dy++) for (int dx = -1; dx <= 1; dx++)
                    {
                        int nx = x + dx, ny = y + dy;
                        if (nx < 0 || nx >= width || ny < 0 || ny >= height) continue;
                        int next = ny * width + nx;
                        if (solid[next]) { solid[next] = false; queue[count++] = next; }
                    }
                }
                if (count > largest) { second = largest; largest = count; }
                else second = Math.Max(second, count);
            }
            CheckThirdPersonArt(second < 64, "Detached neighboring figure fragment in firearm action cell: " + second + " pixels");
        }

        internal static void RunThirdPersonPresentationSelfTest()
        {
            string previous = Profile.TestDataDirectory;
            string output = Path.Combine(Environment.CurrentDirectory, "third_person_presentation");
            Directory.CreateDirectory(output);
            Profile.TestDataDirectory = Path.Combine(output, "isolated_profiles");
            int checkedFrames = 0;
            try
            {
                RunDirectionalPlayerPresentationSelfTests();
                foreach (string map in new[] { "bunker", "colditz" })
                using (GameForm form = new GameForm(true, new Profile { Username = "ArtTest", ProfileId = "art-test" }, false))
                {
                    form.selectedMapIndex = map == "bunker" ? 0 : 1;
                    form.LoadContentForCurrentMap();
                    form.ResetRun();
                    Bitmap normal = form.assets["playerWeaponSheet"];
                    foreach (string key in new[] { "playerWeaponSheet", "playerWeaponPinkPistolSheet", "playerWeaponRedPistolSheet" })
                    {
                        Bitmap atlas = form.assets[key];
                        CheckThirdPersonArt(atlas.Width == 6912 && atlas.Height == 960 && PlayerWeaponSheetColumns(atlas, 3) == 36, "Explicit atlas dimensions");
                        for (int actor = 0; actor < 3; actor++) for (int col = 0; col < 36; col++)
                        {
                            Rectangle source = new Rectangle(col * 192, actor * 320, 192, 320);
                            Bitmap frame = form.PlayerSheetFrameBitmap(atlas, source);
                            CheckThirdPersonArt(frame.Width == 192 && frame.Height == 320, "Cell changed size during cleanup");
                            CheckThirdPersonArt(ThirdPersonOpaquePixels(frame) > 8000, "Partial/empty character");
                            Rectangle destination = PlayerSheetFrameDestination(new Rectangle(100, 100, 60, 320), frame);
                            CheckThirdPersonArt(destination.Width == 192 && destination.Height == 320, "Aspect distortion");
                            if (key != "playerWeaponSheet" && col % 18 >= 3)
                                CheckThirdPersonArt(ThirdPersonPixelsEqual(frame, form.PlayerSheetFrameBitmap(normal, source)), "Card modified non-pistol figure");
                            checkedFrames++;
                        }
                    }
                    foreach (string key in new[] { "thirdPersonActionsGuard", "thirdPersonActionsMedic", "thirdPersonActionsScavenger", "thirdPersonPistolPoses", "thirdPersonPistolPosesPink", "thirdPersonPistolPosesRed" })
                    {
                        Bitmap atlas = form.assets[key];
                        for (int y = 0; y < atlas.Height; y += 320) for (int x = 0; x < atlas.Width; x += 320)
                        {
                            Bitmap frame = form.PlayerSheetFrameBitmap(atlas, new Rectangle(x, y, 320, 320));
                            CheckThirdPersonArt(ThirdPersonOpaquePixels(frame) > 6000, "Partial/empty action pose");
                            if (key.StartsWith("thirdPersonActions", StringComparison.Ordinal) && y < 640)
                                CheckActionFragments(frame);
                            checkedFrames++;
                        }
                    }
                    form.activeRenderWidth = 960; form.activeRenderHeight = 540;
                    int near = form.ProjectedPlayerSpriteHeight(new SpriteProjection { Depth = 2, ForwardDepth = 2 }, "stand");
                    int far = form.ProjectedPlayerSpriteHeight(new SpriteProjection { Depth = 4, ForwardDepth = 4 }, "stand");
                    CheckThirdPersonArt(Math.Abs(near - far * 2) <= 1, "Distance must halve size");
                    CheckThirdPersonArt(form.ProjectedPlayerSpriteHeight(new SpriteProjection { Depth = 16, ForwardDepth = 16 }, "stand") <
                        form.ProjectedPlayerSpriteHeight(new SpriteProjection { Depth = 14, ForwardDepth = 14 }, "stand"), "Distant size plateau");
                    form.thirdPerson = true;
                    form.splitScreenActive = true;
                    form.splitSecondPlayer = new SplitScreenPlayerState { Character = 2, Weapons = form.weapons, Hp = 100 };
                    form.splitScreenRenderPlayerIndex = 2;
                    using (Bitmap second = new Bitmap(960, 540))
                    using (Bitmap expected = new Bitmap(960, 540))
                    {
                        using (ShooterCanvas g = ShooterCanvas.FromImage(second)) form.DrawThirdPersonPlayer(g);
                        form.splitScreenRenderPlayerIndex = 0; form.profile.Character = 2;
                        using (ShooterCanvas g = ShooterCanvas.FromImage(expected)) form.DrawThirdPersonPlayer(g);
                        CheckThirdPersonArt(ThirdPersonPixelsEqual(second, expected), "P2 inherited P1's character");
                        for (int y = 492; y < 540; y++) for (int x = 0; x < 960; x++)
                            CheckThirdPersonArt(second.GetPixel(x, y).A == 0, "Own feet are hidden by HUD");
                        second.Save(Path.Combine(output, map + "_p2_character.png"), ImageFormat.Png);
                    }
                    form.splitScreenActive = false;
                    form.running = true; form.paused = false; form.gameOver = false;
                    form.shooterCpuReference = true; form.shooterFullResolutionReference = true;
                    foreach (Stance pose in new[] { Stance.Stand, Stance.Crouch, Stance.Prone })
                    {
                        form.stance = pose; form.RenderFrame();
                        form.frame.Save(Path.Combine(output, map + "_" + pose + ".png"), ImageFormat.Png);
                    }
                    form.stance = Stance.Stand; form.meleeTimer = MeleeAnimationSeconds * .4; form.RenderFrame();
                    form.frame.Save(Path.Combine(output, map + "_knife.png"), ImageFormat.Png);
                    form.meleeTimer = 0; form.throwTimer = form.throwDuration = .46; form.RenderFrame();
                    form.frame.Save(Path.Combine(output, map + "_throw.png"), ImageFormat.Png);
                    if (map == "bunker")
                    {
                        Bitmap skin = form.assets["playerWeaponRedPistolSheet"];
                        Rectangle source = form.PlayerWeaponSheetSource(skin, 2, 0, 1, false);
                        CheckThirdPersonArt(form.SelectThirdPersonPose(ref skin, ref source, 2, false, "crouch", 0, 0, 0, 0, 0)
                            && ReferenceEquals(skin, form.assets["thirdPersonPistolPosesRed"]), "Red pistol lost skin during crouch");
                    }
                }
                Console.WriteLine("Third-person presentation PASS: " + checkedFrames + " complete padded frames, exact boundaries, card isolation, distance scale, P2 identity and HUD clearance on both maps. Captures: " + output);
            }
            finally { Profile.TestDataDirectory = previous; }
        }
    }
}
