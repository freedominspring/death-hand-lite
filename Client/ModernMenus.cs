using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.Windows.Forms;

namespace DeadSignalNative
{
    internal sealed partial class GameForm
    {
        [ThreadStatic] private static bool modernMenuPaint;
        private Rectangle modernDetailsViewport;
        private int modernDetailsScroll;
        private int modernDetailsMaxScroll;
        private NativeMenuPage modernDetailsPage = (NativeMenuPage)(-1);
        private int modernDetailsSelection = -1;
        private double modernDetailsRepeat;
        private bool modernControllerHints = true;
        private bool modernNoticeOpen;
        private static readonly Color MenuInk = Color.FromArgb(239, 242, 244);
        private static readonly Color MenuMuted = Color.FromArgb(165, 175, 181);
        private static readonly Color MenuFocus = Color.FromArgb(118, 232, 199);
        private static readonly Color MenuGold = Color.FromArgb(255, 190, 96);
        private readonly Dictionary<string, Bitmap> operationLayouts = new Dictionary<string,Bitmap>();
        private static readonly string[] MenuSections = { "PLAY", "SPLIT SCREEN", "FARM", "RECORDS", "PROFILES", "SETTINGS" };

        private static int ProfileChoiceIndex(List<ProfileSummary> summaries, string item)
        {
            string name = item.StartsWith("Current ", StringComparison.Ordinal) ? item.Substring(8) : item.StartsWith("Switch ", StringComparison.Ordinal) ? item.Substring(7) : item.StartsWith("Use ", StringComparison.Ordinal) ? item.Substring(4) : "";
            return summaries.FindIndex(delegate(ProfileSummary p) { return string.Equals(p.Username, name, StringComparison.OrdinalIgnoreCase); });
        }

        private Font MenuFont(float size, bool bold = false)
        {
            return drawCache.Font("Segoe UI", size * (float)ReleaseUiTextScale, bold ? FontStyle.Bold : FontStyle.Regular);
        }

        private int MenuSection()
        {
            if (IsEconomyMenuPage(menuPage)) return 2;
            if (menuPage == NativeMenuPage.Leaderboard || menuPage == NativeMenuPage.LeaderboardPlayer || menuPage == NativeMenuPage.LiteAchievements) return 3;
            if (menuPage == NativeMenuPage.Profile || menuPage == NativeMenuPage.Profiles) return 4;
            if (menuPage == NativeMenuPage.Settings || menuPage == NativeMenuPage.Controls || menuPage == NativeMenuPage.Credits) return 5;
            if (menuPage == NativeMenuPage.Lobby || menuPage == NativeMenuPage.Friends || menuPage == NativeMenuPage.Multiplayer || menuPage == NativeMenuPage.SplitScreen) return 1;
            return 0;
        }

        private void OpenMenuSection(int section)
        {
            PerformanceCancelEconomyRunPreparation();
            if ((!profileActivationReady || running) && section >= 1 && section <= 3)
            { menuStatus = running ? "Finish this match first." : "Choose a profile first."; return; }
            if (section == 1) { pendingGameMode = HordeGameMode; liteCompetitiveHorde = false; BeginSplitScreenSetup(); return; }
            NativeMenuPage[] pages = { running ? NativeMenuPage.Pause : profileActivationReady ? NativeMenuPage.Main : NativeMenuPage.Profiles, NativeMenuPage.SplitScreen,
                NativeMenuPage.Economy, NativeMenuPage.Leaderboard,
                profileActivationReady ? NativeMenuPage.Profile : NativeMenuPage.Profiles, NativeMenuPage.Settings };
            menuPage = pages[Math.Max(0, Math.Min(pages.Length - 1, section))];
            menuIndex = 0;
            menuStatus = "";
            InvalidateMenuHitTargets();
            Invalidate();
            if (menuPage == NativeMenuPage.Economy) RefreshEconomy();
            if (menuPage == NativeMenuPage.Leaderboard) RefreshLeaderboard("global");
        }

        private void ScrollModernDetails(int pixels)
        {
            modernDetailsScroll = Math.Max(0, Math.Min(modernDetailsMaxScroll, modernDetailsScroll + pixels));
            InvalidateMenuHitTargets();
            Invalidate();
        }

        private bool HandleModernMenuHit(MenuHitTarget hit)
        {
            if (hit.Kind == "notice") { modernNoticeOpen = !modernNoticeOpen; InvalidateMenuHitTargets(); return true; }
            if (hit.Kind == "textKey") { controllerTextIndex = hit.Data; ControllerTextSelect(); InvalidateMenuHitTargets(); return true; }
            if (hit.Kind == "cardBrowse") { SetMenuSelection(hit.Data + 1); return true; }
            if (hit.Kind == "section") { OpenMenuSection(hit.Data); return true; }
            if (hit.Kind == "menuBack") { BackMenuAction(); return true; }
            if (hit.Kind == "botStep")
            {
                if (menuPage == NativeMenuPage.LiteBots && hit.MenuItemIndex==menuIndex)
                    AdjustSelectedMenuValue(hit.Data);
                return true;
            }
            if (hit.Kind == "menuScroll") { MoveMenuLinear(hit.Data); return true; }
            if (hit.Kind == "releaseJump") { JumpPatch(hit.Data); return true; }
            if (hit.Kind == "detailScroll") { ScrollModernDetails(hit.Data); return true; }
            if (hit.Kind == "textCancel")
            {
                textEntryMode = TextEntryMode.None; textEntryValue = ""; pendingBindAction = "";
                InvalidateMenuHitTargets(); return true;
            }
            if (hit.Kind == "textAccept") { CompleteTextEntry(); InvalidateMenuHitTargets(); return true; }
            return false;
        }

        private void MenuText(Graphics g, string value, Rectangle rect, float size, Color color, bool bold = false, bool wrap = false)
        {
            StringFormat format = drawCache.Format(StringAlignment.Near, StringAlignment.Center,
                StringTrimming.EllipsisWord, wrap ? (StringFormatFlags)0 : StringFormatFlags.NoWrap);
            g.DrawString(value ?? "", MenuFont(size, bold), drawCache.Brush(color), rect, format);
        }

        private void MenuRule(Graphics g, int x, int y, int width)
        {
            g.FillRectangle(drawCache.Brush(Color.FromArgb(49, 55, 60)), x, y, width, 1);
        }

