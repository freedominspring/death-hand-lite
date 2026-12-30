using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace DeadSignalNative
{
    internal sealed class DeadSignalOpenGlWallQuad
    {
        public readonly RectangleF Destination;
        public readonly RectangleF SourcePixels;
        public readonly Color TopLeft;
        public readonly Color TopRight;
        public readonly Color BottomRight;
        public readonly Color BottomLeft;

        public DeadSignalOpenGlWallQuad(RectangleF destination, RectangleF sourcePixels, Color color)
            : this(destination, sourcePixels, color, color, color, color)
        {
        }

        public DeadSignalOpenGlWallQuad(RectangleF destination, RectangleF sourcePixels, Color topLeft, Color topRight, Color bottomRight, Color bottomLeft)
        {
            Destination = destination;
            SourcePixels = sourcePixels;
            TopLeft = topLeft;
            TopRight = topRight;
            BottomRight = bottomRight;
            BottomLeft = bottomLeft;
        }
    }

    internal sealed class DeadSignalOpenGlWallBatchRenderer : IDisposable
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

        public DeadSignalOpenGlWallBatchRenderer(DeadSignalOpenGlFunctionLoader loader)
        {
            if (loader == null) throw new ArgumentNullException("loader");
            program = new DeadSignalOpenGlShaderProgram(loader, VertexShaderSource, FragmentShaderSource);
            colorLocation = program.GetAttributeLocation("aColor");
            if (colorLocation < 0) throw new InvalidOperationException("OpenGL wall shader color attribute lookup failed.");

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

        public void RenderBatch(DeadSignalOpenGlTexture texture, IList<DeadSignalOpenGlWallQuad> quads, int viewportWidth, int viewportHeight)
        {
            if (texture == null) throw new ArgumentNullException("texture");
            if (quads == null) throw new ArgumentNullException("quads");
            if (quads.Count == 0) return;

            float[] vertices = new float[quads.Count * 6 * 8];
            int cursor = 0;
            for (int i = 0; i < quads.Count; i++)
            {
                DeadSignalOpenGlWallQuad quad = quads[i];
                RectangleF dest = quad.Destination;
                RectangleF src = quad.SourcePixels;
                float x0 = ToNdcX(dest.Left, viewportWidth);
                float x1 = ToNdcX(dest.Right, viewportWidth);
                float y0 = ToNdcY(dest.Top, viewportHeight);
                float y1 = ToNdcY(dest.Bottom, viewportHeight);
                float u0 = src.Left / Math.Max(1f, texture.Width);
                float u1 = src.Right / Math.Max(1f, texture.Width);
                float v0 = src.Top / Math.Max(1f, texture.Height);
                float v1 = src.Bottom / Math.Max(1f, texture.Height);

                AddVertex(vertices, ref cursor, x0, y0, u0, v0, quad.TopLeft);
                AddVertex(vertices, ref cursor, x1, y0, u1, v0, quad.TopRight);
                AddVertex(vertices, ref cursor, x1, y1, u1, v1, quad.BottomRight);
                AddVertex(vertices, ref cursor, x0, y0, u0, v0, quad.TopLeft);
                AddVertex(vertices, ref cursor, x1, y1, u1, v1, quad.BottomRight);
                AddVertex(vertices, ref cursor, x0, y1, u0, v1, quad.BottomLeft);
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

        private static void AddVertex(float[] vertices, ref int cursor, float x, float y, float u, float v, Color color)
        {
            vertices[cursor++] = x;
            vertices[cursor++] = y;
            vertices[cursor++] = u;
            vertices[cursor++] = v;
            vertices[cursor++] = color.R / 255f;
            vertices[cursor++] = color.G / 255f;
            vertices[cursor++] = color.B / 255f;
            vertices[cursor++] = color.A / 255f;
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

    internal sealed class DeadSignalOpenGlWallProbeFrame
    {
        public readonly GpuWallScene Scene;
        public readonly Bitmap Frame;
        public readonly int TextureId;
        public readonly int ProgramId;
        public readonly int VertexBufferId;
        public readonly int QuadCount;
        public readonly int VertexCount;
        public readonly int BufferUploads;

        public DeadSignalOpenGlWallProbeFrame(GpuWallScene scene, Bitmap frame, int textureId, int programId, int vertexBufferId, int quadCount, int vertexCount, int bufferUploads)
        {
            Scene = scene;
            Frame = frame;
            TextureId = textureId;
            ProgramId = programId;
            VertexBufferId = vertexBufferId;
            QuadCount = quadCount;
            VertexCount = vertexCount;
            BufferUploads = bufferUploads;
        }
    }

    internal sealed class DeadSignalOpenGlWallPassProbeControl : Control
    {
        private readonly NativeContent content;
        private readonly NativeAssets assets;
        private DeadSignalOpenGlContext context;
        private DeadSignalOpenGlTexture texture;
        private DeadSignalOpenGlWallBatchRenderer renderer;
        private Bitmap uploadAtlas;
        private RectangleF whiteSource = RectangleF.Empty;

        public bool VSync = true;
        public string Error = "";

        public DeadSignalOpenGlWallPassProbeControl(NativeContent content, NativeAssets assets)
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

        public DeadSignalOpenGlWallProbeFrame CaptureFrame(GpuWallCamera camera)
        {
            if (IsDisposed || !IsHandleCreated || Width <= 0 || Height <= 0) throw new InvalidOperationException("OpenGL wall probe control is not ready.");
            if (context == null) context = new DeadSignalOpenGlContext(this);
            DeadSignalOpenGlWallProbeFrame frame = null;
            string renderError;
            bool ok = context.Render(Color.FromArgb(6, 8, 12), VSync, delegate(DeadSignalOpenGlFunctionLoader loader, int width, int height)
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
                    renderer = new DeadSignalOpenGlWallBatchRenderer(loader);
                }

                GpuWallScene scene = GpuWallScene.Build(content, camera, width, height, 320);
                List<DeadSignalOpenGlWallQuad> quads = BuildQuads(scene, assets, whiteSource);
                renderer.RenderBatch(texture, quads, width, height);
                Bitmap bitmap = renderer.ReadFrame(width, height);
                frame = new DeadSignalOpenGlWallProbeFrame(scene, bitmap, texture.Id, renderer.ProgramId, renderer.VertexBufferId, renderer.LastQuadCount, renderer.LastVertexCount, renderer.LastFrameBufferUploads);
            }, out renderError);
            Error = renderError;
            if (!ok) throw new InvalidOperationException("OpenGL wall pass render failed: " + renderError);
            if (frame == null || frame.Frame == null) throw new InvalidOperationException("OpenGL wall pass did not produce a frame.");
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

        private static List<DeadSignalOpenGlWallQuad> BuildQuads(GpuWallScene scene, NativeAssets assets, RectangleF whiteSource)
        {
            List<DeadSignalOpenGlWallQuad> quads = new List<DeadSignalOpenGlWallQuad>(scene.Slices.Count + 2);
            quads.Add(new DeadSignalOpenGlWallQuad(
                new RectangleF(0f, 0f, scene.Width, Math.Max(1, scene.Horizon)),
                whiteSource,
                Color.FromArgb(255, 16, 20, 27),
                Color.FromArgb(255, 16, 20, 27),
                Color.FromArgb(255, 5, 7, 10),
                Color.FromArgb(255, 5, 7, 10)));
            quads.Add(new DeadSignalOpenGlWallQuad(
                new RectangleF(0f, scene.Horizon, scene.Width, Math.Max(1, scene.Height - scene.Horizon)),
                whiteSource,
                Color.FromArgb(255, 23, 21, 18),
                Color.FromArgb(255, 23, 21, 18),
                Color.FromArgb(255, 3, 3, 3),
                Color.FromArgb(255, 3, 3, 3)));

            for (int i = 0; i < scene.Slices.Count; i++)
            {
                GpuWallSlice slice = scene.Slices[i];
                if (slice.Width <= 0 || slice.Height <= 0) continue;
                RectangleF tex = assets.TextureAtlasRect(slice.Texture);
                if (tex == RectangleF.Empty) continue;
                float stripX = tex.X + (float)Math.Max(0.0, Math.Min(0.999, slice.TextureU)) * tex.Width;
                stripX = Math.Max(tex.Left + 0.5f, Math.Min(tex.Right - 0.5f, stripX));
                RectangleF src = new RectangleF(stripX, tex.Y + 0.5f, 0f, Math.Max(1f, tex.Height - 1f));
                int shade = Math.Max(0, Math.Min(255, (int)Math.Round(slice.Shade * 255.0)));
                Color color = Color.FromArgb(255, shade, shade, shade);
                quads.Add(new DeadSignalOpenGlWallQuad(new RectangleF(slice.X, slice.Y, slice.Width, slice.Height), src, color));
            }
            return quads;
        }

        private static Bitmap BuildUploadAtlas(Bitmap source, out RectangleF whiteSource)
        {
            if (source == null) throw new InvalidOperationException("Wall pass requires a textureAtlas asset.");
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
            whiteSource = new RectangleF(1f, source.Height + 1f, 0f, 2f);
            return output;
        }
    }

    internal sealed class DeadSignalOpenGlWallValidation
    {
        public readonly string MapId;
        public readonly string CapturePath;
        public readonly GpuWallScene Scene;
        public readonly bool DepthUsable;
        public readonly double MeanColorDelta;
        public readonly double MaxColorDelta;
        public readonly bool Passed;
        public readonly int TextureId;
        public readonly int ProgramId;
        public readonly int VertexBufferId;
        public readonly int QuadCount;
        public readonly int VertexCount;
        public readonly int BufferUploads;

        public DeadSignalOpenGlWallValidation(string mapId, string capturePath, GpuWallScene scene, bool depthUsable, double meanColorDelta, double maxColorDelta, bool passed, int textureId, int programId, int vertexBufferId, int quadCount, int vertexCount, int bufferUploads)
        {
            MapId = mapId ?? "";
            CapturePath = capturePath ?? "";
            Scene = scene;
            DepthUsable = depthUsable;
            MeanColorDelta = meanColorDelta;
            MaxColorDelta = maxColorDelta;
            Passed = passed;
            TextureId = textureId;
            ProgramId = programId;
            VertexBufferId = vertexBufferId;
            QuadCount = quadCount;
            VertexCount = vertexCount;
            BufferUploads = bufferUploads;
        }
    }

    internal static class DeadSignalOpenGlWallPassProbe
    {
        public static void Run(string buildName)
        {
            string cleanBuild = string.IsNullOrWhiteSpace(buildName) ? "Client" : buildName.Trim();
            string root = AppDomain.CurrentDomain.BaseDirectory;
            string stamp = DateTime.UtcNow.ToString("yyyyMMdd_HHmmss", CultureInfo.InvariantCulture);
            string outputDir = Path.Combine(root, "diagnostics", "opengl_wall_pass_probe", "opengl_wall_pass_probe_" + SafeName(cleanBuild) + "_" + stamp);
            Directory.CreateDirectory(outputDir);

            List<DeadSignalOpenGlWallValidation> validations = new List<DeadSignalOpenGlWallValidation>();
            List<GpuWallTextureStability> stabilityChecks = new List<GpuWallTextureStability>();
            DeadSignalOpenGlStatus finalStatus = new DeadSignalOpenGlStatus();
            Exception failure = null;

            string[] mapIds = new string[] { "bunker", "colditz" };
            for (int i = 0; i < mapIds.Length; i++)
            {
                string mapId = mapIds[i];
                try
                {
                    using (NativeAssets assets = NativeAssets.Load(NativeContent.Load(mapId)))
                    {
                        NativeContent content = NativeContent.Load(mapId);
                        using (Form form = new Form())
                        using (DeadSignalOpenGlWallPassProbeControl control = new DeadSignalOpenGlWallPassProbeControl(content, assets))
                        {
                            form.Text = cleanBuild + " OpenGL Wall Pass Probe - " + mapId;
                            form.StartPosition = FormStartPosition.CenterScreen;
                            form.ClientSize = new Size(960, 540);
                            form.BackColor = Color.Black;
                            form.FormBorderStyle = FormBorderStyle.FixedSingle;
                            form.MaximizeBox = false;
                            form.MinimizeBox = false;
                            control.Dock = DockStyle.Fill;
                            control.VSync = true;
                            form.Controls.Add(control);

                            form.Shown += delegate
                            {
                                try
                                {
                                    GpuWallCamera primary = new GpuWallCamera(mapId + "_start", content.PlayerStartX, content.PlayerStartY, content.PlayerStartAngle, 0.0, Math.PI / 3.0);
                                    GpuWallCamera shifted = new GpuWallCamera(mapId + "_shifted", content.PlayerStartX + 0.04, content.PlayerStartY + 0.02, content.PlayerStartAngle + 0.008, 0.0, Math.PI / 3.0);
                                    DeadSignalOpenGlWallValidation primaryValidation = CaptureAndValidate(outputDir, mapId, control, assets, primary, "primary");
                                    DeadSignalOpenGlWallValidation shiftedValidation = CaptureAndValidate(outputDir, mapId, control, assets, shifted, "shifted");
                                    validations.Add(primaryValidation);
                                    validations.Add(shiftedValidation);
                                    stabilityChecks.Add(GpuWallTextureStability.Compare(primaryValidation.Scene, shiftedValidation.Scene));
                                    WriteDepthCsv(Path.Combine(outputDir, mapId + "_wall_depth_buffer.csv"), primaryValidation.Scene);
                                    using (Bitmap depth = GpuWallReferenceRenderer.RenderDepth(primaryValidation.Scene))
                                    {
                                        depth.Save(Path.Combine(outputDir, mapId + "_depth_buffer_debug.png"), ImageFormat.Png);
                                    }
                                    finalStatus = control.Status;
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
                        }
                    }
                }
                catch (Exception ex)
                {
                    failure = ex;
                }
                if (failure != null) break;
            }

            string reportPath = Path.Combine(outputDir, "opengl_wall_pass_probe_report.md");
            bool passed = failure == null && validations.Count == 4 && finalStatus.FunctionLoaderReady;
            for (int i = 0; i < validations.Count; i++) passed = passed && validations[i].Passed;
            for (int i = 0; i < stabilityChecks.Count; i++) passed = passed && stabilityChecks[i].Passed;

            using (StreamWriter writer = new StreamWriter(reportPath, false))
            {
                writer.WriteLine("# OpenGL Wall Pass Probe");
                writer.WriteLine();
                writer.WriteLine("Build: `" + cleanBuild + "`");
                writer.WriteLine("Date UTC: `" + DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture) + "`");
                writer.WriteLine("Result: `" + (passed ? "passed" : "failed") + "`");
                writer.WriteLine();
                writer.WriteLine("This diagnostic pass keeps the existing ray hit data and wall visibility rules, then draws Bunker and Colditz wall slices through the custom shader/VBO OpenGL batch path. Production gameplay remains on GDI until the later parity gates are ready.");
                writer.WriteLine();
                writer.WriteLine("## Validation");
                writer.WriteLine();
                writer.WriteLine("| Map | Capture | Ray slices | Quads | Vertices | Buffer uploads | Depth usable | Mean GL/GDI delta | Max GL/GDI delta | Result |");
                writer.WriteLine("|---|---|---:|---:|---:|---:|---|---:|---:|---|");
                for (int i = 0; i < validations.Count; i++) WriteValidationRow(writer, validations[i]);
                writer.WriteLine();
                writer.WriteLine("## Texture Stability");
                writer.WriteLine();
                writer.WriteLine("| Map | Stable matching slices | Compared slices | Largest offset jump | Result |");
                writer.WriteLine("|---|---:|---:|---:|---|");
                for (int i = 0; i < stabilityChecks.Count && i < mapIds.Length; i++)
                {
                    GpuWallTextureStability stability = stabilityChecks[i];
                    writer.WriteLine("| `" + mapIds[i] + "` | " + stability.StableMatches.ToString(CultureInfo.InvariantCulture) + " | " + stability.ComparedSlices.ToString(CultureInfo.InvariantCulture) + " | " + stability.MaxOffsetJump.ToString("0.0000", CultureInfo.InvariantCulture) + " | " + (stability.Passed ? "pass" : "fail") + " |");
                }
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
                if (failure != null) throw new InvalidOperationException("OpenGL wall pass probe failed. Report: " + reportPath, failure);
                throw new InvalidOperationException("OpenGL wall pass validation failed. Report: " + reportPath);
            }

            Console.WriteLine("OpenGL wall pass probe passed.");
            Console.WriteLine("Report: " + reportPath);
            Console.WriteLine("Maps: bunker, colditz");
        }

        private static DeadSignalOpenGlWallValidation CaptureAndValidate(string outputDir, string mapId, DeadSignalOpenGlWallPassProbeControl control, NativeAssets assets, GpuWallCamera camera, string label)
        {
            DeadSignalOpenGlWallProbeFrame frame = control.CaptureFrame(camera);
            string capturePath = Path.Combine(outputDir, mapId + "_" + label + "_opengl_wall_quads.png");
            string referencePath = Path.Combine(outputDir, mapId + "_" + label + "_gdi_wall_reference.png");
            frame.Frame.Save(capturePath, ImageFormat.Png);
            using (frame.Frame)
            using (Bitmap reference = GpuWallReferenceRenderer.Render(frame.Scene, assets))
            {
                reference.Save(referencePath, ImageFormat.Png);
                using (Bitmap glCapture = new Bitmap(capturePath))
                {
                    GpuWallImageDelta delta = GpuWallImageDelta.Compare(glCapture, reference);
                    bool depthUsable = frame.Scene.DepthUsable;
                    bool colorClose = delta.Mean <= 10.0 && delta.Max <= 250.0;
                    bool structureReady = frame.Scene.Slices.Count >= 240 && frame.QuadCount >= frame.Scene.Slices.Count && frame.BufferUploads == 1;
                    bool passed = depthUsable && colorClose && structureReady;
                    return new DeadSignalOpenGlWallValidation(mapId, capturePath, frame.Scene, depthUsable, delta.Mean, delta.Max, passed, frame.TextureId, frame.ProgramId, frame.VertexBufferId, frame.QuadCount, frame.VertexCount, frame.BufferUploads);
                }
            }
        }

        private static void WriteValidationRow(StreamWriter writer, DeadSignalOpenGlWallValidation validation)
        {
            writer.WriteLine("| `" + validation.MapId + "` | `" + Path.GetFileName(validation.CapturePath) + "` | " +
                validation.Scene.Slices.Count.ToString(CultureInfo.InvariantCulture) + " | " +
                validation.QuadCount.ToString(CultureInfo.InvariantCulture) + " | " +
                validation.VertexCount.ToString(CultureInfo.InvariantCulture) + " | " +
                validation.BufferUploads.ToString(CultureInfo.InvariantCulture) + " | " +
                (validation.DepthUsable ? "yes" : "no") + " | " +
                validation.MeanColorDelta.ToString("0.00", CultureInfo.InvariantCulture) + " | " +
                validation.MaxColorDelta.ToString("0.00", CultureInfo.InvariantCulture) + " | " +
                (validation.Passed ? "pass" : "fail") + " |");
        }

        private static void WriteDepthCsv(string path, GpuWallScene scene)
        {
            using (StreamWriter writer = new StreamWriter(path, false))
            {
                writer.WriteLine("ray,x,width,depth,tile_x,tile_y,tile,side,texture,offset");
                for (int i = 0; i < scene.Slices.Count; i++)
                {
                    GpuWallSlice slice = scene.Slices[i];
                    writer.WriteLine(string.Join(",",
                        i.ToString(CultureInfo.InvariantCulture),
                        slice.X.ToString(CultureInfo.InvariantCulture),
                        slice.Width.ToString(CultureInfo.InvariantCulture),
                        slice.Depth.ToString("0.0000", CultureInfo.InvariantCulture),
                        slice.TileX.ToString(CultureInfo.InvariantCulture),
                        slice.TileY.ToString(CultureInfo.InvariantCulture),
                        slice.Tile.ToString(CultureInfo.InvariantCulture),
                        slice.Side.ToString(CultureInfo.InvariantCulture),
                        slice.Texture.ToString(CultureInfo.InvariantCulture),
                        slice.TextureU.ToString("0.0000", CultureInfo.InvariantCulture)));
                }
            }
        }

        private static string SafeName(string value)
        {
            foreach (char c in Path.GetInvalidFileNameChars()) value = value.Replace(c, '_');
            return value.Replace(' ', '_');
        }
    }
}
