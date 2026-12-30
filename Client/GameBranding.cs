using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;

namespace DeadSignalNative
{
    internal sealed partial class GameForm
    {
        private const string LiteRelease = NativeServerClient.ProtocolVersion + "+20261230T021239Z";
        private const int GameBrandingFooterHeight = 24;
        private const string GameDeveloperCredit = "Developed by Joseph Leo Hickey III (JLH3)";
        private const string GamePublisherCredit = "Published by Melodium House";
        private NativeMenuPage creditsReturnPage = NativeMenuPage.Main;
        private int creditsReturnIndex;
        private string creditsReturnStatus = "";

        private static string GameBrandingLabel
        {
            get { return "Death Hand Lite " + LiteRelease + " by Melodium House"; }
        }

        private string[] MenuItems()
        {
            if (IsReleaseInfoPage()) return new[] { "Back" };
            string[] original = GameMenuItemsWithoutCredits();
            if (menuPage != NativeMenuPage.Main && menuPage != NativeMenuPage.Pause &&
                menuPage != NativeMenuPage.Profiles && menuPage != NativeMenuPage.Profile &&
                menuPage != NativeMenuPage.Settings) return original;
            List<string> items = new List<string>(original);
            int index = items.IndexOf("Back");
            if (index < 0) index = items.IndexOf("Exit Game");
            items.InsertRange(index < 0 ? items.Count : index, new[] { "Credits", "What's New" });
            if (LiteOffline.Enabled)
            {
                if (menuPage == NativeMenuPage.Profile)
                    items.Insert(0, System.IO.File.Exists(LitePinPath(profile)) ? "Remove Access PIN" : "Set Access PIN");
                items.RemoveAll(item => item == "Find LAN Servers" || item == "Set Server URL" || item == "Set Server Code" ||
                    (liteRustHosted && (item.StartsWith("Renderer:") || item.StartsWith("Render Scale:") || item.StartsWith("Display:"))) ||
                    item.StartsWith("Voice:") || item == "Server Account" || item == "Import Connection Profile" || item == "Export Connection Profile");
                return items.ToArray();
            }
            if (menuPage == NativeMenuPage.Main || menuPage == NativeMenuPage.Profiles ||
                menuPage == NativeMenuPage.Profile || menuPage == NativeMenuPage.Settings)
                items.Insert(Math.Max(0, items.IndexOf("Credits")), "Server Account");
            if (!items.Contains("How to Play")) items.Insert(Math.Max(0, items.IndexOf("Credits")), "How to Play");
            if (menuPage == NativeMenuPage.Profiles || menuPage == NativeMenuPage.Profile || menuPage == NativeMenuPage.Settings) {
                items.Insert(Math.Max(0, items.IndexOf("Credits")), "Export Connection Profile");
                items.Insert(Math.Max(0, items.IndexOf("Credits")), "Import Connection Profile");
            }
            return items.ToArray();
        }

        private bool IsReleaseInfoPage()
        {
            return menuPage == NativeMenuPage.Credits || menuPage == NativeMenuPage.PatchHistory;
        }

        private void OpenGameCredits(bool history = false)
        {
            if (IsReleaseInfoPage()) return;
            creditsReturnPage = menuPage;
            creditsReturnIndex = menuIndex;
            creditsReturnStatus = menuStatus;
            menuPage = history ? NativeMenuPage.PatchHistory : NativeMenuPage.Credits;
            modernDetailsScroll = 0;
            menuIndex = 0;
            menuStatus = "";
            modernNoticeOpen = false;
            InvalidateMenuHitTargets();
            EnterMenuMode();
            Invalidate();
        }

        private bool BackGameCredits()
        {
            if (!IsReleaseInfoPage()) return false;
            menuPage = creditsReturnPage;
            menuIndex = Math.Max(0, Math.Min(creditsReturnIndex, MenuItems().Length - 1));
            menuStatus = creditsReturnStatus;
            InvalidateMenuHitTargets();
            Invalidate();
            return true;
        }

        private void DrawGameMenuTitle(Graphics g)
        {
            Rectangle title = new Rectangle(24, 8, 230, 32);
            Color background = Color.FromArgb(23, 27, 30);
            Color ink = MenuInk;
            int dimAlpha = textEntryMode != TextEntryMode.None ? 220 : modernNoticeOpen ? 230 : 0;
            if (dimAlpha > 0)
            {
                // Keep the existing modal's header dimming when replacing the legacy title.
                background = Blend(background, Color.FromArgb(5, 7, 9), dimAlpha / 255.0);
                ink = Blend(ink, Color.FromArgb(5, 7, 9), dimAlpha / 255.0);
            }
            g.FillRectangle(drawCache.Brush(background), title);
            MenuText(g, "DEATH HAND LITE", title, 17, ink, true);
        }

        private void DrawGameCredits(Graphics g, Rectangle rect)
        {
            MenuText(g, "DEATH HAND LITE", new Rectangle(rect.X, rect.Y + 6, rect.Width, 48), 25, MenuInk, true);
            MenuText(g, "Version " + LiteRelease + "  /  In Development",
                new Rectangle(rect.X, rect.Y + 60, rect.Width, 28), 10, MenuMuted);
            MenuRule(g, rect.X, rect.Y + 104, rect.Width);
            MenuText(g, GameDeveloperCredit,
                new Rectangle(rect.X, rect.Y + 123, rect.Width, 64), 15, MenuInk, true, true);
            MenuText(g, GamePublisherCredit,
                new Rectangle(rect.X, rect.Y + 203, rect.Width, 56), 14, MenuFocus, true, true);
            MenuText(g, "MelodiumHouse.com", new Rectangle(rect.X, rect.Y + 266, rect.Width, 32), 12, MenuInk);
        }

        private Rectangle GameBrandingFooterBounds()
        {
            Size clientSize = ClientSize;
            return new Rectangle(0, Math.Max(0, clientSize.Height - GameBrandingFooterHeight),
                clientSize.Width, Math.Min(GameBrandingFooterHeight, clientSize.Height));
        }

        private void DrawGameBrandingFooter(Graphics g)
        {
            Rectangle footer = GameBrandingFooterBounds();
            if (footer.Width <= 0 || footer.Height <= 0 || drawCache == null) return;
            GraphicsState state = g.Save();
            try
            {
                g.ResetTransform();
                g.SetClip(footer);
                g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
                g.FillRectangle(drawCache.Brush(Color.FromArgb(12, 15, 17)), footer);
                g.FillRectangle(drawCache.Brush(Color.FromArgb(42, 49, 53)), footer.X, footer.Y, footer.Width, 1);
                Font font = MenuFont(8.5f);
                StringFormat near = drawCache.Format(StringAlignment.Near, StringAlignment.Center,
                    StringTrimming.EllipsisCharacter, StringFormatFlags.NoWrap);
                StringFormat far = drawCache.Format(StringAlignment.Far, StringAlignment.Center,
                    StringTrimming.EllipsisCharacter, StringFormatFlags.NoWrap);
                int statusWidth = footer.Width >= 520 ? 112 : 0;
                g.DrawString(GameBrandingLabel, font, drawCache.Brush(MenuMuted),
                    new Rectangle(12, footer.Y + 1, Math.Max(1, footer.Width - statusWidth - 24), footer.Height - 1), near);
                if (statusWidth > 0)
                    g.DrawString("In Development", font, drawCache.Brush(MenuMuted),
                        new Rectangle(footer.Right - statusWidth - 12, footer.Y + 1, statusWidth, footer.Height - 1), far);
            }
            finally { g.Restore(state); }
        }
    }
}
