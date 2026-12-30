using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Collections.Generic;
using System.Reflection;

namespace DeadSignalNative
{
    internal sealed partial class GameForm
    {
        private void RunSmpDirectCheck(string output,string edition)
        {
            IDeadSignalRenderer original=renderer;
            int oldW=activeRenderWidth,oldH=activeRenderHeight;
            double oldYaw=explorationSmpYaw,oldPitch=explorationSmpPitch;
            bool oldNight=explorationSmpNight;
            var weapon=SmpEquippedItem();
            if(weapon!=null && weapon.Weapon!=null) weapon.Weapon.Reloading=false;
            ResetSmpBlockFeedback();
            using(var gpuRenderer=new ExperimentalGpuDeadSignalRenderer())
            using(var control=new DeadSignalOpenGlProductionPresentControl())
            {
                renderer=gpuRenderer;
                IntPtr handle=control.Handle;
                try {
                    int cases=0;
                    foreach(int w in new[]{640,960})
                    foreach(double angle in new[]{-SmpCamera.MaxPitch,-0.7,0,0.7,SmpCamera.MaxPitch})
                    {
                        activeRenderWidth=w;activeRenderHeight=w*9/16;
                        control.Size=new Size(RenderWidth,RenderHeight);
                        explorationSmpPitch=angle;explorationSmpYaw=0.4;
                        explorationSmpNight=cases%2==0;
                        UpdateExplorationSmpTarget();
                        smpBlockFx.Clear();
                        if(cases%2==0) {
                            var camera=CurrentSmpCamera();
                            var ray=camera.Ray(RenderWidth*0.4,RenderHeight*0.43);
                            smpBlockFx.Particles[0]=new SmpBlockParticle {
                                X=camera.X+ray.X*0.25,Y=camera.Y+ray.Y*0.25,Z=camera.Z+ray.Z*0.25,
                                Life=0.4,InitialLife=0.8,Size=0.012,Block=10,Patch=7
                            };
                        }
                        smpDirectCapture=false;smpDirectSuppress=true;
                        using(var g=Graphics.FromImage(frame)) RenderSingleGameplayView(g,true);
                        using(var expected=frame.Clone(new Rectangle(0,0,RenderWidth,RenderHeight),frame.PixelFormat))
                        using(var actual=new Bitmap(RenderWidth,RenderHeight,PixelFormat.Format32bppPArgb))
                        {
                            smpDirectSuppress=false;smpDirectCapture=true;
                            // Compare one unchanged targeting state in both routes.
                            using(var g=Graphics.FromImage(frame)) RenderSingleGameplayView(g,true);
                            smpDirectCapture=false;
                            if(smpDirectFrame==null || !smpDirectFrame.Ready) throw new Exception("SMP direct capture did not prepare terrain");
                            var status=control.PresentSmpFrame(smpDirectFrame,false,DeadSignalRendererSettings.FilterNearest,actual);
                            if(!status.FrameShellOk || control.SmpTerrainReadbacks!=0) throw new Exception("SMP direct present failed: "+status.Error);
                            int delta=CompareSmpFrames(expected,actual);
                            if(delta>RenderWidth*RenderHeight*0.015) {
                                expected.Save(Path.Combine(output,"smp_direct_failure_cpu.png"),ImageFormat.Png);
                                actual.Save(Path.Combine(output,"smp_direct_failure_gpu.png"),ImageFormat.Png);
                                throw new Exception("SMP direct composition differs: "+delta+" pixels / "+w+" / "+angle);
                            }
                            if(w==960 && angle==-0.7) {
                                expected.Save(Path.Combine(output,"smp_direct_"+edition+"_cpu.png"),ImageFormat.Png);
                                actual.Save(Path.Combine(output,"smp_direct_"+edition+"_gpu.png"),ImageFormat.Png);
                            }
                            int before=control.SmpComposedFrames;
                            status=control.PresentSmpFrame(smpDirectFrame,false,DeadSignalRendererSettings.FilterNearest);
                            if(!status.FrameShellOk || control.SmpComposedFrames!=before) throw new Exception("Unchanged SMP paint recomposed geometry");
                        }
                        cases++;
                    }

                    CheckSmpSharpOutput(control,output,edition);
                    smpBlockFx.Clear();
                    // Use the real generation eligibility and render entry point.
                    activeRenderWidth=960;activeRenderHeight=540;explorationSmpPitch=-0.5;explorationSmpNight=false;
                    ClientSize=new Size(960,540);
                    IntPtr formHandle=Handle;
                    if(!CanCaptureSmpDirectFrame()) throw new Exception("SMP production capture eligibility rejected valid GPU gameplay");
                    RenderGameplayFrame(null);
                    if(!smpDirectFrame.Ready) throw new Exception("Production frame did not capture SMP GPU layers");
                    control.RecreateSmpHandleForTest();
                    var recreated=control.PresentSmpFrame(smpDirectFrame,false,DeadSignalRendererSettings.FilterNearest);
                    if(!recreated.FrameShellOk || recreated.VerificationSamples==0) throw new Exception("Recreated SMP context did not reverify pixels: "+recreated.Error);
                    using(var target=new Bitmap(960,540))
                    using(var g=Graphics.FromImage(target))
                    {
                        var packet=new DeadSignalRenderPresentContext(frame,new Rectangle(0,0,960,540),true,this,false,null,1,
                            DeadSignalRendererSettings.FilterNearest,false,false,smpDirectFrame);
                        // The GDI route must resolve a complete CPU frame, never a transparent HUD.
                        using(var cpu=new GdiDeadSignalRenderer()) cpu.Present(g,packet);
                        if(smpDirectFrame.Ready || frame.GetPixel(480,270).A!=255) throw new Exception("SMP fallback did not rebuild a full opaque frame");
                    }
                    // A failed direct present must be recoverable by that same fallback contract.
                    RenderGameplayFrame(null);
                    string previous=Environment.GetEnvironmentVariable("DEAD_SIGNAL_SMP_DIRECT_FORCE_FAILURE");
                    Environment.SetEnvironmentVariable("DEAD_SIGNAL_SMP_DIRECT_FORCE_FAILURE","1");
                    try {
                        var status=control.PresentSmpFrame(smpDirectFrame,false,DeadSignalRendererSettings.FilterNearest);
                        if(!status.Failed) throw new Exception("SMP direct failure injection ignored");
                        smpDirectFrame.EnsureCpuFrame();
                        if(smpDirectFrame.Ready || frame.GetPixel(480,270).A!=255) throw new Exception("Failed SMP composition stranded transparent frame");
                    } finally {Environment.SetEnvironmentVariable("DEAD_SIGNAL_SMP_DIRECT_FORCE_FAILURE",previous);}

                    Console.WriteLine("SMP direct composition: "+cases+" production image/alpha/fragments/night/pitch/resize checks, cached repaint, real capture route and CPU fallback PASS; terrain readbacks=0.");
                    BenchmarkSmpDirect(control);
                    CheckSmpRetainedGeometry(control,output,edition);
                    // Exercise the actual renderer boundary, including menu and runtime-failure branches.
                    using(var target=new Bitmap(960,540))
                    using(var g=Graphics.FromImage(target))
                    {
                        RenderGameplayFrame(null);
                        var packet=new DeadSignalRenderPresentContext(frame,new Rectangle(0,0,960,540),true,this,false,null,1,
                            DeadSignalRendererSettings.FilterNearest,false,false,smpDirectFrame);
                        renderer.Present(g,packet);
                        if(!smpDirectFrame.Ready) {
                            string errors="";
                            foreach(var error in DeadSignalRendererSettings.ConsumeFallbackDiagnostics()) errors+=error.Phase+": "+error.Reason+"; ";
                            throw new Exception("Actual renderer boundary fell back on valid direct SMP frame: "+errors);
                        }
                        paused=true;
                        renderer.Present(g,new DeadSignalRenderPresentContext(frame,new Rectangle(0,0,960,540),false,this,true,null,1,
                            DeadSignalRendererSettings.FilterNearest,false,false,smpDirectFrame));
                        if(smpDirectFrame.Ready) throw new Exception("Menu route did not resolve pending SMP frame");
                        paused=false;
                        RenderGameplayFrame(null);
                        Environment.SetEnvironmentVariable("DEAD_SIGNAL_SMP_DIRECT_FORCE_FAILURE","1");
                        try {
                            renderer.Present(g,new DeadSignalRenderPresentContext(frame,new Rectangle(0,0,960,540),true,this,false,null,1,
                                DeadSignalRendererSettings.FilterNearest,false,false,smpDirectFrame));
                            if(smpDirectFrame.Ready || target.GetPixel(480,270).A!=255 || CanCaptureSmpDirectFrame())
                                throw new Exception("Renderer failure did not resolve opaque fallback and disable direct capture");
                        } finally {Environment.SetEnvironmentVariable("DEAD_SIGNAL_SMP_DIRECT_FORCE_FAILURE",previous);}
                    }
                    Console.WriteLine("SMP actual renderer boundary: direct present, menu transition, injected failure and session fallback PASS");
                }
                finally {
                    renderer=original;activeRenderWidth=oldW;activeRenderHeight=oldH;
                    explorationSmpYaw=oldYaw;explorationSmpPitch=oldPitch;explorationSmpNight=oldNight;
                    smpDirectCapture=false;smpDirectSuppress=false;
                    if(smpDirectFrame!=null) smpDirectFrame.Dispose();
                    smpDirectFrame=null;
                }
            }
        }

