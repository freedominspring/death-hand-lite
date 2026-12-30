using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;

namespace DeadSignalNative
{
    internal static class RedDotSightTests
    {
        internal static void Check(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException("Red dot sight: " + message);
        }

        internal static void RunGeometry()
        {
            Check(RedDotSight.Visibility(false, true, 1, false, 0) == 0, "unequipped sight visible");
            Check(RedDotSight.Visibility(true, false, 1, false, 0) == 0, "unowned weapon visible");
            Check(RedDotSight.Visibility(true, true, 1, true, 0) == 0, "hidden action visible");
            Check(RedDotSight.Visibility(true, true, double.NaN, false, 0) == 0, "invalid ADS visible");
            Check(RedDotSight.Visibility(true, true, 0.3, false, 1) == 0, "sprint obstruction visible");
            Check(RedDotSight.Visibility(true, true, 1, false, 1) == 1, "settled ADS incorrectly suppressed by sprint recovery");
            double previous = 0;
            for (int i = -10; i <= 110; i++)
            {
                double opacity = RedDotSight.Visibility(true, true, i / 100.0, false, 0);
                Check(opacity >= previous && opacity >= 0 && opacity <= 1, "ADS blend is not bounded/monotonic");
                Check(opacity == (i < 50 ? 0 : 1), "dot must appear only with the single opaque ADS pose");
                previous = opacity;
            }
            Check(RedDotSight.Art.Length == 13, "missing weapon/skin artwork");
            var ids = new System.Collections.Generic.HashSet<string>(StringComparer.Ordinal);
            foreach (RedDotSight.Artwork art in RedDotSight.Art)
            {
                Check(ids.Add(art.Id), "duplicate artwork identity");
                Check(art.AnchorX > 0.35 && art.AnchorX < 0.65 && art.AnchorY > 0.2 && art.AnchorY < 0.5,
                    "invalid sight anchor: " + art.Id);
                Check(art.WindowHeight > 0.05 && art.WindowHeight < 0.2, "invalid aperture scale");
            }
            Check(RedDotSight.ForWeapon("unknown", false, false) == null, "unknown gun borrowed artwork");
            Check(RedDotSight.ForWeapon("bunker_pistol", true, false).Id == "bunker_pistol_pink", "pink art selection");
            Check(RedDotSight.ForWeapon("bunker_pistol", false, true).Id == "bunker_pistol_red", "red art selection");
            Check(RedDotSight.ForWeapon("ww2_webley_mk_vi", true, true).Id == "ww2_webley_mk_vi", "skin leaked to Colditz");
            foreach (double angle in new[] { -0.3, 0.0, 0.3 })
            {
                int offset = RedDotSight.HipClearance(100, 430, 600, 0.25, angle, 1.03, 310);
                Check(offset >= 0 && RedDotSight.HipClearance(100 + offset, 430, 600, 0.25, angle, 1.03, 310) == 0,
                    "rotated/scaled hip sprite can obstruct the aperture");
            }
            Console.WriteLine("Red dot artwork catalog/visibility PASS");
        }

