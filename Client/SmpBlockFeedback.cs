using System;
using System.Collections;
using System.Collections.Generic;
using System.Drawing;

namespace DeadSignalNative
{
    internal sealed class SmpBlockEvent
    {
        internal string Id = "";
        internal long Sequence;
        internal int X, Y, Z, Previous, Block, AgeMs;
        internal static SmpBlockEvent Parse(Dictionary<string, object> value)
        {
            if (value == null || !value.ContainsKey("id")) return null;
            SmpBlockEvent e = new SmpBlockEvent();
            e.Id = Convert.ToString(value["id"]);
            e.Sequence = Convert.ToInt64(value["sequence"]);
            e.X = Convert.ToInt32(value["x"]); e.Y = Convert.ToInt32(value["y"]); e.Z = Convert.ToInt32(value["z"]);
            e.Previous = Convert.ToInt32(value["previousBlock"]); e.Block = Convert.ToInt32(value["blockId"]);
            e.AgeMs = value.ContainsKey("ageMs") ? Convert.ToInt32(value["ageMs"]) : 0;
            return e;
        }
    }

    internal sealed class SmpBlockEventInbox
    {
        private readonly HashSet<string> seen = new HashSet<string>();
        private readonly Queue<string> order = new Queue<string>();
        private readonly Dictionary<string, SmpBlockEvent> cellHeads = new Dictionary<string, SmpBlockEvent>();
        private readonly Queue<KeyValuePair<string,string>> cellOrder = new Queue<KeyValuePair<string,string>>();
        internal string Cursor = "";
        internal bool ResetRequired;
        internal void Clear() { seen.Clear(); order.Clear(); cellHeads.Clear(); cellOrder.Clear(); Cursor = ""; ResetRequired = false; }
        internal bool AcceptDelta(SmpBlockEvent e)
        {
            string key=e.X+":"+e.Y+":"+e.Z;
            SmpBlockEvent previous;
            if(cellHeads.TryGetValue(key,out previous))
            {
                string epoch=e.Id.Substring(0,e.Id.LastIndexOf(':'));
                string previousEpoch=previous.Id.Substring(0,previous.Id.LastIndexOf(':'));
                if(epoch==previousEpoch && e.Sequence<=previous.Sequence) return false;
            }
            cellHeads[key]=e;
            cellOrder.Enqueue(new KeyValuePair<string,string>(key,e.Id));
            while(cellOrder.Count>2048)
            {
                var old=cellOrder.Dequeue();
                if(cellHeads.TryGetValue(old.Key,out previous) && previous.Id==old.Value) cellHeads.Remove(old.Key);
            }
            return true;
        }
        internal bool Accept(SmpBlockEvent e)
        {
            if (e == null || e.Id.Length == 0 || !seen.Add(e.Id)) return false;
            order.Enqueue(e.Id);
            while (order.Count > 2048) seen.Remove(order.Dequeue());
            return true;
        }
        internal List<SmpBlockEvent> Read(Dictionary<string, object> response)
        {
            var result = new List<SmpBlockEvent>();
            if (response == null) return result;
            object raw;
            if (response.TryGetValue("blockEvent", out raw)) {
                SmpBlockEvent e = SmpBlockEvent.Parse(raw as Dictionary<string, object>);
                if (Accept(e)) result.Add(e);
            }
            if (response.TryGetValue("blockEvents", out raw)) {
                var batch = raw as Dictionary<string, object>;
                if (batch == null) return result;
                string cursor = Convert.ToString(batch["cursor"]);
                bool reset = batch.ContainsKey("reset") && Convert.ToBoolean(batch["reset"]);
                if (reset && Cursor.Length > 0) ResetRequired = true;
                Cursor = cursor;
                if (batch.TryGetValue("events", out raw) && raw is IEnumerable)
                    foreach (object item in (IEnumerable)raw) {
                        SmpBlockEvent e = SmpBlockEvent.Parse(item as Dictionary<string, object>);
                        if (Accept(e)) result.Add(e);
                    }
            }
            return result;
        }
    }