        private void DrawModernMenu(Graphics g)
        {
            bool before = modernMenuPaint;
            modernMenuPaint = true;
            try
            {
                string[] items = MenuItems();
                menuIndex = Math.Max(0, Math.Min(menuIndex, Math.Max(0, items.Length - 1)));
                if (modernDetailsPage != menuPage || modernDetailsSelection != menuIndex)
                {
                    modernDetailsPage = menuPage; modernDetailsSelection = menuIndex; modernDetailsScroll = 0;
                }
                g.FillRectangle(drawCache.Brush(Color.FromArgb(16, 19, 22)), 0, 0, RenderWidth, RenderHeight);
                g.FillRectangle(drawCache.Brush(Color.FromArgb(23, 27, 30)), 0, 0, RenderWidth, 86);
                g.FillRectangle(drawCache.Brush(MenuFocus),24,14,5,21);
                MenuText(g, "DEATH HAND LITE", new Rectangle(40, 8, 260, 32), 17, MenuInk, true);
                string identity = (string.IsNullOrWhiteSpace(profile.Username) ? "Choose a profile" : profile.Username)
                    + "   /   LV " + profile.DisplayLevel.ToString(CultureInfo.InvariantCulture);
                MenuText(g, identity, new Rectangle(RenderWidth - 340, 8, 316, 32), 10, MenuMuted);
                if (menuPage == NativeMenuPage.PatchHistory) { DrawPatchHistory(g); return; }
                int tabW = (RenderWidth - 48) / MenuSections.Length;
                for (int i = 0; i < MenuSections.Length; i++)
                {
                    Rectangle tab = new Rectangle(24 + i * tabW, 47, tabW - 8, 34);
                    if (i == MenuSection()) {
                        g.FillRectangle(drawCache.Brush(Color.FromArgb(31,48,46)),tab);
                        g.FillRectangle(drawCache.Brush(MenuFocus), tab.X, tab.Bottom - 3, tab.Width, 3);
                    }
                    MenuText(g, MenuSections[i], new Rectangle(tab.X+8,tab.Y,tab.Width-10,tab.Height), 10, i == MenuSection() ? MenuFocus : MenuMuted, true);
                    AddMenuHit(tab, -1, "section", i);
                }

                string heading = menuPage == NativeMenuPage.LiteResults ? "AFTER ACTION" : menuPage == NativeMenuPage.Main ? "OPERATIONS" :
                    menuPage == NativeMenuPage.LiteBots ? "BOT SETUP" :
                    menuPage == NativeMenuPage.Maps ? (ArenaSelectionActive?"ARENAS":"ZOMBIES") :
                    menuPage == NativeMenuPage.SplitScreen ? "SPLIT SCREEN" :
                    menuPage == NativeMenuPage.EconomyLedger ? "PUBLIC LEDGER" : MenuPageTitle(menuPage).ToUpperInvariant();
                MenuText(g, heading, new Rectangle(24, 94, items.Length > 6 ? 190 : 364, 32), heading.Length>13 ? 14 : 18, MenuInk, true);
                string connection = "OFFLINE   /   " + litePads + (litePads == 1 ? " CONTROLLER" : " CONTROLLERS");
                MenuText(g, connection, new Rectangle(430, 98, RenderWidth - 454, 26), 9, onlineReady ? MenuFocus : MenuMuted);

                int listWidth = Math.Min(346, RenderWidth * 38 / 100);
                Rectangle list = new Rectangle(24, 141, listWidth, RenderHeight - 236);
                int rowHeight = ReleaseUiTextScale>1.1 ? 46 : 42;
                int rows = Math.Max(1, list.Height / rowHeight);
                int start = StableMenuScrollStart(items.Length, rows);
                for (int r = 0; r < rows && start + r < items.Length; r++)
                {
                    int index = start + r;
                    Rectangle row = new Rectangle(list.X, list.Y + r * rowHeight, list.Width - 8, rowHeight - 4);
                    bool selected = index == menuIndex;
                    bool equipped=menuPage==NativeMenuPage.Maps && items[index].StartsWith("Selected ",StringComparison.Ordinal);
                    g.FillRectangle(drawCache.Brush(selected ? MenuFocus : Color.FromArgb(28,33,37)), row);
                    string label=ModernActionLabel(items[index]);
                    if(menuPage==NativeMenuPage.Maps) {
                        if (equipped) label=label.Substring(9);
                        else if (label.StartsWith("Select ",StringComparison.Ordinal)) label=label.Substring(7);
                        if (label=="Start Selected") label=splitScreenActive ? "Start split screen" : "Start survival";
                    }
                    if (menuPage==NativeMenuPage.Maps && label==mapOptions[0].Name) label="Facility Bunker";
                    Color ink=selected ? Color.FromArgb(10,29,26) : equipped ? MenuGold : MenuInk;
                    int marker=equipped?75:0;
                    MenuText(g,label,new Rectangle(row.X+14,row.Y+1,row.Width-26-marker,row.Height-2),
                        10.5f,ink,selected||equipped||IsPrimaryMenuAction(items[index]),true);
                    if(equipped) MenuText(g,"ACTIVE",new Rectangle(row.Right-marker+4,row.Y,marker-6,row.Height),8,ink,true);
                    AddMenuHit(row, index, "menu", 0);
                }
                if (items.Length>rows) {
                    int track=rows*rowHeight-4;
                    int thumb=Math.Max(10,track*rows/items.Length);
                    g.FillRectangle(drawCache.Brush(Color.FromArgb(55,63,67)),list.Right-4,list.Top,3,track);
                    g.FillRectangle(drawCache.Brush(MenuFocus),list.Right-4,list.Top+start*(track-thumb)/(items.Length-rows),3,thumb);
                    MenuText(g, (menuIndex+1)+" / "+items.Length,new Rectangle(list.Right-153,98,78,26),9,MenuMuted);
                    DrawModernSmallAction(g,new Rectangle(list.Right-62,99,28,24),"\u25B2","menuScroll",-rows);
                    DrawModernSmallAction(g,new Rectangle(list.Right-28,99,28,24),"\u25BC","menuScroll",rows);
                }
                g.FillRectangle(drawCache.Brush(Color.FromArgb(49, 55, 60)), list.Right + 11, 141, 1, RenderHeight - 230);

                modernDetailsViewport = new Rectangle(list.Right + 36, 141, RenderWidth - list.Right - 70, RenderHeight - 236);
                DrawModernMenuContent(g, modernDetailsViewport, items.Length == 0 ? "" : items[menuIndex]);

                int footerY = RenderHeight - 64;
                if (!string.IsNullOrWhiteSpace(menuStatus))
                {
                    Rectangle status = new Rectangle(24, footerY - 28, RenderWidth - 48, 24);
                    MenuText(g, menuStatus, status, 9, MenuFocus);
                    AddMenuHit(status, -1, "notice", 0);
                }
                MenuRule(g, 24, footerY, RenderWidth - 48);
                DrawModernFooter(g, new Rectangle(24, footerY + 9, RenderWidth - 48, 34));
                if (IsEconomyMenuPage(menuPage) && textEntryMode == TextEntryMode.None && !modernNoticeOpen)
                    DrawLiteAchievementToast(g, profile, new Rectangle(list.Right + 26, 0, RenderWidth - list.Right - 46, footerY + 7));
                if (textEntryMode != TextEntryMode.None) DrawModernTextEntry(g);
                else if (modernNoticeOpen) DrawModernNotice(g);
            }
            finally { modernMenuPaint = before; }
        }

