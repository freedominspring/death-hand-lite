using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using Graphics = DeadSignalNative.ShooterCanvas;

namespace DeadSignalNative
{
    internal sealed class LiteStreakInventory
    {
        internal const int Count = 3;
        private static readonly int[] Threshold = { 5, 7, 9 };
        internal static readonly string[] Name = { "UAV", "Airstrike", "Helicopter" };
        private int kills, earned, spent;
        internal double ScanUntil;
        internal bool Targeting;
        internal double CursorX, CursorY, ScanAt;
        internal struct Blip { internal double X,Y,At; }
        internal readonly Dictionary<object,Blip> Contacts = new Dictionary<object,Blip>();

        internal void Credit() { if (kills < Threshold[Count - 1]) kills++; while (earned < Count && kills >= Threshold[earned]) earned++; }
        internal int Ready { get { return spent < earned ? spent : -1; } }
        internal int Next { get { return earned < Count ? Threshold[earned] - kills : 0; } }
        internal int Use() { int ready = Ready; if (ready >= 0) spent++; return ready; }
        internal void ResetLife() { kills = earned = spent = 0; Targeting = false; }
        internal void ResetMatch() { ResetLife(); ScanUntil = 0; Contacts.Clear(); }

        internal static void SelfTest()
        {
            var a = new LiteStreakInventory();
            var b = new LiteStreakInventory();
            for (int i = 0; i < 4; i++) a.Credit();
            if (a.Ready != -1 || a.Next != 1 || b.Next != 5) throw new InvalidOperationException("Streak trigger or seat isolation");
            a.Credit();
            if (a.Use() != 0 || a.Use() != -1) throw new InvalidOperationException("UAV must be consumed once");
            for (int i = 5; i < 20; i++) a.Credit();
            if (a.Use() != 1 || a.Use() != 2 || a.Use() != -1) throw new InvalidOperationException("Streak queue is not finite");
            a.ScanUntil = 12;
            a.ResetLife();
            if (a.Next != 5 || a.ScanUntil != 12) throw new InvalidOperationException("Life reset must not cancel an active scan");
            a.ResetMatch();
            if (a.ScanUntil != 0) throw new InvalidOperationException("Match reset retained a scan");
            Console.WriteLine("Lite streak inventory and seat isolation passed.");
        }
    }

    internal sealed partial class GameForm
    {
        private sealed class LiteSupport
        {
            internal int Owner, Kind, Pulses;
            internal DeathmatchBot Pilot;
            internal double X, Y, At;
            internal double Hp,Z,Heading,NextRotor,LastFlight,TurnUntil;
            internal int Lock=-1;
            internal bool Scanned;
        }

        private readonly LiteStreakInventory[] liteStreaks = { new LiteStreakInventory(), new LiteStreakInventory() };
        private readonly List<LiteSupport> liteSupport = new List<LiteSupport>();
        private bool liteSupportScoring;

