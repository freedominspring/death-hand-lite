using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;
using Graphics = DeadSignalNative.ShooterCanvas;

namespace DeadSignalNative
{
    // Reused, fixed-size pose history, not video or authoritative gameplay state.
    internal struct KillCamPose
    {
        internal string Id, Name;
        internal int Life, Weapon, Character, Stance;
        internal double X, Y, Z, Angle, Pitch, Hp, Ads, Bob, Fire, Reload, ReloadTotal, Melee, Throw, ThrowTotal, ViewDrop, StanceDrop;
        internal bool Pink, Red, RedDot;

        internal static KillCamPose Blend(KillCamPose a, KillCamPose b, double t)
        {
            if (a.Id != b.Id || a.Life != b.Life || (a.X-b.X)*(a.X-b.X)+(a.Y-b.Y)*(a.Y-b.Y) > 9) return a;
            KillCamPose p = a;
            p.X += (b.X-a.X)*t; p.Y += (b.Y-a.Y)*t; p.Z += (b.Z-a.Z)*t;
            double angle = Math.Atan2(Math.Sin(b.Angle-a.Angle), Math.Cos(b.Angle-a.Angle));
            p.Angle += angle*t; p.Pitch += (b.Pitch-a.Pitch)*t; p.Ads += (b.Ads-a.Ads)*t;
            p.Bob += (b.Bob-a.Bob)*t;
            return p;
        }
    }

    internal sealed class KillCamFrame
    {
        internal double Time;
        internal int Count;
        internal readonly KillCamPose[] Actors = new KillCamPose[12];
        internal int Find(string id, int life)
        {
            for (int i=0; i<Count; i++) if (Actors[i].Id == id && Actors[i].Life == life) return i;
            return -1;
        }
        internal KillCamFrame Copy()
        {
            var copy = new KillCamFrame { Time=Time, Count=Count };
            Array.Copy(Actors, copy.Actors, Count); return copy;
        }
    }

    internal sealed class KillCamClip
    {
        internal readonly KillCamFrame[] Frames;
        internal readonly string KillerId, KillerName;
        internal readonly int KillerLife;
        internal double Elapsed;
        internal bool Skipped;
        internal double Duration { get { return Math.Min(2.5, Frames[Frames.Length-1].Time-Frames[0].Time+0.2); } }
        internal bool Active { get { return !Skipped && Elapsed < Duration; } }
        internal KillCamClip(KillCamFrame[] frames, KillCamPose killer)
        { Frames=frames; KillerId=killer.Id; KillerName=killer.Name; KillerLife=killer.Life; }
        internal void Sample(out KillCamFrame a, out KillCamFrame b, out double fraction)
        {
            double time=Frames[0].Time+Elapsed;
            int index=0;
            while(index+1<Frames.Length && Frames[index+1].Time<=time) index++;
            a=Frames[index]; b=Frames[Math.Min(index+1, Frames.Length-1)];
            fraction=b.Time>a.Time ? Math.Max(0,Math.Min(1,(time-a.Time)/(b.Time-a.Time))) : 0;
        }
    }

