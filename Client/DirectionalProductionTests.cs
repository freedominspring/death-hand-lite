using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Text;

namespace DeadSignalNative
{
    internal sealed partial class GameForm
    {
        private static void DirectionalCheck(bool ok, string message)
        { if (!ok) throw new InvalidOperationException("Directional production: " + message); }

        internal static void RunDirectionalProductionTests()
        {
            string root = AppDomain.CurrentDomain.BaseDirectory;
            string output = Path.Combine(Environment.CurrentDirectory, "directional_production");
            Directory.CreateDirectory(output);
            int frames = 0, draws = 0;
            using (var library = new DirectionalActorSprites(root))
            {
                DirectionalCheck(library.Keys.Count >= 103, "Incomplete actor metadata");
                var requiredSmp = new HashSet<string>(DirectionalSmpEnemies);
                requiredSmp.Add("smp_boss");
                foreach (string key in DirectionalNpcKeys.Values) requiredSmp.Add(key);
                foreach (string key in requiredSmp)
                    DirectionalCheck(library.Keys.Contains(key), "Missing SMP family: " + key);
                foreach (string key in library.Keys)
                {
                    var hashes = new HashSet<string>();
                    using (var contact = new Bitmap(1024, 188))
                    using (var g = System.Drawing.Graphics.FromImage(contact))
                    {
                        g.Clear(Color.FromArgb(26, 32, 37));
                        for (int d = 0; d < 8; d++)
                        {
                            DirectionalActorFrame frame;
                            DirectionalCheck(library.TryFrame(key, d, out frame), "Missing " + key + "/" + d);
                            Rectangle bounds = OpaqueBounds(frame.Image, 0);
                            DirectionalCheck(bounds.Left >= 8 && bounds.Right <= 248 && bounds.Top >= 8 &&
                                bounds.Bottom <= 303 && bounds.Bottom >= 296, "Padding/footline " + key + "/" + d + ": " + bounds);
                            DirectionalCheck(frame.Source == new Rectangle(0, 0, 256, 320), "Source escapes isolated image");
                            for (int y = 0; y < 320; y += 2)
                                DirectionalCheck(frame.Image.GetPixel(0, y).A == 0 && frame.Image.GetPixel(255, y).A == 0, "Opaque side gutter");
                            g.DrawImage(frame.Image, new Rectangle(d * 128, 0, 128, 160));
                            g.DrawString(d.ToString(), SystemFonts.DefaultFont, Brushes.White, d * 128 + 56, 165);
                            using (var sha = System.Security.Cryptography.SHA256.Create())
                            using (var stream = new MemoryStream())
                            { frame.Image.Save(stream, ImageFormat.Png); hashes.Add(BitConverter.ToString(sha.ComputeHash(stream.ToArray()))); }
                            frames++;
                        }
                        DirectionalCheck(hashes.Count == 8, "Duplicate synthetic/repeated views: " + key);
                        contact.Save(Path.Combine(output, key + ".png"), ImageFormat.Png);
                    }
                }
            }
            string previous = Profile.TestDataDirectory;
            Profile.TestDataDirectory = Path.Combine(output, "isolated_profiles");
            var report = new StringBuilder();
            try
            {
                foreach (string map in new[] { "bunker", "colditz" })
                using (var form = new GameForm(true, new Profile { Username = "DirectionCheck", ProfileId = "direction-check" }, false))
                {
                    form.selectedMapIndex = map == "bunker" ? 0 : 1;
                    form.LoadContentForCurrentMap(); form.ResetRun(); form.RefreshZombieSpriteSheetCache();
                    form.activeRenderWidth = 256; form.activeRenderHeight = 320;
                    foreach (var category in form.content.Zombies)
                    using (var contact = new Bitmap(1024, 336))
                    using (var drawing = System.Drawing.Graphics.FromImage(contact))
                    {
                        drawing.Clear(Color.FromArgb(26, 32, 37));
                        for (int d = 0; d < 8; d++)
                        {
                            var zombie = new Zombie { X = form.playerX + 2, Y = form.playerY, Facing = 0,
                                Category = category, Type = category.Frame, Size = category.Size, Hp = category.Hp, MaxHp = category.Hp };
                            double bearing = d * Math.PI / 4;
                            form.renderCameraX = zombie.X + Math.Cos(bearing);
                            form.renderCameraY = zombie.Y + Math.Sin(bearing);
                            var p = new SpriteProjection { Zombie = zombie, Depth = 3, ForwardDepth = 3, ScreenX = 128 };
                            using (var image = new Bitmap(256, 320, PixelFormat.Format32bppArgb))
                            {
                                using (var canvas = ShooterCanvas.FromImage(image))
                                    DirectionalCheck(form.DrawDirectionalZombie(canvas, p, 144, 0), "Legacy fallthrough: " + category.Key);
                                Rectangle body = OpaqueBounds(image, 0);
                                DirectionalCheck(!body.IsEmpty && Math.Abs(body.Bottom - form.WorldSpriteFeet(p)) <= 3,
                                    "Projected floor anchor changed: " + category.Key + "/" + d + " " + body.Bottom);
                                DirectionalCheck(body.Left >= 0 && body.Right <= image.Width && body.Top > 0,
                                    "Body cropped in ordinary view");
                                drawing.DrawImage(image, new Rectangle(d * 128, 0, 128, 160));
                            }
                            zombie.ReactionDuration = .3; zombie.ReactionTimer = .2; zombie.ReactionKind = 3;
                            using (var image = new Bitmap(256, 320)) using (var canvas = ShooterCanvas.FromImage(image))
                                DirectionalCheck(form.DrawDirectionalZombie(canvas, p, 144, .6), "Hit/death angle lost");
                            draws += 2;
                        }
                        contact.Save(Path.Combine(output, map + "-" + category.Key + "-production.png"), ImageFormat.Png);
                    }
                    if (map == "bunker") CheckDirectionalCrawler(form);
                    int resident = form.assets.Directions.ResidentFrameCount;
                    DirectionalActorFrame first, again;
                    string key = form.directionalZombieKeys[0];
                    form.assets.Directions.TryFrame(key, 0, out first);
                    var watch = Stopwatch.StartNew();
                    for (int i = 0; i < 100000; i++)
                    {
                        DirectionalCheck(form.assets.Directions.TryFrame(key, i % 8, out again), "Warmed lookup missing");
                    }
                    watch.Stop();
                    DirectionalCheck(resident == form.assets.Directions.ResidentFrameCount, "Steady lookups decoded more files");
                    report.AppendLine(map + ": 100000 hot lookups " + watch.Elapsed.TotalMilliseconds.ToString("F2") +
                        "ms; resident=" + resident + "; bytes=" + form.assets.Directions.ResidentBytes);
                    if (map == "bunker") draws += CheckDirectionalSmp(form, output);
                }
            }
            finally { Profile.TestDataDirectory = previous; }
            report.AppendLine("PASS: " + frames + " unique grounded isolated AI frames; " + draws + " production enemy draws.");
            report.AppendLine("Lookup timing is not whole-game FPS; no claim of a target framerate on other hardware.");
            File.WriteAllText(Path.Combine(output, "result.txt"), report.ToString());
            Console.WriteLine(report.ToString());
        }
    }
}