        internal static void RunLiteCompetitiveSelfTest()
        {
            LiteStreakInventory.SelfTest();
            LiteHardpoint.SelfTest();
            string previous = Profile.TestDataDirectory;
            Profile.TestDataDirectory = Path.Combine(Path.GetTempPath(), "lite-support-test-" + Guid.NewGuid().ToString("N"));
            try
            {
                RunAuthorityFixture(form =>
                {
                    PrepareDeathmatchPolishFixture(form);
                    form.deathmatchActive = true;
                    form.liteMatchRule = 1;
                    form.currentRunId = "streak-action-test";
                    form.runStartedAt = DateTime.UtcNow;
                    form.liteStreaks[0].Credit();
                    form.liteStreaks[0].Credit();
                    form.UseLiteStreak();
                    AuthorityCheck(form.liteOfflineActions.Count == 0, "locked support was consumed");
                    for (int i = 2; i < 9; i++) form.liteStreaks[0].Credit();
                    form.UseLiteStreak();
                    AuthorityCheck(form.LiteScanActive(0) && !form.LiteScanActive(1), "UAV reveal leaked across seats");
                    form.UseLiteStreak();
                    AuthorityCheck(form.liteStreaks[0].Targeting && form.liteSupport.Count==0,"opening the strike map spent the strike");
                    form.ConfirmLiteTarget(0);
                    var support = form.liteSupport[0];
                    support.X = form.playerX;
                    support.Y = form.playerY;
                    var opponent = PolishTestBot(form, 1, support.X + .5, support.Y);
                    var ally = PolishTestBot(form, 1, support.X, support.Y + .5);
                    AuthorityCheck(form.BotTeam(opponent) == 1 && form.BotTeam(ally) == 0, "test bot team assignment");
                    double allyHealth = ally.Hp;
                    form.TickLiteStreaks();
                    AuthorityCheck(opponent.Hp > 0, "support failed to give a warning");
                    form.combatTime = support.At+1;
                    form.TickLiteStreaks();
                    AuthorityCheck(opponent.Hp == 0 && ally.Hp == allyHealth && form.playerHp == 100, "support side/health regression");
                    form.TestImpactAndVitals(opponent,ally);

                    form.weaponIndex = 0;
                    form.weapons[0].Ammo = 1;
                    form.weapons[0].Reserve = 5;
                    form.StartReload();
                    form.CommitReloadAmmo(0);
                    form.CommitReloadAmmo(0);
                    form.RecordLiteAction(2, "death", "test opponent");
                    AuthorityCheck(form.liteOfflineActions.FindAll(e => (string)e["type"] == "reload_committed").Count == 1
                        && form.liteSecondActions.Count == 1 && form.liteSecondActions[0].ContainsKey("timestamp"), "action attribution or duplicate ammo commit");
                    form.deathmatchActive = false;
                    form.UseLiteStreak();
                    AuthorityCheck(form.liteStreaks[0].Ready == 2 && form.liteSupport.Count == 0, "support used in survival");
                    form.deathmatchActive=true;form.playerHp=100;
                    form.exteriorCellCache=new bool[form.content.MapW*form.content.MapH];
                    form.UseLiteStreak();
                    AuthorityCheck(form.liteStreaks[0].Ready==2 && form.liteSupport.Count==0,"a roof consumed the helicopter");
                    for(int x=8;x<=14;x++)for(int y=3;y<=8;y++)form.exteriorCellCache[form.RenderCellIndex(x,y)]=true;
                    form.UseLiteStreak();
                    var heli=form.liteSupport.Find(e=>e.Kind==2);
                    AuthorityCheck(heli!=null && heli.Z>2.7 && heli.Hp==AircraftHealth && AircraftMesh().Length>=28,"helicopter deployment or mesh missing");
                    AuthorityCheck(form.LiteSupportDamage(heli,5.2,heli.X,heli.Y)>0,"outdoor target missed");
                    form.exteriorCellCache[form.RenderCellIndex((int)heli.X,(int)heli.Y)]=false;
                    AuthorityCheck(form.LiteSupportDamage(heli,5.2,heli.X,heli.Y)==0,"helicopter ignored roof");
                    form.exteriorCellCache[form.RenderCellIndex((int)heli.X,(int)heli.Y)]=true;
                    AuthorityCheck(form.SkyLane(heli.X-1,heli.Y,heli.X+1,heli.Y),"open roof lane");
                    form.exteriorCellCache[form.RenderCellIndex((int)heli.X,(int)heli.Y)]=false;
                    AuthorityCheck(!form.SkyLane(heli.X-1,heli.Y,heli.X+1,heli.Y),"aircraft shot over a roof");
                    form.exteriorCellCache[form.RenderCellIndex((int)heli.X,(int)heli.Y)]=true;
                    opponent.Hp=100;opponent.X=heli.X;opponent.Y=heli.Y;
                    ally.Hp=100;ally.X=heli.X;ally.Y=heli.Y;
                    form.combatTime=heli.At-.6;form.TickLiteStreaks();
                    AuthorityCheck(heli.Lock==form.deathmatchBots.IndexOf(opponent)+2,"missing warning");
                    opponent.X=1;opponent.Y=1;
                    form.combatTime=heli.At;form.TickLiteStreaks();
                    AuthorityCheck(opponent.Hp==100 && ally.Hp==100,"damage after reaching cover");
                    opponent.X=heli.X;opponent.Y=heli.Y;
                    form.combatTime=heli.At-.6;form.TickLiteStreaks();
                    form.combatTime=heli.At;form.TickLiteStreaks();
                    AuthorityCheck(opponent.Hp<100 && ally.Hp==100,"aircraft team damage");
                    heli.Pulses=AircraftPasses;heli.At=form.combatTime+1.4;
                    heli.X=form.playerX+.4;heli.Y=form.playerY;heli.Z=.52;
                    double dealt;var ray=new ThirdPersonPellet();
                    AuthorityCheck(!form.HitAircraft(0,0,form.ViewCenterY(),10,form.weapons[0],out dealt,ray),"own helicopter hit");
                    AuthorityCheck(!form.HitAircraft(1,Math.PI,form.ViewCenterY(),10,form.weapons[0],out dealt,ray),"miss hit aircraft");
                    AuthorityCheck(!form.HitAircraft(1,0,form.ViewCenterY(),.2,form.weapons[0],out dealt,ray),"hit aircraft beyond nearer actor");
                    AuthorityCheck(heli.Pulses==16 && AircraftHealth==1500 && heli.At+15*AircraftInterval-form.combatTime>21,
                        "support expires too early");
                    for(int n=0;n<12;n++)
                        AuthorityCheck(form.HitAircraft(1,0,form.ViewCenterY(),10,form.weapons[0],out dealt,ray) &&
                            form.liteSupport.Contains(heli) && dealt>0, "helicopter failed sustained damage check");
                    heli.Hp=1;
                    AuthorityCheck(form.HitAircraft(1,0,form.ViewCenterY(),10,form.weapons[0],out dealt,ray) && dealt==1 && !form.liteSupport.Contains(heli),"hostile shot failed to cancel support");
                });
            }
            finally { Profile.TestDataDirectory = previous; }
            Console.WriteLine("Windows live combat fixture: support damage, allies, Zombies exclusion and action attribution passed.");
        }