        private static int CompareSmpFrames(Bitmap expected,Bitmap actual)
        {
            int w=expected.Width,h=expected.Height,different=0;
            int[] a=new int[w*h],b=new int[w*h];
            var ba=expected.LockBits(new Rectangle(0,0,w,h),ImageLockMode.ReadOnly,PixelFormat.Format32bppPArgb);
            var bb=actual.LockBits(new Rectangle(0,0,w,h),ImageLockMode.ReadOnly,PixelFormat.Format32bppPArgb);
            try {Marshal.Copy(ba.Scan0,a,0,a.Length);Marshal.Copy(bb.Scan0,b,0,b.Length);}
            finally {expected.UnlockBits(ba);actual.UnlockBits(bb);}
            for(int i=0;i<a.Length;i++) {
                if(Math.Abs(((a[i]>>24)&255)-((b[i]>>24)&255))>3 ||
                    Math.Abs(((a[i]>>16)&255)-((b[i]>>16)&255))>12 ||
                    Math.Abs(((a[i]>>8)&255)-((b[i]>>8)&255))>12 ||
                    Math.Abs((a[i]&255)-(b[i]&255))>12) different++;
            }
            return different;
        }

        private void CheckSmpSharpOutput(DeadSignalOpenGlProductionPresentControl control,string output,string edition)
        {
            activeRenderWidth=960;activeRenderHeight=540;explorationSmpPitch=-.48;explorationSmpYaw=.4;explorationSmpNight=false;
            smpBlockFx.Clear();smpDirectSuppress=false;smpDirectCapture=true;
            using(var g=Graphics.FromImage(frame))RenderSingleGameplayView(g,true);
            smpDirectCapture=false;
            foreach(int w in new[]{1280,1920,2560,960}) {
                control.Size=new Size(w,w*9/16);
                int composed=control.SmpComposedFrames;
                int previousTarget=control.SmpTargetWidth;
                using(var capture=new Bitmap(control.Width,control.Height,PixelFormat.Format32bppPArgb)) {
                    var status=control.PresentSmpFrame(smpDirectFrame,false,DeadSignalRendererSettings.FilterNearest,capture);
                    int expected=Math.Min(w,1920);
                    if(!status.FrameShellOk||control.SmpTargetWidth!=expected||control.SmpTargetHeight!=expected*9/16 ||
                        control.SmpComposedFrames!=composed+(previousTarget==expected?0:1)||control.SmpTerrainReadbacks!=0)
                        throw new Exception("SMP sharp output/resize/cap failed at "+w+": "+status.Error);
                    if(w==1920)capture.Save(Path.Combine(output,"smp_sharp_"+edition+"_1080p.png"),ImageFormat.Png);
                    int before=control.SmpComposedFrames;
                    status=control.PresentSmpFrame(smpDirectFrame,false,DeadSignalRendererSettings.FilterNearest);
                    if(!status.FrameShellOk||control.SmpComposedFrames!=before)throw new Exception("SMP resized output recomposed unchanged paint");
                }
            }
            double[] low=new double[20],high=new double[20];
            for(int pass=0;pass<2;pass++)for(int i=0;i<24;i++) {
                bool sharp=pass==1;
                control.Size=sharp?new Size(1920,1080):new Size(960,540);
                smpDirectFrame.Serial++;
                var timer=Stopwatch.StartNew();
                var status=control.PresentSmpFrame(smpDirectFrame,false,DeadSignalRendererSettings.FilterNearest);
                if(!status.FrameShellOk)throw new Exception("SMP resolution benchmark failed: "+status.Error);
                if(i>=4)(sharp?high:low)[i-4]=timer.Elapsed.TotalMilliseconds;
            }
            Array.Sort(low);Array.Sort(high);control.Size=new Size(960,540);
            Console.WriteLine("SMP sharp GPU output: 720p/1080p/1440p cap/resize/cached repaint PASS; geometry 1080p, CPU projection/HUD 960x540, terrain readbacks=0");
            Console.WriteLine("SMP same-packet steady GPU composition: 540p median="+low[10].ToString("F2")+" p95="+low[18].ToString("F2")+
                "ms; 1080p median="+high[10].ToString("F2")+" p95="+high[18].ToString("F2")+"ms. Excludes CPU scene preparation/simulation/network; resize verification is warmed first.");
        }