    internal sealed class KillCamHistory
    {
        internal const int Capacity=40;
        private readonly KillCamFrame[] frames = new KillCamFrame[Capacity];
        private int next, count;
        internal int Count { get { return count; } }
        internal KillCamHistory() { for(int i=0;i<Capacity;i++) frames[i]=new KillCamFrame(); }
        internal void Clear() { next=count=0; foreach(var f in frames) { f.Count=0; Array.Clear(f.Actors,0,f.Actors.Length); } }
        internal KillCamFrame Record(double time)
        {
            int last=(next+Capacity-1)%Capacity;
            if(count>0 && Math.Abs(frames[last].Time-time)<0.00001) { frames[last].Count=0; return frames[last]; }
            KillCamFrame frame=frames[next]; frame.Time=time; frame.Count=0;
            next=(next+1)%Capacity; count=Math.Min(Capacity,count+1); return frame;
        }
        internal KillCamClip Create(string killerId, string killerName, string victimId, int expectedLife=-1)
        {
            if(count<2) return null;
            KillCamFrame last=null;
            int endOffset=0;
            KillCamPose killer=new KillCamPose(); bool found=false;
            // A delayed death can arrive just after the killer respawns. Use that killer's old life.
            for(;endOffset<count && !found;endOffset++) {
                last=frames[(next+Capacity-1-endOffset)%Capacity];
                for(int i=0;i<last.Count;i++) {
                    KillCamPose actor=last.Actors[i];
                    if(actor.Id==victimId || expectedLife>=0 && actor.Life!=expectedLife) continue;
                    if(!string.IsNullOrEmpty(killerId) ? actor.Id==killerId :
                        !string.IsNullOrEmpty(killerName) && string.Equals(actor.Name,killerName,StringComparison.OrdinalIgnoreCase))
                    { killer=actor; found=true; break; }
                }
            }
            if(!found) return null;
            var selected=new List<KillCamFrame>(30);
            for(int offset=endOffset-1;offset<count;offset++) {
                KillCamFrame frame=frames[(next+Capacity-1-offset)%Capacity];
                if(last.Time-frame.Time>2.2 || frame.Find(killer.Id,killer.Life)<0) break;
                selected.Add(frame.Copy());
            }
            if(selected.Count<2 || last.Time-selected[selected.Count-1].Time<0.08) return null;
            selected.Reverse();
            int endIndex=selected[selected.Count-1].Find(killer.Id,killer.Life);
            if(selected[selected.Count-1].Actors[endIndex].Melee<=0 && selected[selected.Count-1].Actors[endIndex].Throw<=0)
                selected[selected.Count-1].Actors[endIndex].Fire=1;
            return new KillCamClip(selected.ToArray(),killer);
        }
    }

    internal sealed partial class GameForm
    {
        private readonly KillCamHistory deathmatchKillCamHistory = new KillCamHistory();
        private readonly KillCamClip[] deathmatchKillCams = new KillCamClip[2];
        private readonly bool[] killCamControllerSkipHeld = new bool[2];
        private bool killCamKeyboardSkipHeld, deathmatchKillCamRendering;
        private double deathmatchKillCamSampleTimer;
        private KillCamClip deathmatchRenderingClip;
        private KillCamPose deathmatchRenderingKiller;
        private readonly SplitScreenPlayerState killCamLiveState = new SplitScreenPlayerState();
        private readonly SplitScreenPlayerState killCamCaptureState = new SplitScreenPlayerState();
        private readonly SplitScreenPlayerState killCamCameraState = new SplitScreenPlayerState();
        private readonly SplitScreenPlayerState[] killCamActorStates = new SplitScreenPlayerState[12];
        private Weapon[] killCamWeapons;

        private void ResetDeathmatchKillCams()
        {
            deathmatchKillCamHistory.Clear(); deathmatchKillCams[0]=deathmatchKillCams[1]=null;
            deathmatchKillCamSampleTimer=0;
        }

        private void UpdateDeathmatchKillCams(double dt)
        {
            if(!deathmatchActive || !running || gameOver) {
                if(deathmatchKillCamHistory.Count>0) ResetDeathmatchKillCams(); return;
            }
            for(int i=0;i<2;i++) {
                KillCamClip clip=deathmatchKillCams[i];
                bool dead=i==0 ? playerHp<=0 : splitScreenActive && splitSecondPlayer!=null && splitSecondPlayer.Hp<=0;
                if(!dead) deathmatchKillCams[i]=null;
                else if(clip!=null) clip.Elapsed+=dt;
            }
            deathmatchKillCamSampleTimer-=dt;
            if(deathmatchKillCamSampleTimer<=0) { deathmatchKillCamSampleTimer=1.0/12; CaptureDeathmatchKillCamFrame(); }
        }