    internal struct SmpBlockParticle
    {
        internal double X, Y, Z, Vx, Vy, Vz, Life, InitialLife, Size;
        internal int Block, Patch;
    }

    internal sealed class SmpBlockFeedback
    {
        internal readonly SmpBlockParticle[] Particles = new SmpBlockParticle[192];
        private readonly Random random = new Random(7341);
        private int next;
        internal int Count { get { int count = 0; foreach (var p in Particles) if (p.Life > 0) count++; return count; } }
        internal void Clear() { Array.Clear(Particles, 0, Particles.Length); next = 0; }
        internal void Spawn(int material, double x, double y, double z, bool broken)
        {
            for (int i = 0; i < (broken ? 22 : 4); i++) {
                double angle = random.NextDouble() * Math.PI * 2;
                double speed = (broken ? 1.2 : 0.5) * (0.3 + random.NextDouble());
                double life = (broken ? 0.65 : 0.23) + random.NextDouble() * 0.25;
                Particles[next++ % Particles.Length] = new SmpBlockParticle {
                    X=x, Y=y, Z=z, Vx=Math.Cos(angle)*speed, Vy=0.65+random.NextDouble()*1.7, Vz=Math.Sin(angle)*speed,
                    Life=life, InitialLife=life, Size=0.035+random.NextDouble()*0.035, Block=material, Patch=random.Next(49)
                };
            }
            next %= Particles.Length;
        }
        internal void Update(double elapsed, Func<int,int,int,int> block)
        {
            double time = Math.Max(0, Math.Min(0.25, elapsed));
            int steps = Math.Max(1, (int)Math.Ceiling(time / 0.025));
            double dt = time / steps;
            for (int i = 0; i < Particles.Length; i++) {
                SmpBlockParticle p = Particles[i];
                if (p.Life <= 0) continue;
                p.Life = Math.Max(0, p.Life - Math.Max(0, elapsed));
                for (int s = 0; s < steps && p.Life > 0; s++) {
                    double nx=p.X+p.Vx*dt, ny=p.Y+p.Vy*dt, nz=p.Z+p.Vz*dt;
                    p.Vy -= 7.5 * dt;
                    if (block((int)Math.Floor(nx), (int)Math.Floor(ny), (int)Math.Floor(nz)) != 0) {
                        p.Vx *= -0.25; p.Vz *= -0.25;
                        p.Vy = Math.Abs(p.Vy)*0.22;
                        p.Life = Math.Min(p.Life, 0.18);
                        break;
                    }
                    p.X=nx; p.Y=ny; p.Z=nz;
                }
                Particles[i]=p;
            }
        }
        internal static string Material(int block)
        {
            if (block==1 || block==2 || block==6 || block==14) return "soil";
            if (block==10 || block==13 || block>=20) return "wood";
            if (block==7) return "metal";
            if (block==8) return "crystal";
            return "stone";
        }
        internal static string Fallback(string material, string action)
        {
            if (action=="step") return material=="wood" ? "boots_wood_single" : material=="soil" ? "impact_dust" : "boots_stone_single";
            if (action=="break") return material=="crystal" ? "glass_break" : material=="metal" ? "impact_spark" : material=="soil" ? "impact_dust" : "prop_break";
            return material=="soil" ? "impact_dust" : material=="wood" ? "bullet_impact_wood" : material=="metal" ? "bullet_impact_metal" : material=="crystal" ? "bullet_impact_glass" : "bullet_impact_stone";
        }
        internal static int Volume(int master, double distance, string action)
        {
            double gain=action=="dig" ? 0.38 : action=="step" ? 0.23 : action=="place" ? 0.48 : 0.68;
            double attenuation = distance <= 2 ? 1 : Math.Max(0, 1-(distance-2)/22);
            return (int)(Math.Max(0, Math.Min(1000, master))*gain*attenuation*attenuation);
        }
        internal static void SelfTest()
        {
            var fx=new SmpBlockFeedback();
            fx.Spawn(3,0.5,2,0.5,true);
            if(fx.Count!=22) throw new Exception("Missing block burst");
            double y=fx.Particles[0].Y;
            fx.Update(0.08,(x,yy,z)=>yy<0?3:0);
            if(fx.Particles[0].Y==y) throw new Exception("Frozen debris");
            for(int n=0;n<100;n++) fx.Spawn(2,0,1,0,true);
            if(fx.Count!=192) throw new Exception("Unbounded or missing debris");
            fx.Update(2,(x,yy,z)=>0);
            if(fx.Count!=0) throw new Exception("Debris did not expire");
            if(Volume(0,1,"break")!=0 || Volume(850,24,"break")!=0 || Volume(850,12,"break")>=Volume(850,2,"break")) throw new Exception("Material audio attenuation");
            var inbox=new SmpBlockEventInbox();
            var e=new SmpBlockEvent{Id="a:1",Sequence=1};
            if(!inbox.Accept(e)||inbox.Accept(e)||!inbox.Accept(new SmpBlockEvent{Id="b:1",Sequence=1})) throw new Exception("Event duplicate/epoch handling");
            if(!inbox.AcceptDelta(new SmpBlockEvent{Id="a:10",Sequence=10}) ||
                inbox.AcceptDelta(new SmpBlockEvent{Id="a:8",Sequence=8}) ||
                !inbox.AcceptDelta(new SmpBlockEvent{Id="b:1",Sequence=1}))
                throw new Exception("Late feed overwrote a newer acknowledged cell");
            Console.WriteLine("SMP block feedback: moving/expiring/capped debris, audio attenuation and receipt deduplication PASS");
        }
    }

