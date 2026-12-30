using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;

namespace DeadSignalNative {
    internal sealed partial class GameForm {
        private struct AirPart {internal double X,Y,Z,A,B,C,FrontB,FrontC,Rise,Crown,Sweep;internal int Material;internal bool Rotor,Fan;}
        private static readonly Color[] AirPaint={Color.FromArgb(78,95,83),Color.FromArgb(69,132,157),Color.FromArgb(139,151,132),Color.FromArgb(93,111,88),Color.FromArgb(255,186,64),Color.FromArgb(44,51,55),Color.FromArgb(142,151,146),Color.FromArgb(255,240,197),Color.FromArgb(255,58,41)};
        private static readonly int[,] AirFaces={{0,1,3,2},{4,6,7,5},{0,4,5,1},{2,3,7,6},{0,2,6,4},{1,5,7,3}};
        private static AirPart[] aircraftParts;
        private static AirPart[] AircraftMesh(){
            if(aircraftParts!=null)return aircraftParts;
            var parts=new List<AirPart>();var names=new[]{"hull","glass","nose","tail","fin","skid","blade","lamp","beacon"};
            foreach(var line in File.ReadAllLines(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"content","lite_rotor.mesh"))){
                if(line.Length==0||line[0]=='#')continue;var f=line.Split(' ');Func<int,double> n=i=>double.Parse(f[i],CultureInfo.InvariantCulture);
                parts.Add(new AirPart{Material=Array.IndexOf(names,f[1]=="lamp" || f[1]=="beacon" ? f[1] : f[0]),Rotor=f[1]=="rotor",Fan=f[1]=="fan",X=n(2),Y=n(3),Z=n(4),A=n(5),B=n(6),C=n(7),
                    FrontB=f.Length==13?n(8):n(6),FrontC=f.Length==13?n(9):n(7),Rise=f.Length==13?n(10):0,
                    Crown=f.Length==13?n(11):1,Sweep=f.Length==13?n(12):0});
            }
            return aircraftParts=parts.ToArray();
        }
        private struct AirFace {internal double Depth;internal Color Paint;internal PointF A,B,C,D;}
        private readonly List<AirFace> airFaces=new List<AirFace>(288);
        private readonly ProjectedPoint[] airVertices=new ProjectedPoint[8];
        private readonly PointF[] airQuad=new PointF[4];
        private static int FarAirFace(AirFace a,AirFace b){return b.Depth.CompareTo(a.Depth);}
        private static readonly Comparison<AirFace> AirSort=FarAirFace;
        private void DrawLiteAircraft(ShooterCanvas g){
            if(!LiteStreaksEnabled||liteSupport.Count==0)return;
            foreach(var e in liteSupport){
                if(e.Kind!=2||!HasShotLineOfSight(renderCameraX,renderCameraY,e.X,e.Y,.05))continue;
                ProjectedPoint center;if(!ProjectWorldPoint(e.X,e.Y,e.Z,out center)||center.Depth<.45||center.X< -RenderWidth*.5||center.X>RenderWidth*1.5)continue;
                airFaces.Clear();
                double fs=Math.Sin(combatTime*24),fc=Math.Cos(combatTime*24);
                foreach(var part in AircraftMesh()){
                    double angle=e.Heading+(part.Rotor?combatTime*18:0),c=Math.Cos(angle),s=Math.Sin(angle);
                    var pts=airVertices;bool valid=true;
                    for(int i=0;i<8;i++){
                        bool front=(i&1)!=0,top=(i&4)!=0;
                        double x=part.X+(front?part.A:-part.A)+(top?part.Sweep:0);
                        double y=part.Y+((i&2)==0?-1:1)*(front?part.FrontB:part.B)*(top?part.Crown:1);
                        double h=(top?1:-1)*(front?part.FrontC:part.C)+(front?part.Rise:0);
                        if(part.Fan){double u=x-part.X;x=part.X+fc*u-fs*h;h=fs*u+fc*h;}
                        valid &= ProjectWorldPoint(e.X+c*x-s*y,e.Y+s*x+c*y,e.Z+part.Z+h,out pts[i]);}
                    if(!valid)continue;
                    for(int f=0;f<6;f++){var corners=airQuad;double depth=0;
                        for(int j=0;j<4;j++){var p=pts[AirFaces[f,j]];corners[j]=new PointF(p.X,p.Y);depth+=p.Depth;}
                        var color=AirPaint[part.Material];double v=f==1?1:f==0?.64:.71+.045*f;
                        if(part.Material==8)v=combatTime%1<.2?1:.32;
                        if(part.Material==7)v=e.Lock>=0?1:.36;
                        airFaces.Add(new AirFace{Depth=depth,Paint=Color.FromArgb((int)(color.R*v),(int)(color.G*v),(int)(color.B*v)),A=corners[0],B=corners[1],C=corners[2],D=corners[3]});
                    }
                }
                airFaces.Sort(AirSort);foreach(var face in airFaces){airQuad[0]=face.A;airQuad[1]=face.B;airQuad[2]=face.C;airQuad[3]=face.D;g.FillPolygon(drawCache.Brush(face.Paint),airQuad);}
                if(!AlliedAircraft(splitScreenRenderPlayerIndex==2?1:0,e) && center.Y>0 && center.Y<RenderHeight)
                    DrawEnemyVitals(g,new SpriteProjection{ScreenX=center.X},
                        (int)(center.Y-(.42+Math.Max(0,(ViewCenterY()-center.Y)/(double)RenderHeight))*RenderHeight/center.Depth)-9,124,e.Hp,AircraftHealth);
            }
        }
        private bool HitAircraft(int seat,double yaw,double shotY,double nearest,Weapon gun,out double damage,ThirdPersonPellet ray){
            damage=0;if(!LiteStreaksEnabled)return false;
            int index=-1;double ox=ray.Enabled?ray.OriginX:playerX,oy=ray.Enabled?ray.OriginY:playerY;
            double c=Math.Cos(yaw),s=Math.Sin(yaw),slope=(ViewCenterY()-shotY)/RenderHeight;
            for(int i=0;i<liteSupport.Count;i++){var e=liteSupport[i];if(e.Kind!=2||AlliedAircraft(seat,e))continue;
                double x=e.X-ox,y=e.Y-oy,d=x*c+y*s;
                if(d<=0||d>=nearest||Math.Abs(y*c-x*s)>.52||Math.Abs(.52+d*slope-e.Z)>.205||
                    (e.Z>1 && (!SkyLane(ox,oy,e.X,e.Y)||!SkyLane(playerX,playerY,e.X,e.Y)))||
                    !HasShotLineOfSight(ox,oy,e.X,e.Y,.05)||!HasShotLineOfSight(playerX,playerY,e.X,e.Y,.05)||(ray.Enabled&&d>ray.ClearDistance))continue;
                index=i;nearest=d;
            }
            if(index<0)return false;var hit=liteSupport[index];damage=Math.Min(hit.Hp,WeaponEffectiveDamage(gun));hit.Hp-=damage;hitMarkerTimer=.18;
            if(hit.Hp<=0){liteSupport.RemoveAt(index);SpawnFieryExplosion(hit.X,hit.Y,.85,0);audio.Play("explosion");RecordLiteAction(seat+1,"support_destroyed","Helicopter");}
            return true;
        }
    }
}