        private bool LiteStreaksEnabled
        {
            get { return LiteOffline.Enabled && deathmatchActive && !NetworkDeathmatchActive; }
        }
        private bool AlliedAircraft(int seat,LiteSupport e){return (e.Pilot==null && e.Owner==seat)||SameDeathmatchTeam(seat,e.Pilot==null?e.Owner:BotTeam(e.Pilot));}
        private void BotSupportCredit(DeathmatchBot bot){
            if(!LiteStreaksEnabled||liteSupportScoring||++bot.AirChain!=9)return;
            DeployAirSupport(-1,bot,bot.X,bot.Y,bot.Angle);
        }

        private const double AircraftHealth=1500;
        private const int AircraftPasses=16;
        private const double AircraftInterval=1.35, AircraftReach=6.5, AircraftPower=42;
        private bool OpenSky(int x,int y)
        {
            return content.IsInside(x,y) && TileAt(x,y)==0 && exteriorCellCache!=null &&
                exteriorCellCache[RenderCellIndex(x,y)];
        }

        private bool DeployAirSupport(int seat,DeathmatchBot bot,double x,double y,double yaw)
        {
            // Score open landing zones once per call, not each frame. Leave a rotor span around the hull.
            double ax=x+8*Math.Cos(yaw),ay=y+8*Math.Sin(yaw);
            double best=double.PositiveInfinity,bx=0,by=0;
            for(int j=1;j<content.MapH-1;j++)
            for(int i=1;i<content.MapW-1;i++){
                if(!OpenSky(i,j))continue;
                double rank=Distance(ax,ay,i+.5,j+.5)+3*Math.Max(0,6-Distance(x,y,i+.5,j+.5));
                if(rank>=best)continue;
                bool valid=true;
                foreach(var other in liteSupport)
                    if(other.Kind==2&&Distance(other.X,other.Y,i+.5,j+.5)<2.5){valid=false;break;}
                for(int dy=-1;dy<=1&&valid;dy++)
                    for(int dx=-1;dx<=1;dx++)if(!OpenSky(i+dx,j+dy)){valid=false;break;}
                if(valid){best=rank;bx=i+.5;by=j+.5;}
            }
            if(double.IsInfinity(best))return false;
            liteSupport.Add(new LiteSupport{Pilot=bot,Owner=seat,Kind=2,X=bx,Y=by,Hp=AircraftHealth,Z=2.85,
                Heading=yaw,LastFlight=combatTime,Pulses=AircraftPasses,At=combatTime+1.4});
            return true;
        }

        private void ResetLiteStreaks()
        {
            foreach (var streak in liteStreaks) streak.ResetMatch();
            liteSupport.Clear();
        }