        private void CaptureDeathmatchKillCamFrame()
        {
            if(!deathmatchActive || deathmatchKillCamRendering || weapons==null) return;
            KillCamFrame frame=deathmatchKillCamHistory.Record(combatTime);
            SplitScreenPlayerState primary=splitScreenUpdatingSecondPlayer ? splitPlayerScratch : killCamLiveState;
            if(!splitScreenUpdatingSecondPlayer) SaveActivePlayerTo(primary);
            AddKillCamPlayer(frame,primary,"p1",deathmatchDeaths);
            if(splitScreenActive && splitSecondPlayer!=null) {
                if(splitScreenUpdatingSecondPlayer) {
                    SaveActivePlayerTo(killCamCaptureState);
                    // SaveActivePlayerTo normally supplies P1's identity for scratch states.
                    killCamCaptureState.Username=splitSecondPlayer.Username; killCamCaptureState.Character=splitSecondPlayer.Character;
                    killCamCaptureState.PinkPistolEquipped=splitSecondPlayer.PinkPistolEquipped;
                    killCamCaptureState.RedPistolEquipped=splitSecondPlayer.RedPistolEquipped;
                    AddKillCamPlayer(frame,killCamCaptureState,"p2",splitSecondPlayer.Deaths);
                } else AddKillCamPlayer(frame,splitSecondPlayer,"p2",splitSecondPlayer.Deaths);
            }
            foreach(DeathmatchBot bot in deathmatchBots) {
                if(frame.Count>=12) break;
                frame.Actors[frame.Count++]=new KillCamPose { Id="bot:"+bot.Id, Name=bot.Username, Life=bot.Deaths,
                    X=bot.X,Y=bot.Y,Angle=bot.Angle,Hp=bot.Hp,Weapon=bot.WeaponIndex,Character=bot.Character,
                    Pitch=bot.DeathmatchBrain==null || bot.DeathmatchBrain.Human==null?0:Math.Tan(bot.DeathmatchBrain.Human.AimPitch),
                    Ads=bot.DeathmatchBrain!=null && bot.DeathmatchBrain.Human!=null && bot.DeathmatchBrain.Human.Ads?1:0,
                    Fire=bot.DeathmatchBrain==null?0:bot.DeathmatchBrain.FireRemaining/0.18,
                    Reload=bot.ReloadTimer,ReloadTotal=WeaponForIndex(bot.WeaponIndex).ReloadTime,
                    Bob=bot.DeathmatchBrain==null || bot.DeathmatchBrain.Human==null?0:bot.DeathmatchBrain.Human.Locomotion };
            }
            lock(onlineLock) foreach(RemotePlayer remote in online.RemotePlayers.Values) {
                if(frame.Count>=12) break;
                if((DateTime.UtcNow-remote.LastSeen).TotalSeconds>3) continue;
                RemoteThirdPersonDrawState draw=GetRemoteThirdPersonDrawState(remote);
                frame.Actors[frame.Count++]=new KillCamPose { Id="net:"+remote.Id,Name=remote.Username,Life=remote.LifeId,
                    X=remote.X,Y=remote.Y,Angle=remote.Angle,Pitch=remote.Pitch/Math.Max(1,BaseRenderHeight),Hp=remote.Hp,
                    Weapon=remote.WeaponIndex,Character=remote.Character,Stance=remote.Stance=="prone"?2:remote.Stance=="crouch"?1:0,
                    Fire=draw.FireRemaining/0.18,Reload=draw.ReloadRemaining,ReloadTotal=draw.ReloadTotal,
                    Melee=draw.MeleeRemaining,Throw=draw.ThrowRemaining,ThrowTotal=draw.ThrowTotal,
                    Bob=draw.LocomotionSeconds*7,Pink=draw.PistolSkin=="pink_pistol",Red=draw.PistolSkin=="red_pistol",RedDot=RemoteOpticEquipped(remote,draw) };
            }
        }

        private void AddKillCamPlayer(KillCamFrame frame, SplitScreenPlayerState state, string id, int life)
        {
            if(frame.Count>=12 || state==null) return;
            frame.Actors[frame.Count++]=new KillCamPose { Id=id,Name=state.Username,Life=life,
                X=state.X,Y=state.Y,Z=state.PlayerZ,Angle=state.Angle,Pitch=state.Pitch/Math.Max(1,BaseRenderHeight),Hp=state.Hp,
                Weapon=state.WeaponIndex,Character=state.Character,Stance=state.Stance==Stance.Prone?2:state.Stance==Stance.Crouch?1:0,
                Ads=state.AdsAmount,Bob=state.Bob,Fire=state.WeaponKick,Reload=state.ReloadTimer,ReloadTotal=state.ReloadDuration,
                Melee=state.MeleeTimer,Throw=state.ThrowTimer,ThrowTotal=state.ThrowDuration,
                ViewDrop=state.ViewDrop,StanceDrop=state.StanceDropAmount,
                Pink=state.PinkPistolEquipped,Red=state.RedPistolEquipped,RedDot=ThirdPersonOpticEquipped(state) };
        }

