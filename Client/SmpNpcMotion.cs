using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;

namespace DeadSignalNative
{
    // Presentation only: authoritative coordinates still drive interactions.
    internal sealed class SmpNpcMotion
    {
        private sealed class Sample
        {
            internal SmpVector From, To;
            internal double At, Duration;
        }
        private readonly Dictionary<string,Sample> samples=new Dictionary<string,Sample>();
        internal static double Now {get{return Stopwatch.GetTimestamp()/(double)Stopwatch.Frequency;}}
        internal void Receive(List<NativeSmpEntity> entities,double now)
        {
            var alive=new HashSet<string>();
            foreach(var entity in entities) {
                if(!entity.IsNpc||string.IsNullOrEmpty(entity.Id))continue;
                alive.Add(entity.Id);
                SmpVector target=new SmpVector(entity.WorldX,entity.WorldY,entity.WorldZ);Sample old;
                if(!samples.TryGetValue(entity.Id,out old)) {
                    samples[entity.Id]=new Sample{From=target,To=target,At=now,Duration=.2};continue;
                }
                if(Distance(old.To,target)<.00001)continue;
                SmpVector current=Position(entity,now);
                double gap=now-old.At;
                if(Distance(current,target)>4||gap>2)current=target;
                samples[entity.Id]=new Sample{From=current,To=target,At=now,Duration=Math.Max(.08,Math.Min(.35,gap))};
            }
            foreach(string id in new List<string>(samples.Keys))if(!alive.Contains(id))samples.Remove(id);
        }
        internal void Clear(){samples.Clear();}
        private static double Distance(SmpVector a,SmpVector b)
        {return Math.Sqrt((a.X-b.X)*(a.X-b.X)+(a.Y-b.Y)*(a.Y-b.Y)+(a.Z-b.Z)*(a.Z-b.Z));}
        internal SmpVector Position(NativeSmpEntity entity,double now)
        {
            Sample s;
            if(!entity.IsNpc||!samples.TryGetValue(entity.Id,out s))return new SmpVector(entity.WorldX,entity.WorldY,entity.WorldZ);
            double t=Math.Max(0,Math.Min(1,(now-s.At)/s.Duration));
            return new SmpVector(s.From.X+(s.To.X-s.From.X)*t,s.From.Y+(s.To.Y-s.From.Y)*t,s.From.Z+(s.To.Z-s.From.Z)*t);
        }
        internal static int Frame(NativeSmpEntity e,double time)
        {
            string role=(e.Role??"").ToLowerInvariant();
            int row=role=="guard"?1:role=="magician"?2:role=="merchant"||role=="banker"?0:3;
            return row*4+(e.AiState=="walking"?1+(int)(Math.Max(0,time)*7)%3:0);
        }
        internal static void SelfTest()
        {
            var motion=new SmpNpcMotion();var e=new NativeSmpEntity{Id="npc",Kind="npc",Role="guard",ExactX=1,ExactY=1,ExactZ=1};
            var list=new List<NativeSmpEntity>{e};motion.Receive(list,0);e.ExactX=1.2;motion.Receive(list,.2);
            if(Math.Abs(motion.Position(e,.3).X-1.1)>.00001||Math.Abs(motion.Position(e,1).X-1.2)>.00001||e.WorldX!=1.2)
                throw new Exception("NPC interpolation changed authority or overshot.");
            motion.Receive(list,.3);if(Math.Abs(motion.Position(e,.3).X-1.1)>.00001)throw new Exception("Unchanged NPC response restarted interpolation.");
            e.ExactX=20;motion.Receive(list,.4);if(motion.Position(e,.4).X!=20)throw new Exception("NPC teleport interpolated across the world.");
            motion.Receive(new List<NativeSmpEntity>(),.5);if(motion.samples.Count!=0)throw new Exception("Stale NPC retained.");
            foreach(string role in new[]{"merchant","guard","magician","doctor"}) {
                e.Role=role;e.AiState="idle";int idle=Frame(e,0);e.AiState="walking";
                for(int n=0;n<30;n++)if(Frame(e,n*.05)<=idle||Frame(e,n*.05)>idle+3)throw new Exception("NPC animation crossed atlas row.");
            }
            Console.WriteLine("SMP NPC presentation: interpolation, no authority mutation, duplicates, teleport/reset and role frames PASS");
        }
        internal static void ArtSelfTest(NativeAssets assets,string output,string edition)
        {
            Bitmap sheet=assets["smpNpcWalkSheet"];
            if(sheet==null||sheet.Width<512||sheet.Height<512)throw new Exception("NPC walking atlas missing/invalid grid.");
            using(Bitmap preview=new Bitmap(800,800)) {
                using(Graphics g=Graphics.FromImage(preview)) {
                    g.Clear(Color.FromArgb(29,36,39));
                    for(int f=0;f<16;f++) {
                        Rectangle src=assets.SmpNpcSource(f);
                        Rectangle cell=Rectangle.FromLTRB(f%4*sheet.Width/4,f/4*sheet.Height/4,(f%4+1)*sheet.Width/4,(f/4+1)*sheet.Height/4);
                        if(!cell.Contains(src)||src.Height<cell.Height/2)throw new Exception("NPC source crosses an adjacent frame.");
                        int opaque=0,clear=0;
                        for(int y=cell.Top;y<cell.Bottom;y+=3)for(int x=cell.Left;x<cell.Right;x+=3)
                            if(sheet.GetPixel(x,y).A>64)opaque++;else clear++;
                        if(opaque<100||clear<opaque)throw new Exception("NPC atlas has blank/opaque background frames.");
                        assets.DrawSmpNpc(g,f,100+(f%4)*200,190+(f/4)*200,172);
                    }
                }
                preview.Save(Path.Combine(output,"smp_npc_walk_"+edition+".png"));
            }
            Console.WriteLine("SMP AI NPC art: all 16 frames, alpha backgrounds, row isolation, grounded render and preview PASS");
        }
    }
    internal sealed partial class GameForm
    {
        private readonly SmpNpcMotion smpNpcMotion=new SmpNpcMotion();
        private SmpVector SmpNpcRenderPosition(NativeSmpEntity entity,double now)
        {
            SmpVector p=smpNpcMotion.Position(entity,now);
            if(entity.IsNpc&&(SmpCollisionBlock((int)Math.Floor(p.X),(int)Math.Floor(p.Y+.05),(int)Math.Floor(p.Z))!=0||
                SmpCollisionBlock((int)Math.Floor(p.X),(int)Math.Floor(p.Y+1.6),(int)Math.Floor(p.Z))!=0))
                return new SmpVector(entity.WorldX,entity.WorldY,entity.WorldZ);
            return p;
        }
    }
}
