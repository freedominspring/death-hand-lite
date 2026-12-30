using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Runtime.CompilerServices;

namespace DeadSignalNative
{
    // The live shooter records the same ordered drawing calls; ordinary bitmap/cache work stays GDI.
    internal sealed class ShooterCanvas : IDisposable
    {
        internal sealed class Capture : IDisposable
        {
            internal readonly Dictionary<Image, ShooterGpuFrame> Frames = new Dictionary<Image, ShooterGpuFrame>();
            internal readonly List<Bitmap> Owned = new List<Bitmap>();
            internal readonly HashSet<Image> Mutable = new HashSet<Image>();
            internal int Serial;
            internal void Register(Bitmap image)
            {
                if (image != null && !Frames.ContainsKey(image)) Frames.Add(image, new ShooterGpuFrame(image.Width, image.Height));
            }
            public void Dispose()
            {
                Reset();
                Frames.Clear();
            }
            // Commands are borrowed only until presentation completes. Retained viewport owners
            // reset between frames while keeping their surface and command-list capacity.
            internal void Reset()
            {
                foreach (ShooterGpuFrame frame in Frames.Values) frame.Clear();
                foreach (Bitmap image in Owned) image.Dispose();
                Owned.Clear(); Mutable.Clear();
            }
        }

        [ThreadStatic] internal static Capture Active;
        private sealed class ImageStamp { internal int Revision; }
        private static readonly ConditionalWeakTable<Image,ImageStamp> imageStamps=new ConditionalWeakTable<Image,ImageStamp>();
        private static int nextImageRevision;
        internal static void NoteChanged(Image image)
        {
            if(image==null)return;
            if(Active!=null && !Active.Frames.ContainsKey(image)){
                Bitmap snapshot=null;
                foreach(var list in Active.Frames.Values)foreach(var command in list.Commands){
                    if(!ReferenceEquals(command.Image,image))continue;
                    if(snapshot==null){snapshot=((Bitmap)image).Clone(new Rectangle(0,0,image.Width,image.Height),PixelFormat.Format32bppPArgb);Active.Owned.Add(snapshot);}
                    command.Image=snapshot;
                }
            }
            imageStamps.GetOrCreateValue(image).Revision=System.Threading.Interlocked.Increment(ref nextImageRevision);
        }
        private static int ImageRevision(Image image)
        {ImageStamp stamp;return image!=null && imageStamps.TryGetValue(image,out stamp)?stamp.Revision:0;}
        private readonly System.Drawing.Graphics g;
        private readonly bool owns;
        private readonly Bitmap target;
        private readonly Capture capture;
        private readonly ShooterGpuFrame commands;
        private bool dirty;
        private Rectangle dirtyBounds;
        private float[] transformElements;
        private List<PointF[]> clips = new List<PointF[]>();
        private Vertex[] clipInput, clipOutput;
        private int clipCount;
        private readonly Dictionary<GraphicsState,List<PointF[]>> saved = new Dictionary<GraphicsState,List<PointF[]>>();
        internal bool Recording { get { return commands != null; } }
        internal ShooterGpuFrame Commands { get { Flush(); return commands; } }

