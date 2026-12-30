using System;

namespace DeadSignalNative
{
    internal sealed partial class GameForm
    {
        // Reuse scratch across seats, but never overwrite the enemy flow field.
        private int[] crewQueue, crewFirst, crewDepth;
        private static readonly int[] CrewDx = { 1, 0, -1, 0 };
        private static readonly int[] CrewDy = { 0, 1, 0, -1 };

        // No target-radius shortcut. Sample both endpoints and pad more than half
        // the spacing so a ray cannot slip through a pair of touching corners.
        private bool CrewClear(double x, double y, double tx, double ty)
        {
            if (ZombieDoorBlocksSweep(x,y,tx,ty,.04)) return false;
            int steps = Math.Max(1,(int)Math.Ceiling(Distance(x,y,tx,ty)/.07));
            double dx = (tx-x)/steps, dy = (ty-y)/steps;
            for (int i=0; i<=steps; i++)
                if (TileBlockedAt(x+dx*i,y+dy*i,.04)) return false;
            return !SolidPropBlocksSegment(x,y,tx,ty,.04,true);
        }

        private bool CrewSees(DeathmatchBot bot, Zombie z, double d)
        {
            if (d > bot.AwarenessRange) return false;
            double facing = (z.X-bot.X)*Math.Cos(bot.Angle)+(z.Y-bot.Y)*Math.Sin(bot.Angle);
            return (d < 2.5 || facing > -.15*d) && CrewClear(bot.X,bot.Y,z.X,z.Y);
        }

        private static void TurnCrew(DeathmatchBot bot, double goal, double dt)
        {
            double limit = (5.5 + 2.0*Clamp(bot.AimSkill,0,1))*dt;
            bot.Angle = WrapAngle(bot.Angle + Clamp(WrapAngle(goal-bot.Angle),-limit,limit));
        }

        private DeathmatchBot crewRescuer1, crewRescuer2;
        private double crewRescueUntil;
        private int crewDownMask;

        private bool CrewRescueSafe(DeathmatchBot bot, double tx, double ty)
        {
            foreach (Zombie z in zombies)
            {
                if (z.Hp <= 0 || z.DeathFallStarted) continue;
                double d = Distance(bot.X,bot.Y,z.X,z.Y);
                if ((d < 3.4 || DistanceSquared(tx,ty,z.X,z.Y)<4) && CrewSees(bot,z,d)) return false;
            }
            return true;
        }

        private void RefreshCrewRescues()
        {
            int mask = (playerDownAnnounced && playerHp<=0 ? 1 : 0) |
                (splitScreenActive && splitSecondPlayer!=null && splitSecondPlayer.DownAnnounced && splitSecondPlayer.Hp<=0 ? 2 : 0);
            if (mask == crewDownMask && combatTime < crewRescueUntil && crewRescueUntil-combatTime <= .30) return;
            crewDownMask = mask;
            crewRescueUntil = combatTime+.30;
            crewRescuer1 = (mask&1)==0 ? null : SelectCrewRescuer(playerX,playerY,null);
            crewRescuer2 = (mask&2)==0 ? null : SelectCrewRescuer(splitSecondPlayer.X,splitSecondPlayer.Y,crewRescuer1);
        }

        // Reverse flood per downed seat, shared by the squad, independent of hostile routes.
        private DeathmatchBot SelectCrewRescuer(double tx, double ty, DeathmatchBot assigned)
        {
            if (!content.IsInside((int)tx,(int)ty)) return null;
            ClearCrewField();
            int root = CellIndex((int)tx,(int)ty), tail = 1;
            crewQueue[0] = root;
            crewDepth[root] = 1;
            for (int head=0; head<tail; head++)
            {
                int cell = crewQueue[head];
                for (int i=0;i<4;i++)
                {
                    int x=cell%content.MapW+CrewDx[i], y=cell/content.MapW+CrewDy[i];
                    if (!CrewCell(x,y)) continue;
                    int next=CellIndex(x,y);
                    if (crewDepth[next]!=0) continue;
                    crewDepth[next]=crewDepth[cell]+1;
                    crewQueue[tail++]=next;
                }
            }
            DeathmatchBot best = null;
            double cost = double.MaxValue;
            foreach (var b in hordeBots)
            {
                if (b==assigned || b.Hp<=0 || b.RespawnTimer>0 || !content.IsInside((int)b.X,(int)b.Y)) continue;
                int depth = crewDepth[CellIndex((int)b.X,(int)b.Y)];
                double dist = Distance(b.X,b.Y,tx,ty);
                if (depth==0 && !(dist<=HordeBotReviveRange && CrewClear(b.X,b.Y,tx,ty))) continue;
                double value = depth + .05*dist - (b.ReviveTimer>0 ? 1 : 0);
                if (value>=cost || !CrewRescueSafe(b,tx,ty)) continue;
                cost=value;
                best=b;
            }
            return best;
        }