    internal sealed partial class GameForm
    {
        private readonly SmpBlockFeedback smpBlockFx = new SmpBlockFeedback();
        private readonly SmpBlockEventInbox smpBlockInbox = new SmpBlockEventInbox();
        private readonly Dictionary<string, string> smpBlockSounds = new Dictionary<string, string>();
        private double smpToolImpactTimer, smpStepDistance, smpStepX, smpStepZ;
        private double smpFeedbackAudioCooldown;
        private bool smpStepInitialized;
        private int smpImpactCount, smpConfirmedBlockEffects, smpConfirmedSounds;

        private void ResetSmpBlockFeedback()
        {
            smpBlockFx.Clear(); smpBlockInbox.Clear(); smpToolImpactTimer=0; smpStepDistance=0;
            smpStepInitialized=false; smpFeedbackAudioCooldown=0;
            smpImpactCount=0; smpConfirmedBlockEffects=0; smpConfirmedSounds=0;
            if (audio != null && smpBlockSounds.Count == 0) {
                foreach(string material in new[]{"soil","stone","wood","metal","crystal"})
                foreach(string action in new[]{"dig","break","place","step"}) {
                    string key="smp_"+action+"_"+material;
                    string chosen=audio.HasSoundFile(key)?key:SmpBlockFeedback.Fallback(material,action);
                    smpBlockSounds[key]=chosen;
                }
                audio.PrewarmSounds(smpBlockSounds.Values,false);
            }
        }

        private void PlaySmpMaterialSound(int block, string action, double x, double y, double z)
        {
            if(audio==null || !audio.Enabled) return;
            bool confirmed = action=="break" || action=="place";
            if(confirmed ? smpConfirmedSounds>=3 : smpFeedbackAudioCooldown>0) return;
            string key="smp_"+action+"_"+SmpBlockFeedback.Material(block), sound;
            if(!smpBlockSounds.TryGetValue(key,out sound)) return;
            double dx=x-explorationSmpX,dy=y-explorationSmpY,dz=z-explorationSmpZ;
            int volume=SmpBlockFeedback.Volume(audio.Volume,Math.Sqrt(dx*dx+dy*dy+dz*dz),action);
            if(volume<8) return;
            audio.PlayAtVolume(sound,volume);
            if(confirmed) smpConfirmedSounds++;
            smpFeedbackAudioCooldown=0.055;
        }

