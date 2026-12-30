using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Windows.Forms;

namespace DeadSignalNative
{
    internal sealed partial class GameForm
    {
        internal static void RunDeathmatchKillCamSelfTest()
        {
            string previous=Profile.TestDataDirectory;
            Profile.TestDataDirectory=Path.Combine(Path.GetTempPath(),"dead-signal-killcam-"+Guid.NewGuid().ToString("N"));
            try {
                TestKillCamHistory();
                RunAuthorityFixture(TestNetworkKillCam);
                RunAuthorityFixture(TestSplitKillCamPvP);
                foreach(string map in new[]{"bunker","colditz"})
                    RunAuthorityFixture(delegate(GameForm form) { TestKillCamGameplay(form,map); });
                Console.WriteLine(ClientEdition+" killcam history/life/skip/input/bots/network/split/state/GPU PASS");
            } finally { Profile.TestDataDirectory=previous; }
        }

        private static void TestKillCamHistory()
        {
            var history=new KillCamHistory();
            for(int i=0;i<100;i++) {
                KillCamFrame frame=history.Record(i*.1);frame.Count=2;
                frame.Actors[0]=new KillCamPose{Id="p1",Name="Victim",Hp=100};
                frame.Actors[1]=new KillCamPose{Id="bot:a",Name="Killer",Life=4,X=i*.01,Hp=100};
            }
            AuthorityCheck(history.Count==KillCamHistory.Capacity,"killcam history is unbounded");
            KillCamClip clip=history.Create("bot:a","Killer","p1",4);
            AuthorityCheck(clip!=null && clip.Duration<=2.5,"killcam replay length");
            AuthorityCheck(history.Create("bot:a","Killer","p1",5)==null,"killcam replayed wrong killer life");
            AuthorityCheck(history.Create("p1","Victim","p1")==null,"suicide used victim POV");
            AuthorityCheck(history.Create("unknown","Killer","p1")==null,"bad ID fell back to unrelated name");
            KillCamFrame nextLife=history.Record(10);nextLife.Count=1;
            nextLife.Actors[0]=new KillCamPose{Id="bot:a",Name="Killer",Life=5};
            AuthorityCheck(history.Create("bot:a","Killer","p1",4)!=null,"delayed death lost the killer's recorded old life");
            double saved=clip.Frames[0].Actors[1].X;
            for(int i=100;i<150;i++) history.Record(i*.1).Count=0;
            AuthorityCheck(clip.Frames[0].Actors[1].X==saved,"history overwrote frozen replay");
            KillCamPose a=new KillCamPose{Id="k",Life=1,Angle=Math.PI-.1}, b=a;
            b.Angle=-Math.PI+.1;b.X=2;
            KillCamPose mid=KillCamPose.Blend(a,b,.5);
            AuthorityCheck(Math.Abs(mid.Angle-Math.PI)<.001 && mid.X==1,"angle seam interpolation");
            b.Life=2;AuthorityCheck(KillCamPose.Blend(a,b,.5).X==0,"interpolated across respawn");
            b.Life=1;b.X=20;AuthorityCheck(KillCamPose.Blend(a,b,.5).X==0,"interpolated a teleport");
            history.Clear();AuthorityCheck(history.Count==0 && history.Create("k","","p1")==null,"match history reset");
        }