        private static string ModernActionLabel(string item)
        {
            if (item.StartsWith("Bind ", StringComparison.Ordinal)) return item.Substring(5);
            if (item == "Refresh Mining Farm") return "Refresh balances";
            if (item == "Sync SQL Blocks" || item == "Sync JSON Blocks") return "Sync mining blocks";
            if (item == "Zombies") return "Horde Survival";
            if (item=="Start Horde with Bots") return "Start with bots";
            if (item=="Arena: Dead Signal Facility") return "Arena: Facility Bunker";
            return item;
        }

        private void DrawModernSmallAction(Graphics g, Rectangle rect, string label, string kind, int data)
        {
            g.FillRectangle(drawCache.Brush(Color.FromArgb(39, 45, 49)), rect);
            MenuText(g, label, new Rectangle(rect.X + 9, rect.Y, rect.Width - 12, rect.Height), 10, MenuInk, true);
            AddMenuHit(rect, -1, kind, data);
        }

        private void DrawModernFooter(Graphics g, Rectangle rect)
        {
            bool controller = ControllerUsable() && modernControllerHints;
            string[] keys = controller ? new[] { "A", "B", "LT/RT", "RS", "Y", "X" } : new[] { "ENTER", "ESC", "Q/E", "WHEEL", "Y", "F1" };
            string[] labels = { "Select", "Back", "Sections", "Details", "Controls", "Status" };
            int cell = rect.Width / keys.Length;
            for (int i = 0; i < keys.Length; i++)
            {
                Rectangle r = new Rectangle(rect.X + i * cell, rect.Y, cell - 8, rect.Height);
                int keyW = controller ? (i == 2 ? 50 : 32) : 46;
                if (controller && i == 2) {
                    DrawInputPromptIcon(g,new Rectangle(r.X,r.Y+5,24,24),"LT","input_controller_lt",MenuFocus);
                    DrawInputPromptIcon(g,new Rectangle(r.X+26,r.Y+5,24,24),"RT","input_controller_rt",MenuFocus);
                }
                else if (controller && i != 3)
                    DrawInputPromptIcon(g, new Rectangle(r.X, r.Y + 2, 30, 30), keys[i], "input_controller_"+keys[i].ToLowerInvariant(), MenuFocus);
                else
                {
                    g.DrawRectangle(drawCache.Pen(Color.FromArgb(88, 100, 105), 1), r.X, r.Y + 6, keyW, 22);
                    MenuText(g, keys[i], new Rectangle(r.X + 4, r.Y + 6, keyW - 4, 22), 8, MenuInk, true);
                }
                MenuText(g, labels[i], new Rectangle(r.X + keyW + 8, r.Y, r.Width - keyW - 8, r.Height), 9, MenuMuted);
                if (i == 0) AddMenuHit(r, menuIndex, "menu", 0);
                if (i == 1) AddMenuHit(r, -1, "menuBack", 0);
                if (i == 4) AddMenuHit(r, -1, "controls", 0);
                if (i == 5) AddMenuHit(r, -1, "notice", 0);
            }
        }

        private void DrawModernMenuContent(Graphics g, Rectangle rect, string action)
        {
            modernDetailsMaxScroll = 0;
            if (menuPage == NativeMenuPage.LiteResults) { DrawLiteResult(g, rect); return; }
            if(menuPage==NativeMenuPage.Maps) {DrawOperation(g,rect,action);return;}
            if(menuPage==NativeMenuPage.LiteBots) {DrawCrewSetting(g,rect,action);return;}
            if (IsClassPage(menuPage)) { DrawCombatClassDetails(g, rect); return; }
            if (menuPage == NativeMenuPage.Main || menuPage == NativeMenuPage.Pause)
            {
                DrawModernOverview(g, rect, action); return;
            }
            if (menuPage == NativeMenuPage.Profile) { DrawModernProfile(g, rect); return; }
            if (menuPage == NativeMenuPage.SplitScreen) { DrawModernSplitSetup(g, rect); return; }
            if (menuPage == NativeMenuPage.Profiles) { DrawModernProfileChoice(g, rect, action); return; }
            if (menuPage == NativeMenuPage.Settings || menuPage == NativeMenuPage.Controls)
            {
                DrawModernSetting(g, rect, action); return;
            }
            if(menuPage==NativeMenuPage.Deathmatch) {
                MenuText(g,LiteMatchRules[liteMatchRule],new Rectangle(rect.X,rect.Y,rect.Width,36),19,MenuInk,true);
                MenuText(g,MatchTargetText(),new Rectangle(rect.X,rect.Y+40,rect.Width,24),11,MenuGold,true);
                var map=CurrentMap();
                var picture=OperationPreview(map);
                var frame=new Rectangle(rect.X,rect.Y+74,rect.Width,Math.Max(12,rect.Height-164));
                g.FillRectangle(drawCache.Brush(Color.FromArgb(27,36,40)),frame);
                if(picture!=null) g.DrawImage(picture,FitImage(frame,picture.Width,picture.Height));
                MenuText(g,map.Name+"    /    "+LiteDeathmatchCount()+" bots",new Rectangle(rect.X,rect.Bottom-80,rect.Width,28),12,MenuFocus,true);
                MenuText(g,DeathmatchLoadoutLabel(),new Rectangle(rect.X,rect.Bottom-48,rect.Width,44),10,MenuInk,false,true);
                return;
            }
            if (menuPage == NativeMenuPage.DeathmatchLoadout)
            {
                DrawModernLoadout(g, rect); return;
            }


            // Long records keep their full data, but only visible pixels and hit targets reach the screen.
            int height = Math.Max(rect.Height, ModernDetailHeight());
            modernDetailsMaxScroll = Math.Max(0, height - rect.Height);
            modernDetailsScroll = Math.Min(modernDetailsScroll, modernDetailsMaxScroll);
            int firstHit = menuHitTargets.Count;
            GraphicsState state = g.Save();
            try
            {
                g.SetClip(rect, CombineMode.Intersect);
                Rectangle contentRect = new Rectangle(rect.X, rect.Y - modernDetailsScroll, rect.Width - 12, height);
                if (menuPage == NativeMenuPage.LiteAchievements) DrawLiteAchievements(g, contentRect);
                else if (menuPage == NativeMenuPage.Economy) DrawModernFarm(g, contentRect);
                else if (menuPage == NativeMenuPage.EconomyCards || menuPage == NativeMenuPage.EconomyCardShop) DrawModernCardCollection(g, contentRect);
                else DrawMenuDetails(g, contentRect, MenuFont(9.5f), drawCache.Brush(MenuInk), drawCache.Brush(MenuMuted),
                    drawCache.Brush(MenuFocus), drawCache.Brush(Color.FromArgb(117, 211, 232)));
            }
            finally { g.Restore(state); }
            for (int i = menuHitTargets.Count - 1; i >= firstHit; i--)
            {
                MenuHitTarget hit = menuHitTargets[i];
                Rectangle clipped = Rectangle.Intersect(hit.Rect, rect);
                if (clipped.Width <= 0 || clipped.Height <= 0) menuHitTargets.RemoveAt(i);
                else menuHitTargets[i] = new MenuHitTarget(clipped, hit.MenuItemIndex, hit.Kind, hit.Data);
            }
            if (modernDetailsMaxScroll > 0)
            {
                int track = rect.Height - 62;
                int thumb = Math.Max(20, track * rect.Height / height);
                int top = rect.Y + 30 + (track - thumb) * modernDetailsScroll / modernDetailsMaxScroll;
                g.FillRectangle(drawCache.Brush(Color.FromArgb(49, 55, 60)), rect.Right + 5, rect.Y + 30, 3, track);
                g.FillRectangle(drawCache.Brush(MenuFocus), rect.Right + 5, top, 3, thumb);
                DrawModernSmallAction(g, new Rectangle(rect.Right - 5, rect.Y, 26, 24), "^", "detailScroll", -120);
                DrawModernSmallAction(g, new Rectangle(rect.Right - 5, rect.Bottom - 24, 26, 24), "v", "detailScroll", 120);
            }
        }