        private void UpdateSmpBlockFeedback(double dt)
        {
            smpConfirmedSounds=0;
            smpBlockFx.Update(dt,SmpCollisionBlock);
            smpFeedbackAudioCooldown=Math.Max(0,smpFeedbackAudioCooldown-dt);
            if(smpToolImpactTimer>0) {
                smpToolImpactTimer-=dt;
                if(smpToolImpactTimer<=0 && smpMining.Progress>0 && !smpEditPending && explorationSmpHasTarget) {
                    int bx=explorationSmpTargetWorldX,by=explorationSmpTargetWorldY,bz=explorationSmpTargetWorldZ;
                    double x=bx+0.5,y=by+0.5,z=bz+0.5;
                    if(explorationSmpHasPlaceTarget) {
                        x+=(explorationSmpPlaceWorldX-bx)*0.53; y+=(explorationSmpPlaceWorldY-by)*0.53; z+=(explorationSmpPlaceWorldZ-bz)*0.53;
                    }
                    smpBlockFx.Spawn(explorationSmpTargetBlockId,x,y,z,false);
                    PlaySmpMaterialSound(explorationSmpTargetBlockId,"dig",x,y,z); smpImpactCount++;
                }
            }
            double dx=explorationSmpX-smpStepX,dz=explorationSmpZ-smpStepZ;
            double moved=Math.Sqrt(dx*dx+dz*dz);
            if(smpStepInitialized && explorationSmpGrounded && moved<1.5 && explorationSmpHealth>0) {
                smpStepDistance+=moved;
                if(smpStepDistance>=1.7) {
                    smpStepDistance%=1.7;
                    int floor=SmpCollisionBlock((int)Math.Floor(explorationSmpX),(int)Math.Floor(explorationSmpY-1.05),(int)Math.Floor(explorationSmpZ));
                    if(floor!=0) PlaySmpMaterialSound(floor,"step",explorationSmpX,explorationSmpY,explorationSmpZ);
                }
            } else smpStepDistance=0;
            smpStepInitialized=true; smpStepX=explorationSmpX; smpStepZ=explorationSmpZ;
        }

        private void ApplySmpBlockFeedback(NativeServerResult result)
        {
            List<SmpBlockEvent> events=smpBlockInbox.Read(result.SmpProfileResponse);
            if (events.Count > 0 || smpBlockInbox.ResetRequired) explorationSmpRequests.InvalidateReads();
            if(smpBlockInbox.ResetRequired) {
                explorationSmpChunkRefresh.Clear();
                smpBlockInbox.ResetRequired=false;
            }
            bool dirty=false;
            foreach(SmpBlockEvent e in events) {
                if(!smpBlockInbox.AcceptDelta(e)) continue;
                ExplorationSmpChunk chunk=CachedExplorationSmpChunk(SmpFloorDiv(e.X,16),SmpFloorDiv(e.Y,16),SmpFloorDiv(e.Z,16));
                if(chunk!=null && chunk.Blocks!=null) {
                    int at=(SmpPositiveMod(e.Y,16)*16+SmpPositiveMod(e.Z,16))*16+SmpPositiveMod(e.X,16);
                    if(chunk.Blocks[at]==e.Previous) { chunk.Blocks[at]=e.Block; InvalidateSmpBlockGeometry(e.X,e.Y,e.Z); dirty=true; }
                }
                if(e.Previous==e.Block || e.AgeMs>1800) continue;
                double dx=e.X+0.5-explorationSmpX,dy=e.Y+0.5-explorationSmpY,dz=e.Z+0.5-explorationSmpZ;
                if(dx*dx+dy*dy+dz*dz>24*24) continue;
                int material=e.Block==0?e.Previous:e.Block;
                smpBlockFx.Spawn(material,e.X+0.5,e.Y+(e.Block==0?0.5:1.04),e.Z+0.5,e.Block==0);
                PlaySmpMaterialSound(material,e.Block==0?"break":"place",e.X+0.5,e.Y+0.5,e.Z+0.5);
                smpConfirmedBlockEffects++;
            }
            if(dirty) UpdateExplorationSmpTarget();
        }
    }
}