        private void UseLiteStreak()
        {
            if (!LiteStreaksEnabled || SearchIntermission || playerHp <= 0.0) return;
            int seat = ActiveSplitPlayerIndex() - 1;
            var streak = liteStreaks[seat];
            int ready = streak.Ready;
            if (ready < 0) return;
            if (ready == 1)
            {
                streak.Targeting=true;streak.CursorX=playerX;streak.CursorY=playerY;
                fireHeld=false;if(!splitScreenActive) ReleaseMouseLook();return;
            }
            if(ready==2&&!DeployAirSupport(seat,null,playerX,playerY,playerAngle)){
                SetMessage("Airspace busy. Support retained.",1.5);return;
            }
            streak.Use();
            RecordLiteAction(seat + 1, "streak_used", LiteStreakInventory.Name[ready]);
            if (ready == 0)
            {
                streak.ScanUntil = combatTime + 12;
                streak.ScanAt=combatTime;streak.Contacts.Clear();
                audio.Play("pickup");
            }
        }

        private bool SkyBox(double x,double y,double pad)
        {
            int right=(int)Math.Floor(x+pad),bottom=(int)Math.Floor(y+pad);
            for(int j=(int)Math.Floor(y-pad);j<=bottom;j++)
                for(int i=(int)Math.Floor(x-pad);i<=right;i++)
                    if(!OpenSky(i,j))return false;
            return true;
        }
        private bool SkyLane(double x,double y,double toX,double toY)
        {
            int steps=Math.Max(1,(int)Math.Ceiling(Distance(x,y,toX,toY)*10));
            for(int i=0;i<=steps;i++){
                double t=i/(double)steps;
                if(!SkyBox(x+t*(toX-x),y+t*(toY-y),.06))return false;
            }
            return true;
        }

        // Seat slots stay absolute even when a split player borrows P1 feedback.
        private bool AirContact(LiteSupport e,int slot,out double x,out double y)
        {
            x=y=0;
            if(slot==0){
                if(playerHp<=0||AlliedAircraft(0,e))return false;
                x=playerX;y=playerY;
            }else if(slot==1){
                if(!SplitSecondPlayerAlive()||AlliedAircraft(1,e))return false;
                x=splitSecondPlayer.X;y=splitSecondPlayer.Y;
            }else{
                if(slot<2||slot-2>=deathmatchBots.Count)return false;
                var b=deathmatchBots[slot-2];
                if(b.Hp<=0||b==e.Pilot||SameDeathmatchTeam(e.Pilot==null?e.Owner:BotTeam(e.Pilot),BotTeam(b)))return false;
                x=b.X;y=b.Y;
            }
            return Distance(e.X,e.Y,x,y)<AircraftReach && LiteSupportDamage(e,AircraftReach,x,y)>0;
        }
        private void PatrolAircraft(LiteSupport e)
        {
            double dt=Math.Max(0,Math.Min(.1,combatTime-e.LastFlight));
            e.LastFlight=combatTime;
            e.Heading+=dt*(combatTime<e.TurnUntil?1.9:.18);
            double nx=e.X+Math.Cos(e.Heading)*dt*1.12,ny=e.Y+Math.Sin(e.Heading)*dt*1.12;
            bool open=SkyBox(nx,ny,1.12);
            if(open)foreach(var other in liteSupport)
                if(other!=e&&other.Kind==2&&Distance(nx,ny,other.X,other.Y)<2.5){open=false;break;}
            if(open){e.X=nx;e.Y=ny;}
            else if(combatTime>=e.TurnUntil)e.TurnUntil=combatTime+1.1;
            e.Z=2.85+.065*Math.Sin(combatTime*2.4+e.Owner);
            if(e.Scanned || e.At-combatTime>.70)return;
            e.Scanned=true;
            double best=AircraftReach;
            for(int slot=0;slot<2+deathmatchBots.Count;slot++){
                double x,y;
                if(!AirContact(e,slot,out x,out y))continue;
                double d=Distance(e.X,e.Y,x,y);
                if(d<best){best=d;e.Lock=slot;}
            }
        }

