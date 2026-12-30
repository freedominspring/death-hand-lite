using System;
using System.Collections.Generic;
using System.Drawing;

namespace DeadSignalNative
{
    internal sealed partial class GameForm
    {
        private List<CastleWorldFace>[] castleWorldTemplates;
        private List<CastleWorldFace> castleWorldCollecting;
        private int castleWorldTemplateBuilds;

        private sealed class CastleWorldFace
        {
            internal readonly double[] Vertices;
            internal readonly Color Day, Night;
            internal readonly double Shade, Width, Height, U, V;
            internal readonly string Detail;
            internal readonly float Alpha;
            internal CastleWorldFace(double x0,double y0,double z0,double x1,double y1,double z1,
                double x2,double y2,double z2,double x3,double y3,double z3,Color day,double shade,string detail,float alpha)
            {
                Vertices = new[] {x0,y0,z0,x1,y1,z1,x2,y2,z2,x3,y3,z3};
                Day=day; Night=CastleNightColor(day); Shade=shade; Detail=detail; Alpha=alpha;
                Width=Math.Sqrt((x1-x0)*(x1-x0)+(y1-y0)*(y1-y0));
                Height=Math.Max(.05,(Math.Abs(z3-z0)+Math.Abs(z2-z1))*.5);
                U=x0*.731+y0*.527; V=Math.Min(z0,z3)*1.37+(x0+y0)*.043;
            }
        }

        private static Color CastleNightColor(Color day)
        {
            if(day==Color.FromArgb(118,116,102))return Color.FromArgb(43,49,59);
            if(day==Color.FromArgb(134,118,88))return Color.FromArgb(48,45,51);
            if(day==Color.FromArgb(124,70,48))return Color.FromArgb(48,31,30);
            if(day==Color.FromArgb(70,67,59))return Color.FromArgb(27,30,38);
            if(day==Color.FromArgb(34,28,23))return Color.FromArgb(8,9,12);
            throw new InvalidOperationException("Castle palette needs a matching night color.");
        }

        private List<CastleWorldFace> CastleWorldFaces()
        {
            if(castleWorldTemplates==null)castleWorldTemplates=new List<CastleWorldFace>[2];
            int index=running && !paused && !gameOver ? 0 : 1;
            if(castleWorldTemplates[index]!=null)return castleWorldTemplates[index];
            var faces=new List<CastleWorldFace>(768);
            // Authoring/subdivision runs once per detail mode, never once per camera movement.
            castleWorldCollecting=faces;
            try { BuildColditzCastleFaceList(null,0.0); }
            finally { castleWorldCollecting=null; }
            castleWorldTemplates[index]=faces;castleWorldTemplateBuilds++;
            return faces;
        }

        private void ProjectCastleWorldFaces(List<CastleFaceProjection> projected,double night)
        {
            foreach(var face in CastleWorldFaces()) {
                double[] v=face.Vertices;PointF[] points;double depth;bool clipped;
                if(!TryProjectCastleFace(v[0],v[1],v[2],v[3],v[4],v[5],v[6],v[7],v[8],v[9],v[10],v[11],
                    out points,out depth,out clipped))continue;
                if(depth>MaxDepth+16.0 || depth<2.0 || !QuadOnScreen(points,260f) || CastleFaceTooLarge(points))continue;
                projected.Add(new CastleFaceProjection(points,depth,Blend(face.Day,face.Night,night),
                    face.Shade,face.Detail,face.Alpha,face.U,face.V,face.Width,face.Height,!clipped && points.Length==4));
            }
        }
    }
}
