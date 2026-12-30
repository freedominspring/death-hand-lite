using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;

namespace DeadSignalNative
{
    internal sealed partial class GameForm
    {
        private void CheckSmpRetainedGeometry(DeadSignalOpenGlProductionPresentControl control,string output,string edition)
        {
            double oldX=explorationSmpX,oldY=explorationSmpY,oldZ=explorationSmpZ,oldYaw=explorationSmpYaw,oldPitch=explorationSmpPitch;
            bool oldNight=explorationSmpNight;
            long streamBytes=0,retainedBytes=0;
            var streamTimes=new double[60];var retainedTimes=new double[60];
            double streamPrepare=0,retainedPrepare=0;
            int imageChecks=0;
            using(var streamed=new Bitmap(RenderWidth,RenderHeight,PixelFormat.Format32bppPArgb))
            using(var retained=new Bitmap(RenderWidth,RenderHeight,PixelFormat.Format32bppPArgb))
            try {
                for(int i=0;i<68;i++) {
                    // Stationary -> fractional movement -> block crossings -> turns.
                    double move=i<12?0:(i-12)*0.065;
                    explorationSmpX=oldX+move;explorationSmpZ=oldZ+move*.3;
                    explorationSmpYaw=i<36?0.4:0.4+(i-36)*.045;
                    explorationSmpPitch=i<40?-.48:Math.Sin((i-40)*.17)*1.3;
                    explorationSmpNight=i>=52;
                    UpdateExplorationSmpTarget();
                    smpDirectSuppress=false;smpDirectCapture=true;
                    using(var g=Graphics.FromImage(frame)) RenderSingleGameplayView(g,true);
                    smpDirectCapture=false;
                    for(int pass=0;pass<2;pass++) {
                        bool keep=(i+pass)%2==0;
                        control.UseRetainedSmpTerrainForTest(keep);
                        var timer=Stopwatch.StartNew();
                        var status=control.PresentSmpFrame(smpDirectFrame,false,DeadSignalRendererSettings.FilterNearest);
                        if(!status.FrameShellOk) throw new Exception("Retained SMP present failed: "+status.Error);
                        if(i>=8) {
                            (keep?retainedTimes:streamTimes)[i-8]=timer.Elapsed.TotalMilliseconds;
                            if(keep) {retainedBytes+=control.SmpLastGeometryBytes;retainedPrepare+=control.SmpGeometryPrepareMilliseconds;}
                            else {streamBytes+=control.SmpLastGeometryBytes;streamPrepare+=control.SmpGeometryPrepareMilliseconds;}
                        }
                        if(keep && i>1 && i<12 && control.SmpLastGeometryUploads!=0)
                            throw new Exception("Stationary terrain still uploads GPU vertices");
                        if(keep && control.SmpResidentFaces>SmpGpuMeshCache.Capacity)
                            throw new Exception("Retained GPU mesh limit exceeded");
                        if(i%5==0) {
                            status=control.PresentSmpFrame(smpDirectFrame,false,DeadSignalRendererSettings.FilterNearest,keep?retained:streamed);
                            if(!status.FrameShellOk) throw new Exception(status.Error);
                        }
                    }
                    if(i%5==0) {
                        int different=CompareSmpFrames(streamed,retained);
                        if(different>RenderWidth*RenderHeight*.001) {
                            streamed.Save(Path.Combine(output,"smp_retained_failed_stream.png"));
                            retained.Save(Path.Combine(output,"smp_retained_failed_cache.png"));
                            throw new Exception("Retained GPU geometry changed "+different+" pixels at sample "+i);
                        }
                        imageChecks++;
                        if(i==20) retained.Save(Path.Combine(output,"smp_retained_"+edition+".png"));
                    }
                }
                if(retainedBytes>=streamBytes) throw new Exception("Retained GPU geometry did not reduce uploads");
                Array.Sort(streamTimes);Array.Sort(retainedTimes);
                Console.WriteLine("SMP retained GPU terrain: "+imageChecks+" streaming-reference images, idle zero-upload, walking/turning/day-night checks PASS; upload bytes "+streamBytes+" -> "+retainedBytes+"; resident faces="+control.SmpResidentFaces);
                Console.WriteLine("SMP GPU geometry preparation mean: streaming="+(streamPrepare/60).ToString("F3")+"ms; retained="+(retainedPrepare/60).ToString("F3")+"ms.");
                Console.WriteLine("SMP paired GPU composition only (same world/HUD packet, vsync off): streaming median="+streamTimes[30].ToString("F2")+" p95="+streamTimes[57].ToString("F2")+"ms; retained median="+retainedTimes[30].ToString("F2")+" p95="+retainedTimes[57].ToString("F2")+"ms. Not whole-game FPS.");
            }
            finally {
                explorationSmpX=oldX;explorationSmpY=oldY;explorationSmpZ=oldZ;explorationSmpYaw=oldYaw;explorationSmpPitch=oldPitch;explorationSmpNight=oldNight;
                control.UseRetainedSmpTerrainForTest(true);smpDirectCapture=false;smpDirectSuppress=false;
            }
        }
    }
}