        private void TickLiteStreaks()
        {
            if (!LiteStreaksEnabled || SearchIntermission) return;
            for(int seat=0;seat<(splitScreenActive?2:1);seat++)
            {
                var s=liteStreaks[seat];if(!LiteScanActive(seat)||combatTime<=s.ScanAt) continue;
                foreach(var bot in deathmatchBots) if(bot.Hp>0&&!SameDeathmatchTeam(seat,BotTeam(bot))) SampleLiteScan(s,bot,bot.X,bot.Y);
                if(splitScreenActive&&!SameDeathmatchTeam(seat,1-seat)){
                    if(seat==0 && splitSecondPlayer.Hp>0)SampleLiteScan(s,splitSecondPlayer,splitSecondPlayer.X,splitSecondPlayer.Y);
                    if(seat==1 && playerHp>0)SampleLiteScan(s,this,playerX,playerY);
                }
                s.ScanAt=combatTime;
            }
            for (int i = liteSupport.Count - 1; i >= 0; i--)
            {
                LiteSupport effect = liteSupport[i];
                if(effect.Kind==2)PatrolAircraft(effect);
                if(effect.Kind==2 && combatTime>=effect.NextRotor){
                    double d=Distance(playerX,playerY,effect.X,effect.Y);
                    if(splitScreenActive&&splitSecondPlayer!=null)d=Math.Min(d,Distance(splitSecondPlayer.X,splitSecondPlayer.Y,effect.X,effect.Y));
                    audio.PlayAtVolume("support_rotor",(int)(audio.Volume*.95/(1+.085*d)));effect.NextRotor=combatTime+1;
                }
                if (combatTime < effect.At) continue;
                if (--effect.Pulses <= 0) liteSupport.RemoveAt(i);
                else effect.At = combatTime + (effect.Kind==2 ? AircraftInterval : 1.5);
                double radius = effect.Kind == 1 ? 3.8 : effect.Kind==2 ? AircraftReach : 5.2;
                if(effect.Kind==2){
                    double x,y;
                    // Spend the pass even if the warned opponent has moved under cover.
                    if(!AirContact(effect,effect.Lock,out x,out y)){
                        effect.Lock=-1;effect.Scanned=false;continue;
                    }
                    SpawnFieryExplosion(x,y,.42,0);
                }else SpawnFieryExplosion(effect.X, effect.Y, radius, effect.Kind == 1 ? 140 : 38);
                audio.Play(effect.Kind == 1 ? "explosion" : "rifle");
                liteSupportScoring = true;
                try
                {
                    if(effect.Pilot!=null){
                        var bot=effect.Pilot;var weapon=WeaponForIndex(bot.WeaponIndex);
                        foreach(var victim in deathmatchBots){if(effect.Kind==2 && effect.Lock!=deathmatchBots.IndexOf(victim)+2)continue;
                            if(victim==bot||victim.Hp<=0||SameDeathmatchTeam(BotTeam(bot),BotTeam(victim)))continue;
                            double amt=LiteSupportDamage(effect,radius,victim.X,victim.Y);if(amt>0)ApplyDeathmatchBotDamageToBot(bot,victim,amt,false,weapon,false);}
                        double p1=LiteSupportDamage(effect,radius,playerX,playerY);
                        if((effect.Kind!=2||effect.Lock==0)&&playerHp>0&&p1>0&&!AlliedAircraft(0,effect))ApplyDeathmatchBotDamageToTarget(1,p1,false,bot.Username,bot.WeaponIndex,false);
                        if((effect.Kind!=2||effect.Lock==1)&&splitScreenActive&&splitSecondPlayer!=null&&splitSecondPlayer.Hp>0&&!AlliedAircraft(1,effect)){
                            double p2=LiteSupportDamage(effect,radius,splitSecondPlayer.X,splitSecondPlayer.Y);
                            if(p2>0)ApplyDeathmatchBotDamageToTarget(2,p2,false,bot.Username,bot.WeaponIndex,false);}
                    }else if (effect.Owner == 0 || !TryRunWithSplitFeedbackPlayer(2, () => ApplyLiteSupport(effect, radius)))
                        ApplyLiteSupport(effect, radius);
                }
                finally { liteSupportScoring = false; effect.Lock=-1;effect.Scanned=false; }
            }
        }

        private double LiteSupportDamage(LiteSupport effect, double radius, double x, double y)
        {
            if(effect.Kind==2 && (!SkyLane(effect.X,effect.Y,x,y) || !CrewClear(effect.X,effect.Y,x,y)))return 0;
            double distance = Distance(effect.X, effect.Y, x, y);
            if (distance >= radius || !HasShotLineOfSight(effect.X, effect.Y, x, y, .08)) return 0.0;
            return (effect.Kind == 1 ? 140.0 : effect.Kind == 3 ? 36.0 : AircraftPower) * (1.0 - (effect.Kind==2 ? .44 : .65) * distance / radius);
        }

