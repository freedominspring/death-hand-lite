using System;
using System.Drawing;
using System.Globalization;

namespace DeadSignalNative
{
    internal sealed class LiteHardpoint
    {
        internal const int Target = 120;
        internal const double Radius = 2.2, Rotation = 45.0;
        internal PointF[] Sites;
        internal readonly double[] Score = new double[2];
        internal double Remaining = Rotation;
        internal int Site, Owner = -1;
        internal bool Contested;
        internal PointF Point { get { return Sites[Site]; } }
        internal bool Finished { get { return Score[0] >= Target || Score[1] >= Target; } }
        internal void Tick(double dt, bool red, bool blue)
        {
            double occupied = Math.Min(dt, Remaining);
            Contested = red && blue;
            Owner = red == blue ? -1 : red ? 0 : 1;
            if (Owner >= 0) Score[Owner] = Math.Min(Target, Score[Owner] + occupied);
            Remaining -= occupied;
            if (Remaining <= 0 && !Finished)
            {
                Remaining = Rotation;
                Site = (Site + 1) % Sites.Length;
                Owner = -1;
                Contested = false;
            }
        }
        internal static void SelfTest()
        {
            var hill = new LiteHardpoint { Sites = new[] { new PointF(2, 2), new PointF(12, 12) } };
            hill.Tick(6, false, false);
            hill.Tick(1, true, false);
            hill.Tick(7, true, true);
            if (!hill.Contested || hill.Score[0] != 1 || hill.Score[1] != 0) throw new InvalidOperationException("Hardpoint occupation");
            hill.Tick(32, false, true);
            if (hill.Site != 1 || hill.Score[1] != 31 || hill.Remaining != Rotation) throw new InvalidOperationException("Hardpoint rotation");
            hill.Score[1] = Target - 0.5;
            hill.Tick(2, false, true);
            if (!hill.Finished || hill.Score[1] != Target) throw new InvalidOperationException("Hardpoint score limit");
            Console.WriteLine("Lite Hardpoint occupation, contest, rotation and score limit passed.");
        }
    }

    internal sealed partial class GameForm
    {
        private LiteHardpoint liteHardpoint;
        private bool InsideHardpoint(double x, double y)
        {
            return Distance(liteHardpoint.Point.X, liteHardpoint.Point.Y, x, y) <= LiteHardpoint.Radius
                && HasShotLineOfSight(liteHardpoint.Point.X, liteHardpoint.Point.Y, x, y, .08);
        }
        private void TickLiteHardpoint(double dt)
        {
            bool red = playerHp > 0 && InsideHardpoint(playerX, playerY);
            bool blue = SplitSecondPlayerAlive() && InsideHardpoint(splitSecondPlayer.X, splitSecondPlayer.Y);
            for (int i = 0; i < deathmatchBots.Count && !(red && blue); i++)
            {
                var bot = deathmatchBots[i];
                if (bot.Hp <= 0 || !InsideHardpoint(bot.X, bot.Y)) continue;
                if (BotTeam(bot) == 0) red = true; else blue = true;
            }
            liteHardpoint.Tick(dt, red, blue);
        }
        private PointF HardpointBotGoal(DeathmatchBot bot)
        {
            PointF at = liteHardpoint.Point;
            int slot = Math.Max(0, deathmatchBots.IndexOf(bot));
            return ObjectivePost(at,slot,true);
        }
        private Color HillColor()
        {
            return liteHardpoint.Contested ? Color.FromArgb(255,185,25) : liteHardpoint.Owner==0 ? Color.FromArgb(255,50,68)
                : liteHardpoint.Owner==1 ? Color.FromArgb(48,130,255) : Color.FromArgb(63,239,234);
        }
        private void DrawLiteHardpointMap(Graphics g, int x, int y, double scale, double wx, double wy, double limit)
        {
            if (liteHardpoint == null || !deathmatchActive) return;
            PointF at = liteHardpoint.Point;
            DrawMiniClampedDot(g, x, y, scale, wx, wy, at.X, at.Y, HillColor(), 8, limit);
        }
        private void DrawLiteHardpointHud(Graphics g, Rectangle view, double x, double y)
        {
            if (liteHardpoint == null || !deathmatchActive) return;
            PointF at = liteHardpoint.Point;
            string state = liteHardpoint.Contested ? "Contested" : liteHardpoint.Owner < 0 ? "Unclaimed" : liteHardpoint.Owner == 0 ? "Red holding" : "Blue holding";
            string text = "Hill " + (liteHardpoint.Site + 1) + "  " + state + "  " + Math.Ceiling(liteHardpoint.Remaining).ToString(CultureInfo.InvariantCulture)
                + "s  " + ((int)Math.Ceiling(Distance(x, y, at.X, at.Y))).ToString(CultureInfo.InvariantCulture) + "m";
            DrawClippedText(g, text, drawCache.Font(10f, FontStyle.Bold), drawCache.Brush(HtmlGold()),
                new RectangleF(view.X + 10, view.Y + (splitScreenActive ? 154 : 143), view.Width - 20, 18), StringAlignment.Near);
        }
    }
}
