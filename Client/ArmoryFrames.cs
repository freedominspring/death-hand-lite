using System;
using System.Drawing;
using System.Collections.Generic;
using System.Globalization;

namespace DeadSignalNative
{
    // Pixel cut lines follow the AI artwork, not an assumed evenly spaced grid.
    // These same rectangles and anchors are exported to the Android renderer.
    internal sealed class ArmoryFrames
    {
        internal static readonly string[] Sheets = { "smg", "diesel", "carbine", "arcadeheavy", "flash", "hands", "sighted" };
        internal const string Root = "assets/weapons/armory/";
        static readonly int[][] X = {
            new[] { 12,321,621,935,1250 }, new[] { 18,318,610,931,1245 },
            new[] { 12,322,622,946,1252 }, new[] { 8,288,560,836,1121 }
        };
        static readonly int[][] Y = {
            new[] { 20,316,632,945,1240 }, new[] { 6,322,639,946,1256 },
            new[] { 8,305,602,900,1220 }, new[] { 0,278,560,842,1120,1400 }
        };
        internal readonly string Key, Id;
        internal readonly int Sheet, Row, Width;
        internal readonly PointF Muzzle, Sight;
        internal readonly double Falloff, Grouping, Commit, Zoom;
        internal readonly Rectangle[] Cells = new Rectangle[4];

        private ArmoryFrames(string key,int sheet,int row,int mx,int my,int ax,int ay,int width,
            double falloff,double grouping,double commit,double zoom=1)
        {
            Id="dm_"+key; Sheet=sheet; Row=row; Width=width; Key=Sheets[sheet];
            Falloff=falloff; Grouping=grouping; Commit=commit; Zoom=zoom;
            for(int c=0;c<4;c++)
                Cells[c]=Rectangle.FromLTRB(X[sheet][c]+1,Y[sheet][row]+1,X[sheet][c+1]-1,Y[sheet][row+1]-1);
            Muzzle=Local(Cells[0],mx,my);
            Sight=Local(Cells[1],ax,ay);
        }
        private static PointF Local(Rectangle r,int x,int y)
        { return new PointF((x-r.X)/(float)r.Width,(y-r.Y)/(float)r.Height); }