        private static void TestNetworkKillCam(GameForm form)
        {
            form.audio.Enabled=false;
            var self=AuthorityPlayer(form.profile.UserId);
            Dictionary<string,object> response=AuthorityResponse(self);
            for(int i=0;i<20;i++) {
                form.combatTime=i*.1;ApplyAuthorityFixture(form,response);form.CaptureDeathmatchKillCamFrame();
            }
            self["hp"]=0.0;self["respawnRemaining"]=3.0;
            self["killerUserId"]="authority-remote";self["killerUsername"]="AuthorityTwo";self["killerLifeId"]=7;
            self["killerWeaponIndex"]=3;self["killerAttack"]="melee";
            ApplyAuthorityFixture(form,response);
            AuthorityCheck(form.DeathmatchKillCamActive(1) && form.deathmatchKillCams[0].KillerId=="net:authority-remote","network death missing authoritative killer replay");
            KillCamClip clip=form.deathmatchKillCams[0];
            KillCamFrame end=clip.Frames[clip.Frames.Length-1];KillCamPose last=end.Actors[end.Find(clip.KillerId,clip.KillerLife)];
            AuthorityCheck(last.Weapon==3 && last.Melee>0 && last.Fire==0,"authoritative killing weapon/melee pose lost");
            clip.Elapsed=.5;ApplyAuthorityFixture(form,response);
            AuthorityCheck(ReferenceEquals(clip,form.deathmatchKillCams[0]) && clip.Elapsed==.5,"repeated snapshot restarted killcam");
            double timer=form.playerRespawnTimer;
            var key=new KeyEventArgs(Keys.Space);form.OnKeyDown(null,key);
            AuthorityCheck(!form.DeathmatchKillCamActive(1) && key.SuppressKeyPress && !form.keys.Contains(Keys.Space) && form.playerRespawnTimer==timer,"keyboard skip changed respawn/input");
            self["lifeId"]=8;self["hp"]=100.0;self["respawnRemaining"]=0.0;ApplyAuthorityFixture(form,response);
            AuthorityCheck(form.deathmatchKillCams[0]==null && form.playerHp==100,"network respawn retained replay");
            form.OnKeyDown(null,new KeyEventArgs(Keys.Space));
            AuthorityCheck(!form.keys.Contains(Keys.Space),"held skip key leaked into respawn jump");
            form.OnKeyUp(null,new KeyEventArgs(Keys.Space));
            form.OnKeyDown(null,new KeyEventArgs(Keys.Space));
            AuthorityCheck(form.keys.Contains(Keys.Space),"released skip key never recovered");
            form.keys.Clear();
            form.ResetNetworkMatch();AuthorityCheck(form.deathmatchKillCamHistory.Count==0,"network history crossed matches");
        }

        private static void TestSplitKillCamPvP(GameForm form)
        {
            PrepareDeathmatchPolishFixture(form);
            form.splitScreenActive=true;form.playerAngle=0;
            form.splitSecondPlayer=new SplitScreenPlayerState{Username="Two",ProfileId="two",Character=2,
                X=7.5,Y=5.5,Angle=Math.PI,Hp=1,Weapons=Weapon.CreateLoadout(form.content)};
            ApplyDeathmatchLoadoutCore(form.splitSecondPlayer.Weapons,2,0);
            for(int i=0;i<20;i++) {form.combatTime=i*.1;form.CaptureDeathmatchKillCamFrame();}
            bool head,killed;string name;double damage;
            form.TryApplyDeathmatchShot(0,BaseRenderHeight/2,form.weapons[0],0,out head,out killed,out name,out damage,new ThirdPersonPellet());
            AuthorityCheck(killed && form.deathmatchKillCams[1]!=null && form.deathmatchKillCams[1].KillerId=="p1","P1 shot did not start P2's killer POV");
            form.DeathmatchRespawnPlayer(true);
            form.splitSecondPlayer.X=7.5;form.splitSecondPlayer.Y=5.5;form.playerHp=1;
            form.splitSecondPlayer.Lean=.8;form.splitSecondPlayer.ScreenShakeX=12;form.splitSecondPlayer.WeaponSprintPose=1;
            for(int i=0;i<20;i++) {form.combatTime+=.1;form.CaptureDeathmatchKillCamFrame();}
            form.SaveActivePlayerTo(form.splitPlayerScratch);form.ApplyPlayerState(form.splitSecondPlayer);form.splitScreenUpdatingSecondPlayer=true;
            try {
                form.TryApplyDeathmatchShot(Math.PI,BaseRenderHeight/2,form.weapons[0],0,out head,out killed,out name,out damage,new ThirdPersonPellet());
                AuthorityCheck(killed && form.deathmatchKillCams[0]!=null && form.deathmatchKillCams[0].KillerId=="p2","P2 shot did not start P1's killer POV");
                AuthorityCheck(form.killCamCameraState.Lean==0 && form.killCamCameraState.ScreenShakeX==0 && form.killCamCameraState.WeaponSprintPose==0,"P2 capture contaminated replay camera");
            } finally {form.SaveActivePlayerTo(form.splitSecondPlayer);form.splitScreenUpdatingSecondPlayer=false;form.ApplyPlayerState(form.splitPlayerScratch);}
            AuthorityCheck(form.playerHp==0 && form.splitSecondPlayer.Hp==100,"split PvP death affected wrong player");
        }

