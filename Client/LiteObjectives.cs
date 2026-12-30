using System;
using System.Drawing;

namespace DeadSignalNative
{
    internal sealed partial class GameForm
    {
        private static readonly Color SiteGold=Color.FromArgb(255,198,55), SiteMint=Color.FromArgb(72,246,201);
        private void DrawObjectiveWorld(ShooterCanvas g)
        {
            if(!TeamsInPlay) return;
            if(liteHardpoint!=null) DrawObjectiveFloor(g,liteHardpoint.Point,LiteHardpoint.Radius,HillColor());
            if(!SearchInPlay || liteSearch.Break>0) return;
            for(int n=0;n<2;n++)
            {
                PointF site=liteSearch.Sites[n];
                Color tint=liteSearch.ArmedSite==n?HtmlDanger():n==0?SiteGold:SiteMint;
                DrawObjectiveFloor(g,site,LiteSearchRound.Reach,tint);
                DrawObjectiveBeacon(g,site,n,tint);
            }
            if(liteSearch.Carrier<0) DrawObjectiveBeacon(g,liteSearch.Bomb,-1,liteSearch.ArmedSite>=0?HtmlDanger():SiteGold);
        }

        // Intersect each wall ray with the disk. Clip BEFORE projection, including
        // the near intersection behind the camera when standing inside the hill.
        private void DrawObjectiveFloor(ShooterCanvas g,PointF at,double radius,Color color)
        {
            double dx=at.X-renderCameraX,dy=at.Y-renderCameraY;
            double along=dx*Math.Cos(playerAngle)+dy*Math.Sin(playerAngle);
            if(along+radius<=.1)return;
            int count=ActiveDepthRayCount(), horizon=ViewCenterY();
            var corrections=UseSplitWallRayOffsetCache(count)?splitWallRayCorrectionCache:wallRayCorrectionCache;
            double eye=RenderHeight*.516, edge=radius*.91, rr=radius*radius;
            var fill=drawCache.Brush(Color.FromArgb(103,color));
            var rim=drawCache.Brush(Color.FromArgb(239,color));
            var glint=drawCache.Brush(Color.FromArgb(200,255,255,240));
            for(int i=0;i<count;i++)
            {
                double c=wallRayDirXCache[i],s=wallRayDirYCache[i],corr=corrections[i];
                double axis=dx*c+dy*s,cross=dx*s-dy*c,off=cross*cross;
                if(off>=rr || axis<=-radius || corr<=0) continue;
                double half=Math.Sqrt(rr-off), far=Math.Min(depthBuffer[i]-.008,(axis+half)*corr);
                double near=Math.Max(.09,(axis-half)*corr);
                if(far<=near) continue;
                int x=i*RenderWidth/count,w=(i+1)*RenderWidth/count-x;
                int top=horizon+(int)(eye/far),bottom=Math.Min(RenderHeight,horizon+(int)(eye/near));
                if(w<=0 || top>=bottom)continue;
                double inset=Math.Sqrt(Math.Max(0,edge*edge-off));
                int hi=Math.Min(bottom,horizon+(int)(eye/Math.Max(.09,(axis+inset)*corr)));
                int lo=Math.Max(top,horizon+(int)(eye/Math.Max(.09,(axis-inset)*corr)));
                if(hi>top) g.FillRectangle(rim,x,top,w,hi-top);
                if(bottom>lo)g.FillRectangle(rim,x,lo,w,bottom-lo);
                int a=Math.Max(top,hi),b=Math.Min(bottom,lo);
                if(b>a)g.FillRectangle(fill,x,a,w,b-a);
                if(hi>top && hi<bottom) g.FillRectangle(glint,x,hi-1,w,1);
                if(lo>top && lo<bottom) g.FillRectangle(glint,x,lo,w,1);
            }
        }

