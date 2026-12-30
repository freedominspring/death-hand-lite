using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;

namespace DeadSignalNative
{
    internal sealed partial class GameForm
    {
        private static readonly string[] LiteMatchRules = { "Free for All", "Team Deathmatch", "Search and Destroy", "Hardpoint" };
        private int liteMatchRule;
        private LiteSearchRound liteSearch;
        private PointF[][] liteTeamZones;
        private readonly int[] liteTeamSlots = new int[2];
        private readonly PointF[] liteAllyMarker = new PointF[3], liteEnemyMarker = new PointF[4];
        private bool liteOpeningDeployment;
        private int searchSeat = -1, searchSeatSite = -1;
        private double searchActionX, searchActionY, searchActionHp;
        private bool TeamsInPlay { get { return LiteOffline.Enabled && deathmatchActive && liteMatchRule != 0 && !NetworkDeathmatchActive; } }
        private bool SearchInPlay { get { return TeamsInPlay && liteSearch != null; } }

        private void ResetLiteSearch()
        {
            liteSearch = null;
            liteHardpoint = null;
            Array.Clear(recentEliminations,0,recentEliminations.Length);
            Array.Clear(killConfirmations,0,killConfirmations.Length);
            searchSeat = -1;
            liteTeamZones = null;
            liteOpeningDeployment = false;
            Array.Clear(liteTeamSlots, 0, liteTeamSlots.Length);
            if (!TeamsInPlay) return;
            PointF[] sites = content.ArenaSites.Count==2 ? content.ArenaSites.ToArray()
                : LiteSearchRound.PickSites(deathmatchSpawnPoints, content.MapW, content.MapH);
            if (liteMatchRule == 2)
            {
                liteSearch = new LiteSearchRound(sites[0], sites[1]);
            }
            if (liteMatchRule == 3)
                liteHardpoint = new LiteHardpoint { Sites = sites };
            liteTeamZones = LiteTeamDeployment.Build(deathmatchSpawnPoints, content.MapW, content.MapH,
                at => !IsBlocked(at.X, at.Y, PlayerBodyRadius, false),
                (a,b) => HasShotLineOfSight(a.X, a.Y, b.X, b.Y, .08));
            liteOpeningDeployment = true;
            if (liteSearch != null)
            {
                PointF start = liteTeamZones == null ? deathmatchSpawnPoints[0] : liteTeamZones[0][0];
                double a = DeathmatchSpawnFacing(start.X,start.Y);
                liteSearch.Bomb=liteSearch.Deployment=start;
                foreach(double drift in new[]{0.0,.33,-.33,.58,-.58})
                {
                    PointF p=new PointF((float)(start.X+1.15*Math.Cos(a+drift)),(float)(start.Y+1.15*Math.Sin(a+drift)));
                    if(IsBlocked(p.X,p.Y,PlayerBodyRadius,false) || !HasShotLineOfSight(start.X,start.Y,p.X,p.Y,.02))continue;
                    liteSearch.Bomb=liteSearch.Deployment=p;
                    if(liteTeamZones==null || !Array.Exists(liteTeamZones[0],t=>DistanceSquared(t.X,t.Y,p.X,p.Y)<.16)) break;
                }
            }
        }

        private bool StartSearchInteraction()
        {
            if (!SearchInPlay || playerHp <= 0) return false;
            int seat = splitScreenUpdatingSecondPlayer ? 1 : 0;
            int site = LiteSearchRound.Nearest(liteSearch.Sites, playerX, playerY);
            if (CanTakeCase(seat,playerX,playerY) && liteSearch.Take(seat,seat))
            {
                liteSearch.Bomb = new PointF((float)playerX,(float)playerY);
                RecordLiteAction(seat+1,"search_pickup","");
                return true;
            }
            if (!CanUseSite(seat,seat,site,playerX,playerY)) return false;
            if (searchSeat == seat) return true;
            searchSeat = seat;
            searchSeatSite = site;
            searchActionX = playerX;
            searchActionY = playerY;
            searchActionHp = playerHp;
            return true;
        }