        private void BeginDeathmatchKillCam(int victim, string killerName, string killerId="", int killerLife=-1, int killingWeapon=-1, string attack="")
        {
            if(!deathmatchActive || SearchInPlay || gameOver || victim<1 || victim>2 || deathmatchKillCams[victim-1]!=null) return;
            CaptureDeathmatchKillCamFrame();
            deathmatchKillCams[victim-1]=deathmatchKillCamHistory.Create(killerId,killerName,victim==1?"p1":"p2",killerLife);
            KillCamClip clip=deathmatchKillCams[victim-1];
            if(clip!=null) {
                KillCamFrame end=clip.Frames[clip.Frames.Length-1];int index=end.Find(clip.KillerId,clip.KillerLife);
                if(killingWeapon>=0 && killingWeapon<weapons.Length) end.Actors[index].Weapon=killingWeapon;
                if(attack=="melee") {end.Actors[index].Melee=0.28;end.Actors[index].Fire=0;}
            }
        }

        private bool DeathmatchKillCamActive(int player)
        {
            if(!deathmatchActive || gameOver || player<1 || player>2) return false;
            bool dead=player==1 ? playerHp<=0 && playerRespawnTimer>0 :
                splitScreenActive && splitSecondPlayer!=null && splitSecondPlayer.Hp<=0 && splitSecondPlayer.RespawnTimer>0;
            KillCamClip clip=deathmatchKillCams[player-1]; return dead && clip!=null && clip.Active;
        }

        private bool SkipDeathmatchKillCam(int player)
        {
            if(!DeathmatchKillCamActive(player)) return false;
            deathmatchKillCams[player-1].Skipped=true; return true;
        }

        private bool ConsumeDeathmatchKillCamKey(KeyEventArgs e)
        {
            if(e.KeyCode!=Keys.Space) return false;
            if(!killCamKeyboardSkipHeld && (!running || paused || !SkipDeathmatchKillCam(1))) return false;
            killCamKeyboardSkipHeld=true; keys.Remove(Keys.Space); e.SuppressKeyPress=true; return true;
        }

        private void UpdateDeathmatchKillCamControllerSkip()
        {
            for(int i=0;i<2;i++) {
                NativeGamepadState current=i==0?controllerState:splitSecondControllerState;
                NativeGamepadState previous=i==0?previousControllerState:splitSecondPreviousControllerState;
                bool down=current.Connected && (current.Buttons&NativeXInput.A)!=0;
                if(!down) killCamControllerSkipHeld[i]=false;
                if(!running || paused || gameOver || textEntryMode!=TextEntryMode.None) continue;
                if(down && (previous.Buttons&NativeXInput.A)==0 && SkipDeathmatchKillCam(i+1)) killCamControllerSkipHeld[i]=true;
            }
        }

        private void SetKillCamRenderState(SplitScreenPlayerState state, KillCamPose pose)
        {
            state.Weapons=killCamWeapons; state.X=pose.X;state.Y=pose.Y;state.Angle=pose.Angle;state.PlayerZ=pose.Z;
            state.Hp=pose.Hp;state.Username=pose.Name;state.Character=pose.Character;state.Pitch=pose.Pitch*RenderHeight;
            state.WeaponIndex=ClampInt(pose.Weapon,0,killCamWeapons.Length-1);state.AdsAmount=pose.Ads;state.Bob=pose.Bob;
            state.WeaponKick=pose.Fire;state.ReloadTimer=pose.Reload;state.ReloadDuration=pose.ReloadTotal;
            state.ReloadWeaponIndex=pose.Reload>0?state.WeaponIndex:-1;state.MeleeTimer=pose.Melee;
            state.ThrowTimer=pose.Throw;state.ThrowDuration=pose.ThrowTotal;
            state.PinkPistolEquipped=pose.Pink;state.RedPistolEquipped=pose.Red;
            state.KillCamRedDot=pose.RedDot;
            state.Stance=pose.Stance==2?Stance.Prone:pose.Stance==1?Stance.Crouch:Stance.Stand;
            state.ViewDrop=pose.ViewDrop;state.StanceDropAmount=pose.StanceDrop;
        }