        private readonly System.Collections.Generic.List<Zombie> crewPressure = new System.Collections.Generic.List<Zombie>();

        private void PickHordeExit(DeathmatchBot bot, Zombie target, ref double dx, ref double dy)
        {
            if(combatTime>=bot.EscapeUntil || Distance(bot.X,bot.Y,bot.EscapeX,bot.EscapeY)<.28 ||
                Distance(bot.EscapeX,bot.EscapeY,target.X,target.Y)<Distance(bot.X,bot.Y,target.X,target.Y)-.15)
            {
                double best=double.NegativeInfinity;
                double away=Math.Atan2(bot.Y-target.Y,bot.X-target.X);
                bool seekCover=IsCastleMap() && (bot.ReloadTimer>0 || bot.MagazineAmmo==0 || bot.Hp<40)
                    && !IsColditzInfectedCategory(target.Category);
                crewPressure.Clear();
                foreach (var z in zombies)
                {
                    if (z==target || z.Hp<=0 || z.DeathFallStarted) continue;
                    double dist=Distance(bot.X,bot.Y,z.X,z.Y);
                    if (dist<5.6 && CrewSees(bot,z,dist)) crewPressure.Add(z);
                }
                bot.EscapeX=bot.X;bot.EscapeY=bot.Y;
                for(int i=0;i<16;i++){
                    double a=away+i*Math.PI/8, vx=Math.Cos(a), vy=Math.Sin(a);
                    double d=0;
                    for(int n=1;n<=14;n++){
                        if(IsBlocked(bot.X+vx*n*.24,bot.Y+vy*n*.24,PlayerBodyRadius,false))break;
                        d=n*.24;
                    }
                    if(d<.48) continue;
                    double x=bot.X+vx*d,y=bot.Y+vy*d;
                    double gap=Distance(x,y,target.X,target.Y);
                    double route=Distance(bot.X+vx*d*.45,bot.Y+vy*d*.45,target.X,target.Y);
                    double penalty=0;
                    foreach (Zombie other in crewPressure)
                    {
                        gap=Math.Min(gap,Distance(x,y,other.X,other.Y));
                        route=Math.Min(route,Distance(bot.X+vx*d*.45,bot.Y+vy*d*.45,other.X,other.Y));
                        if (DistancePointToSegmentSquared(other.X,other.Y,bot.X,bot.Y,x,y)<.72 &&
                            DistanceSquared(x,y,other.X,other.Y)<DistanceSquared(bot.X,bot.Y,other.X,other.Y)+d*d)
                            penalty+=9;
                    }
                    foreach (var peer in hordeBots)
                        if (peer!=bot && peer.Hp>0 && DistanceSquared(peer.X,peer.Y,x,y)<2.25) penalty+=3;
                    if (seekCover && !CrewClear(x,y,target.X,target.Y)) penalty-=6;
                    int room=0;
                    for(int n=0;n<4;n++) if(WalkableCell((int)x+CrewDx[n],(int)y+CrewDy[n]))room++;
                    double score=gap+route*1.5+room*.42+d*.24-(route<.88?8:0)-penalty;
                    if(score>best){best=score;bot.EscapeX=x;bot.EscapeY=y;}
                }
                bot.EscapeUntil=combatTime+.36;
            }
            dx=bot.EscapeX-bot.X;dy=bot.EscapeY-bot.Y;
        }

        // A crew callout is a fixed, recently seen location, never a hidden live target.
        private bool CrewCallout(DeathmatchBot bot, int slot, out double x, out double y)
        {
            x=y=0;
            if (bot.MagazineAmmo<=0 || bot.Hp<40 || bot.ReloadTimer>0) return false;
            foreach (var peer in hordeBots)
            {
                if (peer==bot || peer.Hp<=0 || peer.TargetMemory<.85 || peer.HordeFocus==null) continue;
                double d=Distance(bot.X,bot.Y,peer.CachedHordeTargetX,peer.CachedHordeTargetY);
                if (d<3 || d>14 || slot%3==2 && peer.Hp>=55) continue;
                x=peer.CachedHordeTargetX;y=peer.CachedHordeTargetY;
                return true;
            }
            return false;
        }