        internal static void RunRecording()
        {
            ShooterCanvas.Capture previous = ShooterCanvas.Active;
            try
            {
                foreach (int width in new[] { 480, 960 })
                using (var target = new Bitmap(width, 540, PixelFormat.Format32bppPArgb))
                using (var capture = new ShooterCanvas.Capture())
                using (var cache = new DrawingResourceCache())
                {
                    capture.Register(target); ShooterCanvas.Active = capture;
                    using (var g = ShooterCanvas.FromImage(target))
                    {
                        g.TranslateTransform(3, 7);
                        float[] before = g.Transform.Elements;
                        RedDotSight.Draw(g, new PointF(width / 2.0f, 270), RedDotSight.ScaleFor(width, 540), 1, cache);
                        float[] after = g.Transform.Elements;
                        for (int i = 0; i < before.Length; i++) Check(before[i] == after[i], "sight leaked a canvas transform");
                    }
                    Check(capture.Owned.Count == 0, "optic allocated a raster fallback layer");
                    Check(capture.Frames[target].Commands.Count > 0, "reticle helper recorded nothing");
                    foreach (ShooterGpuCommand command in capture.Frames[target].Commands)
                    {
                        Check(command.Image == null && command.Custom == null && command.CustomTransformed == null,
                            "optic depends on an image/custom GPU-only artifact");
                        foreach (PointF point in command.Points)
                            Check(Math.Abs(point.X - (width / 2.0f + 3)) <= 5.6 * RedDotSight.ScaleFor(width, 540) &&
                                Math.Abs(point.Y - 277) <= 5.6 * RedDotSight.ScaleFor(width, 540),
                                "reticle helper drew an overlay housing");
                    }
                    ShooterCanvas.Active = null;
                    using (var g = ShooterCanvas.FromImage(target))
                    {
                        g.Clear(Color.Transparent);
                        g.SmoothingMode = SmoothingMode.None;
                        RedDotSight.Draw(g, new PointF(width / 2.0f, 270), RedDotSight.ScaleFor(width, 540), 1, cache);
                    }
                    CheckAperture(target, new PointF(width / 2.0f, 270), RedDotSight.ScaleFor(width, 540), 1);
                }
            }
            finally { ShooterCanvas.Active = previous; }
            Console.WriteLine("Red dot luminous-point recording/reference aperture PASS (no overlay housing)");
        }

        internal static void CheckAperture(Bitmap image, PointF aim, float scale, double opacity)
        {
            int cx = (int)Math.Round(aim.X), cy = (int)Math.Round(aim.Y);
            Color center = image.GetPixel(cx, cy);
            Check(center.A >= (int)(opacity * 150) && center.R > 180 && center.G < 110, "small red dot missing at actual aim");
            int redPixels = 0;
            for (int y = -((int)(20 * scale)); y <= (int)(20 * scale); y++)
            for (int x = -((int)(30 * scale)); x <= (int)(30 * scale); x++)
            {
                Color pixel = image.GetPixel(cx + x, cy + y);
                if (pixel.A > 0 && pixel.R > 180 && pixel.G < 110) redPixels++;
                if (x * x + y * y > Math.Pow(7 * scale + 1, 2))
                    Check(pixel.A <= 20, "weapon/iron sight or opaque glass blocks the aperture at " + x + "," + y);
            }
            Check(redPixels > 0 && redPixels < 180 * scale * scale, "reticle is missing or oversized");
        }
    }