        private void DrawObjectiveBeacon(ShooterCanvas g, PointF at,int site, Color tint)
        {
            ProjectedPoint foot;
            if(!ProjectWorldPoint(at.X,at.Y,0,out foot) || foot.Depth<.42 ||
                !HasShotLineOfSight(renderCameraX,renderCameraY,at.X,at.Y,.01))return;
            float unit=(float)(RenderHeight/foot.Depth);
            float x=foot.X,y=foot.Y;
            var ink=drawCache.Brush(Color.FromArgb(20,24,29));
            var light=drawCache.Brush(tint);
            if(site<0)
            {
                g.FillRectangle(ink,x-.12f*unit,y-.37f*unit,.24f*unit,.12f*unit);
                g.FillRectangle(light,x-.08f*unit,y-.34f*unit,.16f*unit,.06f*unit);
                g.FillRectangle(ink,x-.32f*unit,y-.29f*unit,.64f*unit,.29f*unit);
                g.FillRectangle(light,x-.30f*unit,y-.27f*unit,.60f*unit,.04f*unit);
                g.FillRectangle(light,x-.30f*unit,y-.06f*unit,.60f*unit,.04f*unit);
                for(int i=-1;i<=1;i+=2)g.FillRectangle(light,x+(i*.20f-.03f)*unit,y-.26f*unit,.06f*unit,.21f*unit);
                g.FillRectangle(drawCache.Brush(Color.White),x-.055f*unit,y-.18f*unit,.11f*unit,.055f*unit);
                return;
            }
            // Raised terminal with a recessed readout. Keep the planted case clear of the badge.
            var steel=drawCache.Brush(Color.FromArgb(75,88,94));
            var rim=drawCache.Brush(Color.FromArgb(134,147,145));
            var live=liteSearch!=null && liteSearch.ArmedSite==site;
            var lamp=live && combatTime%.7<.35 ? drawCache.Brush(Color.White) : light;
            g.FillRectangle(ink,x-.35f*unit,y-.14f*unit,.70f*unit,.14f*unit);
            g.FillRectangle(steel,x-.31f*unit,y-.18f*unit,.62f*unit,.05f*unit);
            for(int i=0;i<9;i++)
                for(int j=0;j<3;j++)
                    g.FillRectangle(light,x+(-.335f+i*.074f+j*.011f)*unit,y-(.056f+j*.026f)*unit,.039f*unit,.027f*unit);
            g.FillRectangle(steel,x-.225f*unit,y-.51f*unit,.45f*unit,.34f*unit);
            g.FillRectangle(ink,x-.184f*unit,y-.48f*unit,.368f*unit,.29f*unit);
            for(int i=0;i<4;i++)
                g.FillRectangle(rim,x-.148f*unit,y-(.228f+i*.039f)*unit,.296f*unit,.012f*unit);
            for(int i=0;i<5;i++)
                g.FillRectangle(i<3?lamp:steel,x+(-.147f+i*.061f)*unit,y-.45f*unit,.048f*unit,.047f*unit);
            float size=Math.Max(13,unit*.49f);
            float center=y-unit*.73f;
            g.FillRectangle(light,x-size*.5f,center-size*.5f,size,size);
            g.FillRectangle(ink,x-size*.44f,center-size*.44f,size*.88f,size*.88f);
            for(int a=-1;a<=1;a+=2)
                for(int b=-1;b<=1;b+=2)
                    g.FillRectangle(rim,x+(a*.381f-.027f)*size,center+(b*.381f-.027f)*size,.054f*size,.054f*size);
            g.FillRectangle(ink,x-.108f*unit,center-size*.5f-.04f*unit,.216f*unit,.04f*unit);
            g.FillRectangle(lamp,x-.077f*unit,center-size*.5f-.081f*unit,.154f*unit,.047f*unit);
            g.DrawString(site==0?"A":"B",drawCache.Font(Math.Min(60,Math.Max(8,(int)(size*.46f))),FontStyle.Bold),
                light,new PointF(x,center),drawCache.Format(StringAlignment.Center,StringAlignment.Center,StringTrimming.None,0));
        }
    }
}