        private void UpdateHordeBotPlan(DeathmatchBot bot, int slot, double dt)
        {
            Weapon w = WeaponForIndex(bot.WeaponIndex);
            if (w == null) return;
            if (bot.MagazineAmmo * 2 <= w.MagSize && bot.ReserveAmmo > 0 &&
                (bot.MagazineAmmo == 0 || !hordeBots.Exists(peer => peer!=bot && peer.Hp>0 &&
                    peer.ReloadTimer>0 && DistanceSquared(peer.X,peer.Y,bot.X,bot.Y)<9)))
                StartHordeBotReload(bot, w);
            bool investigate = bot.TargetMemory>0 && bot.MagazineAmmo>0 && bot.ReloadTimer<=0 && bot.Hp>=40 &&
                DistanceSquared(bot.X,bot.Y,bot.CachedHordeTargetX,bot.CachedHordeTargetY)>1;
            if (combatTime >= bot.HordeNextPlan || !bot.HordeRescue && investigate)
            {
                double x,y;
                if (investigate) PlanHordeMove(bot,slot,w,bot.CachedHordeTargetX,bot.CachedHordeTargetY);
                else if (CrewCallout(bot,slot,out x,out y)) PlanHordeMove(bot,slot,w,x,y);
                else PlanHordeMove(bot,slot,w);
            }
            MoveCrewStep(bot,dt);
        }

        // Detect both zero motion and repeated shuffling in place, then commit
        // to a collision-tested side exit briefly before asking for a fresh route.
        private void CrewDetour(DeathmatchBot bot,double dx,double dy)
        {
            if (bot.CrewAnchorUntil>combatTime && bot.CrewAnchorUntil-combatTime<1) return;
            bool stalled=bot.CrewAnchorUntil>0 && combatTime-bot.CrewAnchorUntil<.2 &&
                DistanceSquared(bot.X,bot.Y,bot.CrewAnchorX,bot.CrewAnchorY)<.09;
            bot.CrewAnchorX=bot.X;bot.CrewAnchorY=bot.Y;bot.CrewAnchorUntil=combatTime+.85;
            if (!stalled) return;
            bot.HordeNextPlan=0;bot.HordeTargetRefreshTimer=0;
            double angle=Math.Atan2(dy,dx),best=0;
            for(int i=1;i<8;i++)
            {
                double a=angle+i*Math.PI/4, c=Math.Cos(a),s=Math.Sin(a);
                for(int j=1;j<=6;j++)
                {
                    double d=.2*j,x=bot.X+d*c,y=bot.Y+d*s;
                    if(IsBlocked(x,y,PlayerBodyRadius,false) || BlockedByZombie(x,y,bot.X,bot.Y) ||
                        BlockedByOtherDeathmatchBody(bot,x,y,bot.X,bot.Y))break;
                    double score=d+.35*Math.Cos(a-angle);
                    if(score<=best)continue;
                    best=score;bot.CrewBypassX=x;bot.CrewBypassY=y;bot.CrewBypassUntil=combatTime+.56;
                }
            }
        }

        private void MoveCrewStep(DeathmatchBot bot,double dt)
        {
            double dx = bot.HordeGoalX - bot.X, dy = bot.HordeGoalY - bot.Y;
            double d = Math.Sqrt(dx * dx + dy * dy);
            if(d>.18)CrewDetour(bot,dx,dy);
            if(bot.CrewBypassUntil>combatTime && bot.CrewBypassUntil-combatTime<=.57)
            {
                dx=bot.CrewBypassX-bot.X;dy=bot.CrewBypassY-bot.Y;d=Math.Sqrt(dx*dx+dy*dy);
                if(d<.15)bot.CrewBypassUntil=0;
            }
            double scan = bot.HordeRescue ? 0 : .76*Math.Sin(combatTime*1.55+bot.StrafePhase);
            double facing = bot.HordeCheckUntil>combatTime ? bot.HordeCheckAngle :
                d < .14 ? bot.Angle + dt*2 : Math.Atan2(dy,dx)+scan;
            TurnCrew(bot,facing,dt);
            // Stop close enough to use a reachable supply point on the next plan.
            if (d < .035) return;
            double step = Math.Min(d, (bot.HordeRescue ? 2.45 : 1.55 + bot.MovementSkill * .6) * dt);
            double ox=bot.X, oy=bot.Y;
            TryMoveDeathmatchBot(bot, dx / d * step, dy / d * step);
            double travelled=Distance(ox,oy,bot.X,bot.Y);
            bot.HordeStride+=travelled*5;
            if (travelled<step*.15) bot.HordeNextPlan=Math.Min(bot.HordeNextPlan,combatTime+.12);
            else if (d-travelled<.14) bot.HordeNextPlan=0;
        }