        private int ModernDetailHeight()
        {
            if (menuPage == NativeMenuPage.LiteAchievements) return 30 + LiteAchievements.Catalog.Length * 47;
            if (menuPage == NativeMenuPage.Lobby) return Math.Max(350, 245 + online.Players.Count * 32);
            if (menuPage == NativeMenuPage.Leaderboard) return 130 + Math.Min(LeaderboardPageSize, online.Leaderboard.Count) * 44;
            if (menuPage == NativeMenuPage.Friends) return 140 + online.Friends.Count * 35;
            if (menuPage == NativeMenuPage.LeaderboardPlayer)
                return 390 + online.PlayerRuns.Count * 42 + online.LeaderboardPlayer.Achievements.Count * 41;
            if (menuPage == NativeMenuPage.EconomyLedger) return 140 + (online.Economy == null ? 0 : online.Economy.PublicLedger.Count * 44);
            if (menuPage == NativeMenuPage.Economy) return 560;
            if (menuPage == NativeMenuPage.EconomyCardShop) return 320;
            if (menuPage == NativeMenuPage.EconomyCards)
            {
                NativeEconomyState e = online.Economy ?? new NativeEconomyState();
                int selected = SelectedOwnedCardIndex(e);
                NativeCardStackInfo stack = StackForSelectedCard(BuildOwnedCardStacks(e.Cards), selected >= 0 ? e.Cards[selected] : null);
                return stack == null ? 320 : 375 + stack.Cards.Count * 32;
            }
            NativeEconomyState economy = online.Economy ?? new NativeEconomyState();
            if (menuPage == NativeMenuPage.EconomyMinerShop) return 145 + economy.MinerCatalog.Count * 38;
            if (menuPage == NativeMenuPage.EconomyMiners) return 140 + economy.Miners.Count * 38;
            if (menuPage == NativeMenuPage.EconomyMarketplace) return 295 + economy.CardListings.Count * 66 + economy.MinerListings.Count * 38;
            if (IsEconomySubPage(menuPage)) return 550;
            if (menuPage == NativeMenuPage.ExplorationSmp) return 430;
            return 350;
        }

        // Generate the two small floor plans once; never load a map into the active run for a preview.
        private Bitmap OperationPreview(MapOption map)
        {
            Bitmap layout;
            if(LiteArenaPack.IsAdded(map.Id)) return assets["arenaPreview_"+map.Id];
            if(operationLayouts.TryGetValue(map.Id,out layout)) return layout;
            NativeContent plan=content!=null && content.MapId==map.Id ? content : NativeContent.Load(map.Id);
            layout=new Bitmap(plan.MapW,plan.MapH);
            for(int y=0;y<plan.MapH;y++)
                for(int x=0;x<plan.MapW;x++)
                    layout.SetPixel(x,y,plan.BaseMap[x,y]==0 ? Color.FromArgb(134,177,174) : Color.FromArgb(27,36,40));
            operationLayouts.Add(map.Id,layout);
            return layout;
        }

        private void DrawOperation(Graphics g,Rectangle r,string action)
        {
            bool picker=menuPage==NativeMenuPage.Maps;
            bool dm=picker?ArenaSelectionActive:action=="Deathmatch";
            int index=dm && arenaMapIndex>=0 ? arenaMapIndex:selectedMapIndex;
            if(!dm) index=Math.Min(index,1);
            int chosen=index;
            if(picker) for(int i=0;i<SelectableMapCount;i++) if(MapChoiceLabel(i)==action) index=i;
            var map=mapOptions[index];
            if(!picker) MenuText(g,ModernActionLabel(action),new Rectangle(r.X,r.Y,r.Width,34),20,MenuInk,true);
            int top=r.Y+(picker?0:42);
            MenuText(g,(index==chosen?"ACTIVE   /   ":"PREVIEW   /   ")+(dm?LiteMatchRules[liteMatchRule].ToUpperInvariant():"SURVIVAL"),
                new Rectangle(r.X,top,r.Width,20),9,index==chosen?MenuGold:MenuFocus,true);
            MenuText(g,index==0?"Facility Bunker":map.Name,new Rectangle(r.X,top+21,r.Width,36),19,MenuInk,true);
            var image=OperationPreview(map);
            Rectangle frame=new Rectangle(r.X,top+65,r.Width,r.Bottom-top-118);
            g.FillRectangle(drawCache.Brush(Color.FromArgb(27,36,40)),frame);
            if(image!=null && frame.Height>0) {
                Rectangle fit=FitImage(frame,image.Width,image.Height);
                g.DrawImage(image,fit);
            }
            string summary=map.Id=="bunker"?"Operations Core  /  Generator Bay  /  Loading Dock":
                map.Id=="colditz"?"Courtyard  /  Chapel  /  Gatehouse":map.Subtitle+"   /   "+map.Description;
            MenuText(g,summary,new Rectangle(r.X,r.Bottom-48,r.Width,46),10,MenuMuted,false,true);
        }

