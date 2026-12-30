using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace DeadSignalNative
{
    // Real world-space terrain, shared by direct GPU composition and the diagnostic
    // readback bridge. External instances must be used/disposed with their owner context current.
    internal sealed class SmpGpuTerrain : IDisposable
    {
        private const uint Framebuffer=0x8D40, Renderbuffer=0x8D41, ColorAttachment=0x8CE0, DepthAttachment=0x8D00;
        private const uint Texture2D=0x0DE1, ArrayBuffer=0x8892, Float=0x1406;
        private readonly TerrainSurface surface;
        private readonly DeadSignalOpenGlContext context;
        private DeadSignalOpenGlFunctionLoader api;
        private DeadSignalOpenGlShaderProgram program;
        private DeadSignalOpenGlTexture atlas, backgroundTexture, overlayTexture;
        internal int ColorTextureId {get {return colorTexture;}}
        internal int ColorReadbacks;
        internal int TargetWidth {get {return width;}}
        internal int TargetHeight {get {return height;}}
        private int framebuffer, colorTexture, depthBuffer, buffer, residentBuffer, indexBuffer, width, height;
        private int rightUniform, upUniform, forwardUniform, originUniform, chunkUniform;
        private SmpGpuMeshCache meshCache;
        internal bool RetainChunks=Environment.GetEnvironmentVariable("DEAD_SIGNAL_SMP_GPU_RETAIN_TERRAIN")=="1"
            && Environment.GetEnvironmentVariable("DEAD_SIGNAL_SMP_GPU_STREAM_TERRAIN")!="1";
        private bool retainedFrame;
        internal int LastGeometryUploads,LastGeometryBytes,GeometryUploads;
        internal long GeometryBytes;
        internal int ResidentFaceCount {get {return meshCache==null?0:meshCache.Count;}}
        internal double GeometryPrepareMilliseconds;
        private float[] vertices=new float[4096];
        private GCHandle pixelPin, depthPin;
        private int[] pinnedPixels;
        private float[] pinnedDepths;
        private bool failed, disposed;
        private readonly bool forceFailure=Environment.GetEnvironmentVariable("DEAD_SIGNAL_SMP_GPU_FORCE_FAILURE")=="1";
        internal string Error="", Device="";
        internal int Frames, VertexCount;
        internal double DrawMilliseconds, ReadbackMilliseconds;

        private GenObjects genBuffers,genTextures,genFramebuffers,genRenderbuffers;
        private DeleteObjects deleteBuffers,deleteTextures,deleteFramebuffers,deleteRenderbuffers;
        private BindObject bindBuffer,bindTexture,bindFramebuffer,bindRenderbuffer;
        private BufferData bufferData;
        private BufferDataPointer bufferAllocate;
        private BufferSubData bufferSubData;
        private IndexData indexData;
        private DrawElements drawElements;
        private TextureImage textureImage;
        private TextureParameter textureParameter;
        private AttachTexture attachTexture;
        private AttachRenderbuffer attachRenderbuffer;
        private RenderbufferStorage renderbufferStorage;
        private CheckFramebuffer checkFramebuffer;
        private Capability enable,disable,activeTexture,depthFunc;
        private DepthMask depthMask;
        private ClearDepth clearDepth;
        private AttributeArray enableAttribute,disableAttribute;
        private AttributePointer attributePointer;
        private DrawArrays drawArrays;
        private GetUniform getUniform;
        private Uniform4 uniform4;
        private ReadPixels readPixels;

        internal SmpGpuTerrain(bool externalContext=false)
        {
            if(externalContext) return;
            surface=new TerrainSurface();
            surface.Size=new Size(16,16);
            IntPtr handle=surface.Handle;
            context=new DeadSignalOpenGlContext(surface);
        }

        internal bool TryDraw(List<SmpVoxelFaceProjection> faces,SmpCamera camera,int[][] tiles,double daylight,
            int targetX,int targetY,int targetZ,bool target,double mining,int[] pixels,float[] depths,bool readDepth)
        {
            if(failed || disposed) return false;
            if(forceFailure) return Fail("Forced SMP terrain diagnostic failure.");
            for(int i=0;i<faces.Count;i++) if(faces[i].WorldVertices==null) return false;
            try
            {
                PrepareGeometry(faces,camera,daylight,targetX,targetY,targetZ,target);
                string error;
                bool ok=context.RunWithCurrent(delegate(DeadSignalOpenGlFunctionLoader loader)
                {
                    if(program==null) Initialize(loader,tiles);
                    Resize((int)camera.Width,(int)camera.Height,pixels,depths);
                    var timer=System.Diagnostics.Stopwatch.StartNew();
                    bindFramebuffer(Framebuffer,framebuffer);
                    try
                    {
                        DeadSignalWglNative.glViewport(0,0,width,height);
                        depthMask(1);clearDepth(1);
                        DeadSignalWglNative.glClearColor(0,0,0,0);
                        DeadSignalWglNative.glClear(0x00004000|0x00000100);
                        DrawTriangles(camera,mining,true);
                        DrawMilliseconds=timer.Elapsed.TotalMilliseconds;
                        timer.Restart();
                        readPixels(0,0,width,height,0x80E1,0x1401,pixelPin.AddrOfPinnedObject());
                        ColorReadbacks++;
                        if(readDepth) readPixels(0,0,width,height,0x1902,Float,depthPin.AddrOfPinnedObject());
                        ReadbackMilliseconds=timer.Elapsed.TotalMilliseconds;
                    }
                    finally { bindFramebuffer(Framebuffer,0); }
                },out error);
                if(!ok) return Fail(error);
                // The offscreen projection is Y-flipped so GL readback is already top-first.
                if(readDepth) for(int i=0;i<depths.Length;i++) depths[i]=LinearDepth(depths[i]);
                Frames++;
                return true;
            }
            catch(Exception ex) { return Fail(ex.Message); }
        }

        internal void Compose(DeadSignalOpenGlFunctionLoader loader,SmpDirectFrame frame,DeadSignalOpenGlProductionFramePresenter presenter,int targetWidth,int targetHeight)
        {
            if(disposed || failed || forceFailure) throw new InvalidOperationException("SMP direct terrain unavailable or forced to fail.");
            if(program==null) Initialize(loader,frame.Tiles);
            PrepareGeometry(frame.Faces,frame.Camera,frame.Daylight,frame.TargetX,frame.TargetY,frame.TargetZ,frame.Target);
            Resize(targetWidth,targetHeight,null,null);
            UpdateLayer(loader,ref backgroundTexture,frame.Background,"SMP sky");
            UpdateLayer(loader,ref overlayTexture,frame.Overlay,"SMP transparent objects and HUD");
            bindFramebuffer(Framebuffer,framebuffer);
            try {
                DeadSignalWglNative.glViewport(0,0,width,height);
                disable(0x0C11);depthMask(1);clearDepth(1);
                DeadSignalWglNative.glClearColor(0,0,0,1);
                DeadSignalWglNative.glClear(0x00004000|0x00000100);
                presenter.RenderTexture(backgroundTexture.Id,width,height,new RectangleF(0,0,width,height),false,false,true,false);
                DrawTriangles(frame.Camera,frame.Mining,false);
                presenter.RenderTexture(overlayTexture.Id,width,height,new RectangleF(0,0,
                    (float)(frame.Overlay.Width*width/frame.Camera.Width),(float)(frame.Overlay.Height*height/frame.Camera.Height)),false,false,true,false);
                Frames++;
            }
            finally {bindFramebuffer(Framebuffer,0);}
        }

        private static void UpdateLayer(DeadSignalOpenGlFunctionLoader loader,ref DeadSignalOpenGlTexture texture,Bitmap bitmap,string label)
        {
            if(texture==null || texture.Width!=bitmap.Width || texture.Height!=bitmap.Height) {
                if(texture!=null) texture.Dispose();
                texture=new DeadSignalOpenGlTexture(loader,bitmap,label);
            } else texture.Update(bitmap);
        }

        private void DrawTriangles(SmpCamera camera,double mining,bool topFirst)
        {
            disable(0x0BE2);disable(0x0B44);disable(0x0C11);disable(0x0BD0);
            enable(0x0B71);depthFunc(0x0201);depthMask(1);
            program.Use();
            uniform4(rightUniform,(float)camera.Right.X,(float)camera.Right.Y,(float)camera.Right.Z,(float)(2*camera.Projection/camera.Width));
            uniform4(upUniform,(float)camera.Up.X,(float)camera.Up.Y,(float)camera.Up.Z,(float)((topFirst?-2:2)*camera.Projection/camera.Height));
            uniform4(forwardUniform,(float)camera.Forward.X,(float)camera.Forward.Y,(float)camera.Forward.Z,(float)SmpCamera.Near);
            uniform4(originUniform,(float)(camera.X-Math.Floor(camera.X)),(float)(camera.Y-Math.Floor(camera.Y)),
                (float)(camera.Z-Math.Floor(camera.Z)),(float)mining);
            activeTexture(0x84C0);atlas.Bind();
            enableAttribute(program.PositionLocation);enableAttribute(program.TexCoordLocation);
            if(retainedFrame) {
                uniform4(chunkUniform,(float)(meshCache.OriginX-camera.X),(float)(meshCache.OriginY-camera.Y),(float)(meshCache.OriginZ-camera.Z),0);
                DrawResidentGeometry();
            } else {
                uniform4(chunkUniform,0,0,0,0);
                DrawBuffer(buffer,vertices,VertexCount,true,0x88E0);
            }
            disableAttribute(program.PositionLocation);disableAttribute(program.TexCoordLocation);
            bindBuffer(ArrayBuffer,0);program.Stop();
        }

        private void DrawBuffer(int id,float[] data,int count,bool upload,uint usage)
        {
            bindBuffer(ArrayBuffer,id);
            if(upload) {
                int bytes=count*7*4;
                bufferData(ArrayBuffer,new IntPtr(bytes),data,usage);
                LastGeometryUploads++;GeometryUploads++;LastGeometryBytes+=bytes;GeometryBytes+=bytes;
            }
            attributePointer(program.PositionLocation,3,Float,0,28,IntPtr.Zero);
            attributePointer(program.TexCoordLocation,4,Float,0,28,new IntPtr(12));
            drawArrays(0x0004,0,count);
        }

        private void CountUpload(int bytes)
        {
            LastGeometryUploads++;GeometryUploads++;LastGeometryBytes+=bytes;GeometryBytes+=bytes;
        }

        private void DrawResidentGeometry()
        {
            if(residentBuffer==0) {
                genBuffers(1,out residentBuffer);genBuffers(1,out indexBuffer);
                bindBuffer(ArrayBuffer,residentBuffer);
                bufferAllocate(ArrayBuffer,new IntPtr(meshCache.Vertices.Length*4),IntPtr.Zero,0x88E8);
            } else bindBuffer(ArrayBuffer,residentBuffer);
            if(meshCache.DirtySlots.Count>0) {
                var pin=GCHandle.Alloc(meshCache.Vertices,GCHandleType.Pinned);
                try {
                    int i=0;
                    while(i<meshCache.DirtySlots.Count) {
                        int start=meshCache.DirtySlots[i],end=start;
                        // A few unchanged slots are cheaper than another driver call.
                        while(++i<meshCache.DirtySlots.Count && meshCache.DirtySlots[i]<=end+32) end=meshCache.DirtySlots[i];
                        int offset=start*SmpGpuMeshCache.FloatsPerFace*4;
                        int bytes=(end-start+1)*SmpGpuMeshCache.FloatsPerFace*4;
                        bufferSubData(ArrayBuffer,new IntPtr(offset),new IntPtr(bytes),IntPtr.Add(pin.AddrOfPinnedObject(),offset));
                        CountUpload(bytes);
                    }
                } finally {pin.Free();}
            }
            bindBuffer(0x8893,indexBuffer);
            if(meshCache.IndicesDirty) {
                indexData(0x8893,new IntPtr(meshCache.IndexCount*4),meshCache.Indices,0x88E0);
                CountUpload(meshCache.IndexCount*4);
            }
            attributePointer(program.PositionLocation,3,Float,0,28,IntPtr.Zero);
            attributePointer(program.TexCoordLocation,4,Float,0,28,new IntPtr(12));
            drawElements(0x0004,meshCache.IndexCount,0x1405,IntPtr.Zero);
            bindBuffer(0x8893,0);
        }

        private void PrepareGeometry(List<SmpVoxelFaceProjection> faces,SmpCamera camera,double daylight,
            int tx,int ty,int tz,bool target)
        {
            long started=System.Diagnostics.Stopwatch.GetTimestamp();
            LastGeometryUploads=0;LastGeometryBytes=0;
            if(RetainChunks && meshCache==null) meshCache=new SmpGpuMeshCache();
            retainedFrame=RetainChunks && meshCache.Prepare(faces,camera,daylight,tx,ty,tz,target);
            if(retainedFrame) VertexCount=meshCache.IndexCount;
            else BuildVertices(faces,camera,daylight,tx,ty,tz,target);
            GeometryPrepareMilliseconds=(System.Diagnostics.Stopwatch.GetTimestamp()-started)*1000.0/System.Diagnostics.Stopwatch.Frequency;
        }

        private static float LinearDepth(float depth)
        {
            return depth>=1 ? float.MaxValue : (float)(SmpCamera.Near/(1-depth));
        }

        private bool Fail(string error)
        {
            Error=error; failed=true;
            var status=context.Status;
            try { DeadSignalRendererSettings.ReportFallbackDiagnostic("smp_terrain",error,
                new DeadSignalOpenGlProductionPresentStatus { GlVendor=status.Vendor,GlRenderer=status.Renderer,
                    GlVersion=status.Version,Error=error,FrameWidth=width,FrameHeight=height }); } catch { }
            Dispose();
            return false;
        }

        private void BuildVertices(List<SmpVoxelFaceProjection> faces,SmpCamera camera,double daylight,
            int tx,int ty,int tz,bool target)
        {
            int needed=faces.Count*6*7;
            if(vertices.Length<needed) vertices=new float[Math.Max(needed,vertices.Length*2)];
            int at=0;
            for(int i=faces.Count-1;i>=0;i--)
            {
                var face=faces[i]; double[] v=face.WorldVertices;
                float tile=SmpVoxelRaster.Tile(face.BlockId,face.Top);
                float shade=Math.Max(0,Math.Min(8,(int)Math.Round((face.Light*daylight-0.20)*10)));
                float selected=target && face.WorldX==tx && face.WorldY==ty && face.WorldZ==tz ? 1 : 0;
                for(int n=0;n<6;n++)
                {
                    int k=(n<3?n:n==3?0:n==4?2:3)*3;
                    vertices[at++]=(float)(v[k]-camera.X);
                    vertices[at++]=(float)(v[k+1]-camera.Y);
                    vertices[at++]=(float)(v[k+2]-camera.Z);
                    vertices[at++]=tile; vertices[at++]=shade; vertices[at++]=face.Axis; vertices[at++]=selected;
                }
            }
            VertexCount=at/7;
        }

        private void Initialize(DeadSignalOpenGlFunctionLoader loader,int[][] tiles)
        {
            api=loader;
            genBuffers=api.GetDelegate<GenObjects>("glGenBuffers"); genTextures=api.GetDelegate<GenObjects>("glGenTextures");
            genFramebuffers=api.GetDelegate<GenObjects>("glGenFramebuffers"); genRenderbuffers=api.GetDelegate<GenObjects>("glGenRenderbuffers");
            deleteBuffers=api.GetDelegate<DeleteObjects>("glDeleteBuffers"); deleteTextures=api.GetDelegate<DeleteObjects>("glDeleteTextures");
            deleteFramebuffers=api.GetDelegate<DeleteObjects>("glDeleteFramebuffers"); deleteRenderbuffers=api.GetDelegate<DeleteObjects>("glDeleteRenderbuffers");
            bindBuffer=api.GetDelegate<BindObject>("glBindBuffer"); bindTexture=api.GetDelegate<BindObject>("glBindTexture");
            bindFramebuffer=api.GetDelegate<BindObject>("glBindFramebuffer"); bindRenderbuffer=api.GetDelegate<BindObject>("glBindRenderbuffer");
            bufferData=api.GetDelegate<BufferData>("glBufferData"); textureImage=api.GetDelegate<TextureImage>("glTexImage2D");
            bufferAllocate=api.GetDelegate<BufferDataPointer>("glBufferData");
            bufferSubData=api.GetDelegate<BufferSubData>("glBufferSubData");
            indexData=api.GetDelegate<IndexData>("glBufferData");
            drawElements=api.GetDelegate<DrawElements>("glDrawElements");
            textureParameter=api.GetDelegate<TextureParameter>("glTexParameteri"); attachTexture=api.GetDelegate<AttachTexture>("glFramebufferTexture2D");
            attachRenderbuffer=api.GetDelegate<AttachRenderbuffer>("glFramebufferRenderbuffer");
            renderbufferStorage=api.GetDelegate<RenderbufferStorage>("glRenderbufferStorage");
            checkFramebuffer=api.GetDelegate<CheckFramebuffer>("glCheckFramebufferStatus");
            enable=api.GetDelegate<Capability>("glEnable"); disable=api.GetDelegate<Capability>("glDisable");
            activeTexture=api.GetDelegate<Capability>("glActiveTexture"); depthFunc=api.GetDelegate<Capability>("glDepthFunc");
            depthMask=api.GetDelegate<DepthMask>("glDepthMask"); clearDepth=api.GetDelegate<ClearDepth>("glClearDepth");
            enableAttribute=api.GetDelegate<AttributeArray>("glEnableVertexAttribArray"); disableAttribute=api.GetDelegate<AttributeArray>("glDisableVertexAttribArray");
            attributePointer=api.GetDelegate<AttributePointer>("glVertexAttribPointer"); drawArrays=api.GetDelegate<DrawArrays>("glDrawArrays");
            getUniform=api.GetDelegate<GetUniform>("glGetUniformLocation"); uniform4=api.GetDelegate<Uniform4>("glUniform4f");
            readPixels=api.GetDelegate<ReadPixels>("glReadPixels");

            program=new DeadSignalOpenGlShaderProgram(api,VertexSource,FragmentSource);
            rightUniform=getUniform(program.Id,"uRight"); upUniform=getUniform(program.Id,"uUp");
            forwardUniform=getUniform(program.Id,"uForward"); originUniform=getUniform(program.Id,"uOrigin");
            chunkUniform=getUniform(program.Id,"uChunk");
            if(rightUniform<0 || upUniform<0 || forwardUniform<0 || originUniform<0 || chunkUniform<0)
                throw new InvalidOperationException("SMP terrain camera uniforms are missing.");
            using(var bitmap=new Bitmap(1024,576,PixelFormat.Format32bppArgb))
            {
                int[] packed=new int[1024*576];
                for(int tile=0;tile<16;tile++) for(int shade=0;shade<9;shade++)
                    for(int y=0;y<64;y++) Array.Copy(tiles[tile*9+shade],y*64,packed,(shade*64+y)*1024+tile*64,64);
                var bits=bitmap.LockBits(new Rectangle(0,0,1024,576),ImageLockMode.WriteOnly,PixelFormat.Format32bppArgb);
                try { Marshal.Copy(packed,0,bits.Scan0,packed.Length); } finally { bitmap.UnlockBits(bits); }
                atlas=new DeadSignalOpenGlTexture(api,bitmap,"SMP terrain materials");
            }
            genBuffers(1,out buffer); genTextures(1,out colorTexture);
            genFramebuffers(1,out framebuffer); genRenderbuffers(1,out depthBuffer);
            if(context!=null) Device=context.Status.Vendor+" / "+context.Status.Renderer+" / "+context.Status.Version;
        }

        private void Resize(int w,int h,int[] pixels,float[] depths)
        {
            if(w!=width || h!=height)
            {
                bindTexture(Texture2D,colorTexture);
                textureParameter(Texture2D,0x2801,0x2600); textureParameter(Texture2D,0x2800,0x2600);
                textureImage(Texture2D,0,0x8058,w,h,0,0x80E1,0x1401,IntPtr.Zero);
                bindRenderbuffer(Renderbuffer,depthBuffer); renderbufferStorage(Renderbuffer,0x81A6,w,h);
                bindFramebuffer(Framebuffer,framebuffer);
                attachTexture(Framebuffer,ColorAttachment,Texture2D,colorTexture,0);
                attachRenderbuffer(Framebuffer,DepthAttachment,Renderbuffer,depthBuffer);
                uint status=checkFramebuffer(Framebuffer);
                bindFramebuffer(Framebuffer,0);
                if(status!=0x8CD5) throw new InvalidOperationException("SMP terrain framebuffer incomplete: "+status.ToString("X"));
                width=w; height=h;
            }
            if(pixels!=null && depths!=null && (!ReferenceEquals(pinnedPixels,pixels) || !ReferenceEquals(pinnedDepths,depths)))
            {
                FreePins();
                pixelPin=GCHandle.Alloc(pixels,GCHandleType.Pinned); pinnedPixels=pixels;
                depthPin=GCHandle.Alloc(depths,GCHandleType.Pinned); pinnedDepths=depths;
            }
        }

        private void FreePins()
        {
            if(pixelPin.IsAllocated) pixelPin.Free();
            if(depthPin.IsAllocated) depthPin.Free();
            pinnedPixels=null; pinnedDepths=null;
        }

        private void ReleaseObjects()
        {
            if(meshCache!=null) meshCache.Clear();
            if(residentBuffer!=0) deleteBuffers(1,ref residentBuffer);
            if(indexBuffer!=0) deleteBuffers(1,ref indexBuffer);
            if(buffer!=0) deleteBuffers(1,ref buffer);
            if(framebuffer!=0) deleteFramebuffers(1,ref framebuffer);
            if(depthBuffer!=0) deleteRenderbuffers(1,ref depthBuffer);
            if(colorTexture!=0) deleteTextures(1,ref colorTexture);
            if(atlas!=null) atlas.Dispose();
            if(backgroundTexture!=null) backgroundTexture.Dispose();
            if(overlayTexture!=null) overlayTexture.Dispose();
            if(program!=null) program.Dispose();
        }

        public void Dispose()
        {
            if(disposed) return;
            disposed=true;
            string ignored;
            if(api!=null) {
                if(context==null) ReleaseObjects();
                else context.RunWithCurrent(delegate(DeadSignalOpenGlFunctionLoader unused) {ReleaseObjects();},out ignored);
            }
            FreePins();
            if(context!=null) context.Dispose();
            if(surface!=null) surface.Dispose();
        }

        private sealed class TerrainSurface : Control
        {
            protected override CreateParams CreateParams
            {
                get { var p=base.CreateParams; p.ClassStyle|=0x20; return p; }
            }
        }

        private const string VertexSource=@"#version 120
attribute vec3 aPosition;
attribute vec4 aTexCoord;
uniform vec4 uRight, uUp, uForward, uOrigin, uChunk;
varying vec3 vWorld;
varying vec4 vMaterial;
void main() {
    vec3 relative=aPosition+uChunk.xyz;
    float z=dot(relative,uForward.xyz);
    gl_Position=vec4(dot(relative,uRight.xyz)*uRight.w,dot(relative,uUp.xyz)*uUp.w,z-2.0*uForward.w,z);
    vWorld=relative+uOrigin.xyz;
    vMaterial=aTexCoord;
}";
        private const string FragmentSource=@"#version 120
uniform sampler2D uTexture;
uniform vec4 uOrigin;
varying vec3 vWorld;
varying vec4 vMaterial;
void main() {
    float u=fract(vMaterial.z<0.5 ? vWorld.z : vWorld.x);
    float v=fract(vMaterial.z>0.5 && vMaterial.z<1.5 ? vWorld.z : -vWorld.y);
    vec2 uv=vec2((vMaterial.x*64.0+floor(u*64.0)+0.5)/1024.0,
                 (vMaterial.y*64.0+floor(v*64.0)+0.5)/576.0);
    vec4 color=texture2D(uTexture,uv);
    if(vMaterial.w>0.5) {
        if(u<0.025 || u>0.975 || v<0.025 || v>0.975) color=vec4(246.0,223.0,154.0,255.0)/255.0;
        else if(uOrigin.w>0.0 && (abs(u-v)<0.012 || (uOrigin.w>0.35 && abs(u+v-1.0)<0.014) ||
            (uOrigin.w>0.65 && abs(u-0.5-0.12*sin(v*20.0))<0.015))) color=vec4(33.0,29.0,25.0,255.0)/255.0;
    }
    gl_FragColor=color;
}";

        [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate void GenObjects(int count,out int value);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate void DeleteObjects(int count,ref int value);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate void BindObject(uint target,int value);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate void BufferData(uint target,IntPtr size,float[] data,uint usage);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate void BufferDataPointer(uint target,IntPtr size,IntPtr data,uint usage);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate void BufferSubData(uint target,IntPtr offset,IntPtr size,IntPtr data);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate void IndexData(uint target,IntPtr size,int[] data,uint usage);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate void DrawElements(uint mode,int count,uint type,IntPtr indices);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate void TextureImage(uint target,int level,int format,int w,int h,int border,uint sourceFormat,uint type,IntPtr data);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate void TextureParameter(uint target,uint name,int value);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate void AttachTexture(uint target,uint attachment,uint textureTarget,int texture,int level);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate void AttachRenderbuffer(uint target,uint attachment,uint bufferTarget,int buffer);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate void RenderbufferStorage(uint target,uint format,int w,int h);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate uint CheckFramebuffer(uint target);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate void Capability(uint value);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate void DepthMask(byte value);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate void ClearDepth(double value);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate void AttributeArray(int index);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate void AttributePointer(int index,int size,uint type,byte normalized,int stride,IntPtr offset);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate void DrawArrays(uint mode,int first,int count);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate int GetUniform(int program,string name);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate void Uniform4(int location,float x,float y,float z,float w);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate void ReadPixels(int x,int y,int w,int h,uint format,uint type,IntPtr pixels);
    }
}