        private void ApplyLiteSupport(LiteSupport effect, double radius)
        {
            if (effect.Owner == 1 && !splitScreenUpdatingSecondPlayer) return;
            foreach (var bot in deathmatchBots)
            {
                if (effect.Kind==2 && effect.Lock!=deathmatchBots.IndexOf(bot)+2) continue;
                if (bot.Hp <= 0 || SameDeathmatchTeam(effect.Owner, BotTeam(bot))) continue;
                double damage = LiteSupportDamage(effect, radius, bot.X, bot.Y);
                if (damage <= 0) continue;
                damage = Math.Min(bot.Hp, damage);
                RecordRunDamageDealt(damage);
                bot.Hp -= damage;
                bot.LastHitTimer = 0.3;
                bot.BodyHit.Start(combatTime,Math.Atan2(bot.Y-effect.Y,bot.X-effect.X));
                bot.HealthRegenBlockTimer = DeathmatchHealthRegenDelaySeconds;
                if (bot.Hp > 0) continue;
                CreditDeathmatchKill(bot.X, bot.Y, false, bot.Username, false, false);
                bot.Deaths++;
                BeginDeathmatchBotRespawn(bot);
            }
            if(effect.Kind==2 && effect.Lock!=1-effect.Owner)return;
            var other = effect.Owner == 0 ? splitSecondPlayer : splitPlayerScratch;
            if (!splitScreenActive || SameDeathmatchTeam(effect.Owner, 1 - effect.Owner) || other == null || other.Hp <= 0) return;
            double amount = LiteSupportDamage(effect, radius, other.X, other.Y);
            if (amount <= 0) return;
            string attacker = ActiveProgressProfile().Username;
            amount = Math.Min(other.Hp, amount);
            RecordRunDamageDealt(amount);
            other.Hp -= amount;
            other.HealthRegenBlockTimer = DeathmatchHealthRegenDelaySeconds;
            AddDeathmatchDamageCueToState(other, amount, false, attacker);
            if (other.Hp > 0) return;
            CreditDeathmatchKill(other.X, other.Y, false, other.Username, true, false);
            if (effect.Owner == 0) BeginDeathmatchRespawn(true, attacker, "p1");
            else BeginDeathmatchRespawnForState(other, profile.Username, profile.UserId, false, attacker, "p2");
        }

        private bool LiteScanActive(int seat) { return liteStreaks[seat].ScanUntil > combatTime; }
        private void SampleLiteScan(LiteStreakInventory s,object key,double tx,double ty)
        {
            double phase=s.ScanUntil-12+3*tx/Math.Max(1,content.MapW);
            if(Math.Floor((combatTime-phase)/3)>Math.Floor((s.ScanAt-phase)/3))
                s.Contacts[key]=new LiteStreakInventory.Blip{X=tx,Y=ty,At=combatTime};
        }
        private void ConfirmLiteTarget(int seat)
        {
            var s=liteStreaks[seat];if(!s.Targeting||!LiteStreaksEnabled||SearchIntermission||s.Ready!=1)return;
            if(TileAt((int)s.CursorX,(int)s.CursorY)>0)return;
            s.Targeting=false;s.Use();RecordLiteAction(seat+1,"streak_used","Airstrike");
            if(running&&!splitScreenActive&&!ControllerUsable())CaptureMouseLook();
            for(int i=0;i<3;i++){
                double x=s.CursorX+(i-1)*2;
                if(x>=0&&x<content.MapW&&TileAt((int)x,(int)s.CursorY)==0)
                    liteSupport.Add(new LiteSupport{Owner=seat,Kind=1,Pulses=1,X=x,Y=s.CursorY,At=combatTime+1.4+i*.2});
            }
        }
        private void MoveStrikeCursor(int seat,double x,double y)
        {
            var s=liteStreaks[seat];s.CursorX=Clamp(s.CursorX+x,.5,content.MapW-.5);s.CursorY=Clamp(s.CursorY+y,.5,content.MapH-.5);
        }
        private RectangleF strikeMapBounds;

