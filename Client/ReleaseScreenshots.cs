using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Text;
using System.Web.Script.Serialization;
using System.Windows.Forms;

namespace DeadSignalNative
{
    internal sealed partial class GameForm
    {
        // This CLI never logs in, starts a server run, advances simulation, or submits a transaction.
        internal static void RunReleaseScreenshots(string outputDirectory)
        {
            string previous = Profile.TestDataDirectory;
            string fixtureDirectory = Path.Combine(Path.GetTempPath(), "death-hand-release-shots-" + Guid.NewGuid().ToString("N"));
            Profile.TestDataDirectory = fixtureDirectory;
            try
            {
                if (string.IsNullOrWhiteSpace(outputDirectory)) throw new ArgumentException("An output directory is required.");
                string output = Path.GetFullPath(outputDirectory);
                Directory.CreateDirectory(output);
                Directory.CreateDirectory(fixtureDirectory);
                var captions = new List<Dictionary<string, object>>();
                foreach (string scene in new[] { "bunker_action", "colditz_courtyard", "bunker_split", "deathmatch_bots" })
                using (GameForm form = CreateReleaseScreenshotForm())
                using (DeadSignalOpenGlProductionPresentControl control = new DeadSignalOpenGlProductionPresentControl())
                {
                    form.StageReleaseGameplay(scene);
                    Rectangle viewport = form.gameRect;
                    Size clientSize = form.ClientSize;
                    control.Size = viewport.Size;
                    IntPtr handle = control.Handle;
                    using (Bitmap gpu = new Bitmap(control.Width, control.Height, PixelFormat.Format32bppPArgb))
                    using (Bitmap window = new Bitmap(clientSize.Width, clientSize.Height, PixelFormat.Format32bppPArgb))
                    {
                        // Warm the actual scene caches, then read the production GL backbuffer before swap.
                        for (int frameIndex = 0; frameIndex < 3; frameIndex++)
                        {
                            form.RenderFrame();
                            if (form.shooterDirectFrame == null || !form.shooterDirectFrame.Ready)
                                throw new InvalidOperationException("Production GPU capture was not selected for " + scene + ". Check OpenGL/environment compatibility settings.");
                            var status = control.PresentShooterFrame(form.shooterDirectFrame, false, "nearest", frameIndex == 2 ? gpu : null);
                            if (!status.FrameShellOk) throw new InvalidOperationException("Production GPU capture failed for " + scene + ": " + status.Error);
                        }
                        using (Graphics g = Graphics.FromImage(window))
                        {
                            g.Clear(Color.Black);
                            g.DrawImageUnscaled(gpu, viewport.Location);
                            form.DrawGameBrandingFooter(g);
                        }
                        string title = scene == "bunker_action" ? "Bunker survival" : scene == "colditz_courtyard" ? "Colditz courtyard" :
                            scene == "bunker_split" ? "Local split-screen survival" : "Deathmatch with bots";
                        string details = scene == "bunker_action" ? "Operations Core, early-wave bunker enemies, SMG firing presentation and the real survival HUD." :
                            scene == "colditz_courtyard" ? "Authored Inner Courtyard with pistol, Kar98k and MP40 guards; Sten viewmodel and Colditz HUD. Wave 4 precedes the later infected transition." :
                            scene == "bunker_split" ? "Two independent survivor viewpoints in the authored bunker, with separate weapons, health, HUDs and one full-window branding footer." :
                            "Bunker deathmatch with eleven temporary bot characters, the real combatant sprites, match timer and deathmatch HUD. No zombies or live bot accounts.";
                        SaveReleaseScreenshot(window, output, captions, (captions.Count + 1).ToString("00", CultureInfo.InvariantCulture) + "_" + scene,
                            title, details, "Production OpenGL PresentShooterFrame backbuffer readback + window footer");
                    }
                    form.DisposeReleaseScreenshotResources();
                }

                using (GameForm form = CreateReleaseScreenshotForm())
                {
                    Size clientSize = form.ClientSize;
                    using (Bitmap window = new Bitmap(clientSize.Width, clientSize.Height, PixelFormat.Format32bppPArgb))
                    {
                    form.LoadContentForCurrentMap();
                    form.ApplyRendererMode(DeadSignalRendererSettings.Gdi, false);
                    form.running = false;
                    form.online.Economy = CreateReleaseEconomyFixture();
                    form.onlineMessage = "Offline staged demo fixture";
                    foreach (NativeMenuPage page in new[] { NativeMenuPage.Economy, NativeMenuPage.EconomyCardShop,
                        NativeMenuPage.EconomyCards, NativeMenuPage.Main, NativeMenuPage.Credits, NativeMenuPage.Settings })
                    {
                        form.menuPage = page;
                        form.menuIndex = page == NativeMenuPage.EconomyCardShop || page == NativeMenuPage.EconomyCards ? 1 : 0;
                        form.modernDetailsScroll = 0;
                        form.menuStatus = "";
                        using (Graphics g = Graphics.FromImage(window))
                        {
                            g.Clear(Color.Black);
                            form.DrawHighResolutionMenu(g);
                            form.DrawGameBrandingFooter(g);
                        }
                        string slug = page == NativeMenuPage.Economy ? "mining_farm" : page == NativeMenuPage.EconomyCardShop ? "pink_pistol_shop" :
                            page == NativeMenuPage.EconomyCards ? "owned_cards" : page == NativeMenuPage.Main ? "main_menu" :
                            page == NativeMenuPage.Settings ? "settings" : "credits";
                        string title = page == NativeMenuPage.Economy ? "Mining farm" : page == NativeMenuPage.EconomyCardShop ? "Official trading-card shop" :
                            page == NativeMenuPage.EconomyCards ? "Trading-card collection" : page == NativeMenuPage.Main ? "Operations menu" :
                            page == NativeMenuPage.Settings ? "Settings and accessibility" : "Credits";
                        SaveReleaseScreenshot(window, output, captions, (captions.Count + 1).ToString("00", CultureInfo.InvariantCulture) + "_" + slug,
                            title, "Actual production menu with in-memory demonstration balances, miners and cards. All quantities/serials are example data; no purchase, mining reward, ledger verification or live account is represented.",
                            "Production high-resolution GDI menu renderer + window footer (normal menu path)");
                    }
                    form.DisposeReleaseScreenshotResources();
                    }
                }
                var manifest = new Dictionary<string, object> { { "version", NativeServerClient.ProtocolVersion }, { "edition", ClientEdition },
                    { "capturedAtUtc", DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture) }, { "width", 1920 }, { "height", 1080 },
                    { "stagedOfflineFixture", true }, { "screenshots", captions } };
                using (var sha = System.Security.Cryptography.SHA256.Create())
                using (var exe = File.OpenRead(System.Reflection.Assembly.GetExecutingAssembly().Location))
                    manifest["clientExeSha256"] = BitConverter.ToString(sha.ComputeHash(exe)).Replace("-", "").ToLowerInvariant();
                File.WriteAllText(Path.Combine(output, ClientEdition + "_release_screenshots.json"), new JavaScriptSerializer().Serialize(manifest), new UTF8Encoding(false));
                var text = new StringBuilder("Death Hand " + NativeServerClient.ProtocolVersion + " / " + ClientEdition + "\r\n\r\n");
                text.Append("All screenshots are staged offline fixtures rendered by the real client. They are not recordings of a live match. Gameplay uses the authored level and actual sprites, weapons and HUD; economy values are illustrative and never saved to a server.\r\n\r\n");
                foreach (var caption in captions) text.Append(caption["file"]).Append("\r\n").Append(caption["title"]).Append("\r\n").Append(caption["caption"]).Append("\r\n").Append(caption["renderer"]).Append("\r\n\r\n");
                File.WriteAllText(Path.Combine(output, ClientEdition + "_CAPTIONS.txt"), text.ToString(), new UTF8Encoding(false));
                Console.WriteLine("Release screenshots saved: " + output + " (" + captions.Count + " staged fixtures, no live accounts).");
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine("Release screenshot capture failed: " + ex);
                Environment.ExitCode = 1;
            }
            finally { Profile.TestDataDirectory = previous; ShooterCanvas.Active = null; }
        }