        private DeathmatchBot watchingBot;
        private readonly DeathmatchBot[] followTarget=new DeathmatchBot[2];
        private readonly double[] followYaw=new double[2],followTime=new double[2];
        private bool WatchingCrew(DeathmatchBot bot)
        {
            return (playerHp<=0 && LivingFeedBot(1)==bot) ||
                (splitScreenActive && !SplitSecondPlayerAlive() && LivingFeedBot(2)==bot);
        }
        private double FollowHeading(int player,DeathmatchBot bot)
        {
            // Smooth the displayed heading only. Never change the simulated aim or position.
            int i=player-1;
            double dt=combatTime-followTime[i];
            if(followTarget[i]!=bot || dt<0 || dt>.20 || bot.HordeFlash>.15)
                followYaw[i]=bot.Angle;
            else followYaw[i]=WrapAngle(followYaw[i]+WrapAngle(bot.Angle-followYaw[i])*(1-Math.Exp(-dt*14)));
            followTarget[i]=bot; followTime[i]=combatTime;
            return followYaw[i];
        }
        private DeathmatchBot LivingFeedBot(int player)
        {
            if (deathmatchActive && !SearchInPlay) return null;
            var bots = deathmatchActive ? deathmatchBots : hordeBots;
            for (int i=0;i<bots.Count;i++) {
                if (deathmatchActive && ((i+(splitScreenActive?2:1))&1)!=player-1) continue;
                if (bots[i]!=null && bots[i].Hp>0 && bots[i].RespawnTimer<=0) return bots[i];
            }
            return null;
        }

        // Never swap input, progression or controller ownership. Only the draw
        // pass borrows a teammate's view, and restores the downed seat afterwards.
        private bool TryWatchAlly(Graphics g, Rectangle view, int player)
        {
            if(gameOver || NetworkCoopActive || NetworkDeathmatchActive || IsExplorationSmp()) return false;
            var other=splitScreenActive && !deathmatchActive ? (player==1?splitSecondPlayer:splitPlayerScratch) : null;
            if(other!=null && other.Hp<=0) other=null;
            var bot=other==null?LivingFeedBot(player):null;
            if(other==null && bot==null)return false;
            int oldRender=splitScreenRenderPlayerIndex;
            SaveActivePlayerTo(killCamLiveState);
            string label=bot==null ? other.Username : "[BOT] "+bot.Username;
            try {
                watchingBot=bot;
                if (bot!=null){
                    if(killCamWeapons==null || killCamWeapons.Length!=weapons.Length) killCamWeapons=Weapon.CreateLoadout(content);
                    var brain=bot.DeathmatchBrain;
                    var human=brain==null?null:brain.Human;
                    var pose=new KillCamPose {Name=label,Hp=bot.Hp,X=bot.X,Y=bot.Y,Angle=deathmatchActive?bot.Angle:FollowHeading(player,bot),
                        Weapon=bot.WeaponIndex,Character=bot.Character,Reload=bot.ReloadTimer,
                        ReloadTotal=WeaponForIndex(bot.WeaponIndex).ReloadTime,
                        Pitch=!deathmatchActive || human==null?0:Math.Tan(human.AimPitch),Ads=deathmatchActive && human!=null && human.Ads?1:0,
                        Fire=(deathmatchActive && brain!=null?brain.FireRemaining:bot.HordeFlash)/.18,
                        Bob=deathmatchActive && human!=null ? human.Locomotion : bot.HordeStride};
                    SetKillCamRenderState(killCamCameraState,pose);
                    splitScreenRenderPlayerIndex=splitScreenActive?player:0;
                    ApplyPlayerState(killCamCameraState);
                    var w=weapons[weaponIndex];w.Owned=true;w.Recoil=Clamp(pose.Fire,0,1);
                    w.KickX=w.KickY=w.Pump=0;
                } else {
                    splitScreenRenderPlayerIndex=3-player;
                    ApplyPlayerState(other);
                }
                thirdPerson=false;
                if(splitScreenActive) {
                    using(Graphics vg=Graphics.FromImage(splitViewFrame))RenderSplitViewport(vg);
                    DrawProfiledImageUnscaled(g,splitViewFrame,view.X,view.Y,"drawimage_split_composite");
                } else RenderSingleGameplayView(g,false);
            } finally {
                watchingBot=null;
                ApplyPlayerState(killCamLiveState);
                splitScreenRenderPlayerIndex=oldRender;
                UpdateRenderCamera();
            }
            Rectangle banner=new Rectangle(view.X+8,view.Bottom-42,view.Width-16,30);
            g.FillRectangle(drawCache.Brush(Color.FromArgb(205,8,10,12)),banner);
            g.DrawString("WATCHING   "+label,drawCache.Font(splitScreenActive?10f:13f,FontStyle.Bold),
                drawCache.Brush(HtmlGold()),banner,drawCache.Format(StringAlignment.Center,StringAlignment.Center,StringTrimming.EllipsisCharacter,0));
            if(SearchInPlay) {
                DrawLiteTeamIdentity(g,view,player-1);
                DrawSearchStatus(g,view,player-1,bot.X,bot.Y,0);
            }
            return true;
        }

