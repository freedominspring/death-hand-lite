using System;
using System.Drawing;
using System.Collections.Generic;

namespace DeadSignalNative
{
    internal sealed class LiteSearchRound
    {
        internal const int TargetWins = 4;
        internal const double RoundSeconds = 70, DeviceSeconds = 30, BreakSeconds = 4;
        internal const double Reach = 1.2, PlantSeconds = 2, DisarmSeconds = 3;
        internal readonly int[] Wins = new int[2];
        internal readonly PointF[] Sites;
        internal int Round, ArmedSite = -1, LastWinner = -1, Actor = -1;
        internal PointF Bomb, Deployment;
        internal int Carrier = -1, WorkSite = -1, Courier = -1;
        private bool claimed;
        internal double Priority { get { return !claimed && Loose ? Math.Max(0,Time-RoundSeconds+8) : 0; } }
        internal bool Loose { get { return Break == 0 && !Complete && ArmedSite < 0 && Carrier < 0; } }
        internal bool Take(int actor, int team)
        {
            if (!Loose || team != Attacker || actor < 0) return false;
            claimed = true; Carrier = actor;
            Courier = -1;
            return true;
        }
        internal void Drop()
        {
            Carrier = Actor = Courier = -1;
            ActionTime = 0;
        }
        internal double Time = RoundSeconds, Break, ActionTime;
        internal int Attacker { get { return Round & 1; } }
        internal int Defender { get { return 1 - Attacker; } }
        internal bool Complete { get { return Wins[0] == TargetWins || Wins[1] == TargetWins; } }

        internal LiteSearchRound(PointF a, PointF b) { Sites = new[] { a, b }; }

        internal static PointF[] PickSites(IList<PointF> spawn, int width, int height)
        {
            var sites = new PointF[2];
            for (int side = 0; side < 2; side++)
            {
                double x = width * (side == 0 ? .35 : .65), y = height * .5;
                double best = double.PositiveInfinity;
                foreach (PointF candidate in spawn)
                {
                    double dx = candidate.X - x, dy = candidate.Y - y;
                    double separation = side == 0 ? 15 : Math.Abs(candidate.X - sites[0].X) + Math.Abs(candidate.Y - sites[0].Y);
                    double rank = dx * dx + dy * dy + (separation >= 8 ? 0 : width * width + height * height);
                    if (rank < best) { sites[side] = candidate; best = rank; }
                }
            }
            return sites;
        }

        internal static int Nearest(PointF[] sites, double x, double y)
        {
            for (int n = 0; n < sites.Length; n++)
            {
                double dx = x - sites[n].X, dy = y - sites[n].Y;
                if (dx * dx + dy * dy <= Reach * Reach) return n;
            }
            return -1;
        }

        internal bool CanAct(int actor, int team, int site)
        {
            return Break == 0 && !Complete && site >= 0 && site < Sites.Length &&
                (ArmedSite < 0 ? team == Attacker && actor == Carrier && actor >= 0 : team == Defender && site == ArmedSite);
        }

        internal bool Work(int actor, int team, int site, double dt)
        {
            if (!CanAct(actor, team, site)) return false;
            if (Actor != actor || WorkSite != site) { WorkSite = site; Actor = actor; ActionTime = 0; }
            ActionTime += dt;
            if (ActionTime < (ArmedSite < 0 ? PlantSeconds : DisarmSeconds)) return false;
            Actor = -1;
            ActionTime = 0;
            if (ArmedSite < 0) { ArmedSite = site; Carrier = -1; Bomb = Sites[site]; Time = DeviceSeconds; }
            else Award(Defender);
            return true;
        }

        internal bool Advance(double dt, int redAlive, int blueAlive)
        {
            if (Complete) return false;
            if (Break > 0)
            {
                Break = Math.Max(0, Break - dt);
                if (Break > 0) return false;
                Round++;
                Drop(); claimed = false; Bomb = Deployment;
                ArmedSite = -1;
                Time = RoundSeconds;
                return true;
            }
            Time = Math.Max(0, Time - dt);
            int attack = Attacker == 0 ? redAlive : blueAlive;
            int defend = Defender == 0 ? redAlive : blueAlive;
            if (ArmedSite >= 0)
            {
                if (defend == 0 || Time == 0) Award(Attacker);
            }
            else if (attack == 0 || Time == 0) Award(Defender);
            else if (defend == 0) Award(Attacker);
            return false;
        }

        private void Award(int team)
        {
            LastWinner = team;
            Wins[team]++;
            Break = BreakSeconds;
            Actor = -1;
            ActionTime = 0;
        }

        internal static void SelfTest()
        {
            var r = new LiteSearchRound(new PointF(3, 7), new PointF(8, 9));
            if(r.Priority!=8)throw new InvalidOperationException("Opening pickup priority.");
            if (r.Advance(0.1, 1, 1) || r.Work(0, 0, 1, 3) || r.Take(1, 1) || !r.Take(0, 0) || r.Take(2, 0)) throw new InvalidOperationException("Search opening roles.");
            if (r.Work(0, 0, 1, 1.9) || r.Work(0, 0, 0, .3)) throw new InvalidOperationException("Cross-site progress.");
            r.Drop();
            if (r.Priority!=0 || !r.Take(2, 0) || r.Work(2, 0, 1, 0.2)) throw new InvalidOperationException("Search must not transfer progress.");
            if (!r.Work(2, 0, 1, 1.81) || r.ArmedSite != 1 || r.Time != DeviceSeconds || r.CanAct(1, 1, 0) || r.Carrier >= 0) throw new InvalidOperationException("Search plant.");
            r.Advance(1, 0, 1);
            if (r.Wins[1] != 0 || !r.Work(1, 1, 1, DisarmSeconds) || r.Wins[1] != 1) throw new InvalidOperationException("Search must allow a disarm after the attackers are gone.");
            if (!r.Advance(BreakSeconds, 0, 1) || r.Attacker != 1 || r.ArmedSite >= 0) throw new InvalidOperationException("Search round reset.");
            r.Advance(RoundSeconds, 1, 1);
            if (r.Wins[0] != 1 || r.Wins[1] != 1) throw new InvalidOperationException("Search unarmed time-out.");
            if (!r.Advance(BreakSeconds, 1, 1) || r.Priority!=8 || !r.Take(0, 0) || !r.Work(0, 0, 0, PlantSeconds)) throw new InvalidOperationException("Search round three.");
            r.Advance(DeviceSeconds, 0, 1);
            if (r.Wins[0] != 2) throw new InvalidOperationException("Search armed time-out.");
            for (int i = 0; i < 2; i++)
            {
                r.Advance(BreakSeconds, 1, 1);
                r.Advance(0.1, 1, 0);
            }
            if (!r.Complete || r.LastWinner != 0 || r.Advance(BreakSeconds, 1, 1)) throw new InvalidOperationException("Search first to four.");
        }
    }
}
