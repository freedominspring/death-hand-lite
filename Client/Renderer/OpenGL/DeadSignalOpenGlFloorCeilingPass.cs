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
    internal sealed class DeadSignalOpenGlFloorQuad
    {
        public readonly RectangleF Destination;
        public readonly RectangleF TexturePixels;
        public readonly double U00;
        public readonly double V00;
        public readonly double U10;
        public readonly double V10;
        public readonly double U11;
        public readonly double V11;
        public readonly double U01;
        public readonly double V01;
        public readonly Color TopLeft;
        public readonly Color TopRight;
        public readonly Color BottomRight;
        public readonly Color BottomLeft;

        public DeadSignalOpenGlFloorQuad(RectangleF destination, RectangleF texturePixels, Color color)
            : this(destination, texturePixels, 0.0, 0.0, 1.0, 0.0, 1.0, 1.0, 0.0, 1.0, color, color, color, color)
        {
        }

        public DeadSignalOpenGlFloorQuad(RectangleF destination, RectangleF texturePixels, Color topLeft, Color topRight, Color bottomRight, Color bottomLeft)
            : this(destination, texturePixels, 0.0, 0.0, 1.0, 0.0, 1.0, 1.0, 0.0, 1.0, topLeft, topRight, bottomRight, bottomLeft)
        {
        }

        public DeadSignalOpenGlFloorQuad(RectangleF destination, RectangleF texturePixels, double u00, double v00, double u10, double v10, double u11, double v11, double u01, double v01, Color color)
            : this(destination, texturePixels, u00, v00, u10, v10, u11, v11, u01, v01, color, color, color, color)
        {
        }

        private DeadSignalOpenGlFloorQuad(RectangleF destination, RectangleF texturePixels, double u00, double v00, double u10, double v10, double u11, double v11, double u01, double v01, Color topLeft, Color topRight, Color bottomRight, Color bottomLeft)
        {
            Destination = destination;
            TexturePixels = texturePixels;
            U00 = u00;
            V00 = v00;
            U10 = u10;
            V10 = v10;
            U11 = u11;
            V11 = v11;
            U01 = u01;
            V01 = v01;
            TopLeft = topLeft;
            TopRight = topRight;
            BottomRight = bottomRight;
            BottomLeft = bottomLeft;
        }
    }

    internal sealed class DeadSignalOpenGlFloorBatchRenderer : IDisposable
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
        public int LastQuadCount;
        public int LastVertexCount;
        public int LastFrameBufferUploads;
        public int TotalBufferUploads;

        public DeadSignalOpenGlFloorBatchRenderer(DeadSignalOpenGlFunctionLoader loader)
        {
            if (loader == null) throw new ArgumentNullException("loader");
            program = new DeadSignalOpenGlShaderProgram(loader, VertexShaderSource, FragmentShaderSource);
            colorLocation = program.GetAttributeLocation("aColor");
            if (colorLocation < 0) throw new InvalidOperationException("OpenGL floor shader color attribute lookup failed.");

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

        public void RenderBatch(DeadSignalOpenGlTexture texture, IList<DeadSignalOpenGlFloorQuad> quads, int viewportWidth, int viewportHeight)
        {
            if (texture == null) throw new ArgumentNullException("texture");
            if (quads == null) throw new ArgumentNullException("quads");
            if (quads.Count == 0) return;

            float[] vertices = new float[quads.Count * 6 * 8];
            int cursor = 0;
            for (int i = 0; i < quads.Count; i++)
            {
                DeadSignalOpenGlFloorQuad quad = quads[i];
                RectangleF dest = quad.Destination;
                RectangleF tex = quad.TexturePixels;
                AddVertex(vertices, ref cursor, dest.Left, dest.Top, tex, quad.U00, quad.V00, quad.TopLeft, texture.Width, texture.Height, viewportWidth, viewportHeight);
                AddVertex(vertices, ref cursor, dest.Right, dest.Top, tex, quad.U10, quad.V10, quad.TopRight, texture.Width, texture.Height, viewportWidth, viewportHeight);
                AddVertex(vertices, ref cursor, dest.Right, dest.Bottom, tex, quad.U11, quad.V11, quad.BottomRight, texture.Width, texture.Height, viewportWidth, viewportHeight);
                AddVertex(vertices, ref cursor, dest.Left, dest.Top, tex, quad.U00, quad.V00, quad.TopLeft, texture.Width, texture.Height, viewportWidth, viewportHeight);
                AddVertex(vertices, ref cursor, dest.Right, dest.Bottom, tex, quad.U11, quad.V11, quad.BottomRight, texture.Width, texture.Height, viewportWidth, viewportHeight);
                AddVertex(vertices, ref cursor, dest.Left, dest.Bottom, tex, quad.U01, quad.V01, quad.BottomLeft, texture.Width, texture.Height, viewportWidth, viewportHeight);
            }

            LastQuadCount = quads.Count;
            LastVertexCount = quads.Count * 6;
            LastFrameBufferUploads = 0;

            glDisable(GL_DEPTH_TEST);
            glEnable(GL_BLEND);
            glBlendFunc(GL_SRC_ALPHA, GL_ONE_MINUS_SRC_ALPHA);
            glActiveTexture(GL_TEXTURE0);
            glBindTexture(GL_TEXTURE_2D, texture.Id);
            program.Use();
            glBindBuffer(GL_ARRAY_BUFFER, vertexBuffer);
            glBufferData(GL_ARRAY_BUFFER, new IntPtr(vertices.Length * sizeof(float)), vertices, GL_DYNAMIC_DRAW);
            LastFrameBufferUploads++;
            TotalBufferUploads++;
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

        private static void AddVertex(float[] vertices, ref int cursor, float x, float y, RectangleF tex, double u, double v, Color color, int textureWidth, int textureHeight, int viewportWidth, int viewportHeight)
        {
            vertices[cursor++] = ToNdcX(x, viewportWidth);
            vertices[cursor++] = ToNdcY(y, viewportHeight);
            vertices[cursor++] = (float)((tex.X + PositiveFraction(u) * tex.Width) / Math.Max(1, textureWidth));
            vertices[cursor++] = (float)((tex.Y + PositiveFraction(v) * tex.Height) / Math.Max(1, textureHeight));
            vertices[cursor++] = color.R / 255f;
            vertices[cursor++] = color.G / 255f;
            vertices[cursor++] = color.B / 255f;
            vertices[cursor++] = color.A / 255f;
        }

        private static double PositiveFraction(double value)
        {
            double f = value - Math.Floor(value);
            return f < 0.0 ? f + 1.0 : f;
        }

        private static float ToNdcX(float x, int viewportWidth)
        {
            return (x / Math.Max(1, viewportWidth)) * 2f - 1f;
        }

        private static float ToNdcY(float y, int viewportHeight)
        {
            return 1f - (y / Math.Max(1, viewportHeight)) * 2f;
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

    internal sealed class DeadSignalOpenGlFloorProbeFrame
    {
        public readonly Bitmap Frame;
        public readonly GpuFloorViewportScene[] Scenes;
        public readonly int TextureId;
        public readonly int ProgramId;
        public readonly int VertexBufferId;
        public readonly int QuadCount;
        public readonly int VertexCount;
        public readonly int BufferUploads;
        public readonly int FloorQuads;
        public readonly int CeilingQuads;
        public readonly int SkyPixels;
        public readonly int BackdropQuads;
        public readonly int UniqueTextures;

        public DeadSignalOpenGlFloorProbeFrame(Bitmap frame, GpuFloorViewportScene[] scenes, int textureId, int programId, int vertexBufferId, int quadCount, int vertexCount, int bufferUploads, int floorQuads, int ceilingQuads, int skyPixels, int backdropQuads, int uniqueTextures)
        {
            Frame = frame;
            Scenes = scenes;
            TextureId = textureId;
            ProgramId = programId;
            VertexBufferId = vertexBufferId;
            QuadCount = quadCount;
            VertexCount = vertexCount;
            BufferUploads = bufferUploads;
            FloorQuads = floorQuads;
            CeilingQuads = ceilingQuads;
            SkyPixels = skyPixels;
            BackdropQuads = backdropQuads;
            UniqueTextures = uniqueTextures;
        }
    }

    internal sealed class DeadSignalOpenGlFloorPassProbeControl : Control
    {
        private readonly NativeContent content;
        private readonly NativeAssets assets;
        private DeadSignalOpenGlContext context;
        private DeadSignalOpenGlTexture texture;
        private DeadSignalOpenGlFloorBatchRenderer renderer;
        private Bitmap uploadAtlas;
        private RectangleF whiteSource = RectangleF.Empty;

        public bool VSync = true;
        public string Error = "";

        public DeadSignalOpenGlFloorPassProbeControl(NativeContent content, NativeAssets assets)
        {
            if (content == null) throw new ArgumentNullException("content");
            if (assets == null) throw new ArgumentNullException("assets");
            this.content = content;
            this.assets = assets;
            SetStyle(ControlStyles.Opaque | ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint, true);
            BackColor = Color.Black;
        }

        public DeadSignalOpenGlStatus Status
        {
            get { return context != null ? context.Status : new DeadSignalOpenGlStatus(); }
        }

        public DeadSignalOpenGlFloorProbeFrame CaptureFrame(GpuFloorViewportScene[] scenes, bool divider)
        {
            if (IsDisposed || !IsHandleCreated || Width <= 0 || Height <= 0) throw new InvalidOperationException("OpenGL floor probe control is not ready.");
            if (scenes == null || scenes.Length == 0) throw new ArgumentException("At least one floor scene is required.", "scenes");
            if (context == null) context = new DeadSignalOpenGlContext(this);
            DeadSignalOpenGlFloorProbeFrame frame = null;
            string renderError;
            bool ok = context.Render(Color.FromArgb(3, 4, 6), VSync, delegate(DeadSignalOpenGlFunctionLoader loader, int width, int height)
            {
                if (uploadAtlas == null)
                {
                    uploadAtlas = BuildUploadAtlas(assets["textureAtlas"], out whiteSource);
                }
                if (texture == null)
                {
                    texture = new DeadSignalOpenGlTexture(loader, uploadAtlas, "textureAtlas+white");
                }
                if (renderer == null)
                {
                    renderer = new DeadSignalOpenGlFloorBatchRenderer(loader);
                }

                FloorBuildStats stats;
                List<DeadSignalOpenGlFloorQuad> quads = BuildQuads(scenes, assets, whiteSource, divider, out stats);
                renderer.RenderBatch(texture, quads, width, height);
                Bitmap bitmap = renderer.ReadFrame(width, height);
                frame = new DeadSignalOpenGlFloorProbeFrame(bitmap, scenes, texture.Id, renderer.ProgramId, renderer.VertexBufferId, renderer.LastQuadCount, renderer.LastVertexCount, renderer.LastFrameBufferUploads, stats.FloorQuads, stats.CeilingQuads, stats.SkyPixels, stats.BackdropQuads, stats.UniqueTextures);
            }, out renderError);
            Error = renderError;
            if (!ok) throw new InvalidOperationException("OpenGL floor/ceiling pass render failed: " + renderError);
            if (frame == null || frame.Frame == null) throw new InvalidOperationException("OpenGL floor/ceiling pass did not produce a frame.");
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

        private static List<DeadSignalOpenGlFloorQuad> BuildQuads(GpuFloorViewportScene[] scenes, NativeAssets assets, RectangleF whiteSource, bool divider, out FloorBuildStats stats)
        {
            List<DeadSignalOpenGlFloorQuad> quads = new List<DeadSignalOpenGlFloorQuad>(4096);
            HashSet<int> uniqueTextures = new HashSet<int>();
            int floorQuads = 0;
            int ceilingQuads = 0;
            int skyPixels = 0;
            int backdropQuads = 0;

            for (int s = 0; s < scenes.Length; s++)
            {
                GpuFloorViewportScene viewport = scenes[s];
                GpuFloorScene scene = viewport.Scene;
                int ox = viewport.OffsetX;
                int oy = viewport.OffsetY;
                RectangleF skyRect = new RectangleF(ox, oy, scene.Width, Math.Max(1, scene.Horizon));
                quads.Add(new DeadSignalOpenGlFloorQuad(skyRect, whiteSource, scene.SkyTop, scene.SkyTop, scene.SkyBottom, scene.SkyBottom));
                skyPixels += scene.SkyPixels;

                if (ShouldDrawExteriorBackdrop(scene))
                {
                    RectangleF band = BackdropBand(scene, ox, oy);
                    Color top = scene.Night ? Color.FromArgb(42, 25, 32, 42) : Color.FromArgb(18, 25, 32, 42);
                    Color bottom = scene.Night ? Color.FromArgb(92, 8, 11, 18) : Color.FromArgb(58, 8, 11, 18);
                    quads.Add(new DeadSignalOpenGlFloorQuad(band, whiteSource, top, top, bottom, bottom));
                    backdropQuads++;
                }

                quads.Add(new DeadSignalOpenGlFloorQuad(
                    new RectangleF(ox, oy + scene.Horizon, scene.Width, Math.Max(1, scene.Height - scene.Horizon)),
                    whiteSource,
                    scene.FloorTop,
                    scene.FloorTop,
                    scene.FloorBottom,
                    scene.FloorBottom));

                for (int i = 0; i < scene.Quads.Count; i++)
                {
                    GpuFloorQuad source = scene.Quads[i];
                    RectangleF tex = assets.TextureAtlasRect(source.Texture);
                    if (tex == RectangleF.Empty) continue;
                    int shade = Math.Max(0, Math.Min(255, (int)Math.Round(source.Shade * 255.0)));
                    Color color = Color.FromArgb(255, shade, shade, shade);
                    RectangleF dest = new RectangleF(ox + source.X0, oy + source.Y0, source.X1 - source.X0, source.Y1 - source.Y0);
                    quads.Add(new DeadSignalOpenGlFloorQuad(dest, tex, source.U00, source.V00, source.U10, source.V10, source.U11, source.V11, source.U01, source.V01, color));
                    uniqueTextures.Add(source.Texture);
                    if (source.Floor) floorQuads++;
                    else ceilingQuads++;
                }
            }

            if (divider && scenes.Length > 1)
            {
                int dividerX = scenes[1].OffsetX - 2;
                int height = scenes[0].Scene.Height;
                quads.Add(new DeadSignalOpenGlFloorQuad(new RectangleF(dividerX, 0, 4, height), whiteSource, Color.FromArgb(255, 222, 196, 136), Color.FromArgb(255, 222, 196, 136), Color.FromArgb(255, 112, 83, 42), Color.FromArgb(255, 112, 83, 42)));
            }

            stats = new FloorBuildStats(floorQuads, ceilingQuads, skyPixels, backdropQuads, uniqueTextures.Count);
            return quads;
        }

        private static bool ShouldDrawExteriorBackdrop(GpuFloorScene scene)
        {
            return scene != null &&
                scene.Content != null &&
                string.Equals(scene.Content.MapId, "colditz", StringComparison.OrdinalIgnoreCase) &&
                scene.SkyPixels > 0;
        }

        private static RectangleF BackdropBand(GpuFloorScene scene, int ox, int oy)
        {
            int bandH = Math.Max(34, Math.Min((int)(scene.Height * 0.42), Math.Max(1, scene.Horizon - 2)));
            int bandY = Math.Max(0, scene.Horizon - bandH);
            return new RectangleF(ox, oy + bandY, scene.Width, Math.Max(1, scene.Horizon - bandY));
        }

        private static Bitmap BuildUploadAtlas(Bitmap source, out RectangleF whiteSource)
        {
            if (source == null) throw new InvalidOperationException("Floor/ceiling pass requires a textureAtlas asset.");
            Bitmap output = new Bitmap(source.Width, source.Height + 4, PixelFormat.Format32bppArgb);
            using (Graphics g = Graphics.FromImage(output))
            {
                g.CompositingMode = CompositingMode.SourceCopy;
                g.InterpolationMode = InterpolationMode.NearestNeighbor;
                g.Clear(Color.Transparent);
                g.DrawImageUnscaled(source, 0, 0);
                using (Brush white = new SolidBrush(Color.White))
                {
                    g.FillRectangle(white, 0, source.Height, 4, 4);
                }
            }
            whiteSource = new RectangleF(1f, source.Height + 1f, 2f, 2f);
            return output;
        }

        private sealed class FloorBuildStats
        {
            public readonly int FloorQuads;
            public readonly int CeilingQuads;
            public readonly int SkyPixels;
            public readonly int BackdropQuads;
            public readonly int UniqueTextures;

            public FloorBuildStats(int floorQuads, int ceilingQuads, int skyPixels, int backdropQuads, int uniqueTextures)
            {
                FloorQuads = floorQuads;
                CeilingQuads = ceilingQuads;
                SkyPixels = skyPixels;
                BackdropQuads = backdropQuads;
                UniqueTextures = uniqueTextures;
            }
        }
    }

    internal sealed class DeadSignalOpenGlFloorValidation
    {
        public readonly string CaptureName;
        public readonly string MapId;
        public readonly int FloorQuads;
        public readonly int CeilingQuads;
        public readonly int SkyPixels;
        public readonly int BackdropQuads;
        public readonly int UniqueTextures;
        public readonly int TotalQuads;
        public readonly int Vertices;
        public readonly int BufferUploads;
        public readonly double GlRenderMs;
        public readonly double ReferenceMs;
        public readonly double MeanDelta;
        public readonly double MaxDelta;
        public readonly bool Passed;

        public DeadSignalOpenGlFloorValidation(string captureName, string mapId, int floorQuads, int ceilingQuads, int skyPixels, int backdropQuads, int uniqueTextures, int totalQuads, int vertices, int bufferUploads, double glRenderMs, double referenceMs, double meanDelta, double maxDelta, bool passed)
        {
            CaptureName = captureName ?? "";
            MapId = mapId ?? "";
            FloorQuads = floorQuads;
            CeilingQuads = ceilingQuads;
            SkyPixels = skyPixels;
            BackdropQuads = backdropQuads;
            UniqueTextures = uniqueTextures;
            TotalQuads = totalQuads;
            Vertices = vertices;
            BufferUploads = bufferUploads;
            GlRenderMs = glRenderMs;
            ReferenceMs = referenceMs;
            MeanDelta = meanDelta;
            MaxDelta = maxDelta;
            Passed = passed;
        }
    }

    internal static class DeadSignalOpenGlFloorReferenceRenderer
    {
        public static Bitmap Render(GpuFloorScene scene, NativeAssets assets)
        {
            Bitmap bitmap = GpuFloorReferenceRenderer.Render(scene, assets);
            if (ShouldDrawExteriorBackdrop(scene))
            {
                using (Graphics g = Graphics.FromImage(bitmap))
                {
                    g.SmoothingMode = SmoothingMode.None;
                    g.CompositingQuality = CompositingQuality.HighSpeed;
                    RectangleF band = BackdropBand(scene);
                    using (LinearGradientBrush haze = new LinearGradientBrush(
                        Rectangle.Round(band),
                        scene.Night ? Color.FromArgb(42, 25, 32, 42) : Color.FromArgb(18, 25, 32, 42),
                        scene.Night ? Color.FromArgb(92, 8, 11, 18) : Color.FromArgb(58, 8, 11, 18),
                        90f))
                    {
                        g.FillRectangle(haze, band);
                    }
                }
            }
            return bitmap;
        }

        public static Bitmap RenderSplit(GpuFloorViewportScene[] scenes, NativeAssets assets, int width, int height, bool divider)
        {
            Bitmap output = new Bitmap(width, height, PixelFormat.Format32bppArgb);
            using (Graphics g = Graphics.FromImage(output))
            {
                g.SmoothingMode = SmoothingMode.None;
                g.CompositingQuality = CompositingQuality.HighSpeed;
                g.Clear(Color.FromArgb(3, 4, 6));
                for (int i = 0; i < scenes.Length; i++)
                {
                    using (Bitmap view = Render(scenes[i].Scene, assets))
                    {
                        g.DrawImageUnscaled(view, scenes[i].OffsetX, scenes[i].OffsetY);
                    }
                }
                if (divider && scenes.Length > 1)
                {
                    int dividerX = scenes[1].OffsetX - 2;
                    using (LinearGradientBrush brush = new LinearGradientBrush(new Rectangle(dividerX, 0, 4, height), Color.FromArgb(222, 196, 136), Color.FromArgb(112, 83, 42), 90f))
                    {
                        g.FillRectangle(brush, dividerX, 0, 4, height);
                    }
                }
            }
            return output;
        }

        private static bool ShouldDrawExteriorBackdrop(GpuFloorScene scene)
        {
            return scene != null &&
                scene.Content != null &&
                string.Equals(scene.Content.MapId, "colditz", StringComparison.OrdinalIgnoreCase) &&
                scene.SkyPixels > 0;
        }

        private static RectangleF BackdropBand(GpuFloorScene scene)
        {
            int bandH = Math.Max(34, Math.Min((int)(scene.Height * 0.42), Math.Max(1, scene.Horizon - 2)));
            int bandY = Math.Max(0, scene.Horizon - bandH);
            return new RectangleF(0, bandY, scene.Width, Math.Max(1, scene.Horizon - bandY));
        }
    }

    internal static class DeadSignalOpenGlFloorCeilingPassProbe
    {
        public static void Run(string buildName)
        {
            string cleanBuild = string.IsNullOrWhiteSpace(buildName) ? "Client" : buildName.Trim();
            string root = AppDomain.CurrentDomain.BaseDirectory;
            string stamp = DateTime.UtcNow.ToString("yyyyMMdd_HHmmss", CultureInfo.InvariantCulture);
            string outputDir = Path.Combine(root, "diagnostics", "opengl_floor_ceiling_pass_probe", "opengl_floor_ceiling_pass_probe_" + SafeName(cleanBuild) + "_" + stamp);
            Directory.CreateDirectory(outputDir);

            List<DeadSignalOpenGlFloorValidation> validations = new List<DeadSignalOpenGlFloorValidation>();
            DeadSignalOpenGlStatus finalStatus = new DeadSignalOpenGlStatus();
            Exception failure = null;

            try
            {
                CaptureMapSet(cleanBuild, outputDir, "bunker", validations, ref finalStatus);
                CaptureMapSet(cleanBuild, outputDir, "colditz", validations, ref finalStatus);
                CaptureSplit(cleanBuild, outputDir, validations, ref finalStatus);
            }
            catch (Exception ex)
            {
                failure = ex;
            }

            string reportPath = Path.Combine(outputDir, "opengl_floor_ceiling_pass_probe_report.md");
            bool passed = failure == null && validations.Count >= 5 && finalStatus.FunctionLoaderReady;
            for (int i = 0; i < validations.Count; i++) passed = passed && validations[i].Passed;

            using (StreamWriter writer = new StreamWriter(reportPath, false))
            {
                writer.WriteLine("# OpenGL Perspective Floors, Ceilings, And Sky Probe");
                writer.WriteLine();
                writer.WriteLine("Build: `" + cleanBuild + "`");
                writer.WriteLine("Date UTC: `" + DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture) + "`");
                writer.WriteLine("Result: `" + (passed ? "passed" : "failed") + "`");
                writer.WriteLine();
                writer.WriteLine("This diagnostic pass moves the perspective floor, ceiling, and exterior sky/backdrop work onto the custom shader/VBO OpenGL path. It reuses the existing `GpuFloorScene` extraction math and keeps production gameplay on GDI until later parity gates are ready.");
                writer.WriteLine();
                writer.WriteLine("## Validation");
                writer.WriteLine();
                writer.WriteLine("| Capture | Map | Floor quads | Ceiling quads | Sky pixels | Backdrop quads | Textures | Total quads | Vertices | Buffer uploads | GL ms | Reference ms | Mean delta | Max delta | Result |");
                writer.WriteLine("|---|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|---|");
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
                if (failure != null) throw new InvalidOperationException("OpenGL floor/ceiling pass probe failed. Report: " + reportPath, failure);
                throw new InvalidOperationException("OpenGL floor/ceiling validation failed. Report: " + reportPath);
            }

            Console.WriteLine("OpenGL floor/ceiling pass probe passed.");
            Console.WriteLine("Report: " + reportPath);
            Console.WriteLine("Captures: " + validations.Count.ToString(CultureInfo.InvariantCulture));
        }

        private static void CaptureMapSet(string cleanBuild, string outputDir, string mapId, List<DeadSignalOpenGlFloorValidation> validations, ref DeadSignalOpenGlStatus finalStatus)
        {
            using (NativeAssets assets = NativeAssets.Load(NativeContent.Load(mapId)))
            {
                NativeContent content = NativeContent.Load(mapId);
                using (Form form = new Form())
                using (DeadSignalOpenGlFloorPassProbeControl control = new DeadSignalOpenGlFloorPassProbeControl(content, assets))
                {
                    form.Text = cleanBuild + " OpenGL Floor/Ceiling Probe - " + mapId;
                    form.StartPosition = FormStartPosition.CenterScreen;
                    form.ClientSize = new Size(960, 540);
                    form.BackColor = Color.Black;
                    form.FormBorderStyle = FormBorderStyle.FixedSingle;
                    form.MaximizeBox = false;
                    form.MinimizeBox = false;
                    control.Dock = DockStyle.Fill;
                    control.VSync = true;
                    form.Controls.Add(control);

                    Exception failure = null;
                    DeadSignalOpenGlStatus capturedStatus = new DeadSignalOpenGlStatus();
                    form.Shown += delegate
                    {
                        try
                        {
                            GpuFloorCamera primary = new GpuFloorCamera(mapId + "_start", content.PlayerStartX, content.PlayerStartY, content.PlayerStartAngle, 0.0, Math.PI / 3.0);
                            GpuFloorCamera shifted = new GpuFloorCamera(mapId + "_shifted", content.PlayerStartX + 0.10, content.PlayerStartY + 0.05, content.PlayerStartAngle + 0.018, 0.0, Math.PI / 3.0);
                            validations.Add(CaptureAndValidate(outputDir, mapId, control, assets, content, primary, mapId + "_primary", false, 6, 12, false));
                            validations.Add(CaptureAndValidate(outputDir, mapId, control, assets, content, shifted, mapId + "_shifted", false, 6, 12, false));
                            if (string.Equals(mapId, "colditz", StringComparison.OrdinalIgnoreCase))
                            {
                                GpuFloorCamera interior = CameraForRoom(content, "chapel", "colditz_chapel");
                                GpuFloorCamera exterior = CameraForExterior(content);
                                validations.Add(CaptureAndValidate(outputDir, mapId, control, assets, content, interior, "colditz_interior", false, 6, 12, false));
                                validations.Add(CaptureAndValidate(outputDir, mapId, control, assets, content, exterior, "colditz_exterior_night", true, 6, 12, false));
                            }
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
                    if (failure != null) throw failure;
                }
            }
        }

        private static void CaptureSplit(string cleanBuild, string outputDir, List<DeadSignalOpenGlFloorValidation> validations, ref DeadSignalOpenGlStatus finalStatus)
        {
            using (NativeAssets assets = NativeAssets.Load(NativeContent.Load("bunker")))
            {
                NativeContent content = NativeContent.Load("bunker");
                using (Form form = new Form())
                using (DeadSignalOpenGlFloorPassProbeControl control = new DeadSignalOpenGlFloorPassProbeControl(content, assets))
                {
                    form.Text = cleanBuild + " OpenGL Split Floor/Ceiling Probe";
                    form.StartPosition = FormStartPosition.CenterScreen;
                    form.ClientSize = new Size(1280, 720);
                    form.BackColor = Color.Black;
                    form.FormBorderStyle = FormBorderStyle.FixedSingle;
                    form.MaximizeBox = false;
                    form.MinimizeBox = false;
                    control.Dock = DockStyle.Fill;
                    control.VSync = true;
                    form.Controls.Add(control);

                    Exception failure = null;
                    DeadSignalOpenGlStatus capturedStatus = new DeadSignalOpenGlStatus();
                    form.Shown += delegate
                    {
                        try
                        {
                            int half = Math.Max(1, control.Width / 2);
                            GpuFloorScene left = GpuFloorScene.Build(content, new GpuFloorCamera("split_left", content.PlayerStartX, content.PlayerStartY, content.PlayerStartAngle, 0.0, Math.PI / 3.0), half, control.Height, false, 8, 16);
                            GpuFloorScene right = GpuFloorScene.Build(content, new GpuFloorCamera("split_right", content.PlayerStartX + 1.25, content.PlayerStartY + 0.75, content.PlayerStartAngle + 0.35, 0.0, Math.PI / 3.0), control.Width - half, control.Height, false, 8, 16);
                            GpuFloorViewportScene[] scenes = new GpuFloorViewportScene[]
                            {
                                new GpuFloorViewportScene(left, 0, 0),
                                new GpuFloorViewportScene(right, half, 0)
                            };
                            validations.Add(CaptureAndValidateScenes(outputDir, "bunker", control, assets, scenes, "split_screen", true));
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
                    if (failure != null) throw failure;
                }
            }
        }

        private static DeadSignalOpenGlFloorValidation CaptureAndValidate(string outputDir, string mapId, DeadSignalOpenGlFloorPassProbeControl control, NativeAssets assets, NativeContent content, GpuFloorCamera camera, string label, bool night, int rowStep, int colStep, bool divider)
        {
            GpuFloorScene scene = GpuFloorScene.Build(content, camera, control.Width, control.Height, night, rowStep, colStep);
            GpuFloorViewportScene[] scenes = new GpuFloorViewportScene[] { new GpuFloorViewportScene(scene, 0, 0) };
            return CaptureAndValidateScenes(outputDir, mapId, control, assets, scenes, label, divider);
        }

        private static DeadSignalOpenGlFloorValidation CaptureAndValidateScenes(string outputDir, string mapId, DeadSignalOpenGlFloorPassProbeControl control, NativeAssets assets, GpuFloorViewportScene[] scenes, string label, bool divider)
        {
            Stopwatch glClock = Stopwatch.StartNew();
            DeadSignalOpenGlFloorProbeFrame frame = control.CaptureFrame(scenes, divider);
            glClock.Stop();
            string capturePath = Path.Combine(outputDir, label + "_opengl_floor_ceiling.png");
            string referencePath = Path.Combine(outputDir, label + "_gdi_floor_ceiling_reference.png");
            frame.Frame.Save(capturePath, ImageFormat.Png);

            Stopwatch refClock = Stopwatch.StartNew();
            Bitmap reference = scenes.Length == 1
                ? DeadSignalOpenGlFloorReferenceRenderer.Render(scenes[0].Scene, assets)
                : DeadSignalOpenGlFloorReferenceRenderer.RenderSplit(scenes, assets, control.Width, control.Height, divider);
            refClock.Stop();
            reference.Save(referencePath, ImageFormat.Png);
            GpuFloorImageDelta delta;
            using (frame.Frame)
            using (reference)
            using (Bitmap glCapture = new Bitmap(capturePath))
            {
                delta = GpuFloorImageDelta.Compare(glCapture, reference);
            }

            bool hasFloors = frame.FloorQuads > 500;
            bool hasCeilingsOrSky = frame.CeilingQuads > 150 || frame.SkyPixels > control.Width * 20;
            bool enoughTextures = frame.UniqueTextures >= 2;
            bool closeEnough = delta.Mean < 42.0 && delta.Max < 252.0;
            bool saneBatch = frame.QuadCount >= frame.FloorQuads + frame.CeilingQuads && frame.BufferUploads == 1 && frame.VertexCount == frame.QuadCount * 6;
            bool passed = hasFloors && hasCeilingsOrSky && enoughTextures && closeEnough && saneBatch;
            return new DeadSignalOpenGlFloorValidation(Path.GetFileName(capturePath), mapId, frame.FloorQuads, frame.CeilingQuads, frame.SkyPixels, frame.BackdropQuads, frame.UniqueTextures, frame.QuadCount, frame.VertexCount, frame.BufferUploads, glClock.Elapsed.TotalMilliseconds, refClock.Elapsed.TotalMilliseconds, delta.Mean, delta.Max, passed);
        }

        private static GpuFloorCamera CameraForRoom(NativeContent content, string id, string name)
        {
            for (int i = 0; i < content.Rooms.Count; i++)
            {
                RoomDef room = content.Rooms[i];
                if (!string.Equals(room.Id, id, StringComparison.OrdinalIgnoreCase)) continue;
                return new GpuFloorCamera(name, room.X + room.W * 0.52, room.Y + room.H * 0.58, -Math.PI / 2.0, 0.0, Math.PI / 3.0);
            }
            return new GpuFloorCamera(name, content.PlayerStartX, content.PlayerStartY, content.PlayerStartAngle, 0.0, Math.PI / 3.0);
        }

        private static GpuFloorCamera CameraForExterior(NativeContent content)
        {
            for (int i = 0; i < content.Rooms.Count; i++)
            {
                RoomDef room = content.Rooms[i];
                if (!room.Exterior) continue;
                return new GpuFloorCamera("colditz_exterior", room.X + room.W * 0.52, room.Y + room.H * 0.50, -Math.PI / 2.0, -18.0, Math.PI / 3.0);
            }
            return new GpuFloorCamera("colditz_exterior", content.PlayerStartX, content.PlayerStartY, content.PlayerStartAngle, -18.0, Math.PI / 3.0);
        }

        private static void WriteValidationRow(StreamWriter writer, DeadSignalOpenGlFloorValidation v)
        {
            writer.WriteLine("| `" + v.CaptureName + "` | `" + v.MapId + "` | " +
                v.FloorQuads.ToString(CultureInfo.InvariantCulture) + " | " +
                v.CeilingQuads.ToString(CultureInfo.InvariantCulture) + " | " +
                v.SkyPixels.ToString(CultureInfo.InvariantCulture) + " | " +
                v.BackdropQuads.ToString(CultureInfo.InvariantCulture) + " | " +
                v.UniqueTextures.ToString(CultureInfo.InvariantCulture) + " | " +
                v.TotalQuads.ToString(CultureInfo.InvariantCulture) + " | " +
                v.Vertices.ToString(CultureInfo.InvariantCulture) + " | " +
                v.BufferUploads.ToString(CultureInfo.InvariantCulture) + " | " +
                v.GlRenderMs.ToString("0.00", CultureInfo.InvariantCulture) + " | " +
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