        private void BenchmarkSmpDirect(DeadSignalOpenGlProductionPresentControl control)
        {
            double[] bridge=new double[30],direct=new double[30];
            var costs=new Dictionary<string,double>();
            var sections=typeof(PerformanceProfiler).GetField("currentFrameSections",BindingFlags.Instance|BindingFlags.NonPublic);
            bool profilingBefore=performance.Enabled;
            if(!profilingBefore)performance.ToggleOverlay();
            control.Size=new Size(960,540);
            for(int i=0;i<34;i++)
            {
                explorationSmpYaw=i*0.026;explorationSmpPitch=Math.Sin(i*0.2)*1.3;
                for(int pass=0;pass<2;pass++)
                {
                    bool gpu=(i+pass)%2==0;
                    smpDirectCapture=gpu;smpDirectSuppress=false;
                    long profileStart=performance.BeginFrame(1.0/60);
                    var timer=Stopwatch.StartNew();
                    using(var g=Graphics.FromImage(frame)) RenderSingleGameplayView(g,true);
                    smpDirectCapture=false;
                    var status=gpu ? control.PresentSmpFrame(smpDirectFrame,false,DeadSignalRendererSettings.FilterNearest) :
                        control.PresentFrame(frame,false,DeadSignalRendererSettings.FilterNearest);
                    if(!status.FrameShellOk) throw new Exception("SMP paired present failed: "+status.Error);
                    if(i>=4) (gpu?direct:bridge)[i-4]=timer.Elapsed.TotalMilliseconds;
                    if(gpu && i>=4)foreach(var pair in (Dictionary<string,double>)sections.GetValue(performance)) {
                        double value;costs.TryGetValue(pair.Key,out value);costs[pair.Key]=value+pair.Value;
                    }
                    performance.EndFrame(profileStart,"smp","exploration_smp",true,false,0,0,0,0,0,0,RenderWidth,RenderHeight);
                }
            }
            Array.Sort(bridge);Array.Sort(direct);
            if(!profilingBefore)performance.ToggleOverlay();
            Console.WriteLine("SMP paired render+GL present 960x540 vsync off: bridge median="+bridge[15].ToString("F2")+
                " p95="+bridge[28].ToString("F2")+"ms; direct median="+direct[15].ToString("F2")+
                " p95="+direct[28].ToString("F2")+"ms. Excludes simulation/network.");
            foreach(var pair in costs)Console.WriteLine("SMP direct mean stage "+pair.Key+"="+(pair.Value/30).ToString("F2")+"ms");
        }
    }
}
