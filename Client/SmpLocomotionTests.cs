using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.Serialization;
using System.IO;
using System.Web.Script.Serialization;

namespace DeadSignalNative
{
    internal static class SmpLocomotionTests
    {
        private const BindingFlags Fields = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
        private static void Set(GameForm form, string field, object value) { typeof(GameForm).GetField(field, Fields).SetValue(form, value); }
        private static object Get(GameForm form, string field) { return typeof(GameForm).GetField(field, Fields).GetValue(form); }
        private static double Number(GameForm form, string field) { return Convert.ToDouble(Get(form, field)); }
        private static object Call(GameForm form, string method, params object[] args) { return typeof(GameForm).GetMethod(method, Fields).Invoke(form, args); }
        private static void Check(bool condition, string message) { if (!condition) throw new Exception("SMP locomotion: " + message); }

        private static GameForm Fixture(Func<int,int,int,int> block)
        {
            var form = (GameForm)FormatterServices.GetUninitializedObject(typeof(GameForm));
            var cache = new Dictionary<string, ExplorationSmpChunk>();
            for (int cy=-4;cy<=3;cy++) for(int cz=-1;cz<=1;cz++) for(int cx=-1;cx<=1;cx++)
            {
                var chunk = new ExplorationSmpChunk { X=cx, Y=cy, Z=cz, Size=16, Blocks=new int[4096] };
                for(int y=0;y<16;y++) for(int z=0;z<16;z++) for(int x=0;x<16;x++)
                    chunk.Blocks[ExplorationSmpWorld.Flatten(x,y,z)]=block(cx*16+x,cy*16+y,cz*16+z);
                cache[cx+":"+cy+":"+cz]=chunk;
            }
            Set(form,"explorationSmpChunkCache",cache);
            Set(form,"explorationSmpChunkRefresh",new Dictionary<string,DateTime>());
            Set(form,"smpJumpInput",new SmpJumpInput());
            Set(form,"smpMining",new SmpMiningCharge());
            Set(form,"explorationSmpX",.5);Set(form,"explorationSmpZ",.5);Set(form,"explorationSmpY",2.0);
            Set(form,"explorationSmpGrounded",true);
            return form;
        }

