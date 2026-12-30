using System;
using System.Collections.Generic;
using System.Drawing;
using Graphics = DeadSignalNative.ShooterCanvas;

namespace DeadSignalNative
{
    internal sealed partial class GameForm
    {
        // Authored secondary motion between the existing hand poses. No extra textures or ammo commits.
        private static readonly double[] ReloadKeys={0,-2,-6,-10,-5,3,8,11,7,1,-6,-9,3,5,2,0};
        private static double ReloadInbetween(double t){
            double u=Math.Max(0,Math.Min(1,t))*15;int i=Math.Min(14,(int)u);double f=u-i;f=f*f*(3-2*f);
            return ReloadKeys[i]+(ReloadKeys[i+1]-ReloadKeys[i])*f;
        }
        // Positions in the uncropped hip/firing artwork, not viewport coordinates.
        private static PointF HipBarrel(string id,bool firing){
            switch(MultiplayerArmory.PoseId(id)){
                case "bunker_pistol":return firing?new PointF(.405f,.371f):new PointF(.399f,.40f);
                case "bunker_shotgun":return firing?new PointF(.30f,.296f):new PointF(.327f,.283f);
                case "bunker_smg":return firing?new PointF(.329f,.423f):new PointF(.267f,.442f);
                case "bunker_rifle":return firing?new PointF(.25f,.39f):new PointF(.17f,.294f);
                case "bunker_ak47":return firing?new PointF(.031f,.16f):new PointF(.048f,.162f);
                case "ww2_webley_mk_vi":return firing?new PointF(.131f,.467f):new PointF(.047f,.453f);
                case "ww2_sten_mk_ii":return firing?new PointF(.451f,.421f):new PointF(.427f,.426f);
                case "ww2_captured_mp40":return firing?new PointF(.37f,.427f):new PointF(.339f,.434f);
                case "ww2_lee_enfield_no4":return firing?new PointF(.154f,.435f):new PointF(.123f,.434f);
                case "ww2_captured_kar98k":return firing?new PointF(.35f,.463f):new PointF(.324f,.466f);
                case "ww2_thompson_m1a1":return firing?new PointF(.399f,.285f):new PointF(.296f,.157f);
                case Beacon70.Id:return firing?new PointF(.265f,.42f):new PointF(.30f,.47f);
                default:return new PointF(.35f,.4f);
            }
        }
        private static PointF IronSight(string id,Bitmap image,Rectangle src,Dictionary<string,PointF> cache){
            switch(MultiplayerArmory.PoseId(id)){
                case "bunker_smg":return new PointF(src.Width*145.5f/297,src.Height*65.5f/677);
                case "ww2_sten_mk_ii":return new PointF(src.Width*143.5f/297,src.Height*47f/704);
                case "ww2_captured_mp40":return new PointF(src.Width*147.5f/297,src.Height*38.5f/704);
                case "ww2_thompson_m1a1":return new PointF(image.Width*475.5f/940-src.X,image.Height*603f/1672-src.Y);
                default:return AdsSightAnchor(image,src,cache);
            }
        }
        private static PointF PosePoint(double cx,double cy,double dx,double dy,double angle,double scale){
            double c=Math.Cos(angle)*scale,s=Math.Sin(angle)*scale;
            return new PointF((float)(cx+dx*c-dy*s),(float)(cy+dx*s+dy*c));
        }
        private struct RoundTrace {internal double EndX,EndY,EndZ,Until;internal int Seat,Level;internal string Gun;}
        private readonly List<RoundTrace> roundTraces=new List<RoundTrace>(48);
        private void AddRoundTrace(Weapon weapon,double yaw,double screenY,double depth,WorldProp prop,WallWindowState window){
            if(prop!=null)depth=Math.Min(depth,Distance(playerX,playerY,prop.X,prop.Y));
            if(window!=null)depth=Math.Min(depth,Distance(playerX,playerY,window.Def.X,window.Def.Y));
            if(depth<.35)return;
            double c=Math.Cos(yaw),s=Math.Sin(yaw),eye=.52+playerZ;
            if(roundTraces.Count==48)roundTraces.RemoveAt(0);
            roundTraces.Add(new RoundTrace{Gun=weapon.Id,
                EndX=playerX+c*depth,EndY=playerY+s*depth,EndZ=Math.Max(.02,eye+(ViewCenterY()-screenY)*depth/RenderHeight),
                Until=combatTime+.09,Seat=ActiveSplitPlayerIndex(),Level=weapon.DamageUpgradeLevel});
        }
        private void DrawRoundTraces(Graphics g,Weapon weapon,PointF muzzle){
            if(deathmatchActive||thirdPerson||reloadTimer>0||playerHp<=0)return;
            for(int i=roundTraces.Count-1;i>=0;i--){var t=roundTraces[i];
                if(t.Until<=combatTime){roundTraces.RemoveAt(i);continue;}
                if(t.Seat!=Math.Max(1,splitScreenRenderPlayerIndex)||t.Gun!=weapon.Id)continue;
                ProjectedPoint b;if(!ProjectWorldPoint(t.EndX,t.EndY,t.EndZ,out b))continue;
                double v=Clamp(t.Level*.1,0,1);
                g.DrawLine(drawCache.Pen(Color.FromArgb(190,(int)(255-112*v),(int)(227-211*v),(int)(165-140*v)),1.5f),muzzle.X,muzzle.Y,b.X,b.Y);
            }
        }
        private void DrawCombatReticle(Graphics g,int x,int y,int w,int h,Weapon gun,Stance pose,double vx,double vy,double z,double kick,double bloom,double alpha){
            if(gun==null)return;
            float scale=(float)Clamp(Math.Min(w,h)/540.0,.65,1.6);
            float gap=scale*(float)Clamp(4+(gun.IsShotgun?4:0)+Math.Sqrt(vx*vx+vy*vy)*.8+Math.Abs(z)*6+kick*3+bloom*5-(int)pose,2,24);
            int a=(int)Clamp(alpha*240,0,255);bool ring=gun.Id==Beacon70.Id;
            for(int layer=0;layer<2;layer++){
                var pen=drawCache.Pen(layer==0?Color.FromArgb(a,20,23,24):Color.FromArgb(a,ring?Color.PaleTurquoise:Color.WhiteSmoke),layer==0?3:1);
                if(ring){float r=gap+6*scale;g.DrawEllipse(pen,x-r,y-r,2*r,2*r);}
                float inner=ring?gap+7*scale:gap,outer=inner+(ring?3:6)*scale;
                g.DrawLine(pen,x-inner,y,x-outer,y);g.DrawLine(pen,x+inner,y,x+outer,y);
                if(ring||gun.IsAutomatic||gun.IsRifle||gun.IsShotgun)g.DrawLine(pen,x,y-inner,x,y-outer);
                g.DrawLine(pen,x,y+inner,x,y+outer);
            }
        }
        private void DrawEnemyVitals(Graphics g,SpriteProjection p,int y,int height,double hp,double max){
            if(hp<=0 || max<=0 || deathmatchKillCamRendering)return;
            int center=(int)p.ScreenX;
            if(center<0 || center>=RenderWidth || y>=RenderHeight || y+height+8<=0)return;
            bool focus=Math.Abs(center-RenderWidth/2)<=Math.Max(6,height*.21);
            int w=(int)Clamp(height*.43,focus?36:23,66),thick=focus?4:3;
            int x=Math.Max(2,Math.Min(RenderWidth-w-2,center-w/2));
            y=Math.Max(Math.Min(26,RenderHeight/12),Math.Min(RenderHeight-thick-2,y));
            if(focus)g.FillRectangle(drawCache.Brush(HtmlGold()),x-2,y-2,w+4,thick+4);
            g.FillRectangle(drawCache.Brush(Color.FromArgb(246,24,17,17)),x-1,y-1,w+2,thick+2);
            g.FillRectangle(drawCache.Brush(HtmlDanger()),x,y,Math.Max(1,(int)Math.Round(w*Clamp(hp/max,0,1))),thick);
        }
        private void DrawCombatXp(Graphics g,int cx,int cy,int width,double timer,int gain){
            if(timer<=0||gain<=0)return;
            double t=Clamp(timer/.85,0,1);int nx=cx+Math.Max(18,width/32),ny=cy-12-(int)((1-t)*15);
            DrawClippedText(g,"+"+gain+" XP",drawCache.Font(11,FontStyle.Bold),drawCache.Brush(Color.FromArgb((int)(255*Math.Min(1,t*3)),HtmlGold())),new RectangleF(nx,ny,96,23),StringAlignment.Near);
        }
        private void TestImpactAndVitals(DeathmatchBot enemy,DeathmatchBot ally){
            // Drive the real throw/update path into a wall, then advance past the burst.
            enemy.Hp=100;enemy.X=1.5;enemy.Y=5.5;ally.X=1.5;ally.Y=5.7;
            playerX=1.5;playerY=5.5;playerAngle=Math.PI;throwableIndex=1;molotovs=1;
            int fires=areaEffects.Count,fx=impactEffects.Count;ThrowActiveItem();
            for(int i=0;i<8;i++)UpdateThrownItems(.025);
            AuthorityCheck(molotovs==0&&thrownItems.Count==0&&areaEffects.Count==fires+1&&impactEffects.Count>fx,"bottle did not shatter once at wall");
            var fire=areaEffects[fires];AuthorityCheck(fire.X>=1&&enemy.Hp<100&&ally.Hp==100,"bottle burst location, team or damage");
            UpdateThrownItems(.05);AuthorityCheck(areaEffects.Count==fires+1,"bottle ignited twice");
            double[] health={100,50,0};int previous=1000;
            foreach(double hp in health) using(var b=new Bitmap(100,40))using(var graphics=System.Drawing.Graphics.FromImage(b)){
                DrawEnemyVitals(graphics,new SpriteProjection{ScreenX=50},28,90,hp,100);
                int pixels=0;for(int x=0;x<100;x++)if(b.GetPixel(x,29).R==HtmlDanger().R)pixels++;
                AuthorityCheck(pixels<previous&&(hp<=0?pixels==0:pixels>0),"enemy health fill did not track actual HP");previous=pixels;
            }
        }
    }
}