        private ShooterCanvas(System.Drawing.Graphics graphics, bool owned, Bitmap bitmap)
        {
            g = graphics; owns = owned; target = bitmap;
            capture = Active;
            if (capture != null && bitmap != null) capture.Frames.TryGetValue(bitmap, out commands);
        }
        public static ShooterCanvas FromImage(Image image)
        {
            NoteChanged(image);
            if (Active != null) Active.Mutable.Add(image);
            return new ShooterCanvas(System.Drawing.Graphics.FromImage(image), true, image as Bitmap);
        }
        public static implicit operator ShooterCanvas(System.Drawing.Graphics graphics)
        { return graphics == null ? null : new ShooterCanvas(graphics, false, null); }
        public static implicit operator System.Drawing.Graphics(ShooterCanvas canvas)
        {
            if (canvas == null) return null;
            // External GDI-only helpers paint a transparent layer at their exact place in the command stream.
            if (canvas.Recording) canvas.MarkDirty(new RectangleF(0,0,canvas.target.Width,canvas.target.Height),false);
            canvas.transformElements=null;
            return canvas.g;
        }
        public void Dispose() { Flush(); if (owns) g.Dispose(); }
        public SmoothingMode SmoothingMode { get { return g.SmoothingMode; } set { g.SmoothingMode=value; } }
        public CompositingMode CompositingMode { get { return g.CompositingMode; } set { g.CompositingMode=value; } }
        public CompositingQuality CompositingQuality { get { return g.CompositingQuality; } set { g.CompositingQuality=value; } }
        public InterpolationMode InterpolationMode { get { return g.InterpolationMode; } set { g.InterpolationMode=value; } }
        public PixelOffsetMode PixelOffsetMode { get { return g.PixelOffsetMode; } set { g.PixelOffsetMode=value; } }
        public TextRenderingHint TextRenderingHint { get { return g.TextRenderingHint; } set { g.TextRenderingHint=value; } }
        public Matrix Transform { get { return g.Transform; } set { g.Transform=value;transformElements=null; } }
        public void TranslateTransform(float x,float y) { g.TranslateTransform(x,y);transformElements=null; }
        public void ScaleTransform(float x,float y) { g.ScaleTransform(x,y);transformElements=null; }
        public void RotateTransform(float angle) { g.RotateTransform(angle);transformElements=null; }
        public GraphicsState Save() { var state=g.Save(); if(Recording) saved[state]=new List<PointF[]>(clips); return state; }
        public void Restore(GraphicsState state)
        { Flush(); g.Restore(state);transformElements=null; List<PointF[]> old; if(saved.TryGetValue(state,out old)) {clips=old; saved.Remove(state);} }
        public void SetClip(Rectangle rect) {SetClip(rect,CombineMode.Replace);}
        public void SetClip(Rectangle rect,CombineMode mode)
        {
            Flush();
            g.SetClip(rect,mode); if(!Recording)return;
            if(mode==CombineMode.Replace)clips.Clear();
            clips.Add(Transformed(Corners(rect)));
        }
        public void SetClip(GraphicsPath path,CombineMode mode)
        {
            Flush();
            g.SetClip(path,mode); if(!Recording)return;
            if(mode==CombineMode.Replace)clips.Clear();
            using(var flat=(GraphicsPath)path.Clone()) {flat.Flatten();clips.Add(Transformed(flat.PathPoints));}
        }
        public void Clear(Color color)
        {
            if(!Recording){g.Clear(color);return;}
            dirty=false;dirtyBounds=Rectangle.Empty;commands.Clear();g.Clear(Color.Transparent);
            Add(null,Corners(new Rectangle(0,0,target.Width,target.Height)),null,Repeat(color,4),true,false);
        }
        private void Raster(Action<System.Drawing.Graphics> draw)
        { draw(g); if(Recording)MarkDirty(new RectangleF(0,0,target.Width,target.Height),false); }
        private void Raster(RectangleF bounds,Action<System.Drawing.Graphics> draw)
        { draw(g); if(Recording)MarkDirty(bounds,true); }
        private void MarkDirty(RectangleF bounds,bool transform)
        {
            Rectangle region=transform?Bounds(Transformed(Corners(bounds))):Rectangle.Ceiling(bounds);
            region.Inflate(3,3);region=Rectangle.Intersect(new Rectangle(0,0,target.Width,target.Height),region);
            if(region.Width<=0 || region.Height<=0)return;
            dirtyBounds=dirty?Rectangle.Union(dirtyBounds,region):region;dirty=true;
        }
        private void Flush()
        {
            if(!Recording || !dirty)return;
            dirty=false;
            Rectangle region=dirtyBounds;dirtyBounds=Rectangle.Empty;
            Bitmap layer=target.Clone(region,PixelFormat.Format32bppPArgb);
            capture.Owned.Add(layer);
            Add(layer,Corners(region),Corners(new Rectangle(0,0,region.Width,region.Height)),Repeat(Color.White,4),false,false);
            GraphicsState state=g.Save();g.ResetTransform();g.ResetClip();g.Clear(Color.Transparent);g.Restore(state);
        }
        private PointF[] Transformed(PointF[] points)
        {
            if(transformElements==null)using(var transform=g.Transform)transformElements=transform.Elements;
            var m=transformElements;var copy=new PointF[points.Length];
            for(int i=0;i<points.Length;i++)copy[i]=new PointF(points[i].X*m[0]+points[i].Y*m[2]+m[4],points[i].X*m[1]+points[i].Y*m[3]+m[5]);
            return copy;
        }
        private static PointF[] Corners(RectangleF r)
        {return new[]{new PointF(r.Left,r.Top),new PointF(r.Right,r.Top),new PointF(r.Right,r.Bottom),new PointF(r.Left,r.Bottom)};}
        private static Color[] Repeat(Color color,int count) {var colors=new Color[count];for(int i=0;i<count;i++)colors[i]=color;return colors;}
        private struct Vertex
        {
            internal PointF P,U;internal Color C;
            internal Vertex(PointF p,PointF u,Color c){P=p;U=u;C=c;}
        }
        private void Add(Bitmap image,PointF[] points,PointF[] uv,Color[] colors,bool copy,bool linear)
        {
            if(points.Length<3)return;
            if(clips.Count==0){
                // Most walls, shades and outlines are convex and need no temporary clipping vertices.
                int count=(points.Length-2)*3;var positions=new PointF[count];var texels=uv==null?null:new PointF[count];
                bool uniform=true;for(int i=1;i<colors.Length;i++)if(colors[i]!=colors[0]){uniform=false;break;}
                var tint=uniform?new[]{colors[0]}:new Color[count];int cursor=0;
                for(int i=1;i<points.Length-1;i++)for(int corner=0;corner<3;corner++){
                    int source=corner==0?0:corner==1?i:i+1;positions[cursor]=points[source];
                    if(texels!=null)texels[cursor]=uv[source];if(!uniform)tint[cursor]=colors[source];cursor++;
                }
                var direct=commands.AddTriangles(image,positions,texels,tint,new Rectangle(0,0,commands.Width,commands.Height),ImageRevision(image),copy,linear);
                if(image!=null && uv!=null)direct.SourceBounds=TextureBounds(uv);
                return;
            }
            // Scratch vertices never escape recording. Commands retain independent triangle arrays.
            if(clipInput==null){clipInput=new Vertex[8];clipOutput=new Vertex[8];}
            if(clipInput.Length<points.Length)Array.Resize(ref clipInput,Math.Max(points.Length,clipInput.Length*2));
            clipCount=points.Length;
            for(int i=0;i<points.Length;i++)clipInput[i]=new Vertex(points[i],uv==null?PointF.Empty:uv[i],colors[i]);
            foreach(PointF[] clip in clips)Clip(clip);
            var vertices=clipInput;
            if(clipCount<3)return;
            int n=(clipCount-2)*3;var p=new PointF[n];var u=new PointF[n];var c=new Color[n];int at=0;
            for(int i=1;i<clipCount-1;i++)for(int corner=0;corner<3;corner++){
                Vertex v=vertices[corner==0?0:corner==1?i:i+1];p[at]=v.P;u[at]=v.U;c[at++]=v.C;
            }
            var command=commands.AddTriangles(image,p,u,c,new Rectangle(0,0,commands.Width,commands.Height),ImageRevision(image),copy,linear);
            if(image!=null && uv!=null)command.SourceBounds=TextureBounds(uv);
        }
        private static RectangleF TextureBounds(PointF[] uv)
        {float minX=uv[0].X,maxX=minX,minY=uv[0].Y,maxY=minY;foreach(var texel in uv){minX=Math.Min(minX,texel.X);maxX=Math.Max(maxX,texel.X);minY=Math.Min(minY,texel.Y);maxY=Math.Max(maxY,texel.Y);}return RectangleF.FromLTRB(minX,minY,maxX,maxY);}
        private void Clip(PointF[] bounds)
        {
            if(bounds.Length<3)return;
            double area=0;for(int i=0;i<bounds.Length;i++){var a=bounds[i];var b=bounds[(i+1)%bounds.Length];area+=a.X*b.Y-b.X*a.Y;}
            float sign=area>=0?1:-1;
            for(int e=0;e<bounds.Length && clipCount>0;e++){
                // An edge can emit at most one intersection and one retained vertex per input.
                if(clipOutput.Length<clipCount*2)Array.Resize(ref clipOutput,Math.Max(clipCount*2,clipOutput.Length*2));
                var input=clipInput;var output=clipOutput;int count=0;
                PointF a=bounds[e],b=bounds[(e+1)%bounds.Length];Vertex prev=input[clipCount-1];
                float pd=sign*((b.X-a.X)*(prev.P.Y-a.Y)-(b.Y-a.Y)*(prev.P.X-a.X));
                for(int i=0;i<clipCount;i++){Vertex next=input[i];float nd=sign*((b.X-a.X)*(next.P.Y-a.Y)-(b.Y-a.Y)*(next.P.X-a.X));
                    if((pd>=0)!=(nd>=0)){float t=pd/(pd-nd);output[count++]=new Vertex(Mix(prev.P,next.P,t),Mix(prev.U,next.U,t),Mix(prev.C,next.C,t));}
                    if(nd>=0)output[count++]=next;prev=next;pd=nd;
                }clipInput=output;clipOutput=input;clipCount=count;
            }
        }
        private static PointF Mix(PointF a,PointF b,float t){return new PointF(a.X+(b.X-a.X)*t,a.Y+(b.Y-a.Y)*t);}
        private static Color Mix(Color a,Color b,float t){return Color.FromArgb((int)(a.A+(b.A-a.A)*t),(int)(a.R+(b.R-a.R)*t),(int)(a.G+(b.G-a.G)*t),(int)(a.B+(b.B-a.B)*t));}
        public void FillRectangle(Brush brush,float x,float y,float w,float h){FillRectangle(brush,new RectangleF(x,y,w,h));}
        public void FillRectangle(Brush brush,Rectangle rect){FillRectangle(brush,(RectangleF)rect);}
        public void FillRectangle(Brush brush,RectangleF rect)
        {
            var solid=brush as SolidBrush;
            if(Recording && solid==null && TryGradient(brush as LinearGradientBrush,rect))return;
            if(!Recording || solid==null){Raster(rect,delegate(System.Drawing.Graphics c){c.FillRectangle(brush,rect);});return;}
            Flush();Add(null,Transformed(Corners(rect)),null,Repeat(solid.Color,4),g.CompositingMode==CompositingMode.SourceCopy,false);
        }
        private bool TryGradient(LinearGradientBrush brush,RectangleF rect)
        {
            if(brush==null || brush.GammaCorrection || brush.Blend==null || brush.Blend.Factors.Length>2)return false;
            PointF[] sample=Corners(rect);Color[] colors=new Color[4];Color[] ends=brush.LinearColors;
            using(var transform=brush.Transform){if(!transform.IsInvertible)return false;transform.Invert();transform.TransformPoints(sample);}
            for(int i=0;i<sample.Length;i++){
                float t=(sample[i].X-brush.Rectangle.X)/brush.Rectangle.Width;
                if(t<-.001 || t>1.001)return false;
                colors[i]=Mix(ends[0],ends[1],Math.Max(0,Math.Min(1,t)));
            }
            Flush();Add(null,Transformed(Corners(rect)),null,colors,g.CompositingMode==CompositingMode.SourceCopy,false);return true;
        }
        public void FillPolygon(Brush brush,Point[] points){FillPolygon(brush,Array.ConvertAll(points,p=>new PointF(p.X,p.Y)));}
        public void FillPolygon(Brush brush,PointF[] points)
        {
            var solid=brush as SolidBrush;
            if(!Recording || solid==null){Raster(delegate(System.Drawing.Graphics c){c.FillPolygon(brush,points);});return;}
            if(IsConvex(points)){Flush();Add(null,Transformed(points),null,Repeat(solid.Color,points.Length),false,false);return;}
            // Ear clipping preserves concave furniture silhouettes, unlike a triangle fan.
            Flush();var polygon=new List<PointF>(points);float area=0;
            for(int i=0;i<polygon.Count;i++){var a=polygon[i];var b=polygon[(i+1)%polygon.Count];area+=a.X*b.Y-b.X*a.Y;}
            float sign=area>=0?1:-1;int guard=polygon.Count*polygon.Count;
            while(polygon.Count>2 && guard-->0){bool found=false;for(int i=0;i<polygon.Count;i++){
                PointF a=polygon[(i+polygon.Count-1)%polygon.Count],b=polygon[i],c=polygon[(i+1)%polygon.Count];
                if(Cross(a,b,c)*sign<=0)continue;bool occupied=false;
                for(int j=0;j<polygon.Count;j++){PointF q=polygon[j];if(q==a||q==b||q==c)continue;
                    if(Cross(a,b,q)*sign>=0 && Cross(b,c,q)*sign>=0 && Cross(c,a,q)*sign>=0){occupied=true;break;}}
                if(occupied)continue;Add(null,Transformed(new[]{a,b,c}),null,Repeat(solid.Color,3),false,false);polygon.RemoveAt(i);found=true;break;
            }if(!found)break;}
        }
        private static float Cross(PointF a,PointF b,PointF p){return (b.X-a.X)*(p.Y-a.Y)-(b.Y-a.Y)*(p.X-a.X);}
        private static bool IsConvex(PointF[] points)
        {
            if(points.Length<3 || points.Length>4)return false;
            float direction=0;
            for(int i=0;i<points.Length;i++){
                float cross=Cross(points[i],points[(i+1)%points.Length],points[(i+2)%points.Length]);
                if(cross==0)continue;if(direction!=0 && (cross>0)!=(direction>0))return false;direction=cross;
            }
            return direction!=0;
        }
        public void FillEllipse(Brush brush,float x,float y,float w,float h){FillEllipse(brush,new RectangleF(x,y,w,h));}
        public void FillEllipse(Brush brush,Rectangle rect){FillEllipse(brush,(RectangleF)rect);}
        public void FillEllipse(Brush brush,RectangleF rect)
        {
            if(!Recording){g.FillEllipse(brush,rect);return;}
            var points=new PointF[40];for(int i=0;i<points.Length;i++){double a=i*Math.PI*2/points.Length;points[i]=new PointF(rect.X+rect.Width*(.5f+.5f*(float)Math.Cos(a)),rect.Y+rect.Height*(.5f+.5f*(float)Math.Sin(a)));}
            FillPolygon(brush,points);
        }
        public void DrawLine(Pen pen,float x1,float y1,float x2,float y2){DrawLine(pen,new PointF(x1,y1),new PointF(x2,y2));}
        public void DrawLine(Pen pen,PointF a,PointF b)
        {
            if(!Recording){g.DrawLine(pen,a,b);return;}
            if(pen.DashStyle!=DashStyle.Solid){var bounds=RectangleF.FromLTRB(Math.Min(a.X,b.X),Math.Min(a.Y,b.Y),Math.Max(a.X,b.X),Math.Max(a.Y,b.Y));bounds.Inflate(pen.Width+1,pen.Width+1);Raster(bounds,delegate(System.Drawing.Graphics c){c.DrawLine(pen,a,b);});return;}
            double len=Math.Sqrt((b.X-a.X)*(b.X-a.X)+(b.Y-a.Y)*(b.Y-a.Y));if(len<.0001)return;
            float dx=(float)((b.Y-a.Y)/len*pen.Width*.5),dy=(float)((a.X-b.X)/len*pen.Width*.5);
            Flush();Add(null,Transformed(new[]{new PointF(a.X+dx,a.Y+dy),new PointF(b.X+dx,b.Y+dy),new PointF(b.X-dx,b.Y-dy),new PointF(a.X-dx,a.Y-dy)}),null,Repeat(pen.Color,4),false,false);
        }
        public void DrawRectangle(Pen pen,int x,int y,int w,int h){DrawRectangle(pen,new Rectangle(x,y,w,h));}
        public void DrawRectangle(Pen pen,float x,float y,float w,float h){DrawPolygon(pen,Corners(new RectangleF(x,y,w,h)));}
        public void DrawRectangle(Pen pen,Rectangle rect){if(!Recording){g.DrawRectangle(pen,rect);return;}DrawPolygon(pen,Corners(rect));}
        public void DrawPolygon(Pen pen,Point[] points){DrawPolygon(pen,Array.ConvertAll(points,p=>new PointF(p.X,p.Y)));}
        public void DrawPolygon(Pen pen,PointF[] points)
        {
            if(!Recording){g.DrawPolygon(pen,points);return;}
            if(clips.Count!=0 || pen.DashStyle!=DashStyle.Solid) {
                for(int i=0;i<points.Length;i++)DrawLine(pen,points[i],points[(i+1)%points.Length]);
                return;
            }
            // Preserve the exact edge triangles and their alpha overlap order, but avoid
            // four native pen queries and four command/array groups for every castle quad.
            float width=pen.Width;Color color=pen.Color;
            var triangles=new PointF[points.Length*6];int count=0;
            for(int i=0;i<points.Length;i++) {
                PointF a=points[i],b=points[(i+1)%points.Length];
                double len=Math.Sqrt((b.X-a.X)*(b.X-a.X)+(b.Y-a.Y)*(b.Y-a.Y));if(len<.0001)continue;
                float dx=(float)((b.Y-a.Y)/len*width*.5),dy=(float)((a.X-b.X)/len*width*.5);
                PointF p0=new PointF(a.X+dx,a.Y+dy),p1=new PointF(b.X+dx,b.Y+dy);
                PointF p2=new PointF(b.X-dx,b.Y-dy),p3=new PointF(a.X-dx,a.Y-dy);
                triangles[count++]=p0;triangles[count++]=p1;triangles[count++]=p2;
                triangles[count++]=p0;triangles[count++]=p2;triangles[count++]=p3;
            }
            if(count==0)return;
            if(count!=triangles.Length)Array.Resize(ref triangles,count);
            Flush();
            commands.AddTriangles(null,Transformed(triangles),null,new[]{color},
                new Rectangle(0,0,commands.Width,commands.Height));
        }
        public void DrawEllipse(Pen pen,float x,float y,float w,float h){var bounds=new RectangleF(x,y,w,h);bounds.Inflate(pen.Width+1,pen.Width+1);Raster(bounds,delegate(System.Drawing.Graphics c){c.DrawEllipse(pen,x,y,w,h);});}
        public void DrawEllipse(Pen pen,Rectangle rect){DrawEllipse(pen,rect.X,rect.Y,rect.Width,rect.Height);}
        public void DrawEllipse(Pen pen,RectangleF rect){DrawEllipse(pen,rect.X,rect.Y,rect.Width,rect.Height);}
        public void DrawPath(Pen pen,GraphicsPath path){Raster(path.GetBounds(null,pen),delegate(System.Drawing.Graphics c){c.DrawPath(pen,path);});}
        public void FillPath(Brush brush,GraphicsPath path)
        {
            if(Recording && brush is SolidBrush){
                int starts=0;bool lines=true;foreach(byte kind in path.PathTypes){if((kind&7)==0)starts++;else if((kind&7)!=1)lines=false;}
                if(starts==1 && lines){FillPolygon(brush,path.PathPoints);return;}
            }
            Raster(path.GetBounds(),delegate(System.Drawing.Graphics c){c.FillPath(brush,path);});
        }
        public SizeF MeasureString(string text,Font font){return g.MeasureString(text,font);}
        public SizeF MeasureString(string text,Font font,int width){return g.MeasureString(text,font,width);}
        private void RasterText(RectangleF bounds,Action<System.Drawing.Graphics> draw)
        {
            TextRenderingHint previous=g.TextRenderingHint;
            // ClearType assumes an opaque destination and leaves dark fringes in alpha layers.
            if(Recording && (previous==TextRenderingHint.ClearTypeGridFit || previous==TextRenderingHint.SystemDefault))g.TextRenderingHint=TextRenderingHint.AntiAliasGridFit;
            try{Raster(bounds,draw);}finally{g.TextRenderingHint=previous;}
        }
        public void DrawString(string text,Font font,Brush brush,float x,float y){RasterText(TextBounds(text,font,new PointF(x,y),null),delegate(System.Drawing.Graphics c){c.DrawString(text,font,brush,x,y);});}
        public void DrawString(string text,Font font,Brush brush,PointF point,StringFormat format){RasterText(TextBounds(text,font,point,format),delegate(System.Drawing.Graphics c){c.DrawString(text,font,brush,point,format);});}
        public void DrawString(string text,Font font,Brush brush,RectangleF rect,StringFormat format){var bounds=rect;bounds.Inflate(font.Size*2,font.Size*2);RasterText(bounds,delegate(System.Drawing.Graphics c){c.DrawString(text,font,brush,rect,format);});}
        private RectangleF TextBounds(string text,Font font,PointF point,StringFormat format)
        {
            SizeF size=g.MeasureString(text,font);float x=point.X,y=point.Y;
            if(format!=null){if(format.Alignment==StringAlignment.Center)x-=size.Width/2;else if(format.Alignment==StringAlignment.Far)x-=size.Width;
                if(format.LineAlignment==StringAlignment.Center)y-=size.Height/2;else if(format.LineAlignment==StringAlignment.Far)y-=size.Height;}
            var rect=new RectangleF(x,y,size.Width,size.Height);rect.Inflate(font.Size,font.Size);return rect;
        }
        public void DrawImageUnscaled(Image image,int x,int y){DrawImage(image,new Rectangle(x,y,image.Width,image.Height));}
        public void DrawImage(Image image,Rectangle dest){DrawImage(image,(RectangleF)dest);}
        public void DrawImage(Image image,RectangleF dest){DrawImageAlpha(image,dest,new RectangleF(0,0,image.Width,image.Height),1);}
        public void DrawImage(Image image,RectangleF dest,RectangleF source,GraphicsUnit unit){DrawImageAlpha(image,dest,source,1);}
        public void DrawImage(Image image,Rectangle dest,int sx,int sy,int sw,int sh,GraphicsUnit unit){DrawImageAlpha(image,dest,new RectangleF(sx,sy,sw,sh),1);}
        public void DrawImage(Image image,Rectangle dest,int sx,int sy,int sw,int sh,GraphicsUnit unit,ImageAttributes attributes)
        {Raster(delegate(System.Drawing.Graphics c){c.DrawImage(image,dest,sx,sy,sw,sh,unit,attributes);});}
        internal void DrawImageAlpha(Image image,RectangleF dest,RectangleF source,float alpha,bool preferSourceCrop=false)
        {
            if(!Recording){if(alpha>=.985f)g.DrawImage(image,dest,source,GraphicsUnit.Pixel);else using(var a=new ImageAttributes()){var m=new ColorMatrix();m.Matrix33=alpha;a.SetColorMatrix(m);g.DrawImage(image,Rectangle.Round(dest),source.X,source.Y,source.Width,source.Height,GraphicsUnit.Pixel,a);}return;}
            Flush();ShooterGpuFrame child;
            if(capture.Frames.TryGetValue(image,out child)){
                using(var transform=new Matrix(dest.Width/source.Width,0,0,dest.Height/source.Height,
                    dest.X-source.X*dest.Width/source.Width,dest.Y-source.Y*dest.Height/source.Height))
                using(var parent=g.Transform){
                    transform.Multiply(parent,MatrixOrder.Append);
                    commands.Append(child,transform,Rectangle.Intersect(CurrentClip(), Bounds(Transformed(Corners(dest)))));
                }
                return;
            }
            Bitmap bitmap=image as Bitmap;if(bitmap==null){Raster(delegate(System.Drawing.Graphics c){c.DrawImage(image,dest,source,GraphicsUnit.Pixel);});return;}
            int before=commands.Commands.Count;
            Add(bitmap,Transformed(Corners(dest)),Corners(source),Repeat(Color.FromArgb((int)(Math.Max(0,Math.Min(1,alpha))*255),255,255,255),4),g.CompositingMode==CompositingMode.SourceCopy,g.InterpolationMode!=InterpolationMode.NearestNeighbor);
            if(commands.Commands.Count>before)commands.Commands[commands.Commands.Count-1].PreferSourceCrop=preferSourceCrop;
        }

