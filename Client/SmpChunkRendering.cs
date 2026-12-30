using System;
using System.Collections.Generic;
using System.Drawing;

namespace DeadSignalNative
{
    internal sealed partial class GameForm
    {
        private readonly SmpChunkMeshes smpChunkMeshes=new SmpChunkMeshes();
        private bool smpSynchronousMeshTest;
        private int smpColdVisibleChunks;
        private readonly double[] smpChunkFaceVertices=new double[12];
        private void DrawSmpChunkTerrain(List<SmpVoxelFaceProjection> faces,Rectangle view,int horizon,double projection)
        {
            int x=(int)Math.Floor(explorationSmpX),y=(int)Math.Floor(explorationSmpY),z=(int)Math.Floor(explorationSmpZ);
            if(smpSynchronousMeshTest)smpChunkMeshes.Drain(x,y,z,ExplorationSmpWorld.GeneratorVersion,CachedExplorationSmpChunk);
            else smpChunkMeshes.Update(x,y,z,ExplorationSmpWorld.GeneratorVersion,CachedExplorationSmpChunk);
            if(smpChunkMeshes.Error.Length>0)explorationSmpStatus="Terrain mesh: "+smpChunkMeshes.Error;
            smpColdVisibleChunks=0;
            foreach(var chunk in smpChunkMeshes.Active) {
                if(!SmpChunkInView(smpSceneCamera,chunk.Key))continue;
                if(!chunk.Ready) {smpColdVisibleChunks++;continue;}
                string biome=SmpBiomeForChunkLayer(chunk.Key.X,chunk.Key.Y,chunk.Key.Z);
                foreach(var face in chunk.Faces) {
                    int dx=Math.Abs(face.X-x),dy=Math.Abs(face.Y-y),dz=Math.Abs(face.Z-z);
                    if(dx>SmpChunkMeshes.ViewRadius||dy>SmpChunkMeshes.ViewRadius||dz>SmpChunkMeshes.ViewRadius)continue;
                    if(face.Block==ExplorationSmpBlocks.Leaves && ExplorationSmpWorld.GeneratorVersion==3 &&
                        (dx>=SmpChunkMeshes.ViewRadius-3 || dz>=SmpChunkMeshes.ViewRadius-3) &&
                        !SmpTerrainV3.TreeAnchorInView(face.X,face.Z,x-SmpChunkMeshes.ViewRadius,x+SmpChunkMeshes.ViewRadius,
                            z-SmpChunkMeshes.ViewRadius,z+SmpChunkMeshes.ViewRadius)) continue;
                    if(dx<=SmpTerrainMesh.Radius&&dy<=SmpTerrainMesh.Radius&&dz<=SmpTerrainMesh.Radius)continue;
                    double eye=face.Axis==0?explorationSmpX:face.Axis==1?explorationSmpY+.35:explorationSmpZ;
                    double plane=(face.Axis==0?face.X:face.Axis==1?face.Y:face.Z)+(face.Sign>0?1:0);
                    if((eye-plane)*face.Sign<=0)continue;
                    double shade=Clamp(1.08-Math.Sqrt(dx*dx+dy*dy+dz*dz)/(ExplorationSmpVoxelMaxDistance*.78),.24,1.05);
                    double[] v=smpChunkFaceVertices;
                    SmpChunkMeshes.WriteVertices(face,v);
                    AddExplorationSmpVoxelFace(faces,view,horizon,projection,v[0],v[1],v[2],v[3],v[4],v[5],v[6],v[7],v[8],v[9],v[10],v[11],
                        face.Block,SmpMaterialSeed(face.X,face.Y,face.Z,face.Block),face.X,face.Y,face.Z,SmpBlockColor(face.Block,biome),
                        shade*(face.Axis==1?(face.Sign>0?1:.6):face.Axis==0?.76:.88),face.Axis==1&&face.Sign>0);
                }
            }
        }
        private static bool SmpChunkInView(SmpCamera camera,SmpChunkKey key)
        {
            var p=camera.Transform(key.X*16+8,key.Y*16+8,key.Z*16+8);
            const double radius=13.856406461;
            double hx=camera.Width*.5/camera.Projection,hy=camera.Height*.5/camera.Projection;
            return p.Z+radius>=SmpCamera.Near && Math.Abs(p.X)-p.Z*hx<=radius*Math.Sqrt(1+hx*hx) &&
                Math.Abs(p.Y)-p.Z*hy<=radius*Math.Sqrt(1+hy*hy);
        }
    }
}