        private void DrawCrewSetting(Graphics g,Rectangle r,string action)
        {
            MenuText(g,"SURVIVAL",new Rectangle(r.X,r.Y,r.Width/2,20),9,MenuFocus,true);
            MenuText(g,"DEATHMATCH",new Rectangle(r.X+r.Width/2,r.Y,r.Width/2,20),9,MenuFocus,true);
            MenuText(g,hordeBotCount+" / 3",new Rectangle(r.X,r.Y+21,r.Width/2,46),24,MenuInk,true);
            MenuText(g,LiteDeathmatchCount()+" / "+(splitScreenActive?"10":"11"),
                new Rectangle(r.X+r.Width/2,r.Y+21,r.Width/2,46),24,MenuInk,true);
            MenuRule(g,r.X,r.Y+84,r.Width);
            MenuText(g,action,new Rectangle(r.X,r.Y+101,r.Width,50),17,MenuInk,true,true);
            if(action!="Back") {
                for(int step=-1;step<=1;step+=2) {
                    var key=new Rectangle(r.X+(step==1?84:0),r.Y+162,72,42);
                    g.FillRectangle(drawCache.Brush(Color.FromArgb(39,55,54)),key);
                    MenuText(g,step==1?"+":"-",new Rectangle(key.X+28,key.Y,38,42),18,MenuFocus,true);
                    AddMenuHit(key,menuIndex,"botStep",step);
                }
            }
            MenuText(g,"SKILL   /   "+LiteSkills[liteSkill].ToUpperInvariant(),new Rectangle(r.X,r.Bottom-54,r.Width,22),10,MenuGold,true);
            MenuText(g,"Revives: "+(liteBotRevive?"On":"Off")+"     Loot: "+(liteBotPickups?"On":"Off"),
                new Rectangle(r.X,r.Bottom-28,r.Width,26),10,MenuMuted);
        }

        private void DrawModernOverview(Graphics g, Rectangle rect, string action)
        {
            if(!gameOver && menuPage==NativeMenuPage.Main && (action=="Zombies" || action=="Deathmatch")) {
                DrawOperation(g,rect,action);return;
            }
            MenuText(g, gameOver ? "RUN COMPLETE" : menuPage == NativeMenuPage.Pause ? "MATCH PAUSED" : "READY FOR DEPLOYMENT",
                new Rectangle(rect.X, rect.Y, rect.Width, 22), 9, MenuFocus, true);
            MenuText(g, ModernActionLabel(action), new Rectangle(rect.X, rect.Y + 26, rect.Width, 62), 24, MenuInk, true, true);
            string detail = action == "What's New" ? "Release notes for Windows and Android, newest first."
                : gameOver || menuPage == NativeMenuPage.Pause ? CurrentMap().Name + "\nWave " + wave + "   /   " + score + " score   /   " + kills + " kills"
                : action == "Zombies" || action == "Deathmatch" || action == "Mining Farm" || action == "Exploration SMP" ? ModeTileSubtitle(action)
                : action=="Bot Setup" ? hordeBotCount+" survival allies    /    "+liteDeathmatchBots+" multiplayer bots"
                : action=="Split Screen" ? Math.Min(2,litePads)+" / 2 controllers connected"
                : action=="Competitive Zombies" ? "Highest unspent point balance wins."
                : action == "Quickplay Duo" ? "Find a teammate. Deploy together after the match countdown."
                : action == "Lobby" || action == "Friends" ? "Your squad, invitations, and shared operations."
                : action == "Settings" || action == "Controls" ? "Input, audio, display, and connection preferences."
                : action == "Leaderboard" ? "Cumulative standings and player run history."
                : "Level " + profile.DisplayLevel + "   /   " + Profile.FormatXp(profile.DisplayTotalXp) + " XP";
            MenuText(g, detail, new Rectangle(rect.X, rect.Y + 95, rect.Width - 150, 90), 11, MenuMuted, false, true);
            if (action == "Mining Farm")
                DrawSpriteSheetFrame(g, "miningRigSheet", (int)(DateTime.UtcNow.TimeOfDay.TotalSeconds * 4) % 4,
                    new Rectangle(rect.Right - 160, rect.Y + 100, 155, 160));
            else DrawModernOperator(g, new Rectangle(rect.Right - 154, rect.Y + 91, 140, rect.Height - 105), profile.Character);
            MenuRule(g, rect.X, rect.Bottom - 82, rect.Width - 165);
            MenuText(g, CurrentMap().Name, new Rectangle(rect.X, rect.Bottom - 74, rect.Width - 170, 30), 11, MenuInk, true);
            MenuText(g, "LEVEL " + profile.DisplayLevel + "    CAREER KILLS " + profile.CareerKills,
                new Rectangle(rect.X, rect.Bottom - 39, rect.Width - 165, 32), 9, MenuFocus, true);
        }

        private void DrawModernOperator(Graphics g, Rectangle rect, int character)
        {
            if (!assets.Has("playerWeaponSheet")) return;
            Bitmap sheet = assets["playerWeaponSheet"];
            Rectangle source = PlayerWeaponSheetSource(sheet, character, 0, 0, true);
            Rectangle destination = FitImage(rect, source.Width, source.Height);
            DrawPlayerSheetFrame(g, sheet, destination, source);
        }