        internal void DrawTextureQuad(Bitmap image,Rectangle source,PointF[] polygon,float alpha)
        {
            if(!Recording || polygon.Length<4)throw new InvalidOperationException("A recorded texture quad needs four corners.");
            Flush();
            var points=new[]{polygon[0],polygon[1],new PointF(polygon[1].X+polygon[3].X-polygon[0].X,polygon[1].Y+polygon[3].Y-polygon[0].Y),polygon[3]};
            clips.Add(Transformed(polygon));
            try{Add(image,Transformed(points),Corners(source),Repeat(Color.FromArgb((int)(Math.Max(0,Math.Min(1,alpha))*255),255,255,255),4),false,g.InterpolationMode!=InterpolationMode.NearestNeighbor);}
            finally{clips.RemoveAt(clips.Count-1);}
        }

        private static Rectangle Bounds(PointF[] points)
        {
            float left=points[0].X,right=left,top=points[0].Y,bottom=top;
            foreach(var point in points){left=Math.Min(left,point.X);right=Math.Max(right,point.X);top=Math.Min(top,point.Y);bottom=Math.Max(bottom,point.Y);}
            return Rectangle.FromLTRB((int)Math.Floor(left),(int)Math.Floor(top),(int)Math.Ceiling(right),(int)Math.Ceiling(bottom));
        }
        private Rectangle CurrentClip()
        {
            var clip=new Rectangle(0,0,commands.Width,commands.Height);
            foreach(var polygon in clips)clip=Rectangle.Intersect(clip,Bounds(polygon));
            return clip;
        }
        internal void AddCustom(Action<DeadSignalOpenGlFunctionLoader,int,int,Matrix,Rectangle> render,
            Action<DeadSignalOpenGlFunctionLoader> release)
        {
            if(!Recording)throw new InvalidOperationException("Custom GPU pass needs an active capture.");
            Flush();
            var command=commands.AddCustom(render,CurrentClip(),null,release);
            command.OwnedTransform=g.Transform;
            command.Transform=command.OwnedTransform;
        }
        internal void DrawRetainedFrame(ShooterGpuFrame source)
        {
            if(!Recording)throw new InvalidOperationException("Retained drawing needs a capture.");
            Flush();using(var transform=g.Transform)commands.Append(source,transform,CurrentClip());
        }
    }
}
