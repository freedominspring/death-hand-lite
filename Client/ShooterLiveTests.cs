using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace DeadSignalNative
{
    internal sealed partial class GameForm
    {
        internal static void RunShooterLiveSelfTest()
        {
            string previous=Profile.TestDataDirectory;
            string output=Path.Combine(Directory.GetCurrentDirectory(),"outputs","diagnostics","shooter_"+NativeServerClient.ProtocolVersion.Replace('.','_'),ClientEdition);
            Directory.CreateDirectory(output);
            Profile.TestDataDirectory=Path.Combine(Path.GetTempPath(),"dead-signal-shooter-"+Guid.NewGuid().ToString("N"));
            try {
                foreach(string map in new[]{"bunker","colditz"})
                using(var form=new GameForm(true,new Profile{Username="RenderOne",ProfileId="render-one",TotalXp=10000}))
                using(var control=new DeadSignalOpenGlProductionPresentControl())
                using(var gpu=new Bitmap(BaseRenderWidth,BaseRenderHeight,PixelFormat.Format32bppPArgb))
                {
                    form.selectedMapIndex=map=="bunker"?0:1;
                    form.LoadContentForCurrentMap();
                    form.ResetRun();form.running=true;form.paused=false;form.gameOver=false;
                    form.ApplyRendererMode(DeadSignalRendererSettings.ExperimentalGpu,false);
                    // Exact compatibility-image checks; native-resolution floor detail has its own oracle.
                    form.shooterLegacyFloorSampling=true;
                    control.Size=gpu.Size;IntPtr handle=control.Handle;
                    foreach(string scenario in new[]{"solo","turned","moving","enemies","ads","reload","third_person","split","split_map","split_dead","interior"})
                    {
                        if(scenario=="turned")form.playerAngle+=.72;
                        if(scenario=="enemies"){
                            form.wave=8;for(int i=0;i<16;i++)form.SpawnZombie();
                            int i2=0;foreach(var enemy in form.zombies){
                                double side=(i2%5-2)*.24,front=1.15+(i2/5)*.32;
                                enemy.X=form.playerX+Math.Cos(form.playerAngle)*front-Math.Sin(form.playerAngle)*side;
                                enemy.Y=form.playerY+Math.Sin(form.playerAngle)*front+Math.Cos(form.playerAngle)*side;
                                enemy.SpawnRise=1;enemy.Hp=enemy.MaxHp;enemy.AttackPose=i2%3==0?.7:0;enemy.Moving=1;i2++;
                            }
                        }
                        if(scenario=="ads")form.adsAmount=1;
                        if(scenario=="reload"){form.adsAmount=0;form.weapons[form.weaponIndex].Ammo=0;form.StartReload();form.UpdateWeaponPresentation(.3);}
                        if(scenario=="third_person")form.thirdPerson=true;
                        if(scenario=="split"){
                            form.thirdPerson=false;
                            form.adsAmount=0;form.splitSecondProfile=new Profile{Username="RenderTwo",ProfileId="render-two"};
                            form.splitScreenActive=true;
                            form.splitSecondPlayer=new SplitScreenPlayerState{Username="RenderTwo",ProfileId="render-two",Weapons=Weapon.CreateLoadout(form.content)};
                            form.ResetRun();form.running=true;form.paused=false;form.SaveActivePlayerTo(form.splitPlayerScratch);
                            form.splitSecondPlayer.Angle+=1.3;
                        }
                        if(scenario=="split_map")form.SetFullMapOpenForPlayer(2,true);
                        if(scenario=="split_dead"){
                            form.SetFullMapOpenForPlayer(2,false);
                            form.pendingGameMode=DeathmatchGameMode;form.activeGameMode=DeathmatchGameMode;form.deathmatchMode="splitscreen";
                            form.LoadContentForCurrentMap();form.ResetRun();form.running=true;form.paused=false;
                            form.BeginDeathmatchRespawn(true);
                        }
                        if(scenario=="interior"){
                            form.splitScreenActive=false;form.deathmatchActive=false;form.playerRespawnTimer=0;
                            form.playerHp=100;form.zombies.Clear();form.playerAngle=.35;form.pitch=-18;
                            bool placed=false;
                            foreach(var room in form.content.Rooms){
                                if(room.Exterior)continue;
                                for(int y=room.Y+1;y<room.Y+room.H-1 && !placed;y++)for(int x=room.X+1;x<room.X+room.W-1;x++){
                                    if(form.TileAt(x,y)!=0)continue;
                                    form.playerX=x+.5;form.playerY=y+.5;placed=true;break;
                                }
                                if(placed)break;
                            }
                            RequireShooter(placed,"No interior fixture cell found.");
                            form.screenShakeRoll=.025;form.lean=.35;
                        }
                        form.ClearShooterCapture();form.shooterCpuReference=true;form.shooterFullResolutionReference=true;
                        form.RenderFrame();form.shooterCpuReference=false;
                        form.shooterFullResolutionReference=false;
                        using(var cpu=(Bitmap)form.frame.Clone()){
                            cpu.Save(Path.Combine(output,map+"_"+scenario+"_cpu.png"));
                            form.RenderFrame();
                            RequireShooter(form.shooterDirectFrame!=null && form.shooterDirectFrame.Ready,"Live capture was not selected.");
                            var status=control.PresentShooterFrame(form.shooterDirectFrame,false,"nearest",gpu);
                            RequireShooter(status.FrameShellOk,"GPU frame failed: "+status.Error);
                            gpu.Save(Path.Combine(output,map+"_"+scenario+"_gpu.png"));
                            double mean,bad;CompareShooterImages(cpu,gpu,out mean,out bad);
                            Console.WriteLine(map+"/"+scenario+" mean RGB delta="+mean.ToString("F2")+" pixels>24="+bad.ToString("P2")+" draws="+control.ShooterDrawCalls+" uploads="+control.ShooterTextureUploads);
                            RequireShooter(mean<12 && bad<.14,"Live image parity failed: "+map+"/"+scenario);
                        }
                        var cpuTimes=new List<double>();form.shooterCpuReference=true;form.ClearShooterCapture();
                        double startAngle=form.playerAngle;
                        for(int i=0;i<12;i++){if(scenario=="moving")form.playerAngle=startAngle+i*.015;var timer=Stopwatch.StartNew();form.RenderFrame();timer.Stop();cpuTimes.Add(timer.Elapsed.TotalMilliseconds);}
                        form.shooterCpuReference=false;cpuTimes.Sort();
                        int builds=form.shooterCastleBuilds;
                        var times=new List<double>();var records=new List<double>();var submits=new List<double>();
                        for(int i=0;i<12;i++){
                            if(scenario=="moving")form.playerAngle=startAngle+i*.015;
                            var timer=Stopwatch.StartNew();form.RenderFrame();
                            double record=timer.Elapsed.TotalMilliseconds;records.Add(record);
                            var status=control.PresentShooterFrame(form.shooterDirectFrame,false,"nearest");
                            RequireShooter(status.FrameShellOk,status.Error);timer.Stop();times.Add(timer.Elapsed.TotalMilliseconds);
                            submits.Add(timer.Elapsed.TotalMilliseconds-record);
                        }
                        times.Sort();records.Sort();submits.Sort();Console.WriteLine(map+"/"+scenario+" CPU render median="+cpuTimes[cpuTimes.Count/2].ToString("F2")+"ms GPU record+submit median="+times[times.Count/2].ToString("F2")+"ms (record="+records[6].ToString("F2")+", submit="+submits[6].ToString("F2")+") max="+times[times.Count-1].ToString("F2")+"ms");
                        Console.WriteLine("castle builds="+(form.shooterCastleBuilds-builds)+" commands="+form.shooterDirectFrame.Commands.Commands.Count+" layers="+form.shooterDirectFrame.Capture.Owned.Count);
                    }
                    // The same recorded frame must reconstruct through the compatibility route.
                    form.shooterDirectFrame.EnsureCpuFrame();
                    RequireShooter(form.shooterDirectFrame.CpuReady,"CPU fallback did not reconstruct the frame.");
                    string failureEnvironment=Environment.GetEnvironmentVariable("DEAD_SIGNAL_SHOOTER_FORCE_FAILURE");
                    try{
                        Environment.SetEnvironmentVariable("DEAD_SIGNAL_SHOOTER_FORCE_FAILURE","1");
                        form.shooterDirectFrame.CpuReady=false;
                        var failure=control.PresentShooterFrame(form.shooterDirectFrame,false,"nearest");
                        RequireShooter(!failure.FrameShellOk,"Forced graphics failure did not fail closed.");
                        using(var fallback=new GdiDeadSignalRenderer())using(var target=System.Drawing.Graphics.FromImage(gpu))
                            fallback.Present(target,new DeadSignalRenderPresentContext(form.frame,new Rectangle(0,0,gpu.Width,gpu.Height),true,form,false,null,1,"nearest",false,false,null,form.shooterDirectFrame));
                        RequireShooter(form.shooterDirectFrame.CpuReady,"Failed GPU frame did not reach the real GDI presenter.");
                        Console.WriteLine(map+" forced-failure compatibility reconstruction PASS");
                    }finally{Environment.SetEnvironmentVariable("DEAD_SIGNAL_SHOOTER_FORCE_FAILURE",failureEnvironment);}
                    form.ClearShooterCapture();form.assets.Dispose();form.audio.Dispose();form.socketClient.Dispose();
                    form.frame.Dispose();form.menuHitScratch.Dispose();form.performance.Dispose();form.drawCache.Dispose();form.timer.Dispose();
                }
                Console.WriteLine("Shooter live parity PASS; captures: "+output);
            }finally{Profile.TestDataDirectory=previous;ShooterCanvas.Active=null;}
        }
        private static void RequireShooter(bool condition,string message)
        {if(!condition)throw new InvalidOperationException(message);}
        private static void CompareShooterImages(Bitmap left,Bitmap right,out double mean,out double badFraction)
        {
            var rect=new Rectangle(0,0,left.Width,left.Height);
            BitmapData a=left.LockBits(rect,ImageLockMode.ReadOnly,PixelFormat.Format32bppPArgb);
            BitmapData b=right.LockBits(rect,ImageLockMode.ReadOnly,PixelFormat.Format32bppPArgb);
            try{
                int[] pa=new int[left.Width*left.Height],pb=new int[pa.Length];
                Marshal.Copy(a.Scan0,pa,0,pa.Length);Marshal.Copy(b.Scan0,pb,0,pb.Length);
                long total=0;int bad=0;
                for(int i=0;i<pa.Length;i++){
                    int dr=Math.Abs(((pa[i]>>16)&255)-((pb[i]>>16)&255));
                    int dg=Math.Abs(((pa[i]>>8)&255)-((pb[i]>>8)&255));int db=Math.Abs((pa[i]&255)-(pb[i]&255));
                    total+=dr+dg+db;if(Math.Max(dr,Math.Max(dg,db))>24)bad++;
                }
                mean=total/(pa.Length*3.0);badFraction=bad/(double)pa.Length;
            }finally{left.UnlockBits(a);right.UnlockBits(b);}
        }
    }
}