        private bool TryRenderDeathmatchKillCam(Graphics g, Rectangle view, int player)
        {
            if(!DeathmatchKillCamActive(player)) return false;
            KillCamClip clip=deathmatchKillCams[player-1];
            KillCamFrame a,b;double t;clip.Sample(out a,out b,out t);
            int index=a.Find(clip.KillerId,clip.KillerLife);
            if(index<0) return false;
            KillCamPose killer=a.Actors[index];int next=b.Find(killer.Id,killer.Life);
            if(next>=0) killer=KillCamPose.Blend(killer,b.Actors[next],t);
            int width=activeRenderWidth,height=activeRenderHeight,renderPlayer=splitScreenRenderPlayerIndex;
            SaveActivePlayerTo(killCamLiveState);
            try {
                activeRenderWidth=view.Width;activeRenderHeight=view.Height;splitScreenRenderPlayerIndex=splitScreenActive?player:0;
                if(killCamWeapons==null || killCamWeapons.Length!=weapons.Length) killCamWeapons=Weapon.CreateLoadout(content);
                SetKillCamRenderState(killCamCameraState,killer);
                killCamCameraState.Hp=100;killCamCameraState.ThirdPerson=false;killCamCameraState.RespawnTimer=0;
                ApplyPlayerState(killCamCameraState);
                Weapon weapon=weapons[weaponIndex];weapon.Recoil=Clamp(killer.Fire,0,1);weapon.KickX=weapon.KickY=0;weapon.Pump=0;
                weapon.Owned=true;
                deathmatchKillCamRendering=true;deathmatchRenderingClip=clip;deathmatchRenderingKiller=killer;
                if(splitScreenActive) {
                    using(Graphics vg=Graphics.FromImage(splitViewFrame)) RenderSingleGameplayView(vg,false);
                    DrawProfiledImageUnscaled(g,splitViewFrame,view.X,view.Y,"drawimage_split_composite");
                } else RenderSingleGameplayView(g,false);
            }
            finally {
                deathmatchKillCamRendering=false;deathmatchRenderingClip=null;
                ApplyPlayerState(killCamLiveState);activeRenderWidth=width;activeRenderHeight=height;
                splitScreenRenderPlayerIndex=renderPlayer;UpdateRenderCamera();
            }
            DrawDeathmatchKillCamOverlay(g,view,clip,player,killer.Weapon);
            return true;
        }