        private void UpdateLiteSearch(double dt)
        {
            var r = liteSearch;
            int red = playerHp > 0 ? 1 : 0;
            int blue = splitScreenActive && splitSecondPlayer != null && splitSecondPlayer.Hp > 0 ? 1 : 0;
            for (int i = 0; i < deathmatchBots.Count; i++)
            {
                if (deathmatchBots[i].Hp <= 0) continue;
                if (((i + (splitScreenActive ? 2 : 1)) & 1) == 0) red++; else blue++;
            }
            if (r.Advance(dt, red, blue))
            {
                searchSeat = -1;
                Array.Clear(recentEliminations,0,recentEliminations.Length);
                Array.Clear(killConfirmations,0,killConfirmations.Length);
                Array.Clear(liteTeamSlots, 0, liteTeamSlots.Length);
                playerHp = 0;
                if (splitScreenActive && splitSecondPlayer != null) splitSecondPlayer.Hp = 0;
                foreach (var bot in deathmatchBots) { bot.Hp = 0; bot.AirChain = 0; }
                DeathmatchRespawnPlayer(false, false);
                if (splitScreenActive && splitSecondPlayer != null) DeathmatchRespawnPlayer(true, false);
                foreach (var bot in deathmatchBots) RespawnDeathmatchBot(bot);
                pickups.RemoveAll(item => item.Kind == PickupKind.Weapon);
                pickupSpatialDirty = true;
                thrownItems.Clear();
                areaEffects.Clear();
                enemyFirePings.Clear();
                liteSupport.Clear();
                foreach (var streak in liteStreaks) streak.ResetMatch();
            }
            if (r.Complete) { EndDeathmatch("Round limit reached"); return; }
            if (r.Break > 0) return;
            UpdateObjectiveDuty(r);
            bool used = false;
            if (searchSeat >= 0)
            {
                var p = searchSeat == 1 ? splitSecondPlayer : null;
                double x = p == null ? playerX : p.X, y = p == null ? playerY : p.Y, hp = p == null ? playerHp : p.Hp;
                if (hp <= 0 || hp < searchActionHp || Distance(x, y, searchActionX, searchActionY) > .35 ||
                    !CanUseSite(searchSeat,searchSeat,searchSeatSite,x,y) || LiteSearchRound.Nearest(r.Sites, x, y) != searchSeatSite)
                    searchSeat = -1;
                else
                {
                    used = true;
                    if (r.Work(searchSeat, searchSeat, searchSeatSite, dt))
                    {
                        searchSeat = -1;
                        RecordLiteAction(p == null ? 1 : 2, r.Break > 0 ? "search_disarm" : "search_plant", ((char)('A' + searchSeatSite)).ToString());
                        SetMessage(r.Break > 0 ? "Device disarmed" : "Device armed at " + (char)('A' + r.ArmedSite), 2);
                    }
                }
            }
            if (!used)
                for (int next = 0; next < deathmatchBots.Count; next++)
                {
                    // A second eligible bot entering range must not reset the operator's timer.
                    int first = r.Actor>=2 ? r.Actor-2 : 0;
                    int i = (first+next)%deathmatchBots.Count;
                    var bot = deathmatchBots[i];
                    int team = (i + (splitScreenActive ? 2 : 1)) & 1;
                    if (bot.Hp <= 0 || bot.LastHitTimer > 0 || r.Time>5 && bot.HasLineOfSight &&
                        DistanceSquared(bot.X,bot.Y,bot.DeathmatchBrain.LastSeenX,bot.DeathmatchBrain.LastSeenY)<=16) continue;
                    int site = LiteSearchRound.Nearest(r.Sites, bot.X, bot.Y);
                    if (r.ArmedSite>=0 && r.Courier!=i+2 || !CanUseSite(i+2,team,site,bot.X,bot.Y)) continue;
                    used = true;
                    if (r.Work(i + 2, team, site, dt))
                        SetMessage(r.Break > 0 ? "Device disarmed" : "Device armed at " + (char)('A' + r.ArmedSite), 2);
                    break;
                }
            if (!used) { r.Actor = -1; r.ActionTime = 0; }
        }

        private bool CanTakeCase(int seat, double x, double y)
        {
            var r = liteSearch;
            return r.Loose && seat==r.Attacker && Distance(x,y,r.Bomb.X,r.Bomb.Y)<=LiteSearchRound.Reach &&
                HasShotLineOfSight(x,y,r.Bomb.X,r.Bomb.Y,.02);
        }