        internal static void Run()
        {
            double support;
            Func<int,int,int,int> floor=(x,y,z)=>y<=0?3:0;
            Check(!SmpPlayability.CanStand((x,y,z)=>y<=0||(x==1&&z==1&&y<4)?3:0,.8,.8,2,.34,0,out support),"diagonal corner penetrated");
            Check(!SmpPlayability.FullSupport((x,y,z)=>y==0&&x==0&&z==0?3:0,1.05,.5,2,.34),"partial ledge accepted as safe spawn");
            Check(SmpPlayability.FullSupport(floor,.5,.5,2,.34),"valid full floor rejected");
            Check(SmpPlayability.CanStand((x,y,z)=>0,.5,.5,2,.34,0,out support)&&support==double.MinValue,"air clearance depends on nearby floor");
            var pit=Fixture((x,y,z)=>y==-50?3:0);
            Call(pit,"MoveExplorationSmpWithCollision",.1,0.0);
            Check(Math.Abs(Number(pit,"explorationSmpX")-.6)<.00001,"deep pit blocks air steering");
            var step=Fixture((x,y,z)=>y<=0||(x>=1&&y==1)?3:0);
            Call(step,"MoveExplorationSmpWithCollision",.3,0.0);
            Check(Number(step,"explorationSmpY")==2,"full block rise snapped camera upward");
            var empty=Fixture((x,y,z)=>0);
            Check(!(bool)Call(empty,"EnsureExplorationSmpStablePosition",true,"")&&!(bool)Get(empty,"explorationSmpGrounded"),"failed recovery claimed ground");
            var wall=Fixture((x,y,z)=>y<=0||x==2?3:0);
            Call(wall,"MoveExplorationSmpWithCollision",2.0,0.0);
            Check(Number(wall,"explorationSmpX")<1.67,"horizontal sweep tunneled through wall");
            var unknown=Fixture(floor);
            var chunks=(Dictionary<string,ExplorationSmpChunk>)Get(unknown,"explorationSmpChunkCache");
            var saved=new Dictionary<string,ExplorationSmpChunk>(chunks);
            chunks.Clear();Set(unknown,"smpRequireAuthoritativeTerrain",true);
            Call(unknown,"BeginSmpArrival",true);
            Check(!(bool)Call(unknown,"TryCompleteSmpArrival"),"spawn enabled over unreceived terrain");
            Call(unknown,"MoveExplorationSmpWithCollision",.1,0.0);
            Check(Number(unknown,"explorationSmpX")==.5,"unknown terrain admitted movement");
            foreach(var pair in saved) chunks[pair.Key]=pair.Value;
            Check((bool)Call(unknown,"TryCompleteSmpArrival"),"received safe ground did not release loading");

            var preview=Fixture(floor);
            var previewChunks=(Dictionary<string,ExplorationSmpChunk>)Get(preview,"explorationSmpChunkCache");
            Set(preview,"explorationSmpChunk",previewChunks["0:0:0"]);
            previewChunks.Clear();Set(preview,"smpRequireAuthoritativeTerrain",true);
            Check(!(bool)Call(preview,"SmpKnownBlock",0,1,0),"generated current-chunk preview counted as server terrain");
            Call(preview,"MoveExplorationSmpWithCollision",.1,0.0);
            Check(Number(preview,"explorationSmpX")==.5,"preview terrain admitted movement");

            var airborne=Fixture(floor);
            Set(airborne,"smpRequireAuthoritativeTerrain",true);Set(airborne,"explorationSmpY",2.6);
            Call(airborne,"BeginSmpArrival",false);
            Check((bool)Call(airborne,"TryCompleteSmpArrival")&&!(bool)Get(airborne,"explorationSmpGrounded"),"confirmed airborne arrival stayed in loading");
            for(int i=0;i<120&&!(bool)Get(airborne,"explorationSmpGrounded");i++)
                Call(airborne,"UpdateExplorationSmpVerticalPhysics",1.0/60,false);
            Check(Number(airborne,"explorationSmpY")==2&&(bool)Get(airborne,"explorationSmpGrounded"),"airborne arrival did not land safely");

            var buffered=new SmpJumpInput();
            Check(!buffered.Advance(.01,true,false),"air jump without contact");
            Check(buffered.Advance(.05,true,true),"pre-landing jump buffer lost");
            Check(!buffered.Advance(.01,true,false),"jump repeated in air");
            var coyote=new SmpJumpInput();coyote.Advance(.01,false,true);
            Check(coyote.Advance(.04,true,false),"short ledge grace lost");
            coyote.Reset();coyote.Advance(.01,false,true);coyote.Advance(.2,false,false);
            Check(!coyote.Advance(.01,true,false),"late coyote jump permitted");

            foreach(int hz in new[]{30,60,120})
            {
                var flat=Fixture(floor);
                int jumps=0;double previous=0;
                for(int i=0;i<hz*2;i++)
                {
                    Call(flat,"MoveExplorationSmpWithCollision",3.0/hz,0.0);
                    Call(flat,"UpdateExplorationSmpVerticalPhysics",1.0/hz,true);
                    double velocity=Number(flat,"explorationSmpVerticalVelocity");
                    if(velocity>0&&previous<=0)jumps++;
                    previous=velocity;
                }
                Check(Math.Abs(Number(flat,"explorationSmpX")-6.5)<.001,"movement duration varies at "+hz+"Hz");
                Check(jumps>=2,"held jump did not repeat at "+hz+"Hz");
            }

            var pillar=Fixture(floor);
            var column=(Dictionary<string,ExplorationSmpChunk>)Get(pillar,"explorationSmpChunkCache");
            int placed=0;
            for(int i=0;i<2400&&placed<12;i++)
            {
                Call(pillar,"UpdateExplorationSmpVerticalPhysics",1.0/120,true);
                double py=Number(pillar,"explorationSmpY");
                int blockY=placed+1;
                if(py-1>=blockY+1+.001)
                {
                    var chunk=column["0:"+(blockY/16)+":0"];
                    chunk.Blocks[ExplorationSmpWorld.Flatten(0,blockY%16,0)]=3;
                    placed++;
                }
            }
            Check(placed==12,"held jump pillar could not rise twelve blocks");

            var cancel=Fixture(floor);
            Set(cancel,"smpEditPending",true);Set(cancel,"smpMineBeginPending",true);
            Set(cancel,"smpWeaponPending",true);Set(cancel,"smpBuildMouseHeld",true);
            Call(cancel,"ResetSmpPendingActions");
            Check(!(bool)Get(cancel,"smpEditPending")&&!(bool)Get(cancel,"smpMineBeginPending")&&!(bool)Get(cancel,"smpWeaponPending"),"correction left pending actions");
            Check(!(bool)Get(cancel,"smpBuildMouseHeld"),"correction retained held build");

            var parsed=new NativeServerResult();
            NativeServerClient.ApplyExplorationSmpPayload(new Dictionary<string,object>{
                {"playerState",new Dictionary<string,object>{{"x",.25},{"y",3.25},{"z",-.125},{"movementSequence",17}}}
            },parsed);
            Check(parsed.SmpX==.25&&parsed.SmpY==3.25&&parsed.SmpZ==-.125&&parsed.SmpMovementSequence==17,"continuous movement parse truncated");
            Check(!SmpPlayability.ShouldCorrectPosition(.25,3.25,-.125,parsed),"accepted fractional movement corrected");
            CheckFluidMotion(floor);
            Console.WriteLine("SMP locomotion: full-footprint spawn, unknown-chunk hold/release, corners, deep air, sweeps, jump buffer/grace/repeat, 30/60/120Hz, 12-block pillar, cancellation and fractional wire positions PASS");
        }