        private static GameForm CreateReleaseScreenshotForm()
        {
            var form = new GameForm(true, new Profile { Username = "Operator", ProfileId = "release-fixture-operator",
                TotalXp = 10000, TextureResolution = "ultra", DiagnosticOverlay = false, ControllerEnabled = false,
                SplitScreenQuality = DeadSignalRendererSettings.SplitQualityQuality }, true);
            form.WindowState = FormWindowState.Normal;
            form.ClientSize = new Size(1920, 1080);
            form.CalculateGameRect();
            form.onlineReady = false;
            form.onlineMessage = "";
            form.currentRunId = "";
            form.hordeBotCount = 0;
            form.propDebugOverlay = form.wallBuyDebugOverlay = false;
            form.modernControllerHints = false;
            form.modernNoticeOpen = false;
            form.ApplyRendererRuntimeOptions();
            return form;
        }

        private void StageReleaseGameplay(string scene)
        {
            bool castle = scene == "colditz_courtyard", split = scene == "bunker_split", deathmatch = scene == "deathmatch_bots";
            selectedMapIndex = castle ? 1 : 0;
            pendingGameMode = deathmatch ? DeathmatchGameMode : HordeGameMode;
            // ResetRun's normal bots branch fetches real server profiles; this fixture deliberately bypasses it.
            deathmatchMode = "server";
            if (split)
            {
                splitScreenActive = true;
                splitSecondProfile = new Profile { Username = "Survivor", ProfileId = "release-fixture-survivor", TotalXp = 10000 };
                splitSecondPlayer = new SplitScreenPlayerState { Username = "Survivor", ProfileId = splitSecondProfile.ProfileId };
            }
            LoadContentForCurrentMap();
            ResetRun();
            running = true; paused = false; gameOver = false;
            thirdPerson = false;
            message = ""; messageTimer = 0; waveAnnounceTimer = waveClearBannerTimer = 0;
            nextWaveCountdownTimer = 0;
            wave = deathmatch ? 0 : 4;
            ApplyRendererMode(DeadSignalRendererSettings.ExperimentalGpu, false);
            shooterLegacyFloorSampling = false;
            SetReleaseCamera(castle ? 42 : 21.5, castle ? 38 : 21.1, castle ? -Math.PI / 2 : -0.83);
            SelectReleaseWeapon(castle ? "ww2_sten_mk_ii" : "bunker_smg");
            if (deathmatch)
            {
                deathmatchMode = "bots";
                deathmatchTimeRemaining = 485;
                for (int i = 0; i < DeathmatchBotCount; i++)
                {
                    PointF spawn = DeathmatchSpawnPoint(i + 3, false, null);
                    var bot = new DeathmatchBot { Id = "release-fixture-bot-" + i, Username = "Combatant " + (i + 1), Character = i % content.CharacterCount,
                        X = spawn.X, Y = spawn.Y, WeaponIndex = 2 + i % 3, SidearmIndex = 0, StrafePhase = i * 0.63 };
                    ConfigureDeathmatchBotSkill(bot, i % 3 == 0 ? "Strong" : i % 3 == 1 ? "Casual" : "Beginner");
                    InitializeDeathmatchBotLife(bot, true);
                    if (i < 3)
                    {
                        PointF visible = FindReleaseActorPosition(3.4 + i * 1.3, (i - 1) * 1.1, 0.25);
                        bot.X = visible.X; bot.Y = visible.Y;
                    }
                    bot.Angle = Math.Atan2(playerY - bot.Y, playerX - bot.X);
                    deathmatchBots.Add(bot);
                }
            }
            else
            {
                string[] categories = castle ? new[] { "guard_pistol", "rifleman_kar98k", "smg_mp40", "guard_pistol" } :
                    new[] { "rotter", "runner", "armored", "rotter" };
                for (int i = 0; i < categories.Length; i++)
                {
                    ZombieCategoryDef category = content.Zombies.Find(delegate(ZombieCategoryDef z) { return z.Key == categories[i]; });
                    if (category == null) throw new InvalidOperationException("Missing authored enemy category: " + categories[i]);
                    PointF location = FindReleaseActorPosition(3.6 + i * 1.35, (i % 3 - 1) * (split ? 0.7 : 1.15), Math.Max(.18, category.Radius));
                    double difficulty = wave - 1;
                    double hp = Math.Round(category.Hp + difficulty * category.HpGrowth);
                    var enemy = new Zombie { X = location.X, Y = location.Y, Category = category, Type = category.Frame,
                        Hp = hp, MaxHp = hp, Radius = Math.Max(.18, category.Radius), Size = category.Size,
                        Speed = Math.Max(.42, category.Speed + difficulty * category.SpeedGrowth), Damage = category.Damage,
                        Reward = category.Reward, PointReward = category.Points, Phase = i * .8, SpawnRise = 1, Moving = 1,
                        Facing = Math.Atan2(playerY - location.Y, playerX - location.X), AttackPose = castle && i == 1 ? .65 : 0 };
                    AssignInitialZombieTactic(enemy, category);
                    zombies.Add(enemy);
                }
            }
            if (split)
            {
                PointF second = FindReleaseActorPosition(1.1, 1.5, PlayerBodyRadius);
                splitSecondPlayer.X = second.X; splitSecondPlayer.Y = second.Y;
                splitSecondPlayer.Angle = playerAngle - .2;
                splitSecondPlayer.Hp = 100;
                splitSecondPlayer.WeaponIndex = 1;
                splitSecondPlayer.Weapons[1].Owned = true;
                SaveActivePlayerTo(splitPlayerScratch);
            }
            else if (!castle)
            {
                // Stage the existing firing presentation without inventing a kill or submitting combat events.
                AddMuzzleFlash();
                weaponKick = .62;
                weapons[weaponIndex].Recoil = .6;
            }
            MarkDynamicSpatialIndexesDirty();
        }