        private bool CanUseSite(int actor,int team,int site,double x,double y)
        {
            return liteSearch.CanAct(actor,team,site) &&
                HasShotLineOfSight(x,y,liteSearch.Sites[site].X,liteSearch.Sites[site].Y,.02);
        }

        private void UpdateObjectiveDuty(LiteSearchRound r)
        {
            if (r.Carrier>=0)
            {
                int slot=r.Carrier;
                var b=slot>=2 ? deathmatchBots[slot-2] : null;
                var p=slot==1 ? splitSecondPlayer : null;
                double x=b!=null?b.X:p!=null?p.X:playerX, y=b!=null?b.Y:p!=null?p.Y:playerY;
                r.Bomb=new PointF((float)x,(float)y);
                if ((b!=null?b.Hp:p!=null?p.Hp:playerHp)>0) return;
                r.Drop();
                if(slot<2) RecordLiteAction(slot+1,"search_drop","");
                return;
            }
            // Reserve a single job until it is done or the assigned bot is eliminated.
            int side=r.ArmedSite>=0?r.Defender:r.Attacker;
            if (r.Courier<2 || deathmatchBots[r.Courier-2].Hp<=0)
            {
                double best=double.MaxValue;
                r.Courier=-1;
                for(int i=0;i<deathmatchBots.Count;i++)
                {
                    var bot=deathmatchBots[i];
                    if (bot.Hp<=0 || BotTeam(bot)!=side) continue;
                    double d=DistanceSquared(bot.X,bot.Y,r.Bomb.X,r.Bomb.Y);
                    if (d<best) {r.Courier=i+2;best=d;}
                }
            }
            if(!r.Loose || r.Courier<2) return;
            if(SearchFirstPick(r)) return;
            var courier=deathmatchBots[r.Courier-2];
            if (CanTakeCase(side,courier.X,courier.Y) && r.Take(r.Courier,side))
                r.Bomb=new PointF((float)courier.X,(float)courier.Y);
        }

        private static readonly double[] PostTurns={0,.52,-.52,1.05,-1.05,1.57,-1.57,2.1,-2.1,3.14};
        private PointF ObjectivePost(PointF center,int slot,bool hill)
        {
            double radius=hill?(slot%3==0?1.05:1.63):2.5+slot%3;
            foreach(double turn in PostTurns)
            {
                double angle=slot*2.39996323+turn, c=Math.Cos(angle), s=Math.Sin(angle);
                for(int k=0;k<3;k++)
                {
                    double d=radius*(k==0?1:k==1?.64:.38);
                    double x=center.X+c*d,y=center.Y+s*d;
                    if(!IsBlocked(x,y,PlayerBodyRadius,false) && HasShotLineOfSight(x,y,center.X,center.Y,.02))
                        return new PointF((float)x,(float)y);
                }
            }
            return center;
        }

        private bool SearchFirstPick(LiteSearchRound r)
        {
            return r.Priority>0 && (r.Attacker==0 ? playerHp>0 : SplitSecondPlayerAlive());
        }

        private PointF SearchBotGoal(DeathmatchBot bot)
        {
            var r=liteSearch;
            int i=Math.Max(0,deathmatchBots.IndexOf(bot)),slot=i/2,side=BotTeam(bot);
            bool attacking=side==r.Attacker;
            if(attacking && r.Loose && r.Courier==i+2)
            {
                if(!SearchFirstPick(r)) return r.Bomb;
                var watch=ObjectivePost(r.Bomb,slot,false);
                if(Distance(watch.X,watch.Y,r.Bomb.X,r.Bomb.Y)>LiteSearchRound.Reach) return watch;
            }
            int n=r.ArmedSite>=0?r.ArmedSite:(r.Round/2+(attacking?0:slot))%2;
            // Defenders have no access to the other side's carrier coordinates.
            if(attacking && r.ArmedSite<0 && r.Carrier>=0 && r.Carrier<2)
            {
                double a=Distance(r.Bomb.X,r.Bomb.Y,r.Sites[0].X,r.Sites[0].Y);
                double b=Distance(r.Bomb.X,r.Bomb.Y,r.Sites[1].X,r.Sites[1].Y);
                if(Math.Min(a,b)<8) n=b<a?1:0;
            }
            if(r.Carrier==i+2 || r.ArmedSite>=0 && r.Courier==i+2) return r.Sites[n];
            if(attacking && r.ArmedSite<0 && slot%4==3 && r.Time>25) n=1-n;
            return ObjectivePost(r.Sites[n],slot+6*(side+2*(r.Round%2)),false);
        }

