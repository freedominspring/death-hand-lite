using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Windows.Forms;

namespace DeadSignalNative
{
    internal sealed partial class GameForm
    {
        private static void CheckMenu(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
        }

        private void TestRenderMenu(Bitmap image)
        {
            if (ClientSize != image.Size) ClientSize = image.Size;
            CalculateGameRect();
            using (Graphics g = Graphics.FromImage(image))
            {
                g.Clear(Color.Black);
                DrawHighResolutionMenu(g);
            }
        }

        internal static void RunMenuPresentationSelfTest()
        {
            string previous = Profile.TestDataDirectory;
            Profile.TestDataDirectory = Path.Combine(Path.GetTempPath(), "dead-signal-menu-" + Guid.NewGuid().ToString("N"));
            string output = Path.Combine(Directory.GetCurrentDirectory(), "outputs", "diagnostics", "menus_0_388");
            Directory.CreateDirectory(output);
            try
            {
                using (GameForm form = new GameForm(true, new Profile { Username = "Operator", ProfileId = "menu-test", TotalXp = 10000 }))
                using (Bitmap image = new Bitmap(1280, 720, PixelFormat.Format32bppPArgb))
                {
                    form.LoadContentForCurrentMap();
                    form.profile.Level = Profile.LevelFromXp(form.profile.TotalXp);
                    form.running = false; form.paused = false; form.gameOver = false;
                    form.gameRect = new Rectangle(0, 0, 1280, 720);
                    form.onlineReady = true; form.onlineMessage = "Connected";
                    NativeEconomyState economy = form.online.Economy = new NativeEconomyState();
                    economy.Gold = "1,250.00000000"; economy.ScorePoints = 15000; economy.PersonalPower = 12;
                    economy.NextRewardGold = "12.50000000"; economy.TotalSupplyGold = "21000000"; economy.NextBlockAt = DateTime.UtcNow.AddMinutes(7).ToString("O");
                    economy.CardCatalog.Add(new NativeCardInfo { CardId = "pink_pistol", Name = "Pink Pistol", Rarity = "legendary", TotalSupply = 5, Remaining = 3, OfficialPriceGold = "1000", Description = "Pink slide. Black frame. Bunker pistol skin." });
                    economy.CardCatalog.Add(new NativeCardInfo { CardId = "red_pistol", Name = "Red Pistol", Rarity = "rare", TotalSupply = 1000, Remaining = 983, OfficialPriceGold = "100" });
                    foreach (int serial in new[] { 60, 75, 81 })
                        economy.Cards.Add(new NativeCardInfo { CardId = "red_pistol", Name = "Red Pistol", InstanceId = "red-" + serial, Rarity = "rare", TotalSupply = 1000, SerialNumber = serial });
                    economy.MinerCatalog.Add(new NativeMinerInfo { Name = "Starter Rig", PriceScorePoints = 1000, MiningPower = 1 });
                    economy.Miners.Add(new NativeMinerInfo { Name = "Starter Rig", InstanceId = "miner-test", MiningPower = 1 });
                    economy.CardListings.Add(new NativeCardInfo { Name = "Red Pistol", CardId = "red_pistol", InstanceId = "listing", TotalSupply = 1000, SerialNumber = 108, PriceGold = "50", Seller = "OtherOperator" });
                    for (int i = 0; i < 12; i++) form.online.Players.Add(new NativePlayerInfo { Username = "Operator_" + i, IsHost = i == 0 });
                    for (int i = 0; i < 20; i++) economy.PublicLedger.Add(new NativeLedgerEntry { Type = "mining", AmountGold = "0.0125", To = "Operator_" + i });

                    CheckMenu(ProfileChoiceIndex(new List<ProfileSummary> { new ProfileSummary { Username = "First" }, new ProfileSummary { Username = "Second" } }, "Use First") == 0,
                        "LAN row shifts selected profile.");
                    CheckMenu(ProfileChoiceIndex(new List<ProfileSummary> { new ProfileSummary { Username = "First" }, new ProfileSummary { Username = "Second" } }, "Use Second") == 1,
                        "Second profile resolves to a different user.");
                    int checkedRows = 0;
                    foreach (NativeMenuPage page in Enum.GetValues(typeof(NativeMenuPage)))
                    {
                        form.menuPage = page; form.menuIndex = 0;
                        int count = form.MenuItems().Length;
                        for (int i = 0; i < count; i++)
                        {
                            form.TestRenderMenu(image);
                            bool found = false;
                            foreach (MenuHitTarget hit in form.menuHitTargets)
                            {
                                CheckMenu(hit.Rect.Left >= 0 && hit.Rect.Top >= 0 && hit.Rect.Right <= form.RenderWidth && hit.Rect.Bottom <= form.RenderHeight,
                                    page + " has an off-screen hit target " + hit.Kind + " " + hit.Rect);
                                if (hit.Kind == "menu" && hit.MenuItemIndex == i && hit.Rect.Y < form.RenderHeight - 80) found = true;
                            }
                            CheckMenu(found, page + " selection " + i + " is not visible.");
                            form.MoveMenuSelection(0, 1);
                            CheckMenu(form.menuIndex == Math.Min(count - 1, i + 1), page + " controller order skips an action.");
                            checkedRows++;
                        }
                        form.menuIndex = Math.Min(1, count - 1);
                        form.TestRenderMenu(image);
                        image.Save(Path.Combine(output, ClientEdition + "_" + page + ".png"), ImageFormat.Png);
                        form.ScrollModernDetails(int.MaxValue);
                        form.TestRenderMenu(image);
                        CheckMenu(form.modernDetailsScroll <= form.modernDetailsMaxScroll, "Detail scroll escaped bounds.");
                    }

                    // Use the same input handlers as the real window; don't issue any online/economy requests.
                    form.profile.ControllerEnabled = true;
                    form.controllerState = new NativeGamepadState { Connected = true, Buttons = NativeXInput.DPadDown };
                    form.previousControllerState = new NativeGamepadState { Connected = true };
                    form.menuPage = NativeMenuPage.Main; form.menuIndex = 0;
                    form.UpdateControllerMenu(0.3);
                    CheckMenu(form.menuIndex == 1, "Controller D-pad did not move one visible row.");
                    form.controllerState = new NativeGamepadState { Connected = true, Buttons = NativeXInput.RightShoulder };
                    form.UpdateControllerMenu(0.3);
                    CheckMenu(form.MenuSection() == 1, "Controller shoulder did not switch visible section.");
                    form.controllerState = new NativeGamepadState { Connected = true, Buttons = NativeXInput.B };
                    form.previousControllerState = new NativeGamepadState { Connected = true };
                    form.UpdateControllerMenu(0.3);
                    CheckMenu(form.menuPage == NativeMenuPage.Main, "Controller B did not return.");
                    form.menuIndex = Array.IndexOf(form.MenuItems(), "Controls");
                    form.controllerState = new NativeGamepadState { Connected = true, Buttons = NativeXInput.A };
                    form.previousControllerState = new NativeGamepadState { Connected = true };
                    form.UpdateControllerMenu(0.3);
                    CheckMenu(form.menuPage == NativeMenuPage.Controls, "Controller A did not select the focused action.");
                    form.menuStatus = "Saved settings. Detailed messages remain readable without leaving this menu.";
                    form.controllerState = new NativeGamepadState { Connected = true, Buttons = NativeXInput.X };
                    form.UpdateControllerMenu(0.3);
                    CheckMenu(form.modernNoticeOpen, "Controller X did not open status.");
                    form.TestRenderMenu(image);
                    CheckMenu(form.menuHitTargets.TrueForAll(delegate(MenuHitTarget h) { return h.Kind == "notice"; }), "Status modal allows background actions.");
                    form.controllerState = new NativeGamepadState { Connected = true, Buttons = NativeXInput.B };
                    form.UpdateControllerMenu(0.3);
                    CheckMenu(!form.modernNoticeOpen && form.menuPage == NativeMenuPage.Controls, "Status close changed page.");
                    form.controllerState = new NativeGamepadState { Connected = true };
                    form.modernControllerHints = true;
                    form.TestRenderMenu(image);
                    image.Save(Path.Combine(output, ClientEdition + "_Controller.png"), ImageFormat.Png);

                    form.menuPage = NativeMenuPage.Main; form.menuIndex = 0;
                    form.HandleMenuKey(new KeyEventArgs(Keys.End));
                    CheckMenu(form.menuIndex == form.MenuItems().Length - 1, "End cannot reach last action.");
                    form.HandleMenuKey(new KeyEventArgs(Keys.Home));
                    form.HandleMenuKey(new KeyEventArgs(Keys.Down));
                    CheckMenu(form.menuIndex == 1, "Keyboard selection mismatch.");
                    form.TestRenderMenu(image);
                    MenuHitTarget settings = form.menuHitTargets.Find(delegate(MenuHitTarget h) { return h.Kind == "section" && h.Data == 5; });
                    Point mouse = new Point((settings.Rect.X + 10) * 1280 / form.RenderWidth, (settings.Rect.Y + 10) * 720 / form.RenderHeight);
                    CheckMenu(form.HandleMenuClick(mouse) && form.menuPage == NativeMenuPage.Settings, "Scaled mouse tab click failed.");

                    form.menuPage = NativeMenuPage.Controls; form.menuIndex = 1;
                    form.ExecuteMenuAction();
                    CheckMenu(form.textEntryMode == TextEntryMode.KeyBinding, "Binding capture did not start.");
                    form.TestRenderMenu(image);
                    CheckMenu(form.menuHitTargets.TrueForAll(delegate(MenuHitTarget h) { return h.Kind.StartsWith("text"); }), "Modal permits underlying clicks.");
                    form.ExecuteMenuHit(form.menuHitTargets.Find(delegate(MenuHitTarget h) { return h.Kind == "textCancel"; }), Point.Empty);
                    CheckMenu(form.textEntryMode == TextEntryMode.None, "Mouse cannot cancel binding modal.");

                    form.menuPage = NativeMenuPage.Settings; form.menuIndex = 4;
                    double sensitivity = form.profile.Sensitivity;
                    form.MoveMenuSelection(-1, 0);
                    CheckMenu(form.profile.Sensitivity < sensitivity, "Left increases sensitivity instead of decreasing.");
                    form.MoveMenuSelection(1, 0);
                    CheckMenu(Math.Abs(form.profile.Sensitivity - sensitivity) < 0.001, "Right did not restore sensitivity.");
                    form.textEntryMode = TextEntryMode.FriendName; form.textEntryValue = "";
                    form.TestRenderMenu(image);
                    image.Save(Path.Combine(output, ClientEdition + "_TextEntry.png"), ImageFormat.Png);
                    MenuHitTarget letter = form.menuHitTargets.Find(delegate(MenuHitTarget h) { return h.Kind == "textKey" && h.Data == 0; });
                    CheckMenu(letter != null, "Controller keyboard cells are not clickable.");
                    form.ExecuteMenuHit(letter, Point.Empty);
                    CheckMenu(form.textEntryValue.Length == 1, "Mouse keyboard cell did not type.");
                    form.textEntryMode = TextEntryMode.None;
                    form.menuPage = NativeMenuPage.Main; form.menuIndex = 0; form.gameOver = true; form.score = 1500; form.kills = 12; form.wave = 3;
                    form.TestRenderMenu(image);
                    image.Save(Path.Combine(output, ClientEdition + "_AfterAction.png"), ImageFormat.Png);
                    form.gameOver = false;
                    foreach (Size size in new[] { new Size(960, 540), new Size(1920, 1080), new Size(2560, 1080) })
                    using (Bitmap large = new Bitmap(size.Width, size.Height))
                    {
                        form.gameRect = new Rectangle(Point.Empty, size);
                        form.menuPage = NativeMenuPage.Controls; form.menuIndex = 15;
                        form.TestRenderMenu(large);
                        large.Save(Path.Combine(output, ClientEdition + "_Controls_" + size.Width + ".png"), ImageFormat.Png);
                    }

                    form.menuPage = NativeMenuPage.Main; form.menuIndex = 0;
                    Stopwatch timer = Stopwatch.StartNew();
                    for (int i = 0; i < 30; i++) form.TestRenderMenu(image);
                    Console.WriteLine(ClientEdition + " menu draw average " + (timer.Elapsed.TotalMilliseconds / 30).ToString("F2") + "ms at 1280x720; excludes presentation.");
                    Console.WriteLine("Menu self-test PASS: " + checkedRows + " action rows across all pages; keyboard, synthetic controller, scaled mouse, scrolling and modal isolation.");
                    form.assets.Dispose(); form.audio.Dispose(); form.socketClient.Dispose(); form.frame.Dispose();
                    form.menuHitScratch.Dispose(); form.performance.Dispose(); form.drawCache.Dispose(); form.timer.Dispose();
                }
            }
            finally { Profile.TestDataDirectory = previous; }
        }
    }
}