        private static void TestKillCamGameplay(GameForm form,string map)
        {
            form.online.InLobby=false;form.audio.Enabled=false;
            form.selectedMapIndex=map=="bunker"?0:1;
            form.pendingGameMode=DeathmatchGameMode;form.activeGameMode=DeathmatchGameMode;form.deathmatchMode="bots";
            form.LoadContentForCurrentMap();form.ResetRun();form.running=true;form.paused=form.gameOver=false;form.currentRunId="";
            form.deathmatchBots.Clear();
            PointF point=new PointF((float)form.playerX,(float)form.playerY);
            foreach(PointF candidate in form.deathmatchSpawnPoints)
                if(!form.IsBlocked(candidate.X+2,candidate.Y,.24,true) && form.HasLineOfSight(candidate.X,candidate.Y,candidate.X+2,candidate.Y))
                { point=candidate;break; }
            form.playerX=point.X+2;form.playerY=point.Y;form.playerAngle=Math.PI;
            DeathmatchBot killer=PolishTestBot(form,2,point.X,point.Y);killer.Username="Replay Attacker";killer.Angle=0;
            form.splitSecondProfile=new Profile{Username="Replay Two",ProfileId="replay-two",ControllerEnabled=true};
            form.splitSecondPlayer=new SplitScreenPlayerState{Username="Replay Two",ProfileId="replay-two",Character=1,
                Weapons=Weapon.CreateLoadout(form.content),WeaponIndex=1,X=point.X+2,Y=point.Y+.7,Hp=100};
            ApplyDeathmatchLoadoutCore(form.splitSecondPlayer.Weapons,1,0);
            form.splitScreenActive=true;
            for(int i=0;i<25;i++) {
                form.combatTime=i/12.0;form.CaptureDeathmatchKillCamFrame();
            }
            form.ApplyDeathmatchDamageToPlayer(1000,false,killer.Username,2);
            AuthorityCheck(form.DeathmatchKillCamActive(1) && form.splitSecondPlayer.Hp==100,"bot kill did not start isolated P1 replay");
            KillCamClip first=form.deathmatchKillCams[0];int drops=form.pickups.Count;
            form.BeginDeathmatchRespawn(false,killer.Username);
            AuthorityCheck(ReferenceEquals(first,form.deathmatchKillCams[0]) && form.pickups.Count==drops,"duplicate killcam death/drop");
            form.ApplyDeathmatchBotDamageToTarget(2,1000,false,killer.Username,2);
            AuthorityCheck(form.DeathmatchKillCamActive(2),"bot kill missing P2 replay");
            form.deathmatchKillCams[0].Elapsed=.75;form.deathmatchKillCams[1].Elapsed=.4;
            double x=form.playerX,y=form.playerY,hp=form.playerHp,p2x=form.splitSecondPlayer.X,p2hp=form.splitSecondPlayer.Hp;
            double respawn=form.playerRespawnTimer,p2respawn=form.splitSecondPlayer.RespawnTimer;
            int score=form.score,points=form.points;Weapon[] inventory=form.weapons;int ammo=form.ammo;
            RenderKillCamParity(form,map,"split_both");
            AuthorityCheck(form.playerX==x && form.playerY==y && form.playerHp==hp && form.playerRespawnTimer==respawn &&
                form.splitSecondPlayer.X==p2x && form.splitSecondPlayer.Hp==p2hp && form.splitSecondPlayer.RespawnTimer==p2respawn &&
                form.score==score && form.points==points && ReferenceEquals(form.weapons,inventory) && form.ammo==ammo &&
                !form.deathmatchKillCamRendering && form.splitScreenRenderPlayerIndex==0,"replay rendering mutated live state");
            form.profile.ControllerEnabled=true;
            form.controllerState=new NativeGamepadState{Connected=true,Buttons=NativeXInput.A};
            form.previousControllerState=new NativeGamepadState{Connected=true};
            form.UpdateDeathmatchKillCamControllerSkip();
            AuthorityCheck(!form.DeathmatchKillCamActive(1) && form.DeathmatchKillCamActive(2) && form.playerRespawnTimer==respawn,"P1 controller skip affected P2/timer");
            form.DeathmatchRespawnPlayer(false);
            AuthorityCheck(!form.ControllerButtonDown(NativeXInput.A),"held controller skip leaked into respawn");
            form.controllerState=new NativeGamepadState{Connected=true};form.UpdateDeathmatchKillCamControllerSkip();
            AuthorityCheck(!form.killCamControllerSkipHeld[0],"controller release never recovered");
            RenderKillCamParity(form,map,"split_p2");
            form.splitSecondControllerState=new NativeGamepadState{Connected=true,Buttons=NativeXInput.A};
            form.splitSecondPreviousControllerState=new NativeGamepadState{Connected=true};
            form.UpdateDeathmatchKillCamControllerSkip();
            AuthorityCheck(!form.DeathmatchKillCamActive(2) && form.splitSecondPlayer.RespawnTimer==p2respawn,"P2 skip changed respawn");
            form.splitScreenActive=false;form.deathmatchKillCams[0]=null;form.ResetDeathmatchKillCams();
            for(int i=0;i<25;i++) {form.combatTime+=.1;form.CaptureDeathmatchKillCamFrame();}
            form.ApplyDeathmatchDamageToPlayer(1000,false,killer.Username,2);
            form.deathmatchKillCams[0].Elapsed=.5;
            RenderKillCamParity(form,map,"solo");
            form.UpdateDeathmatchKillCams(3);
            AuthorityCheck(!form.DeathmatchKillCamActive(1) && form.playerHp==0 && form.playerRespawnTimer>0,"replay timeout revived player");
            form.UpdateDeathmatchPlayerRespawns(3.1);
            AuthorityCheck(form.playerHp==100 && form.playerRespawnTimer==0 && CountCarriedDeathmatchWeapons(form.weapons)==2,"killcam prevented class respawn");
            AuthorityCheck(form.deathmatchKillCams[0]==null,"respawn did not clear prior clip immediately");
            form.ApplyDeathmatchDamageToPlayer(1000,false,killer.Username,2);
            AuthorityCheck(form.deathmatchKillCams[0]!=null,"same-tick re-death lost the new replay");
            form.deathmatchActive=false;form.UpdateDeathmatchKillCams(.1);
            AuthorityCheck(form.deathmatchKillCamHistory.Count==0 && !form.DeathmatchKillCamActive(1),"killcam leaked into survival");
        }