        private bool NearSearchObjective(double x, double y, int seat)
        {
            return SearchInPlay && (CanTakeCase(seat,x,y) ||
                CanUseSite(seat,seat,LiteSearchRound.Nearest(liteSearch.Sites,x,y),x,y));
        }

        private bool SearchIntermission { get { return SearchInPlay && liteSearch.Break > 0; } }

        private bool TryLiteTeamSpawn(int team, out PointF at)
        {
            at = PointF.Empty;
            if (!TeamsInPlay || (!liteOpeningDeployment && !SearchInPlay) || liteTeamZones == null) return false;
            int side = SearchInPlay ? team ^ liteSearch.Attacker : team;
            if (liteTeamSlots[team] >= liteTeamZones[side].Length) return false;
            at = liteTeamZones[side][liteTeamSlots[team]++];
            return true;
        }

        private static string LiteTeamName(int team) { return team == 0 ? "RED" : "BLUE"; }

        private void DrawLiteTeamTag(Graphics g, SpriteProjection p, int headY, int team, string name)
        {
            if (team < 0) return;
            bool ally = team == (splitScreenRenderPlayerIndex == 2 ? 1 : 0);
            Color tint = ally ? Color.FromArgb(95, 222, 255) : Color.FromArgb(255, 117, 102);
            float x = (float)p.ScreenX, y = headY - 24;
            if (y < 10 || x < 10 || x > RenderWidth - 10) return;
            PointF[] marker = ally ? liteAllyMarker : liteEnemyMarker;
            marker[0] = new PointF(x, y - 5);
            marker[1] = new PointF(x - 5, y + (ally ? 4 : 0));
            marker[2] = new PointF(ally ? x + 5 : x, y + (ally ? 4 : 5));
            if (!ally) marker[3] = new PointF(x + 5, y);
            g.FillPolygon(drawCache.Brush(tint), marker);
            g.DrawPolygon(drawCache.Pen(Color.FromArgb(24, 21, 24), 1f), marker);
            DrawClippedText(g, (ally ? "ALLY  " : "ENEMY  ") + (name ?? "Player"), drawCache.Font(8f, FontStyle.Bold),
                drawCache.Brush(tint), new RectangleF(x - 90, y + 4, 180, 16), StringAlignment.Center);
        }

        private static string LiveTeamLead(int red, int blue)
        {
            return red == blue ? "TIED" : red > blue ? "RED LEADS" : "BLUE LEADS";
        }

        private static bool FreeForAllTied(List<DeathmatchScoreRow> rows)
        {
            return rows.Count == 0 || (rows.Count > 1 && CompareFreeForAll(rows[0], rows[1]) == 0);
        }