        private bool CrewCell(int x,int y)
        {
            return content.IsInside(x,y) && !IsBlocked(x+.5,y+.5,PlayerBodyRadius,false);
        }

        private void ClearCrewField()
        {
            int size = content.MapW * content.MapH;
            if (crewDepth == null || crewDepth.Length != size)
            {
                crewQueue = new int[size];
                crewFirst = new int[size];
                crewDepth = new int[size];
            }
            Array.Clear(crewDepth, 0, size);
        }

        private void PlanHordeMove(DeathmatchBot bot, int slot, Weapon w, double rescueX=-1, double rescueY=-1)
        {
            bot.HordeRescue=rescueX>=0;
            bot.HordeNextPlan = combatTime + .65 + .07 * slot;
            bot.HordeGoalX = bot.X;
            bot.HordeGoalY = bot.Y;
            ClearCrewField();
            int start = CellIndex((int)bot.X, (int)bot.Y);
            crewQueue[0] = crewFirst[start] = start;
            crewDepth[start] = 1;
            int tail = 1, goal = start;
            double best = double.NegativeInfinity;
            // A lone teammate covers a rotating sector rather than following footsteps.
            bool anchor = IsCastleMap() && hordeBots.Count==1 && playerHp>0;
            double lane = slot * 2.39996 + Math.Floor(combatTime / (6 + slot)) * 1.47;
            double vx = Math.Cos(lane), vy = Math.Sin(lane);
            for (int k = 0; k < tail && (bot.HordeRescue || k < 600); k++)
            {
                int cell = crewQueue[k], x = cell % content.MapW, y = cell / content.MapW;
                int depth = crewDepth[cell];
                if (!bot.HordeRescue && depth > 25) break;
                if (bot.HordeRescue && ((x==(int)rescueX && y==(int)rescueY) ||
                    (DistanceSquared(x+.5,y+.5,rescueX,rescueY)<.80 && CrewClear(x+.5,y+.5,rescueX,rescueY))))
                {
                    int first=crewFirst[cell];
                    bot.HordeGoalX=first==cell?rescueX:first%content.MapW+.5;
                    bot.HordeGoalY=first==cell?rescueY:first/content.MapW+.5;
                    return;
                }
                int exits = 0;
                for (int n = 0; n < 4; n++)
                {
                    int nx = x + CrewDx[n], ny = y + CrewDy[n];
                    if (!CrewCell(nx, ny)) continue;
                    exits++;
                    int next = CellIndex(nx, ny);
                    if (crewDepth[next] != 0) continue;
                    crewDepth[next] = depth + 1;
                    crewFirst[next] = cell == start ? next : crewFirst[cell];
                    crewQueue[tail++] = next;
                }
                if (depth > 9) continue;
                double score = (x + .5 - bot.X) * vx + (y + .5 - bot.Y) * vy
                    + exits * 1.1 - (exits<=1 ? 8 : 0) - Math.Abs(depth - (slot == 1 ? 4 : 7)) * .7;
                if (anchor)
                {
                    double home = Distance(playerX,playerY,x+.5,y+.5);
                    score -= Math.Max(0,home-4.5)*2.8 + Math.Max(0,2.5-home)*2;
                }
                foreach (DeathmatchBot other in hordeBots)
                    if (other != bot && other.Hp > 0 && DistanceSquared(x+.5,y+.5,other.X,other.Y)<6) score -= 5;
                if (score > best) { best = score; goal = cell; }
            }
            // An unreachable remembered location must not freeze patrol.
            if(bot.HordeRescue)
            {
                bot.HordeRescue=false;
                bot.HordeGoalX=crewFirst[goal]%content.MapW+.5;
                bot.HordeGoalY=crewFirst[goal]/content.MapW+.5;
                return;
            }
            bool dry = bot.ReserveAmmo + bot.MagazineAmmo == 0;
            if (liteBotPickups)
            {
                foreach (Pickup p in pickups)
                {
                    if (p.Life <= 0 || !content.IsInside((int)p.X, (int)p.Y)) continue;
                    int cell = CellIndex((int)p.X, (int)p.Y);
                    if (crewDepth[cell] == 0 || crewDepth[cell] > 10) continue;
                    bool heal = p.Kind == PickupKind.Health && bot.Hp < 64;
                    bool ammo = (p.Kind == PickupKind.Ammo || p.Kind == PickupKind.MaxAmmo) && bot.ReserveAmmo < w.MagSize;
                    bool armor = p.Kind == PickupKind.Armor && bot.Armor < 158;
                    if ((!heal && !ammo && !armor) || !CrewClear(bot.X,bot.Y,p.X,p.Y)) continue;
                    double score = (dry && ammo ? 120 : heal ? 90 : ammo ? 65 : 44) - crewDepth[cell];
                    if (score <= best) continue;
                    goal = cell; best = score;
                }
            }
            // The central box is a paid fallback when no nearby wall stocks the current class.
            var box=content.AmmoBox;
            int boxCost=Math.Max(1,box.Cost);
            bool useBox=false;
            if (bot.ReserveAmmo<w.MagSize && bot.Points>=boxCost && content.IsInside((int)box.X,(int)box.Y))
            {
                int cell=CellIndex((int)box.X,(int)box.Y);
                bool near=Distance(bot.X,bot.Y,box.X,box.Y)<1.35 && CrewClear(bot.X,bot.Y,box.X,box.Y);
                double value=(dry ? 93 : 75)-(near ? 0 : crewDepth[cell]);
                if ((near || crewDepth[cell]>0) && value>best)
                {
                    goal=cell;best=value;useBox=true;
                }
            }
            bool supported = content.WallBuys.Exists(b => b.Weapon == bot.WeaponIndex);
            WallBuyDef shop = null;
            foreach (WallBuyDef b in content.WallBuys)
            {
                if (!content.IsInside((int)b.X,(int)b.Y)) continue;
                Weapon offer = WeaponForIndex(b.Weapon);
                if (offer == null) continue;
                bool own = b.Weapon == bot.WeaponIndex;
                if (!own && supported && !dry) continue;
                bool refill = own && bot.ReserveAmmo < w.MagSize;
                int cost = !own ? offer.BuyCost : refill ? w.AmmoCost : UpgradePriceAtLevel(w,bot.HordeLevel);
                if (cost <= 0 || bot.Points < cost + (own && !refill ? w.AmmoCost : 0)) continue;
                int cell = CellIndex((int)b.X,(int)b.Y);
                bool near = Distance(bot.X,bot.Y,b.X,b.Y) < 1.25 && CrewClear(bot.X,bot.Y,b.X,b.Y);
                if (!near && crewDepth[cell] == 0) continue;
                double score = (refill ? 80 : own ? 56 : 42) - (near ? 0 : crewDepth[cell]);
                if (score <= best) continue;
                goal = cell; best = score; shop = b;
            }
            if (shop==null && useBox && Distance(bot.X,bot.Y,box.X,box.Y)<1.35 &&
                CrewClear(bot.X,bot.Y,box.X,box.Y))
            {
                bot.Points-=boxCost;
                bot.ReserveAmmo+=Math.Max(w.MagSize*2,(int)Math.Ceiling(w.StartReserve*.35));
                int loaded=Math.Min(w.MagSize-bot.MagazineAmmo,bot.ReserveAmmo);
                bot.MagazineAmmo+=loaded;bot.ReserveAmmo-=loaded;bot.ReloadTimer=0;
                bot.HordeNextPlan=combatTime+1.2;
                return;
            }
            if (shop != null && bot.ReloadTimer <= 0 && Distance(bot.X,bot.Y,shop.X,shop.Y) < 1.25 &&
                CrewClear(bot.X,bot.Y,shop.X,shop.Y))
            {
                if (shop.Weapon != bot.WeaponIndex)
                {
                    Weapon next = WeaponForIndex(shop.Weapon);
                    bot.Points -= next.BuyCost;
                    bot.WeaponIndex = shop.Weapon;
                    if (bot.WeaponIndex==bot.SidearmIndex) bot.HordeHasBackup=false;
                    bot.HordeLevel = 0;
                    bot.MagazineAmmo = next.MagSize;
                    bot.ReserveAmmo = next.StartReserve;
                }
                else if (bot.ReserveAmmo < w.MagSize)
                {
                    bot.Points -= w.AmmoCost;
                    bot.ReserveAmmo += w.MagSize * 2;
                }
                else
                {
                    bot.Points -= UpgradePriceAtLevel(w, bot.HordeLevel);
                    bot.HordeLevel++;
                    AddFloater(bot.X,bot.Y,bot.Username + "  " + w.Name + " +" + bot.HordeLevel,System.Drawing.Color.Gold);
                }
                bot.HordeNextPlan = combatTime + 1.2;
                return;
            }
            if (crewDepth[goal] == 0) return;
            int step = crewFirst[goal];
            bot.HordeGoalX = step % content.MapW + .5;
            bot.HordeGoalY = step / content.MapW + .5;
        }
    }
}