    internal sealed partial class GameForm
    {
        // Parent CLI can call this directly. No entry-point/version/build changes belong to this helper.
        internal static void RunRedDotSightSelfTest(bool verifyGpu = true)
        {
            RedDotSightTests.RunGeometry();
            RedDotSightTests.RunRecording();
            string previousDirectory = Profile.TestDataDirectory;
            ShooterCanvas.Capture previousCapture = ShooterCanvas.Active;
            Profile.TestDataDirectory = Path.Combine(Path.GetTempPath(), "dead-signal-red-dot-" + Guid.NewGuid().ToString("N"));
            string output = Path.Combine(Environment.CurrentDirectory, "outputs", "diagnostics", "red_dot_sight", ClientEdition);
            int frames = 0, gpuFrames = 0, serial = 0;
            try
            {
                using (var control = verifyGpu ? new DeadSignalOpenGlProductionPresentControl() : null)
                {
                    foreach (string map in new[] { "bunker", "colditz" })
                    foreach (bool combined in new[] { false, true })
                        RunAuthorityFixture(delegate(GameForm form)
                        {
                            form.online.InLobby = false;
                            form.audio.Enabled = false;
                            form.selectedMapIndex = map == "bunker" ? 0 : 1;
                            form.activeGameMode = form.pendingGameMode = combined ? DeathmatchGameMode : HordeGameMode;
                            form.deathmatchActive = combined;
                            form.LoadContentForCurrentMap();
                            form.playerHp = 100;
                            form.running = true; form.paused = form.gameOver = form.thirdPerson = false;
                            form.reloadTimer = form.amuletHealTimer = form.meleeTimer = form.throwTimer = form.weaponSprintPose = 0;
                            form.flashes.Clear();
                            if (combined) RedDotSightTests.Check(DeathmatchArsenalAlreadyCombined(form.content), "mixed DM arsenal fixture missing");
                            TestRedDotResetsAndHiding(form);
                            TestRedDotAimSemantics(form);
                            foreach (int width in new[] { BaseRenderWidth, SplitViewportWidth })
                            {
                                form.activeRenderWidth = width; form.activeRenderHeight = BaseRenderHeight;
                                form.splitScreenActive = width == SplitViewportWidth;
                                for (int index = 0; index < form.weapons.Length; index++)
                                {
                                    form.weaponIndex = index;
                                    Weapon weapon = form.weapons[index];
                                    weapon.Owned = weapon.RedDotEquipped = true;
                                    if (!CombatProgressionRules.CanMountRedDot(weapon.Id)) {
                                        RedDotSightTests.Check(form.FindRedDotArtwork(weapon)==null,"Fixed sight accepted stale attachment: "+weapon.Id);
                                        continue;
                                    }
                                    TestRedDotArtworkSelection(form, weapon);
                                    foreach (double ads in new[] { 0.08, 0.25, 0.5, 0.7, 1.0 })
                                    foreach (bool recoil in new[] { false, true })
                                    {
                                        form.adsAmount = ads; form.playerBob = recoil ? 1.7 : 0;
                                        weapon.Recoil = recoil ? 0.7 : 0;
                                        weapon.KickX = recoil ? -18 : 0; weapon.KickY = recoil ? 28 : 0;
                                        weapon.Pump = recoil && weapon.IsShotgun ? 0.5 : 0;
                                        using (var cpu = new Bitmap(width, BaseRenderHeight, PixelFormat.Format32bppPArgb))
                                        {
                                            DrawRedDotWeaponTestFrame(form, cpu, Color.Transparent);
                                            if (RedDotSight.UseAdsPose(ads))
                                                RedDotSightTests.CheckAperture(cpu, form.RedDotSightAimPoint(), RedDotSight.ScaleFor(width, BaseRenderHeight), form.RedDotSightAlpha(weapon));
                                            if (ads == 1) CheckRedDotWeaponBody(cpu, form.RedDotSightAimPoint(), width);
                                            if (weapon.Id == "bunker_shotgun" && RedDotSight.UseAdsPose(ads))
                                                RedDotSightTests.Check(cpu.GetPixel(width / 2, cpu.Height - 1).A > 240,
                                                    "shotgun stock floats above the bottom edge");
                                            frames++;
                                            if (verifyGpu && recoil && (ads == 1 || (index == 0 && (ads == 0.25 || ads == 0.5))))
                                            {
                                                string label = map + (combined ? "_mixed_" : "_survival_") + weapon.Id + "_" + width + "_" + (ads == 1 ? "ads" : ads == .5 ? "handoff" : "transition");
                                                bool save = index == 0 || form.IsThompsonM1A1(weapon) || weapon.Id == "bunker_shotgun";
                                                TestRedDotGpuFrame(form, control, width, ++serial, save ? Path.Combine(output, label) : null);
                                                gpuFrames++;
                                            }
                                        }
                                    }
                                }
                            }
                            if (!combined) TestWeaponOpticPoses(form, Path.Combine(output, map+"_poses"));
                            TestRedDotSplitIsolation(form);
                            TestRedDotSkinArtwork(form);
                            TestRedDotMissingArtwork(form);
                        });
                }
                Console.WriteLine(ClientEdition + " red dot sight PASS: " + frames + " real weapon/reference frames, " + gpuFrames +
                    " production GPU frames; both maps, mixed DM, recoil/pump, solo/P2, hiding/resets and clear apertures. Captures: " + output);
            }
            finally { Profile.TestDataDirectory = previousDirectory; ShooterCanvas.Active = previousCapture; }
        }