        private void SetReleaseCamera(double x, double y, double angle)
        {
            PointF location = FindReleaseClearPoint(x, y, PlayerBodyRadius, false);
            playerX = renderCameraX = location.X;
            playerY = renderCameraY = location.Y;
            playerAngle = angle; pitch = 0;
            currentRoomName = content.RoomAt(playerX, playerY).Name;
        }

        private PointF FindReleaseActorPosition(double forward, double side, double radius)
        {
            return FindReleaseClearPoint(playerX + Math.Cos(playerAngle) * forward - Math.Sin(playerAngle) * side,
                playerY + Math.Sin(playerAngle) * forward + Math.Cos(playerAngle) * side, radius, true);
        }

        private PointF FindReleaseClearPoint(double x, double y, double radius, bool visible)
        {
            for (int ring = 0; ring <= 8; ring++)
            for (int step = 0; step < (ring == 0 ? 1 : 16); step++)
            {
                double angle = step * Math.PI / 8;
                double px = x + Math.Cos(angle) * ring * .25, py = y + Math.Sin(angle) * ring * .25;
                if (IsBlocked(px, py, radius, false)) continue;
                if (visible && (!HasLineOfSight(playerX, playerY, px, py) || DistanceSquared(playerX, playerY, px, py) < 1.5)) continue;
                bool crowded = false;
                foreach (Zombie enemy in zombies) if (DistanceSquared(px, py, enemy.X, enemy.Y) < Math.Pow(radius + enemy.Radius + .25, 2)) crowded = true;
                foreach (DeathmatchBot bot in deathmatchBots) if (DistanceSquared(px, py, bot.X, bot.Y) < Math.Pow(radius + .5, 2)) crowded = true;
                if (!crowded) return new PointF((float)px, (float)py);
            }
            throw new InvalidOperationException("No clear " + (visible ? "visible actor" : "camera") + " fixture position near " + x + ", " + y + ".");
        }