        static readonly ArmoryFrames[] Catalog = {
            new ArmoryFrames("mp5",0,0,72,128,471,86,344,.037,.25,.61),
            new ArmoryFrames("ump45",0,1,72,425,474,362,353,.031,.29,.69),
            new ArmoryFrames("mp7",0,2,69,722,469,683,322,.056,.38,.56),
            new ArmoryFrames("vector",0,3,66,1027,471,998,345,.066,.43,.64),
            new ArmoryFrames("m9",1,0,67,110,469,78,308,.033,.26,.58),
            new ArmoryFrames("usp45",1,1,59,404,470,372,315,.026,.22,.63),
            new ArmoryFrames("glock18",1,2,69,731,469,700,302,.049,.41,.59),
            new ArmoryFrames("deagle",1,3,55,1036,470,995,334,.021,.18,.70),
            new ArmoryFrames("m4a1",2,0,63,132,473,105,369,.022,.25,.62),
            new ArmoryFrames("scar_h",2,1,39,419,473,387,385,.016,.19,.69),
            new ArmoryFrames("famas_f1",2,2,51,713,470,680,358,.030,.30,.65),
            new ArmoryFrames("svd",2,3,44,1016,473,1031,389,.012,.11,.65,1.65),
            new ArmoryFrames("r870",3,0,24,61,421,36,356,.080,.58,.72),
            new ArmoryFrames("m1014",3,1,24,340,420,312,361,.105,.65,.67),
            new ArmoryFrames("aa12",3,2,32,622,424,593,376,.126,.73,.76),
            new ArmoryFrames("l96a1",3,3,25,901,421,969,382,.009,.07,.73,2.35),
            new ArmoryFrames("m82",3,4,26,1183,422,1205,390,.013,.09,.78,2.75)
        };
        static readonly Dictionary<string,ArmoryFrames> ById = Index();
        static Dictionary<string,ArmoryFrames> Index()
        {
            var dict=new Dictionary<string,ArmoryFrames>(StringComparer.Ordinal);
            foreach(var a in Catalog) dict.Add(a.Id,a);
            return dict;
        }
        internal static ArmoryFrames For(string id)
        {
            ArmoryFrames a;
            return id!=null && ById.TryGetValue(id,out a) ? a : null;
        }
        internal static double Magnification(string id)
        {
            if(id=="ww2_lee_enfield_no4")return 1.48;
            if(id=="ww2_captured_kar98k")return 1.70;
            if(id=="bunker_rifle")return 1.24;
            var a=For(id); return a==null?1:a.Zoom;
        }
        internal string Descriptor()
        {
            var fields=new List<int>{Sheet,Cells[0].Y,Cells[0].Height};
            foreach(var r in Cells){fields.Add(r.X);fields.Add(r.Width);}
            return string.Join(",",fields.ConvertAll(v=>v.ToString(CultureInfo.InvariantCulture)));
        }
        internal static int Column(double t)
        {
            if(t<.11 || t>=.91)return 0;
            return t<.34 || t>.73 ? 2 : 3;
        }
        // The moving hand has its own atlas. Remove its baked-in counterpart
        // once at decode/export, following the gaps in the original artwork.
        // Coordinates are source pixels, like Cells; no per-frame image scans.
        internal static void PrepareReloadFrames(string key, Bitmap sheet)
        {
            int index=Array.IndexOf(Sheets,key);
            if(index<0 || index>=4)return;
            using(var g=Graphics.FromImage(sheet))
            {
                g.CompositingMode=System.Drawing.Drawing2D.CompositingMode.SourceCopy;
                foreach(var art in Catalog)
                {
                    if(art.Sheet!=index)continue;
                    int r=art.Row;
                    Rectangle a=art.Cells[2], b=art.Cells[3];
                    if(index==0){
                        Mask(g,a,a.Bottom-72,r==3?723:727,a.Bottom);
                        Mask(g,b,b.Y+108,1066,b.Y+173,1054,b.Y+192,1024,b.Y+229,1020,b.Bottom);
                    }else if(index==1){
                        Mask(g,a,a.Y+183,r==3?746:756,a.Bottom);
                        int edge=r==0?1076:r==3?1057:1068;
                        Mask(g,b,b.Y+(r==0?110:91),edge,b.Y+177,edge-9,b.Bottom);
                    }else if(index==2){
                        int edge=r==0?780:r==1?770:762;
                        Mask(g,a,a.Y+171,edge,a.Bottom);
                        int tip=r==0?1107:r==1?1099:r==2?1096:1086;
                        Mask(g,b,b.Y+(r==3?25:58),tip-13,b.Y+112,tip,b.Y+143,tip-34,b.Y+209,tip-48,b.Bottom);
                    }else{
                        // The heavy sheet's last two poses meet at an angle.
                        int start=r==2?178:172;
                        Mask(g,a,a.Y+start,694,a.Y+196,709,a.Y+220,715,a.Bottom);
                        Mask(g,b,b.Y+68,919,b.Y+70,938,b.Y+118,949,b.Y+155,935,b.Bottom);
                    }
                }
            }
        }
        private static void Mask(Graphics g, Rectangle cell, int top, params int[] edge)
        {
            var points=new Point[edge.Length/2+3];
            points[0]=new Point(cell.Left,top);
            points[1]=new Point(edge[0],top);
            for(int i=0;i<edge.Length;i+=2)points[2+i/2]=new Point(edge[i],edge[i+1]);
            points[points.Length-1]=new Point(cell.Left,cell.Bottom);
            g.FillPolygon(Brushes.Transparent,points);
        }
    }
}