        private static void TestRedDotArtworkSelection(GameForm form, Weapon weapon)
        {
            RedDotSight.Artwork art = form.FindRedDotArtwork(weapon);
            var frames = ArmoryFrames.For(weapon.Id);
            RedDotSightTests.Check(art != null && art.Id == weapon.Id, "equipped weapon uses wrong/missing art: " + weapon.Id);
            Bitmap bitmap = form.assets[art.AssetKey];
            PointF anchor = art.Anchor(bitmap);
            // Some antialiased windows (Webley) have a one-step alpha residue.
            // Check the whole center instead of requiring an exact zero on a single texel.
            for (int y = (int)anchor.Y - 2; y <= (int)anchor.Y + 2; y++)
            for (int x = (int)anchor.X - 2; x <= (int)anchor.X + 2; x++)
            {
                int alpha = bitmap.GetPixel(x, y).A;
                RedDotSightTests.Check(alpha <= 1, weapon.Id + " window alpha " + alpha + " at " + x + "," + y);
            }
            weapon.RedDotEquipped = false;
            RedDotSightTests.Check(form.FindRedDotArtwork(weapon) == null, "unequipped attachment still selects artwork");
            weapon.RedDotEquipped = true;
            ShooterCanvas.Capture previous = ShooterCanvas.Active;
            double previousAds = form.adsAmount;
            try
            {
                using (var image = new Bitmap(form.RenderWidth, BaseRenderHeight, PixelFormat.Format32bppPArgb))
                using (var capture = new ShooterCanvas.Capture())
                {
                    capture.Register(image); ShooterCanvas.Active = capture; form.adsAmount = 1;
                    DrawRedDotWeaponTestFrame(form, image, Color.Transparent);
                    bool found = false, body = frames == null;
                    foreach (ShooterGpuCommand command in capture.Frames[image].Commands)
                    {
                        if (object.ReferenceEquals(command.Image, bitmap)) found = true;
                        if (frames != null && object.ReferenceEquals(command.Image, bitmap) && !art.Cell.IsEmpty) body = true;
                    }
                    RedDotSightTests.Check(body, "missing unique body: " + weapon.Id);
                    RedDotSightTests.Check(found, "actual ADS draw bypassed mounted artwork: " + art.Id);
                }
            }
            finally { ShooterCanvas.Active = previous; form.adsAmount = previousAds; }
            foreach (int width in new[] { BaseRenderWidth, SplitViewportWidth })
            {
                double window = art.DisplayWidth(bitmap, width, BaseRenderHeight) * bitmap.Height / (double)bitmap.Width * art.WindowHeight;
                double expected = 72 * RedDotSight.ScaleFor(width, BaseRenderHeight);
                if (weapon.Id == "bunker_shotgun")
                {
                    RedDotSightTests.Check(Math.Abs(anchor.X - 624.5) < .1 && Math.Abs(anchor.Y - 456) < .1 &&
                        Math.Abs(art.WindowHeight * bitmap.Height - 178) < .1, "shotgun aperture calibration");
                    foreach (int y in new[] { 372, 456, 539 })
                        RedDotSightTests.Check(bitmap.GetPixel(624, y).A < 50, "shotgun aperture blocked");
                    expected = Math.Max(expected, BaseRenderHeight * .51 * 178 / (1254 - 456));
                }
                RedDotSightTests.Check(Math.Abs(window - expected) < 1,
                    "artwork aperture scale drifts across viewports");
            }
        }