        private void DrawLiteTeamIdentity(ShooterCanvas g, Rectangle view, int team)
        {
            if (!deathmatchActive) return;
            DrawMatchFeed(g,view,team);
            // Leave the split minimap, spectator title, XP and comparison panel clear.
            bool two = splitScreenActive;
            int width = Math.Min(two ? view.Width - 110 : view.Width - 16, 366);
            int x = two ? view.Right - width - 8 : view.X + (view.Width - width) / 2;
            int y = view.Y + (two ? 73 : playerHp <= 0 ? 62 : 6);
            int h = two ? 21 : 39;
            g.FillRectangle(drawCache.Brush(Color.FromArgb(224, 12, 16, 21)), x, y, width, h);
            Font small = drawCache.Font(8.5f, FontStyle.Bold);
            Font value = drawCache.Font(two ? 9f : 10f, FontStyle.Bold);
            Brush gold = drawCache.Brush(HtmlGold());
            Brush ink = drawCache.Brush(HtmlText());
            Brush redInk = drawCache.Brush(Color.FromArgb(255, 158, 146));
            Brush blueInk = drawCache.Brush(Color.FromArgb(146, 213, 255));
            string clockText = DeathmatchTimeLabel();
            if (!two)
            {
                string mode = SearchInPlay ? "SEARCH / RDS" : liteHardpoint != null ? "HARDPOINT / PTS" : TeamsInPlay ? "TDM / KILLS" : "FREE FOR ALL";
                DrawClippedText(g, mode, small, ink, new RectangleF(x+6, y+2, 108, 16), StringAlignment.Near);
                DrawClippedText(g, clockText, small, gold, new RectangleF(x+114, y+2, width-228, 16), StringAlignment.Center);
                DrawClippedText(g, "TAB / SELECT", small, ink, new RectangleF(x+width-114, y+2, 108, 16), StringAlignment.Far);
                y += 18;
            }
            else
            {
                DrawClippedText(g, clockText, small, gold, new RectangleF(x, y+3, 48, 17), StringAlignment.Center);
                x += 48;
                width -= 48;
            }
            if (TeamsInPlay)
            {
                int red, blue;
                LiteTeamTotals(out red, out blue);
                DrawClippedText(g, "YOU: " + LiteTeamName(team), small, team == 0 ? redInk : blueInk, new RectangleF(x, y+3, 77, 17), StringAlignment.Center);
                DrawClippedText(g, "RED " + red, value, redInk, new RectangleF(x+77, y+2, 69, 18), StringAlignment.Center);
                DrawClippedText(g, LiveTeamLead(red, blue), value, gold, new RectangleF(x+146, y+2, width-225, 18), StringAlignment.Center);
                DrawClippedText(g, "BLUE " + blue, value, blueInk, new RectangleF(x+width-79, y+2, 79, 18), StringAlignment.Center);
            }
            else
            {
                var rows = GetDeathmatchScoreRows(false);
                if (rows.Count == 0) return;
                bool tied = FreeForAllTied(rows);
                DrawClippedText(g, tied ? "TIED" : "LEADER", value, gold, new RectangleF(x, y+2, 80, 18), StringAlignment.Center);
                DrawClippedText(g, tied ? "First place" : rows[0].Name, value, ink, new RectangleF(x+80, y+2, width-167, 18), StringAlignment.Center);
                DrawClippedText(g, rows[0].Kills + (rows[0].Kills == 1 ? " KILL" : " KILLS"), value, gold, new RectangleF(x+width-87, y+2, 87, 18), StringAlignment.Center);
            }
        }

