using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;

namespace DeadSignalNative
{
    internal sealed partial class GameForm
    {
        internal static void RunColditzStressSelfTest()
        {
            string previous=Profile.TestDataDirectory;
            Profile.TestDataDirectory=Path.Combine(Path.GetTempPath(),"dead-signal-colditz-stress-"+Guid.NewGuid().ToString("N"));
            try {
                foreach(bool split in new[]{false,true}) {
                    using(var form=new GameForm(true,new Profile{Username="StressOne",ProfileId="stress-one",TotalXp=10000}))
                    using(var control=new DeadSignalOpenGlProductionPresentControl()) {
                        form.selectedMapIndex=1;form.LoadContentForCurrentMap();
                        if(split) {
                            form.splitSecondProfile=new Profile{Username="StressTwo",ProfileId="stress-two"};
                            form.splitScreenActive=true;
                            form.splitSecondPlayer=new SplitScreenPlayerState{Username="StressTwo",ProfileId="stress-two",
                                Weapons=Weapon.CreateLoadout(form.content)};
                        }
                        form.ResetRun();form.running=true;form.paused=false;form.gameOver=false;
                        form.audio.Enabled=false;form.currentRunId="";form.wave=8;
                        form.pendingWave=0;form.spawnLeft=0;
                        int enemyIndex=0;
                        // Clear each entrance before requesting the next fixture enemy.
                        for(int i=0;i<16;i++) {
                            if(!form.SpawnZombie())break;
                            var enemy=form.zombies[form.zombies.Count-1];
                            double side=(enemyIndex%5-2)*.5,front=3.0+(enemyIndex/5)*.5;
                            enemy.X=form.playerX+Math.Cos(form.playerAngle)*front-Math.Sin(form.playerAngle)*side;
                            enemy.Y=form.playerY+Math.Sin(form.playerAngle)*front+Math.Cos(form.playerAngle)*side;
                            enemy.SpawnRise=1;enemy.Hp=enemy.MaxHp;enemyIndex++;
                        }
                        RequireShooter(form.zombies.Count>=16,"Stress enemies did not spawn.");
                        form.ApplyRendererMode(DeadSignalRendererSettings.ExperimentalGpu,false);
                        control.Size=new Size(BaseRenderWidth,BaseRenderHeight);IntPtr handle=control.Handle;
                        var totals=new List<double>();var updates=new List<double>();var renders=new List<double>();
                        var records=new List<double>();var composes=new List<double>();var presents=new List<double>();
                        double angle=form.playerAngle;int surfaces=0,templates=0;
                        for(int frame=0;frame<270;frame++) {
                            form.playerHp=1000;
                            if(split)form.splitSecondPlayer.Hp=1000;
                            form.playerAngle=angle+Math.Sin(frame*.013)*.65;
                            if(split)form.splitSecondPlayer.Angle=angle-Math.Sin(frame*.017)*.65;
                            var timer=Stopwatch.StartNew();
                            form.UpdateGame(1.0/60.0);double updated=timer.Elapsed.TotalMilliseconds;
                            form.RenderFrame();
                            double recorded=timer.Elapsed.TotalMilliseconds-updated;
                            RequireShooter(form.shooterDirectFrame!=null && form.shooterDirectFrame.Ready,"Stress lost GPU capture.");
                            var status=control.PresentShooterFrame(form.shooterDirectFrame,false,"nearest");
                            RequireShooter(status.FrameShellOk,"Stress GPU failed: "+status.Error);
                            timer.Stop();
                            if(frame==29) {surfaces=form.shooterCastleSurfaceAllocations;templates=form.castleWorldTemplateBuilds;}
                            if(frame>=30) {
                                totals.Add(timer.Elapsed.TotalMilliseconds);updates.Add(updated);renders.Add(timer.Elapsed.TotalMilliseconds-updated);
                                records.Add(recorded);composes.Add(control.ShooterComposeMilliseconds);
                                presents.Add(control.ShooterPresentMilliseconds-control.ShooterComposeMilliseconds);
                            }
                        }
                        RequireShooter(form.shooterCastleSurfaceAllocations==surfaces,"Moving scene kept allocating castle surfaces.");
                        RequireShooter(form.castleWorldTemplateBuilds==templates,"Moving scene rebuilt world templates.");
                        totals.Sort();updates.Sort();renders.Sort();
                        records.Sort();composes.Sort();presents.Sort();
                        Console.WriteLine("Colditz "+(split?"split":"solo")+" sustained 240 measured frames after 30 warmup: "+
                            "update+record+submit median="+totals[120].ToString("F2")+"ms p95="+totals[227].ToString("F2")+
                            "ms max="+totals[239].ToString("F2")+"ms; update median="+updates[120].ToString("F2")+
                            "ms render+submit median="+renders[120].ToString("F2")+"ms; extra castle surfaces=0, templates=0.");
                        Console.WriteLine("Stage medians: record="+records[120].ToString("F2")+"ms compose="+composes[120].ToString("F2")+
                            "ms context/present/swap="+presents[120].ToString("F2")+"ms (separate medians, not additive).");
                        // Presentation-call timing is not a GPU timestamp or physical monitor FPS measurement.
                        form.ClearShooterCapture();
                    }
                }
            }finally {Profile.TestDataDirectory=previous;ShooterCanvas.Active=null;}
            Console.WriteLine("Colditz animated AI/turning/split stress PASS (simulation + render submission, not a refresh-rate guarantee).");
        }
    }
}