        private static void TestRedDotSkinArtwork(GameForm form)
        {
            Weapon pistol = Array.Find(form.weapons, delegate(Weapon item) { return item.Id == "bunker_pistol"; });
            if (pistol == null) return;
            NativeEconomyState economy = form.online.Economy;
            var previousCards = economy.EquippedCards;
            int previousIndex = form.weaponIndex, previousPlayer = form.splitScreenRenderPlayerIndex;
            bool previousSplit = form.splitScreenActive;
            SplitScreenPlayerState previousSecond = form.splitSecondPlayer;
            try
            {
                form.splitScreenActive = false; form.weaponIndex = Array.IndexOf(form.weapons, pistol);
                economy.EquippedCards = new System.Collections.Generic.Dictionary<string, NativeCardInfo>();
                foreach (string skin in new[] { "pink", "red" })
                {
                    economy.EquippedCards["pistol_skin"] = new NativeCardInfo { CardId = skin + "_pistol" };
                    RedDotSight.Artwork art = form.FindRedDotArtwork(pistol);
                    RedDotSightTests.Check(art != null && art.Id == "bunker_pistol_" + skin, "profile skin artwork not selected");
                    using (var image = new Bitmap(form.RenderWidth, BaseRenderHeight, PixelFormat.Format32bppPArgb))
                    {
                        form.adsAmount = 1; DrawRedDotWeaponTestFrame(form, image, Color.Transparent);
                        RedDotSightTests.CheckAperture(image, form.RedDotSightAimPoint(),
                            RedDotSight.ScaleFor(form.RenderWidth, BaseRenderHeight), 1);
                    }
                }
                form.splitScreenActive = true; form.splitScreenRenderPlayerIndex = 2;
                form.splitSecondPlayer = new SplitScreenPlayerState();
                RedDotSightTests.Check(form.FindRedDotArtwork(pistol).Id == "bunker_pistol", "P2 inherited P1 red skin artwork");
                form.splitSecondPlayer.PinkPistolEquipped = true;
                RedDotSightTests.Check(form.FindRedDotArtwork(pistol).Id == "bunker_pistol_pink", "P2 own skin artwork missing");
            }
            finally
            {
                economy.EquippedCards = previousCards; form.weaponIndex = previousIndex;
                form.splitScreenActive = previousSplit; form.splitScreenRenderPlayerIndex = previousPlayer;
                form.splitSecondPlayer = previousSecond;
            }
        }

        private static void TestRedDotMissingArtwork(GameForm form)
        {
            NativeAssets previous = form.assets;
            try
            {
                using (NativeAssets missing = NativeAssets.CreateDeferred(new NativeContent(), "", delegate { return null; }, false))
                {
                    form.assets = missing; form.adsAmount = 1;
                    RedDotSightTests.Check(form.FindRedDotArtwork(form.weapons[form.weaponIndex]) == null &&
                        form.RedDotSightAlpha(form.weapons[form.weaponIndex]) == 0, "missing art fabricated an optic");
                }
            }
            finally { form.assets = previous; }
        }

        private static void DrawRedDotWeaponTestFrame(GameForm form, Bitmap image, Color background)
        {
            using (var g = ShooterCanvas.FromImage(image))
            {
                g.Clear(background);
                g.SmoothingMode = SmoothingMode.None;
                g.PixelOffsetMode = PixelOffsetMode.Half;
                g.InterpolationMode = InterpolationMode.NearestNeighbor;
                form.DrawWeapon(g);
            }
        }

        private static void CheckRedDotWeaponBody(Bitmap image, PointF aim, int width)
        {
            int pixels = 0;
            int top = (int)(aim.Y + 90 * RedDotSight.ScaleFor(width, image.Height));
            for (int y = top; y < image.Height; y += 2) for (int x = 0; x < image.Width; x += 2)
                if (image.GetPixel(x, y).A > 80) pixels++;
            RedDotSightTests.Check(pixels > 100, "lowered weapon became invisible/clipped away");
        }