        private void DrawLiteScan(Graphics g, int seat, int x, int y, double scale, double wx, double wy, double limit)
        {
            if (!LiteStreaksEnabled){
                if(!deathmatchActive)foreach(var bot in hordeBots)if(bot.Hp>0)DrawMiniClampedDot(g,x,y,scale,wx,wy,bot.X,bot.Y,Color.Aquamarine,5,limit);
                return;
            }
            var s=liteStreaks[seat];bool full=double.IsInfinity(limit);
            foreach(var bot in deathmatchBots)if(bot.Hp>0&&SameDeathmatchTeam(seat,BotTeam(bot)))
                DrawMiniClampedDot(g,x,y,scale,wx,wy,bot.X,bot.Y,Color.Aquamarine,5,limit);
            foreach(var e in liteSupport)if(e.Kind==2){
                double dx=(e.X-wx)*scale,dy=(e.Y-wy)*scale,k=Math.Min(1,limit/Math.Max(.001,Math.Max(Math.Abs(dx),Math.Abs(dy))));
                float mx=x+(float)(dx*k),my=y+(float)(dy*k);
                var pen=drawCache.Pen(AlliedAircraft(seat,e)?Color.Aquamarine:Color.Salmon,2);
                g.DrawLine(pen,mx-5,my-2,mx+5,my-2);g.DrawLine(pen,mx,my-2,mx,my+3);g.DrawLine(pen,mx-3,my+3,mx+3,my+3);
            }
            if(full && s.Targeting){
                float tx=(float)(x+s.CursorX*scale),ty=(float)(y+s.CursorY*scale);
                var pen=drawCache.Pen(HtmlGold(),2);g.DrawLine(pen,tx-9,ty,tx+9,ty);g.DrawLine(pen,tx,ty-9,tx,ty+9);
                if(!splitScreenActive)strikeMapBounds=new RectangleF(x,y,(float)(content.MapW*scale),(float)(content.MapH*scale));
                DrawClippedText(g,splitScreenActive||ControllerUsable()?"AIRSTRIKE   Stick: aim   A: confirm   B: cancel":"AIRSTRIKE   Click floor or arrows + Enter   Esc: cancel",drawCache.Font(9,FontStyle.Bold),drawCache.Brush(HtmlGold()),new RectangleF(x,y-20,(float)(content.MapW*scale),19),StringAlignment.Center);
            }
            if(!LiteScanActive(seat))return;
            double beam=x+((((combatTime-s.ScanUntil+12)/3)%1)*content.MapW-wx)*scale;
            double extent=full?0:Math.Sqrt(Math.Max(0,limit*limit-(beam-x)*(beam-x)));
            if(full||Math.Abs(beam-x)<limit)g.DrawLine(drawCache.Pen(Color.FromArgb(155,66,235,156),2),(float)beam,(float)(full?y:y-extent),(float)beam,(float)(full?y+content.MapH*scale:y+extent));
            foreach(var c in s.Contacts.Values)if(combatTime-c.At<3) DrawMiniClampedDot(g,x,y,scale,wx,wy,c.X,c.Y,HtmlDanger(),5,limit);
        }

        private void DrawLiteStreakHud(Graphics g, Rectangle view, int seat)
        {
            if (!LiteStreaksEnabled) return;
            var streak = liteStreaks[seat];
            string hint = streak.Ready >= 0 ? LiteStreakInventory.Name[streak.Ready] + "  [" +
                (splitScreenActive || ControllerUsable() ? "D-pad Left + RB" : KeyLabel(profile.BindingFor("streak"))) + "]"
                : streak.Next > 0 ? "Support in " + streak.Next.ToString(CultureInfo.InvariantCulture) + (streak.Next == 1 ? " kill" : " kills") : "";
            if (LiteScanActive(seat)) hint = "UAV " + Math.Ceiling(streak.ScanUntil - combatTime).ToString(CultureInfo.InvariantCulture) + "s  " + hint;
            foreach (var effect in liteSupport)
                if (!AlliedAircraft(seat,effect))
                {
                    if(effect.Kind==2 && effect.Lock==seat){hint="Helicopter lock | Find cover";break;}
                    hint = "Incoming " + LiteStreakInventory.Name[effect.Kind];
                }
            if (hint.Length == 0) return;
            DrawClippedText(g, hint, drawCache.Font(9.0f, FontStyle.Bold), drawCache.Brush(HtmlGold()),
                new RectangleF(view.X + 8, view.Y + (splitScreenActive ? 138 : 126), view.Width - 16, 17), StringAlignment.Near);
        }
    }
}