        private void AddDeathmatchKillCamProjections(List<SpriteProjection> projections)
        {
            // Never show present-day actors, pickups or damage effects in a historical POV.
            projections.RemoveAll(delegate(SpriteProjection p) { return p.Prop==null; });
            KillCamFrame a,b;double t;deathmatchRenderingClip.Sample(out a,out b,out t);
            for(int i=0;i<a.Count;i++) {
                KillCamPose actor=a.Actors[i];
                if(actor.Id==deathmatchRenderingClip.KillerId || actor.Hp<=0) continue;
                int next=b.Find(actor.Id,actor.Life);
                if(next>=0) actor=KillCamPose.Blend(actor,b.Actors[next],t);
                SplitScreenPlayerState state=killCamActorStates[i];
                if(state==null) killCamActorStates[i]=state=new SplitScreenPlayerState();
                SetKillCamRenderState(state,actor);
                SpriteProjection projection=Project(actor.X,actor.Y);
                if(!projection.Visible || SpriteMostlyHidden(projection,ProjectedPlayerSpriteHeight(projection,StanceName(state.Stance)),EnemySpriteDepthCullMargin)) continue;
                projection.SplitPlayer=state;projections.Add(projection);
            }
        }

        private void DrawDeathmatchKillCamOverlay(Graphics g, Rectangle view, KillCamClip clip, int player, int weapon)
        {
            int margin=Math.Max(10,view.Width/35),bar=Math.Max(42,view.Height/10);
            g.FillRectangle(drawCache.Brush(Color.FromArgb(215,8,8,10)),view.X,view.Y,view.Width,bar);
            g.FillRectangle(drawCache.Brush(Color.FromArgb(215,8,8,10)),view.X,view.Bottom-bar,view.Width,bar);
            float size=splitScreenActive?12f:17f;
            g.DrawString("KILL CAM",drawCache.Font(size,FontStyle.Bold),drawCache.Brush(HtmlDanger()),view.X+margin,view.Y+5);
            string label=clip.KillerName+"  |  "+WeaponForIndex(weapon).Name;
            g.DrawString(label,drawCache.Font(splitScreenActive?9f:11f,FontStyle.Bold),drawCache.Brush(HtmlText()),
                new RectangleF(view.X+margin,view.Y+bar/2,view.Width-margin*2,bar/2),
                drawCache.Format(StringAlignment.Near,StringAlignment.Center,StringTrimming.EllipsisCharacter,0));
            bool pad=player==2?splitSecondControllerState.Connected:ControllerUsable();
            string skip=pad?"A":"SPACE";
            double respawn=player==2?splitSecondPlayer.RespawnTimer:playerRespawnTimer;
            int iconSize=Math.Min(32,bar-10);
            Rectangle keyRect=new Rectangle(view.X+margin,view.Bottom-bar+(bar-iconSize)/2,pad?iconSize:iconSize*2,iconSize);
            if(pad) DrawInputPromptIcon(g,keyRect,skip,"input_controller_a",HtmlGold());
            else {
                g.DrawRectangle(drawCache.Pen(HtmlGold(),1),keyRect);
                g.DrawString(skip,drawCache.Font(9f,FontStyle.Bold),drawCache.Brush(HtmlText()),keyRect,
                    drawCache.Format(StringAlignment.Center,StringAlignment.Center,StringTrimming.None,0));
            }
            string footer="Skip    Respawn in "+Math.Max(1,(int)Math.Ceiling(respawn))+"s";
            g.DrawString(footer,drawCache.Font(splitScreenActive?10f:13f,FontStyle.Bold),drawCache.Brush(HtmlText()),
                new RectangleF(view.X+margin+iconSize*2+8,view.Bottom-bar,view.Width-margin*2-iconSize*2-8,bar),
                drawCache.Format(StringAlignment.Center,StringAlignment.Center,StringTrimming.EllipsisCharacter,0));
            float progress=(float)Math.Max(0,Math.Min(1,clip.Elapsed/clip.Duration));
            g.FillRectangle(drawCache.Brush(HtmlDanger()),view.X,view.Bottom-3,view.Width*progress,3);
            g.DrawLine(drawCache.Pen(HtmlText(),1),view.X+view.Width/2-5,view.Y+view.Height/2,view.X+view.Width/2+5,view.Y+view.Height/2);
            g.DrawLine(drawCache.Pen(HtmlText(),1),view.X+view.Width/2,view.Y+view.Height/2-5,view.X+view.Width/2,view.Y+view.Height/2+5);
        }
    }
}
