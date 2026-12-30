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
    internal sealed class DeadSignalOpenGlSpriteBatchQuad
    {
        public readonly RectangleF Destination;
        public readonly RectangleF SourcePixels;

        public DeadSignalOpenGlSpriteBatchQuad(RectangleF destination, RectangleF sourcePixels)
        {
            Destination = destination;
            SourcePixels = sourcePixels;
        }
    }

    internal sealed class DeadSignalOpenGlSpriteBatchRenderer : IDisposable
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

        private readonly DeadSignalOpenGlShaderProgram program;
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

        public DeadSignalOpenGlSpriteBatchRenderer(DeadSignalOpenGlFunctionLoader loader)
        {
            if (loader == null) throw new ArgumentNullException("loader");
            program = new DeadSignalOpenGlShaderProgram(loader, VertexShaderSource, FragmentShaderSource);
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

        public void RenderBatch(DeadSignalOpenGlTexture texture, IList<DeadSignalOpenGlSpriteBatchQuad> quads, int viewportWidth, int viewportHeight)
        {
            if (texture == null) throw new ArgumentNullException("texture");
            if (quads == null) throw new ArgumentNullException("quads");
            if (quads.Count == 0) return;

            float[] vertices = new float[quads.Count * 6 * 4];
            int cursor = 0;
            for (int i = 0; i < quads.Count; i++)
            {
                DeadSignalOpenGlSpriteBatchQuad quad = quads[i];
                RectangleF dest = quad.Destination;
                RectangleF src = quad.SourcePixels;
                float x0 = ToNdcX(dest.Left, viewportWidth);
                float x1 = ToNdcX(dest.Right, viewportWidth);
                float y0 = ToNdcY(dest.Top, viewportHeight);
                float y1 = ToNdcY(dest.Bottom, viewportHeight);
                float u0 = Clamp01(src.Left / Math.Max(1f, texture.Width));
                float u1 = Clamp01(src.Right / Math.Max(1f, texture.Width));
                float v0 = Clamp01(src.Top / Math.Max(1f, texture.Height));
                float v1 = Clamp01(src.Bottom / Math.Max(1f, texture.Height));

                AddVertex(vertices, ref cursor, x0, y0, u0, v0);
                AddVertex(vertices, ref cursor, x1, y0, u1, v0);
                AddVertex(vertices, ref cursor, x1, y1, u1, v1);
                AddVertex(vertices, ref cursor, x0, y0, u0, v0);
                AddVertex(vertices, ref cursor, x1, y1, u1, v1);
                AddVertex(vertices, ref cursor, x0, y1, u0, v1);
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
            glVertexAttribPointer(program.PositionLocation, 2, GL_FLOAT, false, 16, IntPtr.Zero);
            glVertexAttribPointer(program.TexCoordLocation, 2, GL_FLOAT, false, 16, TexCoordOffset);
            glDrawArrays(GL_TRIANGLES, 0, LastVertexCount);
            glDisableVertexAttribArray(program.PositionLocation);
            glDisableVertexAttribArray(program.TexCoordLocation);
            glBindBuffer(GL_ARRAY_BUFFER, 0);
            program.Stop();
            glBindTexture(GL_TEXTURE_2D, 0);
        }

        public Color ReadPixelFromTopLeft(int x, int y, int viewportHeight)
        {
            int glY = Math.Max(0, viewportHeight - 1 - Math.Max(0, y));
            byte[] pixel = new byte[4];
            glReadPixels(Math.Max(0, x), glY, 1, 1, GL_RGBA, GL_UNSIGNED_BYTE, pixel);
            return Color.FromArgb(pixel[3], pixel[0], pixel[1], pixel[2]);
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

        private static void AddVertex(float[] vertices, ref int cursor, float x, float y, float u, float v)
        {
            vertices[cursor++] = x;
            vertices[cursor++] = y;
            vertices[cursor++] = u;
            vertices[cursor++] = v;
        }

        private static float ToNdcX(float x, int viewportWidth)
        {
            return (x / Math.Max(1, viewportWidth)) * 2f - 1f;
        }

        private static float ToNdcY(float y, int viewportHeight)
        {
            return 1f - (y / Math.Max(1, viewportHeight)) * 2f;
        }

        private static float Clamp01(float value)
        {
            if (value < 0f) return 0f;
            if (value > 1f) return 1f;
            return value;
        }

        private const string VertexShaderSource =
            "#version 120\n" +
            "attribute vec2 aPosition;\n" +
            "attribute vec2 aTexCoord;\n" +
            "varying vec2 vTexCoord;\n" +
            "void main() {\n" +
            "  gl_Position = vec4(aPosition, 0.0, 1.0);\n" +
            "  vTexCoord = aTexCoord;\n" +
            "}\n";

        private const string FragmentShaderSource =
            "#version 120\n" +
            "uniform sampler2D uTexture;\n" +
            "varying vec2 vTexCoord;\n" +
            "void main() {\n" +
            "  gl_FragColor = texture2D(uTexture, vTexCoord);\n" +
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

    internal sealed class DeadSignalOpenGlSpriteBatchProbeControl : Control
    {
        private readonly Bitmap atlasBitmap;
        private readonly string sourcePath;
        private DeadSignalOpenGlContext context;
        private DeadSignalOpenGlTexture texture;
        private DeadSignalOpenGlSpriteBatchRenderer renderer;

        public bool VSync = true;
        public bool TextureUploaded;
        public bool ShaderProgramReady;
        public bool VertexBufferReady;
        public bool BatchObserved;
        public bool OrderingObserved;
        public bool AlphaObserved;
        public int TextureId;
        public int ProgramId;
        public int VertexBufferId;
        public int RenderCount;
        public int LastQuadCount;
        public int LastVertexCount;
        public int LastFrameBufferUploads;
        public int TotalBufferUploads;
        public string Error = "";
        public Color CenterPixel = Color.Empty;
        public Color AlphaPixel = Color.Empty;

        public DeadSignalOpenGlSpriteBatchProbeControl(Bitmap atlasBitmap, string sourcePath)
        {
            if (atlasBitmap == null) throw new ArgumentNullException("atlasBitmap");
            this.atlasBitmap = new Bitmap(atlasBitmap);
            this.sourcePath = sourcePath ?? "";
            SetStyle(ControlStyles.Opaque | ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint, true);
            BackColor = Color.Black;
        }

        public DeadSignalOpenGlStatus Status
        {
            get { return context != null ? context.Status : new DeadSignalOpenGlStatus(); }
        }

        public bool RenderSpriteBatch()
        {
            if (IsDisposed || !IsHandleCreated || Width <= 0 || Height <= 0) return false;
            if (context == null) context = new DeadSignalOpenGlContext(this);
            string renderError;
            bool ok = context.Render(Color.FromArgb(6, 9, 18), VSync, delegate(DeadSignalOpenGlFunctionLoader loader, int width, int height)
            {
                if (texture == null)
                {
                    texture = new DeadSignalOpenGlTexture(loader, atlasBitmap, sourcePath);
                    TextureId = texture.Id;
                    TextureUploaded = TextureId != 0;
                }
                if (renderer == null)
                {
                    renderer = new DeadSignalOpenGlSpriteBatchRenderer(loader);
                    ProgramId = renderer.ProgramId;
                    VertexBufferId = renderer.VertexBufferId;
                    ShaderProgramReady = ProgramId != 0;
                    VertexBufferReady = VertexBufferId != 0;
                }

                List<DeadSignalOpenGlSpriteBatchQuad> quads = BuildQuads(width, height);
                renderer.RenderBatch(texture, quads, width, height);
                CenterPixel = renderer.ReadPixelFromTopLeft(width / 2, height / 2, height);
                AlphaPixel = renderer.ReadPixelFromTopLeft(Math.Max(0, width / 2 - 54), Math.Max(0, height / 2 - 54), height);
                LastQuadCount = renderer.LastQuadCount;
                LastVertexCount = renderer.LastVertexCount;
                LastFrameBufferUploads = renderer.LastFrameBufferUploads;
                TotalBufferUploads = renderer.TotalBufferUploads;
                OrderingObserved = CenterPixel.R >= 60 && CenterPixel.G >= 180 && CenterPixel.B >= 140 && CenterPixel.A >= 240;
                AlphaObserved = AlphaPixel.R >= 110 && AlphaPixel.R <= 220 && AlphaPixel.G >= 45 && AlphaPixel.B >= 110 && AlphaPixel.B <= 235 && AlphaPixel.A >= 180;
                BatchObserved = OrderingObserved && AlphaObserved && LastQuadCount == 4 && LastVertexCount == 24 && LastFrameBufferUploads == 1;
                RenderCount++;
            }, out renderError);
            Error = renderError;
            return ok;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            RenderSpriteBatch();
        }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            if (IsHandleCreated) Invalidate();
        }

        protected override void OnHandleDestroyed(EventArgs e)
        {
            ReleaseContext();
            base.OnHandleDestroyed(e);
        }

        protected override void Dispose(bool disposing)
        {
            ReleaseContext();
            if (disposing) atlasBitmap.Dispose();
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
            if (context != null)
            {
                context.Dispose();
                context = null;
            }
        }

        private static List<DeadSignalOpenGlSpriteBatchQuad> BuildQuads(int width, int height)
        {
            float cx = width * 0.5f;
            float cy = height * 0.5f;
            List<DeadSignalOpenGlSpriteBatchQuad> quads = new List<DeadSignalOpenGlSpriteBatchQuad>();
            quads.Add(new DeadSignalOpenGlSpriteBatchQuad(new RectangleF(cx - 150f, cy - 110f, 300f, 220f), new RectangleF(96f, 0f, 32f, 32f)));
            quads.Add(new DeadSignalOpenGlSpriteBatchQuad(new RectangleF(cx - 76f, cy - 76f, 152f, 152f), new RectangleF(1f, 1f, 30f, 30f)));
            quads.Add(new DeadSignalOpenGlSpriteBatchQuad(new RectangleF(cx - 76f, cy - 76f, 152f, 152f), new RectangleF(33f, 1f, 30f, 30f)));
            quads.Add(new DeadSignalOpenGlSpriteBatchQuad(new RectangleF(cx - 18f, cy - 18f, 36f, 36f), new RectangleF(65f, 1f, 30f, 30f)));
            return quads;
        }
    }

    internal static class DeadSignalOpenGlSpriteBatchProbe
    {
        public static void Run(string buildName)
        {
            string cleanBuild = string.IsNullOrWhiteSpace(buildName) ? "Client" : buildName.Trim();
            string root = AppDomain.CurrentDomain.BaseDirectory;
            string stamp = DateTime.UtcNow.ToString("yyyyMMdd_HHmmss", CultureInfo.InvariantCulture);
            string outputDir = Path.Combine(root, "diagnostics", "opengl_sprite_batch_probe", "opengl_sprite_batch_probe_" + SafeName(cleanBuild) + "_" + stamp);
            Directory.CreateDirectory(outputDir);
            string reportPath = Path.Combine(outputDir, "opengl_sprite_batch_probe_report.md");

            DeadSignalTextureRegistry registry = DeadSignalTextureRegistry.Build();
            TextureRegistryEntry selected = SelectTexture(registry);
            if (selected == null) throw new InvalidOperationException("No loadable texture registry entry found for OpenGL sprite batch probe.");
            string selectedPath = Path.GetFullPath(Path.Combine(registry.ClientRoot, selected.SourcePath.Replace('/', Path.DirectorySeparatorChar)));

            Bitmap atlasBitmap = BuildProbeAtlas(selectedPath);
            string atlasPngPath = Path.Combine(outputDir, "opengl_sprite_batch_source.png");
            atlasBitmap.Save(atlasPngPath, ImageFormat.Png);

            bool rendered = false;
            Exception failure = null;
            DeadSignalOpenGlStatus finalStatus = new DeadSignalOpenGlStatus();
            bool textureUploaded = false;
            bool shaderReady = false;
            bool bufferReady = false;
            bool batchObserved = false;
            bool orderingObserved = false;
            bool alphaObserved = false;
            int textureId = 0;
            int programId = 0;
            int bufferId = 0;
            int renderCount = 0;
            int lastQuadCount = 0;
            int lastVertexCount = 0;
            int lastFrameBufferUploads = 0;
            int totalBufferUploads = 0;
            Color centerPixel = Color.Empty;
            Color alphaPixel = Color.Empty;

            using (atlasBitmap)
            using (Form form = new Form())
            using (DeadSignalOpenGlSpriteBatchProbeControl control = new DeadSignalOpenGlSpriteBatchProbeControl(atlasBitmap, selected.SourcePath))
            using (Timer timer = new Timer())
            {
                form.Text = cleanBuild + " OpenGL Sprite Batch Probe";
                form.StartPosition = FormStartPosition.CenterScreen;
                form.ClientSize = new Size(760, 430);
                form.BackColor = Color.Black;
                form.FormBorderStyle = FormBorderStyle.FixedSingle;
                form.MaximizeBox = false;
                form.MinimizeBox = false;

                control.Dock = DockStyle.Fill;
                control.VSync = true;
                form.Controls.Add(control);

                int ticks = 0;
                timer.Interval = 160;
                timer.Tick += delegate
                {
                    try
                    {
                        ticks++;
                        if (ticks == 2) form.ClientSize = new Size(840, 460);
                        if (!control.RenderSpriteBatch())
                        {
                            finalStatus = control.Status;
                            throw new InvalidOperationException("OpenGL sprite batch render failed: " + control.Error);
                        }
                        rendered = true;
                        if (ticks >= 4)
                        {
                            timer.Stop();
                            finalStatus = control.Status;
                            CopyStatus(control, out textureUploaded, out shaderReady, out bufferReady, out batchObserved, out orderingObserved, out alphaObserved, out textureId, out programId, out bufferId, out renderCount, out lastQuadCount, out lastVertexCount, out lastFrameBufferUploads, out totalBufferUploads, out centerPixel, out alphaPixel);
                            form.Close();
                        }
                    }
                    catch (Exception ex)
                    {
                        failure = ex;
                        timer.Stop();
                        finalStatus = control.Status;
                        form.Close();
                    }
                };

                form.Shown += delegate
                {
                    try
                    {
                        control.CreateControl();
                        if (!control.RenderSpriteBatch())
                        {
                            finalStatus = control.Status;
                            throw new InvalidOperationException("Initial OpenGL sprite batch render failed: " + control.Error);
                        }
                        rendered = true;
                        finalStatus = control.Status;
                        timer.Start();
                    }
                    catch (Exception ex)
                    {
                        failure = ex;
                        finalStatus = control.Status;
                        form.Close();
                    }
                };

                Application.Run(form);
            }

            bool passed = failure == null && rendered && textureUploaded && shaderReady && bufferReady && batchObserved && orderingObserved && alphaObserved && finalStatus.FunctionLoaderReady;
            using (StreamWriter writer = new StreamWriter(reportPath, false))
            {
                writer.WriteLine("# OpenGL Sprite Batch Probe");
                writer.WriteLine();
                writer.WriteLine("Build: `" + cleanBuild + "`");
                writer.WriteLine("Date UTC: `" + DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture) + "`");
                writer.WriteLine("Result: `" + (passed ? "passed" : "failed") + "`");
                writer.WriteLine("Selected registry texture: `" + selected.SourcePath + "`");
                writer.WriteLine("Selected atlas group: `" + selected.AtlasGroup + "`");
                writer.WriteLine("Diagnostic source PNG: `" + atlasPngPath + "`");
                writer.WriteLine("Texture uploaded: `" + (textureUploaded ? "yes" : "no") + "`");
                writer.WriteLine("Shader program ready: `" + (shaderReady ? "yes" : "no") + "`");
                writer.WriteLine("Vertex buffer ready: `" + (bufferReady ? "yes" : "no") + "`");
                writer.WriteLine("Sprite batch observed: `" + (batchObserved ? "yes" : "no") + "`");
                writer.WriteLine("Ordering observed: `" + (orderingObserved ? "yes" : "no") + "`");
                writer.WriteLine("Alpha blending observed: `" + (alphaObserved ? "yes" : "no") + "`");
                writer.WriteLine("Batch quads submitted: `" + lastQuadCount.ToString(CultureInfo.InvariantCulture) + "`");
                writer.WriteLine("Batch vertices submitted: `" + lastVertexCount.ToString(CultureInfo.InvariantCulture) + "`");
                writer.WriteLine("Buffer uploads last frame: `" + lastFrameBufferUploads.ToString(CultureInfo.InvariantCulture) + "`");
                writer.WriteLine("Buffer uploads total: `" + totalBufferUploads.ToString(CultureInfo.InvariantCulture) + "`");
                writer.WriteLine("Texture id: `" + textureId.ToString(CultureInfo.InvariantCulture) + "`");
                writer.WriteLine("Program id: `" + programId.ToString(CultureInfo.InvariantCulture) + "`");
                writer.WriteLine("Vertex buffer id: `" + bufferId.ToString(CultureInfo.InvariantCulture) + "`");
                writer.WriteLine("Render count: `" + renderCount.ToString(CultureInfo.InvariantCulture) + "`");
                writer.WriteLine("Center ordering readback RGBA: `" + FormatColor(centerPixel) + "`");
                writer.WriteLine("Alpha overlap readback RGBA: `" + FormatColor(alphaPixel) + "`");
                writer.WriteLine("OpenGL renderer: `" + finalStatus.Renderer + "`");
                writer.WriteLine("OpenGL version: `" + finalStatus.Version + "`");
                writer.WriteLine("Function loader ready: `" + (finalStatus.FunctionLoaderReady ? "yes" : "no") + "`");
                writer.WriteLine("Optional functions loaded: `" + finalStatus.OptionalFunctionsLoaded.ToString(CultureInfo.InvariantCulture) + "`");
                writer.WriteLine("Optional functions missing: `" + finalStatus.OptionalFunctionsMissing.ToString(CultureInfo.InvariantCulture) + "`");
                if (!string.IsNullOrWhiteSpace(finalStatus.LastGlError)) writer.WriteLine("Last GL error check: `" + finalStatus.LastGlError.Replace("`", "'") + "`");
                if (!string.IsNullOrWhiteSpace(finalStatus.Error)) writer.WriteLine("Last OpenGL error: `" + finalStatus.Error.Replace("`", "'") + "`");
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
                if (failure != null) throw failure;
                throw new InvalidOperationException("OpenGL sprite batch probe failed. Report: " + reportPath);
            }

            Console.WriteLine("OpenGL sprite batch probe passed.");
            Console.WriteLine("Report: " + reportPath);
            Console.WriteLine("Texture: " + selected.SourcePath + ", quads " + lastQuadCount.ToString(CultureInfo.InvariantCulture) + ", vertices " + lastVertexCount.ToString(CultureInfo.InvariantCulture));
        }

        private static void CopyStatus(DeadSignalOpenGlSpriteBatchProbeControl control, out bool textureUploaded, out bool shaderReady, out bool bufferReady, out bool batchObserved, out bool orderingObserved, out bool alphaObserved, out int textureId, out int programId, out int bufferId, out int renderCount, out int lastQuadCount, out int lastVertexCount, out int lastFrameBufferUploads, out int totalBufferUploads, out Color centerPixel, out Color alphaPixel)
        {
            textureUploaded = control.TextureUploaded;
            shaderReady = control.ShaderProgramReady;
            bufferReady = control.VertexBufferReady;
            batchObserved = control.BatchObserved;
            orderingObserved = control.OrderingObserved;
            alphaObserved = control.AlphaObserved;
            textureId = control.TextureId;
            programId = control.ProgramId;
            bufferId = control.VertexBufferId;
            renderCount = control.RenderCount;
            lastQuadCount = control.LastQuadCount;
            lastVertexCount = control.LastVertexCount;
            lastFrameBufferUploads = control.LastFrameBufferUploads;
            totalBufferUploads = control.TotalBufferUploads;
            centerPixel = control.CenterPixel;
            alphaPixel = control.AlphaPixel;
        }

        private static TextureRegistryEntry SelectTexture(DeadSignalTextureRegistry registry)
        {
            TextureRegistryEntry fallback = null;
            for (int i = 0; i < registry.Entries.Count; i++)
            {
                TextureRegistryEntry entry = registry.Entries[i];
                if (!IsLoadable(registry, entry)) continue;
                if (fallback == null) fallback = entry;
                string text = (entry.AtlasGroup + " " + entry.SourcePath + " " + entry.Id).ToLowerInvariant();
                if (text.Contains("pink_pistol") || text.Contains("card")) return entry;
            }
            return fallback;
        }

        private static bool IsLoadable(DeadSignalTextureRegistry registry, TextureRegistryEntry entry)
        {
            if (registry == null || entry == null || entry.Missing || entry.Width <= 0 || entry.Height <= 0) return false;
            string path = Path.GetFullPath(Path.Combine(registry.ClientRoot, entry.SourcePath.Replace('/', Path.DirectorySeparatorChar)));
            return File.Exists(path);
        }

        private static Bitmap BuildProbeAtlas(string sourcePath)
        {
            Bitmap output = new Bitmap(128, 128, PixelFormat.Format32bppArgb);
            using (Graphics g = Graphics.FromImage(output))
            {
                g.CompositingMode = CompositingMode.SourceCopy;
                g.Clear(Color.FromArgb(0, 0, 0, 0));
                using (Brush red = new SolidBrush(Color.FromArgb(255, 240, 40, 48))) g.FillRectangle(red, 0, 0, 32, 32);
                using (Brush blue = new SolidBrush(Color.FromArgb(128, 80, 110, 255))) g.FillRectangle(blue, 32, 0, 32, 32);
                using (Brush marker = new SolidBrush(Color.FromArgb(255, 84, 238, 188))) g.FillRectangle(marker, 64, 0, 32, 32);
                using (Bitmap source = new Bitmap(sourcePath))
                {
                    g.InterpolationMode = InterpolationMode.NearestNeighbor;
                    g.DrawImage(source, Fit(source.Width, source.Height, new Rectangle(96, 0, 32, 32)));
                }
                using (Brush checkerA = new SolidBrush(Color.FromArgb(255, 28, 34, 48)))
                using (Brush checkerB = new SolidBrush(Color.FromArgb(255, 72, 82, 112)))
                {
                    for (int y = 64; y < 128; y += 8)
                    {
                        for (int x = 0; x < 64; x += 8)
                        {
                            g.FillRectangle(((x + y) / 8) % 2 == 0 ? checkerA : checkerB, x, y, 8, 8);
                        }
                    }
                }
            }
            return output;
        }

        private static Rectangle Fit(int sourceWidth, int sourceHeight, Rectangle box)
        {
            double scale = Math.Min(box.Width / Math.Max(1.0, sourceWidth), box.Height / Math.Max(1.0, sourceHeight));
            int width = Math.Max(1, (int)Math.Round(sourceWidth * scale));
            int height = Math.Max(1, (int)Math.Round(sourceHeight * scale));
            int x = box.X + (box.Width - width) / 2;
            int y = box.Y + (box.Height - height) / 2;
            return new Rectangle(x, y, width, height);
        }

        private static string FormatColor(Color color)
        {
            return color.R.ToString(CultureInfo.InvariantCulture) + "," + color.G.ToString(CultureInfo.InvariantCulture) + "," + color.B.ToString(CultureInfo.InvariantCulture) + "," + color.A.ToString(CultureInfo.InvariantCulture);
        }

        private static string SafeName(string value)
        {
            foreach (char c in Path.GetInvalidFileNameChars()) value = value.Replace(c, '_');
            return value.Replace(' ', '_');
        }
    }
}