        private void DrawModernProfile(Graphics g, Rectangle rect)
        {
            MenuText(g, profile.Username, new Rectangle(rect.X, rect.Y, rect.Width, 32), 21, MenuInk, true);
            string[] labels = { "LEVEL", "TOTAL XP", "CAREER KILLS", "BEST SCORE", "BEST WAVE", "RUNS" };
            string[] values = { profile.DisplayLevel.ToString(), Profile.FormatXp(profile.DisplayTotalXp), profile.CareerKills.ToString(),
                profile.BestScore.ToString(), profile.BestWave.ToString(), profile.GamesPlayed.ToString() };
            for (int i = 0; i < labels.Length; i++)
            {
                int x = rect.X + (i % 3) * (rect.Width / 3);
                int y = rect.Y + 48 + (i / 3) * 61;
                MenuText(g, labels[i], new Rectangle(x, y, rect.Width / 3, 18), 8, MenuMuted, true);
                MenuText(g, values[i], new Rectangle(x, y + 20, rect.Width / 3, 30), 17, MenuInk, true);
            }
            int count = Math.Min(3, content.CharacterCount);
            for (int i = 0; i < count; i++)
            {
                Rectangle r = new Rectangle(rect.X + i * (rect.Width / 3), rect.Y + 183, rect.Width / 3 - 8, Math.Max(88, rect.Height - 185));
                if (i == profile.Character) g.FillRectangle(drawCache.Brush(Color.FromArgb(36, 48, 40)), r);
                DrawModernOperator(g, new Rectangle(r.X + 10, r.Y + 6, r.Width - 20, r.Height - 33), i);
                MenuText(g, CharacterPreviewName(i), new Rectangle(r.X + 5, r.Bottom - 26, r.Width - 10, 24), 9, MenuInk, true);
                AddMenuHit(r, -1, "character", i);
            }
        }

        private void DrawModernSplitSetup(Graphics g, Rectangle rect)
        {
            MenuText(g, CurrentMap().Name, new Rectangle(rect.X, rect.Y, rect.Width, 35), 19, MenuInk, true);
            MenuText(g, "PLAYER 1", new Rectangle(rect.X, rect.Y + 58, rect.Width, 22), 9, MenuFocus, true);
            MenuText(g, profile.Username + "   /   Level " + profile.DisplayLevel, new Rectangle(rect.X, rect.Y + 84, rect.Width, 32), 16, MenuInk, true);
            MenuText(g, profile.ControllerEnabled ? "Controller " + (profile.ControllerSlot + 1) : "Keyboard and mouse",
                new Rectangle(rect.X, rect.Y + 121, rect.Width, 24), 10, MenuMuted);
            MenuRule(g, rect.X, rect.Y + 160, rect.Width);
            MenuText(g, "PLAYER 2", new Rectangle(rect.X, rect.Y + 178, rect.Width, 22), 9, MenuFocus, true);
            MenuText(g, splitSecondProfile == null ? "Choose a second profile" : splitSecondProfile.Username + "   /   Level " + splitSecondProfile.DisplayLevel,
                new Rectangle(rect.X, rect.Y + 207, rect.Width, 40), 16, MenuInk, true, true);
            MenuText(g, splitScreenActive ? "Split screen enabled" : "Two controllers required",
                new Rectangle(rect.X, rect.Y + 266, rect.Width, 30), 11, MenuMuted);
        }

        private void DrawModernProfileChoice(Graphics g, Rectangle rect, string action)
        {
            List<ProfileSummary> summaries = CachedProfileSummaries();
            int index = ProfileChoiceIndex(summaries, action);
            MenuText(g, index < 0 ? "ACCOUNT ACCESS" : "PLAYER PROFILE", new Rectangle(rect.X, rect.Y, rect.Width, 22), 9, MenuFocus, true);
            if (index < 0)
            {
                MenuText(g, ModernActionLabel(action), new Rectangle(rect.X, rect.Y + 38, rect.Width, 65), 23, MenuInk, true, true);
                MenuText(g, "Local profiles", new Rectangle(rect.X, rect.Y + 122, rect.Width, 60), 11, MenuMuted, false, true);
                MenuText(g, summaries.Count + " available profiles", new Rectangle(rect.X, rect.Y + 220, rect.Width, 30), 11, MenuMuted);
                return;
            }
            ProfileSummary p = summaries[index];
            MenuText(g, p.Username, new Rectangle(rect.X, rect.Y + 34, rect.Width, 60), 25, MenuInk, true);
            MenuText(g, "LEVEL " + p.Level, new Rectangle(rect.X, rect.Y + 116, rect.Width, 34), 17, MenuFocus, true);
            MenuText(g, "Career kills   " + p.CareerKills + "\nBest score   " + p.BestScore + "\nBest wave   " + p.BestWave,
                new Rectangle(rect.X, rect.Y + 171, rect.Width, 99), 13, MenuInk, false, true);
        }

        private void DrawModernSetting(Graphics g, Rectangle rect, string action)
        {
            MenuText(g, menuPage == NativeMenuPage.Controls ? "KEYBOARD BINDING" : "PREFERENCES",
                new Rectangle(rect.X, rect.Y, rect.Width, 20), 9, MenuFocus, true);
            MenuText(g, ModernActionLabel(action), new Rectangle(rect.X, rect.Y + 32, rect.Width, 66), 21, MenuInk, true, true);
            if (menuPage == NativeMenuPage.Controls)
            {
                int bind = menuIndex - 1;
                if (bind >= 0 && bind < BindActionIds.Length)
                {
                    Rectangle key = new Rectangle(rect.X, rect.Y + 126, Math.Min(270, rect.Width), 64);
                    g.DrawRectangle(drawCache.Pen(MenuFocus, 1), key);
                    MenuText(g, KeyLabel(profile.BindingFor(BindActionIds[bind])), Rectangle.Inflate(key, -12, -2), 17, MenuInk, true);
                    AddMenuHit(key, -1, "bind", bind);
                }
                MenuText(g, "CONTROLLER", new Rectangle(rect.X, rect.Y + 213, rect.Width, 22), 9, MenuMuted, true);
                MenuText(g, "X  Use / reload     Y  Swap weapon\nB  Crouch     A  Jump     Y + B  Colditz heal",
                    new Rectangle(rect.X, rect.Y + 241, rect.Width, 57), 11, MenuInk, false, true);
                return;
            }
            string info = action.StartsWith("ADS:") ? "Toggle keeps sights raised until pressed again. Hold aims only while the button is held."
                : action.StartsWith("Display Mode:") ? Profile.DisplayModeLabel(profile.DisplayMode)
                : action.StartsWith("Display Resolution:") ? DisplayResolutionLabel()
                : action.StartsWith("Display:") ? SelectedDisplay().DeviceName
                : action.StartsWith("Renderer:") ? "OpenGL is the preferred renderer. Compatibility fallback remains available."
                : action.StartsWith("Split Quality:") ? "Controls split-screen rendering quality without changing single-player settings."
                : action.StartsWith("Controller:") ? ControllerModeLabel()
                : action.StartsWith("Voice:") ? "Voice mode: " + Profile.VoiceModeLabel(profile.VoiceMode)
                : action == "Set Server URL" || action == "Find LAN Servers" ? profile.ServerUrl
                : "Saved to this profile.";
            MenuText(g, info, new Rectangle(rect.X, rect.Y + 110, rect.Width, 72), 11, MenuMuted, false, true);
            if (action.StartsWith("Sensitivity:"))
                DrawProfileSlider(g, new Rectangle(rect.X, rect.Y + 202, rect.Width, 56), "Sensitivity", profile.Sensitivity, 0.45, 1.75, MenuFont(10));
            if (action.StartsWith("Mouse Accel:"))
                DrawProfileSlider(g, new Rectangle(rect.X, rect.Y + 202, rect.Width, 56), "Mouse Accel", profile.MouseAcceleration, 0, 1, MenuFont(10));
            MenuRule(g, rect.X, rect.Bottom - 36, rect.Width);
            MenuText(g, "Audio " + (audio.Enabled ? "on" : "off") + "   /   Volume " + audio.Volume + "   /   " + ("ADS " + profile.AimMode),
                new Rectangle(rect.X, rect.Bottom - 30, rect.Width, 26), 10, MenuMuted);
        }