        private static void RenderKillCamParity(GameForm form,string map,string scenario)
        {
            string output=Path.Combine(Directory.GetCurrentDirectory(),"outputs","diagnostics","killcam_"+NativeServerClient.ProtocolVersion,ClientEdition);
            Directory.CreateDirectory(output);
            form.ApplyRendererMode(DeadSignalRendererSettings.ExperimentalGpu,false);
            form.ClearShooterCapture();form.shooterCpuReference=true;form.shooterFullResolutionReference=true;
            form.RenderFrame();form.shooterCpuReference=false;form.shooterFullResolutionReference=false;
            using(var cpu=(Bitmap)form.frame.Clone())
            using(var gpu=new Bitmap(BaseRenderWidth,BaseRenderHeight,PixelFormat.Format32bppPArgb))
            using(var control=new DeadSignalOpenGlProductionPresentControl()) {
                control.Size=gpu.Size;IntPtr handle=control.Handle;
                form.RenderFrame();
                AuthorityCheck(form.shooterDirectFrame!=null && form.shooterDirectFrame.Ready,"killcam not captured on GPU");
                var result=control.PresentShooterFrame(form.shooterDirectFrame,false,"nearest",gpu);
                AuthorityCheck(result.FrameShellOk,"killcam GPU failed: "+result.Error);
                double mean,bad;CompareShooterImages(cpu,gpu,out mean,out bad);
                AuthorityCheck(mean<12 && bad<.14,"killcam GPU/reference mismatch: "+mean+" / "+bad);
                cpu.Save(Path.Combine(output,map+"_"+scenario+"_cpu.png"));gpu.Save(Path.Combine(output,map+"_"+scenario+"_gpu.png"));
                Console.WriteLine(map+"/"+scenario+" GPU/reference mean="+mean.ToString("F2")+" bad="+bad.ToString("P2"));
            }
        }
    }
}