        internal static void TestLiveScores()
        {
            string before = Profile.TestDataDirectory;
            Profile.TestDataDirectory = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "lite-hud-" + Guid.NewGuid().ToString("N"));
            try
            {
                using (var f = new GameForm(true, new Profile(), deferTestAssets: true, rustHosted: true))
                using (var image = new Bitmap(960, 470))
                using (var g = Graphics.FromImage(image))
                {
                    f.deathmatchActive = true;
                    f.playerHp = 100;
                    f.deathmatchTimeRemaining = 497;
                    f.liteMatchRule = 1;
                    f.deathmatchBots.Add(new DeathmatchBot { Username = "Bot", Kills = 9 });
                    f.kills = 14;
                    AuthorityCheck(f.LiteTeamScore() == "RED 14   RED LEADS   BLUE 9", "solo team tally");
                    f.DrawLiteTeamIdentity(g, new Rectangle(0,0,960,540), 0);
                    f.splitScreenActive = true;
                    f.deathmatchPlayer2Kills = 26;
                    AuthorityCheck(f.LiteTeamScore() == "RED 23   BLUE LEADS   BLUE 26", "split seat and bot tally");
                    for (int i = 0; i < 2; i++) f.DrawLiteTeamIdentity(g, new Rectangle(480*i,0,480,540), i);
                    f.liteMatchRule = 2;
                    f.liteSearch = new LiteSearchRound(PointF.Empty, new PointF(8,8));
                    f.liteSearch.Wins[0] = f.liteSearch.Wins[1] = 2;
                    AuthorityCheck(f.LiteTeamScore() == "RED 2   TIED   BLUE 2", "round wins not eliminations");
                    for (int i = 0; i < 2; i++) f.DrawLiteTeamIdentity(g, new Rectangle(480*i,60,480,540), i);
                    f.liteSearch = null;
                    f.liteMatchRule = 3;
                    f.liteHardpoint = new LiteHardpoint();
                    f.liteHardpoint.Score[0] = 119.6;
                    f.liteHardpoint.Score[1] = 111.8;
                    AuthorityCheck(f.LiteTeamScore() == "RED 119   RED LEADS   BLUE 111", "hardpoint whole points");
                    for (int i = 0; i < 2; i++) f.DrawLiteTeamIdentity(g, new Rectangle(480*i,120,480,540), i);
                    f.liteHardpoint = null;
                    f.liteMatchRule = 0;
                    f.cachedScoreboardRows = new List<DeathmatchScoreRow> {
                        new DeathmatchScoreRow("A long handle that needs truncation", "P1", 9, 1, 900, true),
                        new DeathmatchScoreRow("Bot", "Bot", 9, 1, 900, false)
                    };
                    f.cachedScoreboardRowsAtTicks = DateTime.UtcNow.Ticks;
                    AuthorityCheck(FreeForAllTied(f.cachedScoreboardRows), "free for all exact tie");
                    f.DrawLiteTeamIdentity(g, new Rectangle(0,180,480,540), 0);
                    f.cachedScoreboardRows[1].Deaths++;
                    AuthorityCheck(!FreeForAllTied(f.cachedScoreboardRows), "free for all deaths break tie");
                    f.DrawLiteTeamIdentity(g, new Rectangle(480,180,480,540), 1);
                    f.deathmatchActive = false;
                    f.DrawLiteTeamIdentity(g, new Rectangle(0,240,480,540), 0);
                    g.Flush();
                    foreach (int y in new[] { 75, 135, 195, 255 })
                        AuthorityCheck(image.GetPixel(300,y).A != 0 && image.GetPixel(780,y).A != 0 &&
                            image.GetPixel(90,y).A == 0 && image.GetPixel(570,y).A == 0, "split score / map separation");
                    AuthorityCheck(image.GetPixel(300,315).A == 0, "no multiplayer strip in survival");
                    string preview = Environment.GetEnvironmentVariable("DHLITE_SCORE_PREVIEW");
                    if (!string.IsNullOrEmpty(preview)) image.Save(preview, System.Drawing.Imaging.ImageFormat.Png);
                    Console.WriteLine("Live score: kills, both seats, bots, round wins, hill points, FFA ties and viewport bounds passed.");
                }
            }
            finally { Profile.TestDataDirectory = before; }
        }

        private static PointF ObjectiveMapPoint(PointF point,double x,double y,double scale,double wx,double wy,double limit)
        {
            double a=(point.X-wx)*scale,b=(point.Y-wy)*scale;
            double ratio=Math.Min(1,limit/Math.Max(.001,Math.Max(Math.Abs(a),Math.Abs(b))));
            return new PointF((float)(x+a*ratio),(float)(y+b*ratio));
        }

        private void DrawSearchMap(Graphics g, double x, double y, double scale, int seat, double wx=0,double wy=0,double limit=double.PositiveInfinity)
        {
            if (!SearchInPlay) return;
            for (int i = 0; i < liteSearch.Sites.Length; i++)
            {
                PointF site = liteSearch.Sites[i];
                Color tint = liteSearch.ArmedSite == i ? HtmlDanger() : HtmlGold();
                PointF at = ObjectiveMapPoint(site,x,y,scale,wx,wy,limit);
                g.FillEllipse(drawCache.Brush(Color.FromArgb(220, 20, 22, 25)), at.X - 9, at.Y - 9, 18, 18);
                g.DrawString(i == 0 ? "A" : "B", drawCache.Font(9f, FontStyle.Bold), drawCache.Brush(tint), at,
                    drawCache.Format(StringAlignment.Center, StringAlignment.Center, StringTrimming.None, 0));
            }
            if (liteSearch.Break==0 && liteSearch.ArmedSite<0 && seat==liteSearch.Attacker)
            {
                var a=ObjectiveMapPoint(liteSearch.Bomb,x,y,scale,wx,wy,limit);
                float top=a.Y+(a.Y<y?-1:1)*10;
                var gold=drawCache.Brush(HtmlGold());
                var dark=drawCache.Brush(Color.FromArgb(23,20,15));
                g.FillRectangle(dark,a.X-8,top-5,16,11);
                g.FillRectangle(gold,a.X-6,top-3,12,7);
                g.FillRectangle(gold,a.X-3,top-6,6,4);
                g.FillRectangle(dark,a.X-1,top-5,2,2);
                g.FillRectangle(dark,a.X-1,top-1,2,3);
            }
        }