        private void DrawModernLoadout(Graphics g, Rectangle rect)
        {
            int index = Math.Min(DeathmatchWeaponCount() - 1, menuIndex);
            if (index < 0) return;
            MenuText(g, DeathmatchSlotName(deathmatchPickingSlot).ToUpperInvariant(),
                new Rectangle(rect.X, rect.Y, rect.Width, 22), 9, MenuFocus, true);
            MenuText(g, RawDeathmatchWeaponName(index), new Rectangle(rect.X, rect.Y + 36, rect.Width, 58), 25, MenuInk, true, true);
            MenuText(g, DeathmatchWeaponPickerSummary(index), new Rectangle(rect.X, rect.Y + 113, rect.Width, 85), 12, MenuMuted, false, true);
            MenuRule(g, rect.X, rect.Y + 218, rect.Width);
            MenuText(g, IsDeathmatchWeaponUnlocked(index) ? "UNLOCKED" : "UNLOCKS AT LEVEL " + DeathmatchWeaponUnlockLevel(index),
                new Rectangle(rect.X, rect.Y + 228, rect.Width, 30), 12, IsDeathmatchWeaponUnlocked(index) ? MenuFocus : Color.FromArgb(237, 179, 103), true);
            MenuText(g, DeathmatchUnlockSummary(), new Rectangle(rect.X, rect.Y + 270, rect.Width, 44), 10, MenuMuted, false, true);
        }

        private void DrawModernFarm(Graphics g, Rectangle rect)
        {
            NativeEconomyState e = online.Economy ?? new NativeEconomyState();
            MenuText(g, "FARM OVERVIEW", new Rectangle(rect.X, rect.Y, rect.Width, 22), 9, MenuFocus, true);
            MenuText(g, e.Gold + " GOLD", new Rectangle(rect.X, rect.Y + 30, rect.Width, 44), 23, MenuInk, true);
            MenuText(g, e.ScorePoints + " SCORE POINTS    /    " + e.PersonalPower.ToString("0.##") + " POWER",
                new Rectangle(rect.X, rect.Y + 79, rect.Width, 25), 10, MenuMuted);
            DrawNativeMiningFarm(g, new Rectangle(rect.X, rect.Y + 117, rect.Width, 120), e, MenuFont(9));
            MenuText(g, "Next block  " + FormatCountdown(EconomyCountdownSeconds(e)) + "     Reward  " + e.NextRewardGold + " GOLD",
                new Rectangle(rect.X, rect.Y + 247, rect.Width, 28), 11, MenuFocus, true);
            MenuText(g, e.Miners.Count + " miners    /    " + e.Cards.Count + " cards    /    Catch-up: " + e.CatchupDue + " blocks",
                new Rectangle(rect.X, rect.Y + 281, rect.Width, 25), 10, MenuMuted);
            MenuRule(g, rect.X, rect.Y + 326, rect.Width);
            string[] stats = {
                "Mined  " + e.TotalMinedGold + " / " + e.TotalSupplyGold + " GOLD",
                "Pending miner pool  " + e.PendingFeeGold + " GOLD",
                "Your next fee share  " + e.NextFeeRewardGold + " GOLD",
                "Ledger entries  " + e.GoldLedgerEntries,
                "Card listings  " + e.CardListings.Count + "    Miner listings  " + e.MinerListings.Count,
                "Authority  " + (string.Equals(ClientEdition, "local", StringComparison.Ordinal) ? "Local JSON" : e.SqlLedgerVerified ? "SQL verified" : "SQL server unavailable")
            };
            for (int i = 0; i < stats.Length; i++)
                MenuText(g, stats[i], new Rectangle(rect.X, rect.Y + 341 + i * 30, rect.Width, 28), 10, MenuMuted);
        }