        private static void TestRedDotGpuFrame(GameForm form, DeadSignalOpenGlProductionPresentControl control,
            int width, int serial, string path)
        {
            ShooterCanvas.Capture previous = ShooterCanvas.Active;
            using (var cpu = new Bitmap(width, BaseRenderHeight, PixelFormat.Format32bppPArgb))
            using (var recorded = new Bitmap(width, BaseRenderHeight, PixelFormat.Format32bppPArgb))
            using (var gpu = new Bitmap(width, BaseRenderHeight, PixelFormat.Format32bppPArgb))
            using (var capture = new ShooterCanvas.Capture())
            {
                try
                {
                    Color background = Color.FromArgb(22, 49, 57);
                    ShooterCanvas.Active = null; DrawRedDotWeaponTestFrame(form, cpu, background);
                    capture.Register(recorded); ShooterCanvas.Active = capture;
                    DrawRedDotWeaponTestFrame(form, recorded, background);
                    ShooterCanvas.Active = null;
                    var frame = new ShooterDirectFrame { Capture = capture, Commands = capture.Frames[recorded], Ready = true, Serial = serial };
                    control.Size = gpu.Size; IntPtr handle = control.Handle;
                    var status = control.PresentShooterFrame(frame, false, "nearest", gpu);
                    RedDotSightTests.Check(status.FrameShellOk, "production GPU failed: " + status.Error);
                    double mean, bad; CompareShooterImages(cpu, gpu, out mean, out bad);
                    RedDotSightTests.Check(mean < 3 && bad < 0.025, "GPU/reference parity: " + mean + " / " + bad);
                    if (RedDotSight.UseAdsPose(form.adsAmount))
                    {
                        PointF aim = form.RedDotSightAimPoint();
                        Color dot = gpu.GetPixel((int)aim.X, (int)aim.Y);
                        RedDotSightTests.Check(dot.R > dot.G + 100, "production GPU dot missing at aim");
                        Color window = gpu.GetPixel((int)(aim.X + 20 * RedDotSight.ScaleFor(width, BaseRenderHeight)), (int)aim.Y);
                        RedDotSightTests.Check(Math.Abs(window.R - background.R) < 3 && Math.Abs(window.G - background.G) < 3,
                            "production aperture is opaque/iron-obstructed");
                    }
                    if (path != null)
                    {
                        Directory.CreateDirectory(Path.GetDirectoryName(path));
                        cpu.Save(path + "_cpu.png", ImageFormat.Png); gpu.Save(path + "_gpu.png", ImageFormat.Png);
                    }
                }
                finally { ShooterCanvas.Active = previous; }
            }
        }

        private static void TestRedDotResetsAndHiding(GameForm form)
        {
            form.weaponIndex = 0; form.adsAmount = 1;
            Weapon weapon = form.weapons[0];
            weapon.RedDotEquipped = true; weapon.Reset();
            RedDotSightTests.Check(!weapon.RedDotEquipped, "Weapon.Reset retained an attachment");
            weapon.Owned = weapon.RedDotEquipped = true;
            form.ClearDeathmatchLoadout(form.weapons);
            foreach (Weapon item in form.weapons) RedDotSightTests.Check(!item.RedDotEquipped, "death reset retained an attachment");
            weapon.Owned = weapon.RedDotEquipped = true;
            RedDotSightTests.Check(form.RedDotSightAlpha(weapon) == 1, "settled fixture sight hidden");
            for (int action = 0; action < 7; action++)
            {
                form.reloadTimer = action == 0 ? 1 : 0;
                form.amuletHealTimer = action == 1 ? 1 : 0;
                form.meleeTimer = action == 2 ? 1 : 0;
                form.throwTimer = action == 3 ? 1 : 0;
                form.thirdPerson = action == 4;
                form.coopRenderingSpectator = action == 5;
                form.playerHp = action == 6 ? 0 : 100;
                RedDotSightTests.Check(form.RedDotSightAlpha(weapon) == 0, "action hiding failed at " + action);
            }
            form.reloadTimer = form.amuletHealTimer = form.meleeTimer = form.throwTimer = 0;
            form.thirdPerson = form.coopRenderingSpectator = false; form.playerHp = 100;
            using (var synthetic = new Bitmap(32, 40, PixelFormat.Format32bppArgb))
            {
                synthetic.SetPixel(1, 7, Color.White); synthetic.SetPixel(16, 20, Color.White);
                RedDotSightTests.Check(RedDotWeaponTop(synthetic, new Rectangle(0, 3, 32, 37)) == 4,
                    "off-center iron-sight prong ignored by clearance scan");
            }
        }