        private void DrawSearchStatus(Graphics g, Rectangle view, int seat, double x, double y, double hp)
        {
            if (!SearchInPlay) return;
            var r = liteSearch;
            string role = seat == r.Attacker ? "Attack" : "Defend";
            string status = r.Break > 0 ? (r.LastWinner == 0 ? "Red" : "Blue") + " takes the round" :
                role + (r.ArmedSite >= 0 ? " | Bomb at " + (char)('A' + r.ArmedSite) : seat!=r.Attacker ? " | Sites A / B" :
                    r.Carrier==seat ? " | Plant at A or B" : r.Loose ? " | Recover bomb" : " | Escort carrier");
            string board = Math.Ceiling(r.Break > 0 ? r.Break : r.Time) + "s   " + status;
            DrawClippedText(g, board, drawCache.Font(11f, FontStyle.Bold), drawCache.Brush(HtmlGold()),
                new RectangleF(view.X + (splitScreenActive ? 98 : 12), view.Y + (splitScreenActive ? 48 : hp <= 0 ? 103 : 72), view.Width - (splitScreenActive ? 108 : 24), 24), StringAlignment.Center);
            int site = LiteSearchRound.Nearest(r.Sites, x, y);
            if (hp > 0 && NearSearchObjective(x,y,seat))
            {
                bool arming = r.ArmedSite < 0;
                string action = r.Loose ? PromptInputLabel("use")+"  Pick up bomb"+(r.Priority>0 ? " | First pick "+Math.Ceiling(r.Priority)+"s" : "") :
                    searchSeat == seat ? (arming ? "Planting" : "Defusing") + " " +
                    Math.Min(100, (int)(r.ActionTime / (arming ? LiteSearchRound.PlantSeconds : LiteSearchRound.DisarmSeconds) * 100)) + "%"
                    : PromptInputLabel("use") + "  " + (arming ? "Plant" : "Defuse") + " site " + (char)('A' + site);
                DrawClippedText(g, action, drawCache.Font(13f, FontStyle.Bold), drawCache.Brush(HtmlText()),
                    new RectangleF(view.X + 12, view.Y + view.Height * .34f, view.Width - 24, 30), StringAlignment.Center);
            }
        }

        private int BotTeam(DeathmatchBot bot)
        {
            int slot = deathmatchBots.IndexOf(bot);
            return slot < 0 ? -1 : (slot + (splitScreenActive ? 2 : 1)) & 1;
        }

        private bool SameDeathmatchTeam(int a, int b)
        {
            return TeamsInPlay && a >= 0 && a == b;
        }

        private void LiteTeamEliminations(out int red, out int blue)
        {
            red = kills;
            blue = splitScreenActive ? deathmatchPlayer2Kills : 0;
            for (int i = 0; i < deathmatchBots.Count; i++)
            {
                if (((i + (splitScreenActive ? 2 : 1)) & 1) == 0) red += deathmatchBots[i].Kills;
                else blue += deathmatchBots[i].Kills;
            }
        }

        private void LiteTeamTotals(out int red, out int blue)
        {
            if (SearchInPlay) { red = liteSearch.Wins[0]; blue = liteSearch.Wins[1]; }
            else if (liteHardpoint != null) { red = (int)liteHardpoint.Score[0]; blue = (int)liteHardpoint.Score[1]; }
            else LiteTeamEliminations(out red, out blue);
        }

        private string LiteTeamScore()
        {
            int red, blue;
            LiteTeamTotals(out red, out blue);
            return "RED " + red + "   " + LiveTeamLead(red, blue) + "   BLUE " + blue;
        }

        private string LiteTeamOutcome()
        {
            int red, blue;
            LiteTeamTotals(out red, out blue);
            return red == blue ? "Draw" : red > blue ? "Red team wins" : "Blue team wins";
        }
    }
}
