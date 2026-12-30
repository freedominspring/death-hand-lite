using System;
using System.Drawing;
using System.IO;

namespace DeadSignalNative
{
    internal sealed partial class GameForm
    {
        private double ScopeScale()
        {
            if (thirdPerson || reloadTimer>0 || meleeTimer>0 || throwTimer>0 || amuletHealTimer>0 ||
                adsAmount<=.15 || weapons==null || weaponIndex<0 || weaponIndex>=weapons.Length) return 1;
            double t=Clamp((adsAmount-.15)/.85,0,1);
            return 1+(ArmoryFrames.Magnification(weapons[weaponIndex].Id)-1)*t*t*(3-2*t);
        }

        private void DrawArmoryFlash(ShooterCanvas g,Weapon w,PointF origin,bool ads)
        {
            if(w.FlashTime<=0 || ReleaseShakeMultiplier==0)return;
            Bitmap sheet=assets["flash"]; if(sheet==null)return;
            int f=(int)Clamp((1-w.FlashTime/.09)*8,0,7);
            int cw=sheet.Width/4,ch=sheet.Height/2;
            int size=ads?58:w.IsShotgun?119:94;
            g.DrawImageAlpha(sheet,new RectangleF(origin.X-size*.5f,origin.Y-size*.5f,size,size),
                new RectangleF(f%4*cw+1,f/4*ch+1,cw-2,ch-2),ads?.38f:.95f);
        }

        private void DrawLens(ShooterCanvas g)
        {
            float cx=RenderWidth*.5f,cy=RenderHeight*.5f,r=Math.Min(cx,cy)*.83f;
            var edge=drawCache.Brush(Color.FromArgb(222,8,9,10));
            var ink=drawCache.Brush(Color.FromArgb(240,13,15,15));
            // Four banks of trapezoids leave the projected scene inside the lens untouched.
            for(int side=-1;side<=1;side+=2)for(int i=0;i<32;i++){
                double a=i*Math.PI/32,b=(i+1)*Math.PI/32;
                float x=cx+(float)Math.Cos(a)*r,xx=cx+(float)Math.Cos(b)*r;
                float y=cy+side*(float)Math.Sin(a)*r,yy=cy+side*(float)Math.Sin(b)*r;
                float end=cy+side*cy;
                g.FillPolygon(edge,new[]{new PointF(x,y),new PointF(xx,yy),new PointF(xx,end),new PointF(x,end)});
            }
            g.FillRectangle(edge,0,0,cx-r,RenderHeight);
            g.FillRectangle(edge,cx+r,0,cx-r,RenderHeight);
            for(int side=-1;side<=1;side+=2){
                float a=side>0?4:-r;
                g.FillRectangle(ink,cx+a,cy-1,r-4,2);
                g.FillRectangle(ink,cx-1,cy+a,2,r-4);
                for(int i=1;i<=4;i++){
                    float d=side*r*i/6;
                    g.FillRectangle(ink,cx+d-1,cy-5,2,10);
                    g.FillRectangle(ink,cx-5,cy+d-1,10,2);
                }
            }
            g.FillRectangle(drawCache.Brush(Color.OrangeRed),cx-1,cy-1,2,2);
        }

        private bool DrawArmoryView(ShooterCanvas g, Weapon w)
        {
            var art=ArmoryFrames.For(w.Id);
            if(art==null)return false;
            var sheet=assets[art.Key];
            if(sheet==null)throw new InvalidDataException("Missing armory art: "+art.Key);
            bool reload=reloadTimer>0 && weaponIndex==reloadWeaponIndex;
            double t=reload?Clamp(1-reloadTimer/Math.Max(.01,reloadDuration),0,1):0;
            bool ads=!reload && adsAmount>=.5 && weaponSprintPose*(1-Math.Min(1,adsAmount*1.5))<.22;
            if(ads && art.Zoom>1){ DrawLens(g); return true; }
            var optic=FindRedDotArtwork(w);
            bool dot=optic!=null;
            PointF aim=RedDotSightAimPoint(), muzzle=aim;
            int col=ads?1:ArmoryFrames.Column(t);
            Rectangle src=art.Cells[col];
            IntegratedHip illustrated=dot && col==0 ? IntegratedHip.For(w.Id) : null;
            if(illustrated!=null){ sheet=assets[IntegratedHip.Key]; src=illustrated.Cell; }
            PointF barrel=illustrated!=null ? illustrated.Muzzle : art.Muzzle;
            float width=ads?440:art.Width,height=width*src.Height/src.Width;
            if(ads){
                DrawRoundTraces(g,w,aim);
                if(dot)
                    g.DrawImage(assets[optic.AssetKey],new RectangleF(aim.X-224,aim.Y-128,448,480),optic.Cell,GraphicsUnit.Pixel);
                else
                    g.DrawImage(sheet,new RectangleF(aim.X-art.Sight.X*width,aim.Y-art.Sight.Y*height,width,height),src,GraphicsUnit.Pixel);
            } else {
                double spring=w.Recoil*w.Recoil, pull=reload?0:adsAmount;
                double gesture=Math.Sin(t*Math.PI), slide=ReloadInbetween(t);
                double roll=.035*spring+weaponSprintPose*.14-.13*gesture+slide*.003;
                double offset=width*(.50-barrel.X)+18;
                double x=RenderWidth*.5+offset*(1-pull)-gesture*55+w.KickX+slide;
                // Keep the moving hand in frame, including at peak insertion.
                double y=RenderHeight-height*.27-gesture*height*.15+slide+weaponSprintPose*70-
                    14*spring+Math.Sin(playerBob*.25)*3-pull*42;
                if(dot && pull<=0)FrameHipMount(illustrated!=null ? LensMount(illustrated) : ArmoryHipMount(art.Id,col),width,height,roll,1,ref x,ref y);
                if(illustrated!=null && pull>0) RaiseIllustratedSight(illustrated,sheet,width,height,roll,1,ref x,ref y);
                muzzle=PosePoint(x,y,(barrel.X-.5)*width,(barrel.Y-.5)*height,roll,1);
                if(!reload)DrawRoundTraces(g,w,muzzle);
                var state=g.Save();
                try{
                    g.TranslateTransform((float)x,(float)y);
                    g.RotateTransform((float)(roll*180/Math.PI));
                    var dst=new RectangleF(-width*.5f,-height*.5f,width,height);
                    g.DrawImage(sheet,dst,src,GraphicsUnit.Pixel);
                    if(col>=2){
                        Bitmap hands=assets["hands"];
                        int f=(int)Clamp((t-.11)*20,0,15),cw=hands.Width/4,ch=hands.Height/4;
                        float lift=(float)(Math.Sin((t-.11)*Math.PI/.8)*.28);
                        g.DrawImage(hands,new RectangleF(dst.X-width*.07f,dst.Y+height*(.68f-lift),width*.61f,height*.62f),
                            new Rectangle(f%4*cw+2,f/4*ch+2,cw-4,ch-4),GraphicsUnit.Pixel);
                    }
                    if(dot && illustrated==null)DrawMountedOptic(g,Rectangle.Round(dst),ArmoryHipMount(art.Id,col),1,optic);
                }finally{g.Restore(state);}
            }
            if(!reload)DrawArmoryFlash(g,w,muzzle,ads);
            DrawRedDotSight(g);
            if(reload)DrawReloadNotice(g);
            return true;
        }
    }
}