        private static void TestRedDotAimSemantics(GameForm form)
        {
            bool dm = form.deathmatchActive;
            foreach (int width in new[] { BaseRenderWidth, SplitViewportWidth })
            {
                form.activeRenderWidth = width;
                form.deathmatchActive = false;
                form.pitch = 73; form.stanceDropAmount = 18; form.viewDrop = 9;
                PointF survival = form.RedDotSightAimPoint();
                RedDotSightTests.Check(survival == new PointF(width / 2.0f, (float)ShotScreenCenterY()), "sight follows the world horizon instead of shots");
                form.deathmatchActive = true;
                form.screenShakeX = 7; form.screenShakeY = -4; form.screenShakeRoll = 0.02; form.lean = 0.6;
                PointF[] screen = { form.RedDotSightAimPoint() };
                using (var world = new Matrix())
                {
                    world.Translate(7, -4); world.Translate(width / 2.0f, BaseRenderHeight / 2.0f);
                    world.Rotate((float)(0.02 * 180 / Math.PI)); world.Translate(-width / 2.0f, -BaseRenderHeight / 2.0f);
                    world.Translate(width / 2.0f, BaseRenderHeight / 2.0f); world.Rotate((float)(0.6 * 0.045 * 180 / Math.PI));
                    world.Translate(-width / 2.0f, -BaseRenderHeight / 2.0f); world.TransformPoints(screen);
                }
                RedDotSightTests.Check(Math.Abs(screen[0].X - width / 2.0) < 0.001 && Math.Abs(screen[0].Y - BaseRenderHeight / 2.0) < 0.001,
                    "DM optic differs from actor-aim HUD center under shake/lean");
            }
            form.deathmatchActive = dm; form.pitch = form.stanceDropAmount = form.viewDrop = 0;
            form.screenShakeX = form.screenShakeY = form.screenShakeRoll = form.lean = 0;
        }

        private static void TestRedDotSplitIsolation(GameForm form)
        {
            form.weaponIndex = 0; form.adsAmount = 1; form.weapons[0].Owned = form.weapons[0].RedDotEquipped = true;
            form.SaveActivePlayerTo(form.splitPlayerScratch);
            var second = new SplitScreenPlayerState { Weapons = Weapon.CreateLoadout(form.content), WeaponIndex = 0, Hp = 100, AdsAmount = 1 };
            second.Weapons[0].Owned = true;
            try
            {
                form.ApplyPlayerState(second);
                RedDotSightTests.Check(form.RedDotSightAlpha(form.weapons[0]) == 0, "P2 inherited P1 attachment");
                second.Weapons[0].RedDotEquipped = true;
                RedDotSightTests.Check(form.RedDotSightAlpha(form.weapons[0]) == 1, "P2 own attachment hidden");
                form.reloadTimer = 1;
                RedDotSightTests.Check(form.RedDotSightAlpha(form.weapons[0]) == 0, "P2 reload sight not hidden");
            }
            finally { form.ApplyPlayerState(form.splitPlayerScratch); }
            RedDotSightTests.Check(form.RedDotSightAlpha(form.weapons[0]) == 1, "P2 reload/attachment affected P1");
        }
    }
}