        private void SelectReleaseWeapon(string weaponId)
        {
            int index = Array.FindIndex(weapons, delegate(Weapon w) { return w.Id == weaponId; });
            if (index < 0) throw new InvalidOperationException("Missing authored weapon: " + weaponId);
            weaponIndex = index;
            weapons[index].Owned = true;
            weapons[index].Ammo = weapons[index].MagSize;
            ammo = weapons[index].Ammo; reserve = weapons[index].Reserve;
        }

        private static NativeEconomyState CreateReleaseEconomyFixture()
        {
            var economy = new NativeEconomyState { Gold = "1250", ScorePoints = 15000, PersonalPower = 12, NextRewardGold = "12.5",
                TotalMinedGold = "12500", NextBlockAt = DateTime.UtcNow.AddSeconds(420).ToString("o", CultureInfo.InvariantCulture), SecondsUntilNextBlock = 420 };
            for (int i = 0; i < 3; i++) economy.Miners.Add(new NativeMinerInfo { MinerId = "demo-miner", InstanceId = "fixture-miner-" + i, Name = "Mining Rig", MiningPower = 4 });
            var pink = new NativeCardInfo { CardId = "pink_pistol", InstanceId = "fixture-pink-1", Name = "Pink Pistol", Rarity = "legendary",
                EffectType = "weapon_skin", EffectSlot = "bunker_pistol", EffectWeapon = "bunker_pistol", TotalSupply = 5, Minted = 2, Remaining = 3,
                SerialNumber = 1, OfficialPriceGold = "1000", PriceGold = "1000", Description = "A pink upper slide and black grip for the bunker pistol. Cosmetic trading card." };
            economy.CardCatalog.Add(pink);
            economy.Cards.Add(pink);
            foreach (int serial in new[] { 60, 75, 81 }) economy.Cards.Add(new NativeCardInfo { CardId = "red_pistol", InstanceId = "fixture-red-" + serial,
                Name = "Red Pistol", Rarity = "rare", EffectType = "weapon_skin", EffectSlot = "bunker_pistol", EffectWeapon = "bunker_pistol",
                TotalSupply = 1000, Minted = 81, Remaining = 919, SerialNumber = serial, Description = "Red pistol cosmetic skin. Example collection serial." });
            return economy;
        }

        private static void SaveReleaseScreenshot(Bitmap image, string output, List<Dictionary<string, object>> captions,
            string slug, string title, string details, string rendererDescription)
        {
            string file = ClientEdition + "_" + slug + ".png";
            image.Save(Path.Combine(output, file), ImageFormat.Png);
            captions.Add(new Dictionary<string, object> { { "file", file }, { "title", title },
                { "caption", "Staged offline demonstration using the actual production client. " + details },
                { "stagedOfflineFixture", true }, { "renderer", rendererDescription } });
            Console.WriteLine("Saved " + file);
        }

        private void DisposeReleaseScreenshotResources()
        {
            ClearShooterCapture();
            if (renderer != null) { renderer.Dispose(); renderer = null; }
            assets.Dispose(); audio.Dispose(); socketClient.Dispose();
            frame.Dispose(); menuHitScratch.Dispose(); performance.Dispose(); drawCache.Dispose(); timer.Dispose();
        }
    }
}
