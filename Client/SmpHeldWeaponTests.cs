using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;

namespace DeadSignalNative
{
    internal sealed partial class GameForm
    {
        private void RunSmpHeldWeaponChecks(string output, string edition)
        {
            Bitmap advanced = assets["smpAdvancedHeldSheet"];
            for (int frame = 4; frame < 8; frame++) {
                Rectangle cell = assets.FrameSource("smpAdvancedHeldSheet", frame, 4, 4);
                for (int y = cell.Top; y < cell.Top + 12; y++) for (int x = cell.Left; x < cell.Right; x++)
                    if (advanced.GetPixel(x, y).A > 64)
                        throw new InvalidOperationException("SMP advanced held frame leaked the preceding row's forearm.");
                Rectangle body = assets.WorldFrameBounds(advanced, cell);
                if (body.IsEmpty || body.Bottom < cell.Bottom - 4)
                    throw new InvalidOperationException("SMP advanced held frame lost its lower hand/receiver edge.");
            }
            NativeContent fixture = new NativeContent();
            fixture.Assets["held-test"] = "unused-test-path";
            using (NativeAssets testAssets = NativeAssets.CreateDeferred(fixture, "", delegate(string key, string path) {
                Bitmap sheet = new Bitmap(16, 10, PixelFormat.Format32bppPArgb);
                using (Graphics paint = Graphics.FromImage(sheet)) {
                    paint.Clear(Color.Red);
                    paint.FillRectangle(Brushes.Blue, 8, 0, 8, 10);
                }
                return sheet;
            }, false))
            using (Bitmap result = new Bitmap(173, 211))
            using (Graphics paint = Graphics.FromImage(result))
            {
                paint.InterpolationMode = InterpolationMode.HighQualityBilinear;
                testAssets.DrawSmpHeldImage(paint, "held-test", new Rectangle(0, 0, 8, 10), new RectangleF(0, 0, 173, 211));
                for (int y = 2; y < result.Height - 2; y++) for (int x = 2; x < result.Width - 2; x++) {
                    Color pixel = result.GetPixel(x, y);
                    if (pixel.A < 64 || pixel.R < 240 || pixel.B > 0)
                        throw new InvalidOperationException("SMP held frame sampled an adjacent atlas cell at " + x + "," + y + ": " + pixel);
                }
                paint.Clear(Color.Transparent);
                testAssets.DrawSmpHeldImage(paint, "held-test", new Rectangle(0, 0, 8, 10),
                    new RectangleF(-73, -51, 310, 411), new Size(121, 157));
                for(int y=2;y<result.Height-2;y++) for(int x=2;x<result.Width-2;x++) {
                    Color pixel=result.GetPixel(x,y);
                    if(x<121 && y<157 ? pixel.A<64 || pixel.R<240 || pixel.B>0 : pixel.A!=0)
                        throw new InvalidOperationException("SMP clipped viewmodel leaked, shifted or painted outside its viewport.");
                }
            }

            int oldWidth = activeRenderWidth, oldHeight = activeRenderHeight;
            string oldWeapon = smpEquippedWeapon;
            double oldAction = explorationSmpHeldActionTimer, oldAds = smpAds, oldMuzzle = smpMuzzle;
            try {
                explorationSmpHeldActionTimer = 0;
                int pictures = 0;
                using (Bitmap gallery = new Bitmap(1920, 1080))
                using (Graphics galleryPaint = Graphics.FromImage(gallery))
                using (Font label = new Font("Consolas", 11f, FontStyle.Bold))
                {
                    galleryPaint.Clear(Color.FromArgb(26, 31, 34));
                    string[] ids = { "weapon_pistol", "weapon_shotgun", "weapon_smg", "weapon_rifle", "weapon_ak47",
                        "weapon_sword", "weapon_energy_sword", "weapon_plasma_rifle", "weapon_frontier_battle_rifle" };
                    foreach (Size view in new[] { new Size(640, 360), new Size(960, 540), new Size(1280, 1024), new Size(2560, 1080) }) {
                        activeRenderWidth = view.Width; activeRenderHeight = view.Height;
                        foreach (string id in ids) {
                            smpEquippedWeapon = id;
                            NativeSmpInventoryItem item = SmpEquippedItem();
                            if (item == null || item.Weapon == null) throw new Exception("SMP weapon fixture missing: " + id);
                            foreach (int pose in new[] { 0, 1, 2, 3, 4, 5, 6 }) {
                                smpAds = pose == 2 ? 1 : 0;
                                smpMuzzle = pose == 1 ? .07 : 0;
                                item.Weapon.Reloading = pose >= 3;
                                item.Weapon.ReloadRemaining = pose >= 3 ? (1 - (pose - 3 + .5) / 4) * item.Weapon.ReloadMs / 1000.0 : 0;
                                item.Weapon.Received = Stopwatch.GetTimestamp();
                                if (!id.Contains("sword") && pose != 2) {
                                    int column = SmpFirearmSpriteColumn(id);
                                    bool shared = column >= 0;
                                    Rectangle cell = assets.FrameSource(shared ? "weaponSheet" : "smpAdvancedHeldSheet",
                                        shared ? column : id == "weapon_plasma_rifle" ? 4 : 6, shared ? 5 : 4, shared ? 6 : 4);
                                    RectangleF layout = SmpHeldWeaponLayout.Hip(id, cell.Size, view.Width, view.Height, 1f);
                                    PointF muzzle = SmpHeldWeaponLayout.ProjectMuzzle(id, layout);
                                    if (Math.Abs(muzzle.X - view.Width * .5f) > view.Height * .03f ||
                                        Math.Abs(muzzle.Y - view.Height * .5f) > view.Height * .06f)
                                        throw new Exception("SMP hip muzzle moved away from aim: " + id);
                                    PointF anchor = SmpHeldWeaponLayout.Muzzle(id);
                                    int occupied = 0;
                                    Bitmap sheet = assets[shared ? "weaponSheet" : "smpAdvancedHeldSheet"];
                                    int ax = cell.Left + (int)(anchor.X * cell.Width), ay = cell.Top + (int)(anchor.Y * cell.Height);
                                    for (int y = Math.Max(cell.Top, ay - 14); y <= Math.Min(cell.Bottom - 1, ay + 14); y++)
                                    for (int x = Math.Max(cell.Left, ax - 14); x <= Math.Min(cell.Right - 1, ax + 14); x++)
                                        if (sheet.GetPixel(x, y).A > 64) occupied++;
                                    if (occupied < 20) throw new Exception("SMP calibrated muzzle lies outside the actual firearm: " + id);
                                }
                                using (Bitmap shot = new Bitmap(view.Width, view.Height, PixelFormat.Format32bppPArgb))
                                using (Graphics paint = Graphics.FromImage(shot)) {
                                    DrawExplorationSmpHeldItem(paint);
                                    int visible = 0, aboveHud = 0;
                                    for (int y = 0; y < shot.Height; y += 8) for (int x = 0; x < shot.Width; x += 8)
                                        if (shot.GetPixel(x, y).A > 64) { visible++; if(y < shot.Height * .75f) aboveHud++; }
                                    if (visible < 40 || aboveHud < 8) throw new Exception("SMP held weapon invisible/hidden behind HUD: " + id + " pose=" + pose);
                                    if(pose==0 && !id.Contains("sword")) {
                                        int centerX=(int)(view.Width*.5f+(id=="weapon_pistol"?0:view.Height*.02f));
                                        int centerY=(int)(view.Height*.55f), radius=Math.Max(8,(int)(view.Height*.035f));
                                        int muzzlePixels=0;
                                        for(int y=centerY-radius;y<=centerY+radius;y+=2)
                                        for(int x=centerX-radius;x<=centerX+radius;x+=2)
                                            if(shot.GetPixel(x,y).A>64) muzzlePixels++;
                                        if(muzzlePixels<8) throw new Exception("Actual SMP hip artwork has no muzzle near aim: "+id);
                                    }
                                    if (view.Width == 960 && id == "weapon_ak47")
                                        shot.Save(Path.Combine(output, "smp_ak_pose_" + edition + "_" + pose + ".png"), ImageFormat.Png);
                                    if (view.Width == 640 && pose == 0) {
                                        int x = pictures % 3 * 640, y = pictures / 3 * 360;
                                        galleryPaint.DrawImageUnscaled(shot, x, y);
                                        galleryPaint.DrawString(id, label, Brushes.White, x + 12, y + 12);
                                        pictures++;
                                    }
                                }
                            }
                            item.Weapon.Reloading = false;
                        }
                    }
                    gallery.Save(Path.Combine(output, "smp_held_weapons_" + edition + "_0_426.png"), ImageFormat.Png);
                }
                activeRenderWidth = 960; activeRenderHeight = 540; smpEquippedWeapon = "weapon_ak47";
                smpAds = 0; smpMuzzle = 0; SmpEquippedItem().Weapon.Reloading = false;
                using (Bitmap warm = new Bitmap(960, 540))
                using (Graphics paint = Graphics.FromImage(warm)) {
                    paint.CompositingQuality=CompositingQuality.HighSpeed;
                    paint.PixelOffsetMode=PixelOffsetMode.Half;
                    paint.InterpolationMode=InterpolationMode.NearestNeighbor;
                    for(int i=0;i<12;i++) DrawSmpGunPose(paint);
                    Stopwatch watch=Stopwatch.StartNew();
                    for(int i=0;i<300;i++) DrawSmpGunPose(paint);
                    watch.Stop();
                    Console.WriteLine("SMP 960px production-filter warm held-weapon draw: " + (watch.Elapsed.TotalMilliseconds/300).ToString("F3") + " ms (isolated fixture, not game FPS).");
                }
                Console.WriteLine("SMP held artwork: isolated atlas filtering, all nine weapons, hip/fire/ADS/four reload stages at four viewport shapes PASS");
            }
            finally {
                activeRenderWidth = oldWidth; activeRenderHeight = oldHeight;
                smpEquippedWeapon = oldWeapon; explorationSmpHeldActionTimer = oldAction; smpAds = oldAds; smpMuzzle = oldMuzzle;
            }
        }
    }
}
