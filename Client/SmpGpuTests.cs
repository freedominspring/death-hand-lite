using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;

namespace DeadSignalNative
{
    internal sealed partial class GameForm
    {
        private void RunSmpGpuLiveCheck(string output,string edition)
        {
            IDeadSignalRenderer original=renderer;
            int oldWidth=activeRenderWidth,oldHeight=activeRenderHeight;
            double oldYaw=explorationSmpYaw,oldPitch=explorationSmpPitch;
            using(var cpu=new GdiDeadSignalRenderer())
            using(var gpu=new ExperimentalGpuDeadSignalRenderer())
            {
                try
                {
                    activeRenderWidth=960;activeRenderHeight=540;
                    double[] cpuTimes=new double[30],gpuTimes=new double[30];
                    using(Graphics g=Graphics.FromImage(frame))
                    for(int i=0;i<34;i++)
                    {
                        explorationSmpYaw=oldYaw+i*0.027;
                        explorationSmpPitch=Math.Sin(i*0.21)*1.35;
                        UpdateExplorationSmpTarget();
                        for(int pass=0;pass<2;pass++)
                        {
                            bool accelerated=(pass+i)%2==0;
                            renderer=accelerated ? (IDeadSignalRenderer)gpu : cpu;
                            var watch=Stopwatch.StartNew();
                            DrawExplorationSmpWorld(g); DrawExplorationSmpHeldItem(g); DrawExplorationSmpHud(g);
                            double elapsed=watch.Elapsed.TotalMilliseconds;
                            if(smpVoxelRaster.LastDrawUsedGpu!=accelerated)
                                throw new Exception("Production SMP renderer route incorrect: "+smpVoxelRaster.GpuError);
                            if(i>=4) (accelerated ? gpuTimes : cpuTimes)[i-4]=elapsed;
                            if(i==14) using(Bitmap shot=frame.Clone(new Rectangle(0,0,960,540),frame.PixelFormat))
                                shot.Save(Path.Combine(output,"smp_gpu_live_"+edition+(accelerated?"_gpu":"_cpu")+".png"),ImageFormat.Png);
                        }
                    }
                    Array.Sort(cpuTimes);Array.Sort(gpuTimes);
                    Console.WriteLine("SMP paired production world/items/HUD 960x540: CPU median="+cpuTimes[15].ToString("F2")+
                        " p95="+cpuTimes[28].ToString("F2")+"ms; GPU bridge median="+gpuTimes[15].ToString("F2")+
                        " p95="+gpuTimes[28].ToString("F2")+"ms; GPU frames="+smpVoxelRaster.GpuFrames+" (not full-game FPS).");
                    Console.WriteLine("SMP production GPU routing and camera sweep PASS: "+smpVoxelRaster.GpuDevice+" "+smpVoxelRaster.GpuTiming);
                }
                finally
                {
                    renderer=original;activeRenderWidth=oldWidth;activeRenderHeight=oldHeight;
                    explorationSmpYaw=oldYaw;explorationSmpPitch=oldPitch;
                }
            }
        }
    }
}