        private static void CheckFluidMotion(Func<int,int,int,int> floor)
        {
            foreach(int hz in new[]{20,30,60,120,240})
            {
                var wall=Fixture((x,y,z)=>y<=0||x==2?3:0);
                for(int i=0;i<hz;i++) Call(wall,"MoveExplorationSmpWithCollision",8.0/hz,3.0/hz);
                Check(Math.Abs(Number(wall,"explorationSmpX")-1.66)<.000001,"wall contact left a frame-dependent gap at "+hz+"Hz");
                Check(Math.Abs(Number(wall,"explorationSmpZ")-3.5)<.000001,"wall slide lost tangent movement at "+hz+"Hz");

                var walking=Fixture(floor);
                for(int i=0;i<hz;i++) Call(walking,"UpdateSmpLocomotion",1.0/hz,1.0,0.0,false,false,true);
                Check(Math.Abs(Number(walking,"explorationSmpX")-8.1)<.00001,"acceleration varies with frame rate at "+hz+"Hz");
                for(int i=0;i<hz/5;i++) Call(walking,"UpdateSmpLocomotion",1.0/hz,0.0,0.0,false,false,true);
                Check(Math.Abs(Number(walking,"explorationSmpX")-8.42)<.00001,"braking varies with frame rate at "+hz+"Hz");
                Check(Number(walking,"smpVelocityX")==0,"release drifts forever");
                Call(walking,"UpdateSmpLocomotion",.05,1.0,0.0,false,false,true);
                double before=Number(walking,"explorationSmpX");
                Call(walking,"UpdateSmpLocomotion",.05,1.0,0.0,false,false,false);
                Check(Number(walking,"explorationSmpX")==before,"menu input did not stop movement immediately");
            }
            var ceiling=Fixture((x,y,z)=>y<=0||y==3?3:0);
            double highest=2;
            for(int i=0;i<120;i++) {
                Call(ceiling,"UpdateSmpLocomotion",1.0/120,0.0,0.0,false,true,true);
                highest=Math.Max(highest,Number(ceiling,"explorationSmpY"));
                Check(SmpPlayability.BodyClear((x,y,z)=>y<=0||y==3?3:0,.5,.5,Number(ceiling,"explorationSmpY"),.34),"head crossed ceiling");
            }
            Check(Math.Abs(SmpPlayability.ClipAxis((x,y,z)=>y==3?3:0,.5,2,.5,.34,1,1)-.35)<.000001,"ceiling sweep did not reach exact contact");
            Check(Math.Abs(highest-2.35)<.001,"ceiling contact lost more than one falling substep: "+highest);
            int reads=0;
            double clipped=SmpPlayability.ClipAxis((x,y,z)=>{reads++;return 0;},.5,-100,.5,.34,0,.1);
            Check(clipped==.1&&reads<=16,"deep-air movement scans distant support columns");
            var voidJump=Fixture((x,y,z)=>0);
            Call(voidJump,"UpdateSmpLocomotion",1.0/60,0.0,0.0,false,true,true);
            Check(Number(voidJump,"explorationSmpY")<2 && Number(voidJump,"explorationSmpVerticalVelocity")<0,"stale grounded flag enabled a jump over a mined-away floor");
            var building=Fixture(floor);
            var buildingChunks=(Dictionary<string,ExplorationSmpChunk>)Get(building,"explorationSmpChunkCache");
            int blocks=0;
            for(int i=0;i<2400&&blocks<12;i++) {
                Call(building,"UpdateSmpLocomotion",1.0/120,0.0,0.0,false,true,true);
                int y=blocks+1;
                if(Number(building,"explorationSmpY")-1>=y+1+.001) {
                    buildingChunks["0:"+(y/16)+":0"].Blocks[ExplorationSmpWorld.Flatten(0,y%16,0)]=3;blocks++;
                }
            }
            Check(blocks==12,"actual unified movement cannot jump/place twelve blocks underfoot");

            var traces=new List<object>();
            foreach(string scenario in new[]{"walk","held_jump","wall_slide","pit_escape"}) {
                Func<int,int,int,int> terrain=scenario=="wall_slide"?(x,y,z)=>y<=0||x==2?3:0:
                    scenario=="pit_escape"?(x,y,z)=>y<=0||(x==1&&y==1)?3:0:floor;
                var form=Fixture(terrain);
                var samples=new List<object>();
                for(int i=0;i<120;i++) {
                    Call(form,"UpdateSmpLocomotion",1.0/60,scenario=="wall_slide"?.8:1.0,scenario=="wall_slide"?.6:0.0,
                        false,scenario=="held_jump"||scenario=="pit_escape",true);
                    if((i+1)%6==0) samples.Add(new Dictionary<string,object>{{"x",Number(form,"explorationSmpX")},
                        {"y",Number(form,"explorationSmpY")},{"z",Number(form,"explorationSmpZ")},{"sequence",(i+1)/6},{"time",(i+1)*1000.0/60}});
                }
                Check(Number(form,"explorationSmpX")>.5 || scenario=="wall_slide","movement did not leave its initial cell");
                traces.Add(new Dictionary<string,object>{{"scenario",scenario},{"samples",samples}});
            }
            string path=Environment.GetEnvironmentVariable("DEAD_SIGNAL_SMP_MOTION_TRACE");
            if(!string.IsNullOrWhiteSpace(path))File.WriteAllText(path,new JavaScriptSerializer().Serialize(traces));
            Console.WriteLine("SMP fluid motion: exact wall sliding at 20/30/60/120/240Hz, timed acceleration/braking, immediate menu stop, ceiling contact, bounded air queries and actual walking/jumping/pit traces PASS");
        }
    }
}