        private void DrawModernCardCollection(Graphics g, Rectangle rect)
        {
            NativeEconomyState economy = online.Economy ?? new NativeEconomyState();
            bool owned = menuPage == NativeMenuPage.EconomyCards;
            List<NativeCardInfo> cards = owned ? economy.Cards : economy.CardCatalog;
            if (cards.Count == 0)
            {
                MenuText(g, owned ? "Your collection is empty" : "No releases loaded",
                    new Rectangle(rect.X, rect.Y, rect.Width, 50), 21, MenuInk, true);
                MenuText(g, owned ? "Trading cards appear here after purchase or transfer." : "Refresh balances to load the game marketplace.",
                    new Rectangle(rect.X, rect.Y + 62, rect.Width, 74), 11, MenuMuted, false, true);
                return;
            }
            int index = owned ? SelectedOwnedCardIndex(economy) : Math.Max(0, Math.Min(cards.Count - 1, menuIndex - 1));
            NativeCardInfo card = cards[index];
            int artWidth = Math.Min(186, rect.Width * 40 / 100);
            Rectangle art = new Rectangle(rect.X, rect.Y + 8, artWidth, 249);
            DrawCardArt(g, card, art);
            int x = art.Right + 24, width = rect.Right - x;
            MenuText(g, (card.Rarity ?? "").ToUpperInvariant(), new Rectangle(x, rect.Y, width, 24), 9, RarityColor(card.Rarity), true);
            MenuText(g, card.Name, new Rectangle(x, rect.Y + 34, width, 72), 23, MenuInk, true, true);
            MenuText(g, owned ? "SERIAL " + ShortCardSerial(card) : card.Remaining + " / " + card.TotalSupply + " REMAINING",
                new Rectangle(x, rect.Y + 113, width, 28), 11, MenuFocus, true);
            MenuText(g, owned ? (card.Equipped ? "Equipped" : card.Listed ? "Listed for sale" : "In collection") :
                CardBuyerTotalGold(card) + " GOLD\nIncludes " + CardFeeGold(card) + " GOLD fee",
                new Rectangle(x, rect.Y + 150, width, 54), 11, MenuInk, false, true);
            MenuText(g, card.Description, new Rectangle(x, rect.Y + 212, width, 67), 10, MenuMuted, false, true);
            DrawModernSmallAction(g, new Rectangle(rect.X, rect.Y + 282, 84, 30), "Previous", "cardBrowse", (index + cards.Count - 1) % cards.Count);
            DrawModernSmallAction(g, new Rectangle(rect.X + 94, rect.Y + 282, 84, 30), "Next", "cardBrowse", (index + 1) % cards.Count);
            if (owned)
            {
                NativeCardStackInfo stack = StackForSelectedCard(BuildOwnedCardStacks(cards), card);
                MenuText(g, stack.Name + "   /   " + stack.Cards.Count + " owned", new Rectangle(rect.X, rect.Y + 330, rect.Width, 26), 12, MenuInk, true);
                int y = rect.Y + 367;
                for (int i = 0; i < stack.Cards.Count; i++)
                {
                    NativeCardInfo serial = stack.Cards[i];
                    Rectangle row = new Rectangle(rect.X, y, rect.Width - 10, 28);
                    if (row.IntersectsWith(modernDetailsViewport))
                    {
                        MenuText(g, ShortCardSerial(serial) + (serial.Equipped ? "   EQUIPPED" : serial.Listed ? "   LISTED" : ""),
                            row, 10, serial == card ? MenuFocus : MenuMuted, serial == card);
                        AddMenuHit(row, -1, "cardBrowse", cards.IndexOf(serial));
                    }
                    y += 32;
                }
            }
        }

        private void DrawModernNotice(Graphics g)
        {
            menuHitTargets.Clear();
            g.FillRectangle(drawCache.Brush(Color.FromArgb(230, 5, 7, 9)), 0, 0, RenderWidth, RenderHeight);
            Rectangle r = new Rectangle(150, 110, RenderWidth - 300, RenderHeight - 220);
            g.FillRectangle(drawCache.Brush(Color.FromArgb(27, 32, 36)), r);
            MenuText(g, "STATUS", new Rectangle(r.X + 20, r.Y + 12, r.Width - 40, 36), 18, MenuInk, true);
            MenuText(g, string.IsNullOrWhiteSpace(menuStatus) ? onlineMessage : menuStatus,
                new Rectangle(r.X + 20, r.Y + 63, r.Width - 40, r.Height - 131), 12, MenuInk, false, true);
            DrawModernSmallAction(g, new Rectangle(r.Right - 124, r.Bottom - 50, 104, 32), "Close", "notice", 0);
        }

        private void DrawModernTextKeyboard(Graphics g, Rectangle rect)
        {
            string[] commands = { "SPACE", "DEL", "DONE", "BACK" };
            int total = ControllerTextCharacters.Length + commands.Length;
            int cols = ControllerTextColumns;
            int rows = (total + cols - 1) / cols;
            int cellWidth = rect.Width / cols;
            int cellHeight = (rect.Height - 24) / rows;
            MenuText(g, "A Type     X Delete     Y Confirm     B Cancel", new Rectangle(rect.X, rect.Y, rect.Width, 20), 9, MenuMuted);
            for (int i = 0; i < total; i++)
            {
                Rectangle cell = new Rectangle(rect.X + i % cols * cellWidth, rect.Y + 24 + i / cols * cellHeight, cellWidth - 3, cellHeight - 2);
                bool selected = i == controllerTextIndex;
                g.FillRectangle(drawCache.Brush(selected ? MenuFocus : Color.FromArgb(40, 47, 52)), cell);
                string label = i < ControllerTextCharacters.Length ? ControllerTextCharacters[i].ToString() : commands[i - ControllerTextCharacters.Length];
                MenuText(g, label, Rectangle.Inflate(cell, -4, 0), 8, selected ? Color.FromArgb(15, 23, 17) : MenuInk, true);
                AddMenuHit(cell, -1, "textKey", i);
            }
        }

        private void DrawModernTextEntry(Graphics g)
        {
            menuHitTargets.Clear();
            g.FillRectangle(drawCache.Brush(Color.FromArgb(220, 5, 7, 9)), 0, 0, RenderWidth, RenderHeight);
            bool keyboard = ControllerUsable() && textEntryMode != TextEntryMode.KeyBinding;
            int height = keyboard ? 378 : 218;
            Rectangle dialog = new Rectangle((RenderWidth - 600) / 2, (RenderHeight - height) / 2, 600, height);
            g.FillRectangle(drawCache.Brush(Color.FromArgb(27, 32, 36)), dialog);
            g.FillRectangle(drawCache.Brush(MenuFocus), dialog.X, dialog.Y, dialog.Width, 3);
            MenuText(g, TextEntryPrompt(), new Rectangle(dialog.X + 24, dialog.Y + 18, dialog.Width - 48, 36), 19, MenuInk, true);
            Rectangle entry = new Rectangle(dialog.X + 24, dialog.Y + 71, dialog.Width - 48, 50);
            g.FillRectangle(drawCache.Brush(Color.FromArgb(12, 16, 19)), entry);
            MenuText(g, textEntryMode == TextEntryMode.KeyBinding ? "Press a key..." : LiteVisibleEntry + "|",
                new Rectangle(entry.X + 12, entry.Y + 3, entry.Width - 24, entry.Height - 6), 12, MenuInk, false, true);
            if (keyboard)
                DrawModernTextKeyboard(g, new Rectangle(dialog.X + 24, entry.Bottom + 12, dialog.Width - 48, 186));
            DrawModernSmallAction(g, new Rectangle(dialog.X + 24, dialog.Bottom - 52, 120, 32), "Cancel", "textCancel", 0);
            if (textEntryMode != TextEntryMode.KeyBinding)
                DrawModernSmallAction(g, new Rectangle(dialog.Right - 144, dialog.Bottom - 52, 120, 32), "Confirm", "textAccept", 0);
        }
    }
}
