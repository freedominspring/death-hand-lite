using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace DeadSignalNative
{
    internal sealed class DeadSignalOpenGlCastleVertex
    {
        public readonly float X;
        public readonly float Y;
        public readonly float U;
        public readonly float V;
        public readonly Color Color;

        public DeadSignalOpenGlCastleVertex(float x, float y, float u, float v, Color color)
        {
            X = x;
            Y = y;
            U = u;
            V = v;
            Color = color;
        }
    }

    internal sealed class DeadSignalOpenGlCastleBatchRenderer : IDisposable
    {
        private const uint GL_TEXTURE_2D = DeadSignalOpenGlTexture.GL_TEXTURE_2D;
        private const uint GL_RGBA = DeadSignalOpenGlTexture.GL_RGBA;
        private const uint GL_UNSIGNED_BYTE = DeadSignalOpenGlTexture.GL_UNSIGNED_BYTE;
        private const uint GL_BLEND = 0x0BE2;
        private const uint GL_DEPTH_TEST = 0x0B71;
        private const uint GL_SRC_ALPHA = 0x0302;
        private const uint GL_ONE_MINUS_SRC_ALPHA = 0x0303;
        private const uint GL_ARRAY_BUFFER = 0x8892;
        private const uint GL_DYNAMIC_DRAW = 0x88E8;
        private const uint GL_FLOAT = 0x1406;
        private const uint GL_TRIANGLES = 0x0004;
        private const uint GL_TEXTURE0 = 0x84C0;
        private static readonly IntPtr TexCoordOffset = new IntPtr(8);
        private static readonly IntPtr ColorOffset = new IntPtr(16);

        private readonly DeadSignalOpenGlShaderProgram program;
        private readonly int colorLocation;
        private readonly GlGenBuffersDelegate glGenBuffers;
        private readonly GlDeleteBuffersDelegate glDeleteBuffers;
        private readonly GlBindBufferDelegate glBindBuffer;
        private readonly GlBufferDataDelegate glBufferData;
        private readonly GlEnableVertexAttribArrayDelegate glEnableVertexAttribArray;
        private readonly GlDisableVertexAttribArrayDelegate glDisableVertexAttribArray;
        private readonly GlVertexAttribPointerDelegate glVertexAttribPointer;
        private readonly GlDrawArraysDelegate glDrawArrays;
        private readonly GlActiveTextureDelegate glActiveTexture;
        private readonly GlBindTextureDelegate glBindTexture;
        private readonly GlEnableDelegate glEnable;
        private readonly GlDisableDelegate glDisable;
        private readonly GlBlendFuncDelegate glBlendFunc;
        private readonly GlReadPixelsDelegate glReadPixels;
        private int vertexBuffer;

        public int VertexBufferId { get { return vertexBuffer; } }
        public int ProgramId { get { return program != null ? program.Id : 0; } }
        public int LastTriangleCount;
        public int LastVertexCount;
        public int LastFrameBufferUploads;

        public DeadSignalOpenGlCastleBatchRenderer(DeadSignalOpenGlFunctionLoader loader)
        {
            if (loader == null) throw new ArgumentNullException("loader");
            program = new DeadSignalOpenGlShaderProgram(loader, VertexShaderSource, FragmentShaderSource);
            colorLocation = program.GetAttributeLocation("aColor");
            if (colorLocation < 0) throw new InvalidOperationException("OpenGL castle shader color attribute lookup failed.");

            glGenBuffers = loader.GetDelegate<GlGenBuffersDelegate>("glGenBuffers");
            glDeleteBuffers = loader.GetDelegate<GlDeleteBuffersDelegate>("glDeleteBuffers");
            glBindBuffer = loader.GetDelegate<GlBindBufferDelegate>("glBindBuffer");
            glBufferData = loader.GetDelegate<GlBufferDataDelegate>("glBufferData");
            glEnableVertexAttribArray = loader.GetDelegate<GlEnableVertexAttribArrayDelegate>("glEnableVertexAttribArray");
            glDisableVertexAttribArray = loader.GetDelegate<GlDisableVertexAttribArrayDelegate>("glDisableVertexAttribArray");
            glVertexAttribPointer = loader.GetDelegate<GlVertexAttribPointerDelegate>("glVertexAttribPointer");
            glDrawArrays = loader.GetDelegate<GlDrawArraysDelegate>("glDrawArrays");
            glActiveTexture = loader.GetDelegate<GlActiveTextureDelegate>("glActiveTexture");
            glBindTexture = loader.GetDelegate<GlBindTextureDelegate>("glBindTexture");
            glEnable = loader.GetDelegate<GlEnableDelegate>("glEnable");
            glDisable = loader.GetDelegate<GlDisableDelegate>("glDisable");
            glBlendFunc = loader.GetDelegate<GlBlendFuncDelegate>("glBlendFunc");
            glReadPixels = loader.GetDelegate<GlReadPixelsDelegate>("glReadPixels");

            int[] buffers = new int[1];
            glGenBuffers(1, buffers);
            vertexBuffer = buffers[0];
            if (vertexBuffer == 0) throw new InvalidOperationException("glGenBuffers returned buffer id 0.");
        }

        public void RenderBatch(DeadSignalOpenGlTexture texture, IList<DeadSignalOpenGlCastleVertex> vertices)
        {
            if (texture == null) throw new ArgumentNullException("texture");
            if (vertices == null) throw new ArgumentNullException("vertices");
            if (vertices.Count == 0) return;

            float[] packed = new float[vertices.Count * 8];
            int cursor = 0;
            for (int i = 0; i < vertices.Count; i++)
            {
                DeadSignalOpenGlCastleVertex v = vertices[i];
                packed[cursor++] = v.X;
                packed[cursor++] = v.Y;
                packed[cursor++] = v.U;
                packed[cursor++] = v.V;
                packed[cursor++] = v.Color.R / 255f;
                packed[cursor++] = v.Color.G / 255f;
                packed[cursor++] = v.Color.B / 255f;
                packed[cursor++] = v.Color.A / 255f;
            }

            LastVertexCount = vertices.Count;
            LastTriangleCount = vertices.Count / 3;
            LastFrameBufferUploads = 0;

            glDisable(GL_DEPTH_TEST);
            glEnable(GL_BLEND);
            glBlendFunc(GL_SRC_ALPHA, GL_ONE_MINUS_SRC_ALPHA);
            glActiveTexture(GL_TEXTURE0);
            glBindTexture(GL_TEXTURE_2D, texture.Id);
            program.Use();
            glBindBuffer(GL_ARRAY_BUFFER, vertexBuffer);
            glBufferData(GL_ARRAY_BUFFER, new IntPtr(packed.Length * sizeof(float)), packed, GL_DYNAMIC_DRAW);
            LastFrameBufferUploads++;
            glEnableVertexAttribArray(program.PositionLocation);
            glEnableVertexAttribArray(program.TexCoordLocation);
            glEnableVertexAttribArray(colorLocation);
            glVertexAttribPointer(program.PositionLocation, 2, GL_FLOAT, false, 32, IntPtr.Zero);
            glVertexAttribPointer(program.TexCoordLocation, 2, GL_FLOAT, false, 32, TexCoordOffset);
            glVertexAttribPointer(colorLocation, 4, GL_FLOAT, false, 32, ColorOffset);
            glDrawArrays(GL_TRIANGLES, 0, LastVertexCount);
            glDisableVertexAttribArray(program.PositionLocation);
            glDisableVertexAttribArray(program.TexCoordLocation);
            glDisableVertexAttribArray(colorLocation);
            glBindBuffer(GL_ARRAY_BUFFER, 0);
            program.Stop();
            glBindTexture(GL_TEXTURE_2D, 0);
        }

        public Bitmap ReadFrame(int width, int height)
        {
            width = Math.Max(1, width);
            height = Math.Max(1, height);
            byte[] rgba = new byte[width * height * 4];
            glReadPixels(0, 0, width, height, GL_RGBA, GL_UNSIGNED_BYTE, rgba);
            Bitmap bitmap = new Bitmap(width, height, PixelFormat.Format32bppArgb);
            BitmapData data = null;
            try
            {
                data = bitmap.LockBits(new Rectangle(0, 0, width, height), ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
                int stridePixels = Math.Abs(data.Stride) / 4;
                int[] pixels = new int[stridePixels * height];
                int o = 0;
                for (int sourceY = 0; sourceY < height; sourceY++)
                {
                    int y = height - 1 - sourceY;
                    int row = y * stridePixels;
                    for (int x = 0; x < width; x++)
                    {
                        int r = rgba[o++];
                        int g = rgba[o++];
                        int b = rgba[o++];
                        int a = rgba[o++];
                        pixels[row + x] = (a << 24) | (r << 16) | (g << 8) | b;
                    }
                }
                for (int y = 0; y < height; y++)
                {
                    IntPtr target = data.Stride >= 0
                        ? IntPtr.Add(data.Scan0, y * data.Stride)
                        : IntPtr.Add(data.Scan0, (height - 1 - y) * -data.Stride);
                    Marshal.Copy(pixels, y * stridePixels, target, width);
                }
            }
            finally
            {
                if (data != null) bitmap.UnlockBits(data);
            }
            return bitmap;
        }

        public void Dispose()
        {
            if (vertexBuffer != 0 && glDeleteBuffers != null)
            {
                int[] buffers = new int[] { vertexBuffer };
                glDeleteBuffers(1, buffers);
                vertexBuffer = 0;
            }
            if (program != null) program.Dispose();
        }

        private const string VertexShaderSource =
            "#version 120\n" +
            "attribute vec2 aPosition;\n" +
            "attribute vec2 aTexCoord;\n" +
            "attribute vec4 aColor;\n" +
            "varying vec2 vTexCoord;\n" +
            "varying vec4 vColor;\n" +
            "void main() {\n" +
            "  gl_Position = vec4(aPosition, 0.0, 1.0);\n" +
            "  vTexCoord = aTexCoord;\n" +
            "  vColor = aColor;\n" +
            "}\n";

        private const string FragmentShaderSource =
            "#version 120\n" +
            "uniform sampler2D uTexture;\n" +
            "varying vec2 vTexCoord;\n" +
            "varying vec4 vColor;\n" +
            "void main() {\n" +
            "  gl_FragColor = texture2D(uTexture, vTexCoord) * vColor;\n" +
            "}\n";

        [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate void GlGenBuffersDelegate(int n, int[] buffers);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate void GlDeleteBuffersDelegate(int n, int[] buffers);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate void GlBindBufferDelegate(uint target, int buffer);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate void GlBufferDataDelegate(uint target, IntPtr size, float[] data, uint usage);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate void GlEnableVertexAttribArrayDelegate(int index);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate void GlDisableVertexAttribArrayDelegate(int index);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate void GlVertexAttribPointerDelegate(int index, int size, uint type, bool normalized, int stride, IntPtr pointer);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate void GlDrawArraysDelegate(uint mode, int first, int count);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate void GlActiveTextureDelegate(uint texture);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate void GlBindTextureDelegate(uint target, int texture);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate void GlEnableDelegate(uint cap);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate void GlDisableDelegate(uint cap);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate void GlBlendFuncDelegate(uint sfactor, uint dfactor);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate void GlReadPixelsDelegate(int x, int y, int width, int height, uint format, uint type, byte[] pixels);
    }

    internal sealed class DeadSignalOpenGlCastleProbeFrame
    {
        public readonly Bitmap Frame;
        public readonly GpuCastleScene Scene;
        public readonly int TextureId;
        public readonly int ProgramId;
        public readonly int VertexBufferId;
        public readonly int TriangleCount;
        public readonly int VertexCount;
        public readonly int BufferUploads;
        public readonly int BackgroundTriangles;
        public readonly int MeshTriangles;

        public DeadSignalOpenGlCastleProbeFrame(Bitmap frame, GpuCastleScene scene, int textureId, int programId, int vertexBufferId, int triangleCount, int vertexCount, int bufferUploads, int backgroundTriangles, int meshTriangles)
        {
            Frame = frame;
            Scene = scene;
            TextureId = textureId;
            ProgramId = programId;
            VertexBufferId = vertexBufferId;
            TriangleCount = triangleCount;
            VertexCount = vertexCount;
            BufferUploads = bufferUploads;
            BackgroundTriangles = backgroundTriangles;
            MeshTriangles = meshTriangles;
        }
    }

    internal sealed class DeadSignalOpenGlCastleGeometryProbeControl : Control
    {
        private const int TextureCell = 256;
        private const double NearPlane = 0.55;
        private readonly NativeAssets assets;
        private DeadSignalOpenGlContext context;
        private DeadSignalOpenGlTexture texture;
        private DeadSignalOpenGlCastleBatchRenderer renderer;
        private Bitmap uploadAtlas;
        private RectangleF whiteSource;

        public bool VSync = true;
        public string Error = "";

        public DeadSignalOpenGlCastleGeometryProbeControl(NativeAssets assets)
        {
            if (assets == null) throw new ArgumentNullException("assets");
            this.assets = assets;
            SetStyle(ControlStyles.Opaque | ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint, true);
            BackColor = Color.Black;
        }

        public DeadSignalOpenGlStatus Status
        {
            get { return context != null ? context.Status : new DeadSignalOpenGlStatus(); }
        }

        public bool RequiredTexturesOk
        {
            get
            {
                return assets.Has("castleStoneTexture") &&
                    assets.Has("castleRoofTexture") &&
                    assets.Has("castleGateTexture");
            }
        }

        public DeadSignalOpenGlCastleProbeFrame CaptureFrame(GpuCastleProbeScenario scenario)
        {
            if (IsDisposed || !IsHandleCreated || Width <= 0 || Height <= 0) throw new InvalidOperationException("OpenGL castle probe control is not ready.");
            if (context == null) context = new DeadSignalOpenGlContext(this);
            DeadSignalOpenGlCastleProbeFrame frame = null;
            string renderError;
            bool ok = context.Render(Color.FromArgb(3, 5, 9), VSync, delegate(DeadSignalOpenGlFunctionLoader loader, int width, int height)
            {
                if (uploadAtlas == null)
                {
                    uploadAtlas = BuildTextureAtlas(assets, out whiteSource);
                }
                if (texture == null)
                {
                    texture = new DeadSignalOpenGlTexture(loader, uploadAtlas, "colditz_castle_mesh_atlas");
                }
                if (renderer == null)
                {
                    renderer = new DeadSignalOpenGlCastleBatchRenderer(loader);
                }

                GpuCastleScene scene = GpuCastleScene.Build(CameraForScenario(scenario), width, height, scenario);
                int backgroundTriangles;
                int meshTriangles;
                List<DeadSignalOpenGlCastleVertex> vertices = BuildVertices(scene, width, height, whiteSource, texture.Width, texture.Height, out backgroundTriangles, out meshTriangles);
                renderer.RenderBatch(texture, vertices);
                Bitmap bitmap = renderer.ReadFrame(width, height);
                frame = new DeadSignalOpenGlCastleProbeFrame(bitmap, scene, texture.Id, renderer.ProgramId, renderer.VertexBufferId, renderer.LastTriangleCount, renderer.LastVertexCount, renderer.LastFrameBufferUploads, backgroundTriangles, meshTriangles);
            }, out renderError);
            Error = renderError;
            if (!ok) throw new InvalidOperationException("OpenGL Colditz castle geometry pass render failed: " + renderError);
            if (frame == null || frame.Frame == null) throw new InvalidOperationException("OpenGL Colditz castle geometry pass did not produce a frame.");
            return frame;
        }

        protected override void OnHandleDestroyed(EventArgs e)
        {
            ReleaseContext();
            base.OnHandleDestroyed(e);
        }

        protected override void Dispose(bool disposing)
        {
            ReleaseContext();
            base.Dispose(disposing);
        }

        private void ReleaseContext()
        {
            if (context != null && (renderer != null || texture != null))
            {
                string cleanupError;
                context.RunWithCurrent(delegate(DeadSignalOpenGlFunctionLoader loader)
                {
                    if (renderer != null)
                    {
                        renderer.Dispose();
                        renderer = null;
                    }
                    if (texture != null)
                    {
                        texture.Dispose();
                        texture = null;
                    }
                }, out cleanupError);
            }
            if (uploadAtlas != null)
            {
                uploadAtlas.Dispose();
                uploadAtlas = null;
            }
            if (context != null)
            {
                context.Dispose();
                context = null;
            }
        }

        private static List<DeadSignalOpenGlCastleVertex> BuildVertices(GpuCastleScene scene, int width, int height, RectangleF whiteSource, int atlasWidth, int atlasHeight, out int backgroundTriangles, out int meshTriangles)
        {
            List<DeadSignalOpenGlCastleVertex> vertices = new List<DeadSignalOpenGlCastleVertex>(Math.Max(256, scene.Segments.Count * 6 + 18));
            backgroundTriangles = 0;
            meshTriangles = 0;

            AddScreenQuad(vertices, 0, 0, width, height * 0.58f, whiteSource, atlasWidth, atlasHeight, width, height, Color.FromArgb(255, 27, 39, 58), Color.FromArgb(255, 27, 39, 58), Color.FromArgb(255, 11, 17, 28), Color.FromArgb(255, 11, 17, 28));
            backgroundTriangles += 2;
            AddScreenQuad(vertices, 0, height * 0.58f, width, height * 0.42f, whiteSource, atlasWidth, atlasHeight, width, height, Color.FromArgb(255, 23, 26, 25), Color.FromArgb(255, 23, 26, 25), Color.FromArgb(255, 4, 5, 5), Color.FromArgb(255, 4, 5, 5));
            backgroundTriangles += 2;
            float moonSize = Math.Max(18f, Math.Min(width, height) * 0.04f);
            AddScreenQuad(vertices, width * 0.77f - moonSize * 0.5f, height * 0.14f - moonSize * 0.5f, moonSize, moonSize, whiteSource, atlasWidth, atlasHeight, width, height, Color.FromArgb(255, 176, 187, 194), Color.FromArgb(255, 176, 187, 194), Color.FromArgb(255, 88, 99, 112), Color.FromArgb(255, 88, 99, 112));
            backgroundTriangles += 2;

            for (int i = 0; i < scene.Segments.Count; i++)
            {
                GpuCastleSegment segment = scene.Segments[i];
                if (!segment.Visible) continue;
                DeadSignalOpenGlCastleVertex[] quad;
                if (!ProjectSegment(scene.Camera, segment, width, height, atlasWidth, atlasHeight, out quad)) continue;
                vertices.Add(quad[0]);
                vertices.Add(quad[1]);
                vertices.Add(quad[2]);
                vertices.Add(quad[0]);
                vertices.Add(quad[2]);
                vertices.Add(quad[3]);
                meshTriangles += 2;
            }

            return vertices;
        }

        private static bool ProjectSegment(GpuCastleCamera camera, GpuCastleSegment segment, int width, int height, int atlasWidth, int atlasHeight, out DeadSignalOpenGlCastleVertex[] vertices)
        {
            vertices = null;
            ProjectedCastlePoint p0;
            ProjectedCastlePoint p1;
            ProjectedCastlePoint p2;
            ProjectedCastlePoint p3;
            if (!Project(camera, segment.X0, segment.Y0, segment.Z0, width, height, out p0)) return false;
            if (!Project(camera, segment.X1, segment.Y1, segment.Z1, width, height, out p1)) return false;
            if (!Project(camera, segment.X2, segment.Y2, segment.Z2, width, height, out p2)) return false;
            if (!Project(camera, segment.X3, segment.Y3, segment.Z3, width, height, out p3)) return false;
            if (!QuadOnScreen(p0, p1, p2, p3, width, height)) return false;

            float shade = (float)segment.Shade;
            if (segment.LodLevel == 1) shade *= 0.92f;
            if (segment.LodLevel == 2) shade *= 0.84f;
            int c = Math.Max(0, Math.Min(255, (int)Math.Round(shade * 255.0)));
            int alpha = Math.Max(0, Math.Min(255, (int)Math.Round(segment.Alpha * 255.0)));
            Color color = Color.FromArgb(alpha, c, c, c);
            RectangleF tex = TextureCellRect(segment.TextureIndex);
            float u0 = (tex.Left + 1f) / atlasWidth;
            float u1 = (tex.Right - 1f) / atlasWidth;
            float v0 = (tex.Top + 1f) / atlasHeight;
            float v1 = (tex.Bottom - 1f) / atlasHeight;
            vertices = new DeadSignalOpenGlCastleVertex[]
            {
                new DeadSignalOpenGlCastleVertex(p0.NdcX, p0.NdcY, u0, v1, color),
                new DeadSignalOpenGlCastleVertex(p1.NdcX, p1.NdcY, u1, v1, color),
                new DeadSignalOpenGlCastleVertex(p2.NdcX, p2.NdcY, u1, v0, color),
                new DeadSignalOpenGlCastleVertex(p3.NdcX, p3.NdcY, u0, v0, color)
            };
            return true;
        }

        private static bool Project(GpuCastleCamera camera, double x, double y, double z, int width, int height, out ProjectedCastlePoint point)
        {
            point = new ProjectedCastlePoint();
            GpuCastleCameraPoint p = GpuCastleScene.ToCamera(camera, x, y, z);
            if (p.Forward <= NearPlane) return false;
            double tanHalf = Math.Tan(camera.Fov * 0.5);
            if (tanHalf <= 0.00001) return false;
            double ndcX = (p.Side / p.Forward) / tanHalf;
            double ndcY = (p.Up / p.Forward) / tanHalf;
            if (double.IsNaN(ndcX) || double.IsInfinity(ndcX) || double.IsNaN(ndcY) || double.IsInfinity(ndcY)) return false;
            point.NdcX = (float)Math.Max(-2.5, Math.Min(2.5, ndcX));
            point.NdcY = (float)Math.Max(-2.5, Math.Min(2.5, ndcY));
            point.ScreenX = (float)(width * 0.5 + point.NdcX * width * 0.5);
            point.ScreenY = (float)(height * 0.5 - point.NdcY * height * 0.5);
            return true;
        }

        private static bool QuadOnScreen(ProjectedCastlePoint a, ProjectedCastlePoint b, ProjectedCastlePoint c, ProjectedCastlePoint d, int width, int height)
        {
            float minX = Math.Min(Math.Min(a.ScreenX, b.ScreenX), Math.Min(c.ScreenX, d.ScreenX));
            float maxX = Math.Max(Math.Max(a.ScreenX, b.ScreenX), Math.Max(c.ScreenX, d.ScreenX));
            float minY = Math.Min(Math.Min(a.ScreenY, b.ScreenY), Math.Min(c.ScreenY, d.ScreenY));
            float maxY = Math.Max(Math.Max(a.ScreenY, b.ScreenY), Math.Max(c.ScreenY, d.ScreenY));
            return maxX >= -width * 0.35f && minX <= width * 1.35f && maxY >= -height * 0.35f && minY <= height * 1.35f;
        }

        private static void AddScreenQuad(List<DeadSignalOpenGlCastleVertex> vertices, float x, float y, float w, float h, RectangleF src, int atlasWidth, int atlasHeight, int viewportWidth, int viewportHeight, Color topLeft, Color topRight, Color bottomRight, Color bottomLeft)
        {
            float safeW = Math.Max(1f, viewportWidth);
            float safeH = Math.Max(1f, viewportHeight);
            float x0 = x / safeW * 2f - 1f;
            float x1 = (x + w) / safeW * 2f - 1f;
            float y0 = 1f - y / safeH * 2f;
            float y1 = 1f - (y + h) / safeH * 2f;
            float u0 = (src.Left + 0.5f) / atlasWidth;
            float u1 = (src.Right - 0.5f) / atlasWidth;
            float v0 = (src.Top + 0.5f) / atlasHeight;
            float v1 = (src.Bottom - 0.5f) / atlasHeight;
            vertices.Add(new DeadSignalOpenGlCastleVertex(x0, y0, u0, v0, topLeft));
            vertices.Add(new DeadSignalOpenGlCastleVertex(x1, y0, u1, v0, topRight));
            vertices.Add(new DeadSignalOpenGlCastleVertex(x1, y1, u1, v1, bottomRight));
            vertices.Add(new DeadSignalOpenGlCastleVertex(x0, y0, u0, v0, topLeft));
            vertices.Add(new DeadSignalOpenGlCastleVertex(x1, y1, u1, v1, bottomRight));
            vertices.Add(new DeadSignalOpenGlCastleVertex(x0, y1, u0, v1, bottomLeft));
        }

        private static RectangleF TextureCellRect(int index)
        {
            int safe = Math.Max(0, Math.Min(2, index));
            return new RectangleF(safe * TextureCell, 0, TextureCell, TextureCell);
        }

        private static Bitmap BuildTextureAtlas(NativeAssets assets, out RectangleF whiteSource)
        {
            Bitmap atlas = new Bitmap(TextureCell * 3 + 4, TextureCell, PixelFormat.Format32bppArgb);
            using (Graphics g = Graphics.FromImage(atlas))
            {
                g.CompositingMode = CompositingMode.SourceCopy;
                g.Clear(Color.Transparent);
                g.CompositingMode = CompositingMode.SourceOver;
                g.SmoothingMode = SmoothingMode.None;
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                DrawTextureCell(g, 0, assets["castleStoneTexture"], Color.FromArgb(118, 116, 102), Color.FromArgb(43, 49, 59), false);
                DrawTextureCell(g, 1, assets["castleRoofTexture"], Color.FromArgb(126, 70, 48), Color.FromArgb(48, 31, 30), true);
                DrawTextureCell(g, 2, assets["castleGateTexture"], Color.FromArgb(54, 42, 30), Color.FromArgb(12, 10, 8), false);
                using (Brush white = new SolidBrush(Color.White))
                {
                    g.FillRectangle(white, TextureCell * 3, 0, 4, 4);
                }
            }
            whiteSource = new RectangleF(TextureCell * 3 + 1, 1, 2, 2);
            return atlas;
        }

        private static void DrawTextureCell(Graphics g, int cell, Bitmap source, Color a, Color b, bool roof)
        {
            Rectangle dest = new Rectangle(cell * TextureCell, 0, TextureCell, TextureCell);
            if (source != null)
            {
                g.DrawImage(source, dest, new Rectangle(0, 0, source.Width, source.Height), GraphicsUnit.Pixel);
                return;
            }

            using (LinearGradientBrush brush = new LinearGradientBrush(dest, a, b, roof ? 25f : 90f))
            {
                g.FillRectangle(brush, dest);
            }
            using (Pen mortar = new Pen(Color.FromArgb(120, 18, 18, 16), 2f))
            {
                for (int y = dest.Y + 24; y < dest.Bottom; y += roof ? 34 : 28) g.DrawLine(mortar, dest.X, y, dest.Right, y);
                for (int x = dest.X + 20; x < dest.Right; x += roof ? 42 : 48) g.DrawLine(mortar, x, dest.Y, x, dest.Bottom);
            }
        }

        private struct ProjectedCastlePoint
        {
            public float NdcX;
            public float NdcY;
            public float ScreenX;
            public float ScreenY;
        }

        private static GpuCastleCamera CameraForScenario(GpuCastleProbeScenario scenario)
        {
            if (scenario == GpuCastleProbeScenario.ShiftedCamera) return new GpuCastleCamera("shifted", 42.2, 39.7, -1.56, 0.02, Math.PI / 3.05);
            if (scenario == GpuCastleProbeScenario.LodAndCulling) return new GpuCastleCamera("lod", 70.5, 42.5, -2.58, -0.01, Math.PI / 3.1);
            if (scenario == GpuCastleProbeScenario.Overlay) return new GpuCastleCamera("overlay", 43.1, 42.0, -1.58, 0.0, Math.PI / 3.0);
            return new GpuCastleCamera("courtyard", 42.1, 42.2, -1.58, 0.0, Math.PI / 3.0);
        }
    }

    internal sealed class DeadSignalOpenGlCastleValidation
    {
        public readonly string CapturePath;
        public readonly string Scenario;
        public readonly int Meshes;
        public readonly int VisibleMeshes;
        public readonly int CulledMeshes;
        public readonly int Lod0Meshes;
        public readonly int Lod1Meshes;
        public readonly int Lod2Meshes;
        public readonly int Triangles;
        public readonly int Vertices;
        public readonly int BufferUploads;
        public readonly bool RequiredTexturesOk;
        public readonly double MainGateScaleFactor;
        public double RelativeScaleError;
        public readonly double GlMs;
        public readonly double ReferenceMs;
        public readonly double MeanDelta;
        public readonly double MaxDelta;
        public readonly bool Passed;

        public DeadSignalOpenGlCastleValidation(string capturePath, GpuCastleScene scene, DeadSignalOpenGlCastleProbeFrame frame, bool requiredTexturesOk, double glMs, double referenceMs, double meanDelta, double maxDelta, bool passed)
        {
            CapturePath = capturePath ?? "";
            Scenario = scene == null ? "" : scene.Scenario.ToString();
            Meshes = scene == null || scene.Segments == null ? 0 : scene.Segments.Count;
            VisibleMeshes = scene == null ? 0 : scene.VisibleMeshes;
            CulledMeshes = scene == null ? 0 : scene.CulledMeshes;
            Lod0Meshes = scene == null ? 0 : scene.Lod0Meshes;
            Lod1Meshes = scene == null ? 0 : scene.Lod1Meshes;
            Lod2Meshes = scene == null ? 0 : scene.Lod2Meshes;
            Triangles = frame == null ? 0 : frame.TriangleCount;
            Vertices = frame == null ? 0 : frame.VertexCount;
            BufferUploads = frame == null ? 0 : frame.BufferUploads;
            RequiredTexturesOk = requiredTexturesOk;
            MainGateScaleFactor = scene == null ? 0.0 : scene.MainGateScaleFactor;
            GlMs = glMs;
            ReferenceMs = referenceMs;
            MeanDelta = meanDelta;
            MaxDelta = maxDelta;
            Passed = passed;
        }
    }

    internal static class DeadSignalOpenGlCastleReferenceRenderer
    {
        public static Bitmap Render(GpuCastleScene scene, Bitmap atlas)
        {
            Bitmap bitmap = new Bitmap(scene.Width, scene.Height, PixelFormat.Format32bppArgb);
            using (Graphics g = Graphics.FromImage(bitmap))
            {
                g.SmoothingMode = SmoothingMode.None;
                g.CompositingQuality = CompositingQuality.HighSpeed;
                using (LinearGradientBrush sky = new LinearGradientBrush(new Rectangle(0, 0, scene.Width, Math.Max(1, (int)(scene.Height * 0.58))), Color.FromArgb(27, 39, 58), Color.FromArgb(11, 17, 28), 90f))
                {
                    g.FillRectangle(sky, 0, 0, scene.Width, scene.Height * 0.58f);
                }
                using (LinearGradientBrush floor = new LinearGradientBrush(new Rectangle(0, (int)(scene.Height * 0.58), scene.Width, Math.Max(1, scene.Height - (int)(scene.Height * 0.58))), Color.FromArgb(23, 26, 25), Color.FromArgb(4, 5, 5), 90f))
                {
                    g.FillRectangle(floor, 0, scene.Height * 0.58f, scene.Width, scene.Height * 0.42f);
                }
                using (LinearGradientBrush moon = new LinearGradientBrush(new Rectangle((int)(scene.Width * 0.77 - 14), (int)(scene.Height * 0.14 - 14), 28, 28), Color.FromArgb(176, 187, 194), Color.FromArgb(88, 99, 112), 90f))
                {
                    g.FillRectangle(moon, scene.Width * 0.77f - 14f, scene.Height * 0.14f - 14f, 28f, 28f);
                }

                for (int i = 0; i < scene.Segments.Count; i++)
                {
                    GpuCastleSegment segment = scene.Segments[i];
                    if (!segment.Visible) continue;
                    PointF[] points;
                    if (!ProjectSegment(scene.Camera, segment, scene.Width, scene.Height, out points)) continue;
                    int shade = Math.Max(0, Math.Min(255, (int)Math.Round(segment.Shade * 255.0)));
                    int alpha = Math.Max(0, Math.Min(255, (int)Math.Round(segment.Alpha * 255.0)));
                    using (GraphicsPath path = new GraphicsPath())
                    {
                        path.AddPolygon(points);
                        GraphicsState state = g.Save();
                        try
                        {
                            g.SetClip(path, CombineMode.Intersect);
                            RectangleF bounds = Bounds(points);
                            Rectangle src = new Rectangle(segment.TextureIndex * 256, 0, 256, 256);
                            if (atlas != null)
                            {
                                g.DrawImage(atlas, bounds, src, GraphicsUnit.Pixel);
                                using (SolidBrush tint = new SolidBrush(Color.FromArgb(Math.Max(0, 255 - shade), 0, 0, 0)))
                                {
                                    g.FillRectangle(tint, bounds);
                                }
                            }
                            else
                            {
                                using (SolidBrush brush = new SolidBrush(Color.FromArgb(alpha, shade, shade, shade)))
                                {
                                    g.FillPolygon(brush, points);
                                }
                            }
                        }
                        finally
                        {
                            g.Restore(state);
                        }
                    }
                }
            }
            return bitmap;
        }

        private static bool ProjectSegment(GpuCastleCamera camera, GpuCastleSegment segment, int width, int height, out PointF[] points)
        {
            points = new PointF[4];
            return Project(camera, segment.X0, segment.Y0, segment.Z0, width, height, out points[0]) &&
                Project(camera, segment.X1, segment.Y1, segment.Z1, width, height, out points[1]) &&
                Project(camera, segment.X2, segment.Y2, segment.Z2, width, height, out points[2]) &&
                Project(camera, segment.X3, segment.Y3, segment.Z3, width, height, out points[3]);
        }

        private static bool Project(GpuCastleCamera camera, double x, double y, double z, int width, int height, out PointF point)
        {
            point = PointF.Empty;
            GpuCastleCameraPoint p = GpuCastleScene.ToCamera(camera, x, y, z);
            if (p.Forward <= 0.55) return false;
            double tanHalf = Math.Tan(camera.Fov * 0.5);
            if (tanHalf <= 0.00001) return false;
            double ndcX = (p.Side / p.Forward) / tanHalf;
            double ndcY = (p.Up / p.Forward) / tanHalf;
            point = new PointF((float)(width * 0.5 + ndcX * width * 0.5), (float)(height * 0.5 - ndcY * height * 0.5));
            return !(float.IsNaN(point.X) || float.IsInfinity(point.X) || float.IsNaN(point.Y) || float.IsInfinity(point.Y));
        }

        private static RectangleF Bounds(PointF[] points)
        {
            float minX = points[0].X;
            float maxX = points[0].X;
            float minY = points[0].Y;
            float maxY = points[0].Y;
            for (int i = 1; i < points.Length; i++)
            {
                minX = Math.Min(minX, points[i].X);
                maxX = Math.Max(maxX, points[i].X);
                minY = Math.Min(minY, points[i].Y);
                maxY = Math.Max(maxY, points[i].Y);
            }
            return new RectangleF(minX, minY, Math.Max(1f, maxX - minX), Math.Max(1f, maxY - minY));
        }
    }

    internal static class DeadSignalOpenGlCastleGeometryPassProbe
    {
        public static void Run(string buildName)
        {
            string cleanBuild = string.IsNullOrWhiteSpace(buildName) ? "Client" : buildName.Trim();
            string root = AppDomain.CurrentDomain.BaseDirectory;
            string stamp = DateTime.UtcNow.ToString("yyyyMMdd_HHmmss", CultureInfo.InvariantCulture);
            string outputDir = Path.Combine(root, "diagnostics", "ogl_castle", SafeName(cleanBuild) + "_" + stamp);
            Directory.CreateDirectory(outputDir);

            List<DeadSignalOpenGlCastleValidation> validations = new List<DeadSignalOpenGlCastleValidation>();
            DeadSignalOpenGlStatus finalStatus = new DeadSignalOpenGlStatus();
            Exception failure = null;

            try
            {
                using (NativeAssets assets = NativeAssets.Load(NativeContent.Load("colditz")))
                using (Form form = new Form())
                using (DeadSignalOpenGlCastleGeometryProbeControl control = new DeadSignalOpenGlCastleGeometryProbeControl(assets))
                {
                    form.Text = cleanBuild + " OpenGL Colditz Castle Geometry Probe";
                    form.StartPosition = FormStartPosition.CenterScreen;
                    form.ClientSize = new Size(1280, 720);
                    form.BackColor = Color.Black;
                    form.FormBorderStyle = FormBorderStyle.FixedSingle;
                    form.MaximizeBox = false;
                    form.MinimizeBox = false;
                    control.Dock = DockStyle.Fill;
                    control.VSync = true;
                    form.Controls.Add(control);

                    DeadSignalOpenGlStatus capturedStatus = new DeadSignalOpenGlStatus();
                    form.Shown += delegate
                    {
                        try
                        {
                            validations.Add(CaptureAndValidate(outputDir, control, GpuCastleProbeScenario.CourtyardBase, "base"));
                            validations.Add(CaptureAndValidate(outputDir, control, GpuCastleProbeScenario.ShiftedCamera, "shift"));
                            validations.Add(CaptureAndValidate(outputDir, control, GpuCastleProbeScenario.LodAndCulling, "lod"));
                            capturedStatus = control.Status;
                        }
                        catch (Exception ex)
                        {
                            failure = ex;
                        }
                        finally
                        {
                            form.Close();
                        }
                    };
                    Application.Run(form);
                    finalStatus = capturedStatus;
                }
            }
            catch (Exception ex)
            {
                failure = ex;
            }

            double relativeScaleError = 999.0;
            if (validations.Count >= 2)
            {
                double scaleError = Math.Abs(validations[0].MainGateScaleFactor - validations[1].MainGateScaleFactor);
                relativeScaleError = scaleError / Math.Max(1.0, Math.Abs(validations[0].MainGateScaleFactor));
                for (int i = 0; i < validations.Count; i++) validations[i].RelativeScaleError = relativeScaleError;
            }

            string reportPath = Path.Combine(outputDir, "report.md");
            bool passed = failure == null && validations.Count == 3 && finalStatus.FunctionLoaderReady && relativeScaleError <= 0.06;
            for (int i = 0; i < validations.Count; i++) passed = passed && validations[i].Passed;

            using (StreamWriter writer = new StreamWriter(reportPath, false))
            {
                writer.WriteLine("# OpenGL Colditz Castle Geometry Pass Probe");
                writer.WriteLine();
                writer.WriteLine("Build: `" + cleanBuild + "`");
                writer.WriteLine("Date UTC: `" + DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture) + "`");
                writer.WriteLine("Result: `" + (passed ? "passed" : "failed") + "`");
                writer.WriteLine();
                writer.WriteLine("This diagnostic pass draws the Colditz scenic castle as stable world-space mesh segments through the custom shader/VBO OpenGL path. Production gameplay remains on GDI until the later parity gates are ready.");
                writer.WriteLine();
                writer.WriteLine("## Validation");
                writer.WriteLine();
                writer.WriteLine("| Capture | Scenario | Meshes | Visible | Culled | LOD0 | LOD1 | LOD2 | Triangles | Vertices | Buffer uploads | Textures | Gate scale | Scale drift | GL ms | Ref ms | Mean delta | Max delta | Result |");
                writer.WriteLine("|---|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|---|---:|---:|---:|---:|---:|---:|---|");
                for (int i = 0; i < validations.Count; i++) WriteValidationRow(writer, validations[i]);
                writer.WriteLine();
                writer.WriteLine("## OpenGL");
                writer.WriteLine();
                writer.WriteLine("- Renderer: `" + finalStatus.Renderer + "`");
                writer.WriteLine("- Version: `" + finalStatus.Version + "`");
                writer.WriteLine("- Function loader ready: `" + (finalStatus.FunctionLoaderReady ? "yes" : "no") + "`");
                writer.WriteLine("- Optional functions loaded: `" + finalStatus.OptionalFunctionsLoaded.ToString(CultureInfo.InvariantCulture) + "`");
                writer.WriteLine("- Optional functions missing: `" + finalStatus.OptionalFunctionsMissing.ToString(CultureInfo.InvariantCulture) + "`");
                if (!string.IsNullOrWhiteSpace(finalStatus.LastGlError)) writer.WriteLine("- Last GL error check: `" + finalStatus.LastGlError.Replace("`", "'") + "`");
                if (!string.IsNullOrWhiteSpace(finalStatus.Error)) writer.WriteLine("- Last OpenGL error: `" + finalStatus.Error.Replace("`", "'") + "`");
                if (failure != null)
                {
                    writer.WriteLine();
                    writer.WriteLine("## Failure");
                    writer.WriteLine();
                    writer.WriteLine("```");
                    writer.WriteLine(failure.ToString());
                    writer.WriteLine("```");
                }
            }

            if (!passed)
            {
                if (failure != null) throw new InvalidOperationException("OpenGL Colditz castle geometry pass probe failed. Report: " + reportPath, failure);
                throw new InvalidOperationException("OpenGL Colditz castle geometry validation failed. Report: " + reportPath);
            }

            Console.WriteLine("OpenGL Colditz castle geometry pass probe passed.");
            Console.WriteLine("Report: " + reportPath);
            Console.WriteLine("Captures: " + validations.Count.ToString(CultureInfo.InvariantCulture));
        }

        private static DeadSignalOpenGlCastleValidation CaptureAndValidate(string outputDir, DeadSignalOpenGlCastleGeometryProbeControl control, GpuCastleProbeScenario scenario, string label)
        {
            Stopwatch glClock = Stopwatch.StartNew();
            DeadSignalOpenGlCastleProbeFrame frame = control.CaptureFrame(scenario);
            glClock.Stop();
            string capturePath = Path.Combine(outputDir, label + "_gl.png");
            string referencePath = Path.Combine(outputDir, label + "_ref.png");
            frame.Frame.Save(capturePath, ImageFormat.Png);
            Stopwatch refClock = Stopwatch.StartNew();
            using (Bitmap atlas = BuildReferenceAtlas(control))
            using (Bitmap reference = DeadSignalOpenGlCastleReferenceRenderer.Render(frame.Scene, atlas))
            {
                refClock.Stop();
                reference.Save(referencePath, ImageFormat.Png);
                using (frame.Frame)
                using (Bitmap glCapture = new Bitmap(capturePath))
                {
                    GpuFloorImageDelta delta = GpuFloorImageDelta.Compare(glCapture, reference);
                    bool countsOk = frame.Scene.Segments.Count >= 80 && frame.Scene.VisibleMeshes >= 18 && frame.Scene.CulledMeshes >= 1 && frame.Scene.Lod0Meshes >= 12 && frame.Scene.Lod1Meshes >= 4 && frame.Scene.Lod2Meshes >= 1;
                    bool batchOk = frame.BufferUploads == 1 && frame.VertexCount == frame.TriangleCount * 3 && frame.MeshTriangles >= frame.Scene.VisibleMeshes;
                    bool visualOk = delta.Mean < 58.0 && delta.Max < 255.0;
                    bool passed = countsOk && batchOk && visualOk && control.RequiredTexturesOk && frame.Scene.MainGateScaleFactor > 100.0;
                    return new DeadSignalOpenGlCastleValidation(capturePath, frame.Scene, frame, control.RequiredTexturesOk, glClock.Elapsed.TotalMilliseconds, refClock.Elapsed.TotalMilliseconds, delta.Mean, delta.Max, passed);
                }
            }
        }

        private static Bitmap BuildReferenceAtlas(DeadSignalOpenGlCastleGeometryProbeControl control)
        {
            // The probe control owns the real upload atlas internally; this small fallback atlas keeps
            // the GDI reference deterministic without reaching into renderer state.
            Bitmap atlas = new Bitmap(256 * 3, 256, PixelFormat.Format32bppArgb);
            using (Graphics g = Graphics.FromImage(atlas))
            {
                using (LinearGradientBrush stone = new LinearGradientBrush(new Rectangle(0, 0, 256, 256), Color.FromArgb(118, 116, 102), Color.FromArgb(43, 49, 59), 90f))
                using (LinearGradientBrush roof = new LinearGradientBrush(new Rectangle(256, 0, 256, 256), Color.FromArgb(126, 70, 48), Color.FromArgb(48, 31, 30), 25f))
                using (LinearGradientBrush gate = new LinearGradientBrush(new Rectangle(512, 0, 256, 256), Color.FromArgb(54, 42, 30), Color.FromArgb(12, 10, 8), 90f))
                {
                    g.FillRectangle(stone, 0, 0, 256, 256);
                    g.FillRectangle(roof, 256, 0, 256, 256);
                    g.FillRectangle(gate, 512, 0, 256, 256);
                }
            }
            return atlas;
        }

        private static void WriteValidationRow(StreamWriter writer, DeadSignalOpenGlCastleValidation v)
        {
            writer.WriteLine("| `" + Path.GetFileName(v.CapturePath) + "` | `" + v.Scenario + "` | " +
                v.Meshes.ToString(CultureInfo.InvariantCulture) + " | " +
                v.VisibleMeshes.ToString(CultureInfo.InvariantCulture) + " | " +
                v.CulledMeshes.ToString(CultureInfo.InvariantCulture) + " | " +
                v.Lod0Meshes.ToString(CultureInfo.InvariantCulture) + " | " +
                v.Lod1Meshes.ToString(CultureInfo.InvariantCulture) + " | " +
                v.Lod2Meshes.ToString(CultureInfo.InvariantCulture) + " | " +
                v.Triangles.ToString(CultureInfo.InvariantCulture) + " | " +
                v.Vertices.ToString(CultureInfo.InvariantCulture) + " | " +
                v.BufferUploads.ToString(CultureInfo.InvariantCulture) + " | " +
                (v.RequiredTexturesOk ? "pass" : "fail") + " | " +
                v.MainGateScaleFactor.ToString("0.000", CultureInfo.InvariantCulture) + " | " +
                (v.RelativeScaleError * 100.0).ToString("0.00", CultureInfo.InvariantCulture) + "% | " +
                v.GlMs.ToString("0.00", CultureInfo.InvariantCulture) + " | " +
                v.ReferenceMs.ToString("0.00", CultureInfo.InvariantCulture) + " | " +
                v.MeanDelta.ToString("0.00", CultureInfo.InvariantCulture) + " | " +
                v.MaxDelta.ToString("0.00", CultureInfo.InvariantCulture) + " | " +
                (v.Passed ? "pass" : "fail") + " |");
        }

        private static string SafeName(string value)
        {
            foreach (char c in Path.GetInvalidFileNameChars()) value = value.Replace(c, '_');
            return value.Replace(' ', '_');
        }
    }
}
