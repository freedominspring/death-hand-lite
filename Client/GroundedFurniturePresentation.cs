using System;
using System.Collections.Generic;
using System.Drawing;
using Graphics = DeadSignalNative.ShooterCanvas;

namespace DeadSignalNative
{
    internal sealed partial class GameForm
    {
        private struct FurnitureFace
        {
            internal PointF[] Points;
            internal double Depth;
            internal double Shade;
        }
        private readonly List<FurnitureFace> furnitureFaces = new List<FurnitureFace>(32);

        private bool DrawGroundedFurniture(Graphics g, SpriteProjection p, WorldProp prop, PropVisualDef visual)
        {
            string key = (visual.Key ?? "").ToLowerInvariant();
            bool chair = key.Contains("chair") || key.Contains("stool");
            bool table = key.Contains("table") || key.Contains("desk") || key.Contains("bench");
            bool box = key.Contains("crate") || key.Contains("chest") || key.Contains("trunk") || key.Contains("pallet");
            if (visual.Flat || !(chair || table || box)) return false;
            double w = (visual.FootprintW > .01 ? visual.FootprintW : Math.Max(.42, visual.Height * Math.Max(.8, visual.Aspect))) * prop.Scale;
            double l = (visual.FootprintL > .01 ? visual.FootprintL : Math.Max(.32, visual.Height * .82)) * prop.Scale;
            double h = Math.Max(.12, visual.Height * prop.Scale);
            furnitureFaces.Clear();
            if (box) AddFurnitureBox(prop, -w*.5, -l*.5, 0, w, l, h);
            else
            {
                double top = chair ? h * .49 : h * .82;
                AddFurnitureBox(prop, -w*.5, -l*.5, top, w, l, h*.12);
                double leg = Math.Min(w,l) * .13;
                for (int x=0;x<2;x++) for(int y=0;y<2;y++)
                    AddFurnitureBox(prop, x==0 ? -w*.46 : w*.46-leg, y==0 ? -l*.46 : l*.46-leg, 0, leg, leg, top);
                if (chair && !key.Contains("stool"))
                    AddFurnitureBox(prop, -w*.5, l*.35, top, w, l*.15, h-top);
            }
            PointF[] footprint; double floorDepth;
            if (BuildFloorQuad(prop.X,prop.Y,w*1.06,l*1.06,prop.Angle,out footprint,out floorDepth))
                DrawFloorShadow(g,footprint,.42f);
            int textureIndex;
            if (!content.Tex.TryGetValue(content.MapId == "colditz" ? "atticFloor" : "door",out textureIndex)) textureIndex=3;
            Bitmap texture=assets["textureAtlas"];
            Rectangle source=Rectangle.Round(assets.TextureAtlasRect(textureIndex));
            PropVisualDef crateMaterial;
            if(content.MapId!="colditz" && content.PropVisuals.TryGetValue("crate",out crateMaterial) && assets.Has("environmentSheet")) {
                // Reuse the existing crate's wood, not the bunker door's hazard stripes.
                Bitmap wood=assets["environmentSheet"];
                Rectangle bounds=assets.WorldFrameBounds(wood,assets.FrameSource("environmentSheet",crateMaterial.Frame,48,1));
                if(bounds.Width>=6 && bounds.Height>=6) {
                    source=new Rectangle(bounds.X+bounds.Width/3,bounds.Y+bounds.Height/3,bounds.Width/3,bounds.Height/3);
                    texture=wood;
                }
            }
            furnitureFaces.Sort((a,b)=>b.Depth.CompareTo(a.Depth));
            float alpha=(float)Clamp(1.14-p.Depth/30,.42,1);
            foreach(FurnitureFace face in furnitureFaces) {
                if (face.Points.Length == 4 && texture!=null && source.Width>0 && source.Height>0)
                    DrawTexturedQuad(g,texture,source,face.Points,alpha,face.Shade,false,Color.Empty);
                else {
                    // Keep clipped near-plane faces solid rather than dropping them.
                    Color material=texture==null || source.Width<=0 || source.Height<=0 ? visual.Color : ReferenceEquals(texture,assets["textureAtlas"])
                        ? assets.SampleAtlasColor(textureIndex,source.Width*.5,source.Height*.5)
                        : texture.GetPixel(source.X+source.Width/2,source.Y+source.Height/2);
                    if(material.IsEmpty) material=visual.Color;
                    g.FillPolygon(drawCache.Brush(Color.FromArgb((int)(alpha*255),
                        (int)(material.R*face.Shade),(int)(material.G*face.Shade),(int)(material.B*face.Shade))),face.Points);
                }
            }
            if(prop.Hurt>0)
                DrawObjectHealthBar(g,prop.Hp,Math.Max(1,prop.MaxHp),(int)p.ScreenX,
                    (int)(WorldSpriteFeet(p)-WorldSpriteSize(p,h))-8,Math.Max(24,WorldSpriteSize(p,w)),visual.Color);
            if(propDebugOverlay && footprint!=null) DrawPropPlacementDebug(g,prop,visual,footprint);
            return true;
        }

        private void AddFurnitureBox(WorldProp prop,double x,double y,double z,double w,double l,double h)
        {
            double c=Math.Cos(prop.Angle),s=Math.Sin(prop.Angle);
            double[] xs={x,x+w,x+w,x};
            double[] ys={y,y,y+l,y+l};
            for(int i=0;i<4;i++) {
                double px=xs[i],py=ys[i];
                xs[i]=prop.X+px*c-py*s; ys[i]=prop.Y+px*s+py*c;
            }
            // Back-face culling bounds each box to at most three textured faces.
            for(int i=0;i<4;i++) {
                int j=(i+1)%4;
                double nx=ys[j]-ys[i],ny=xs[i]-xs[j];
                if((renderCameraX-xs[i])*nx+(renderCameraY-ys[i])*ny<=0)continue;
                AddFurnitureFace(xs[i],ys[i],z+h,xs[j],ys[j],z+h,xs[j],ys[j],z,xs[i],ys[i],z,.72+i*.04);
            }
            if(.52>z+h)
                AddFurnitureFace(xs[0],ys[0],z+h,xs[1],ys[1],z+h,xs[2],ys[2],z+h,xs[3],ys[3],z+h,.98);
        }

        private void AddFurnitureFace(double x0,double y0,double z0,double x1,double y1,double z1,
            double x2,double y2,double z2,double x3,double y3,double z3,double shade)
        {
            PointF[] points; double depth; bool clipped;
            if(TryProjectCastleFace(x0,y0,z0,x1,y1,z1,x2,y2,z2,x3,y3,z3,out points,out depth,out clipped,.06) &&
                points.Length>=3 && QuadOnScreen(points,0))
                furnitureFaces.Add(new FurnitureFace{Points=points,Depth=depth,Shade=shade});
        }
    }
}

