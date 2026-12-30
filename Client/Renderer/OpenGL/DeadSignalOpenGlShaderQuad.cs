using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;

namespace DeadSignalNative
{
    internal sealed class DeadSignalOpenGlShaderProgram : IDisposable
    {
        private const uint GL_VERTEX_SHADER = 0x8B31;
        private const uint GL_FRAGMENT_SHADER = 0x8B30;
        private const uint GL_COMPILE_STATUS = 0x8B81;
        private const uint GL_LINK_STATUS = 0x8B82;
        private const uint GL_INFO_LOG_LENGTH = 0x8B84;

        private readonly GlDeleteProgramDelegate glDeleteProgram;
        private readonly GlUseProgramDelegate glUseProgram;
        private readonly GlGetAttribLocationDelegate glGetAttribLocation;
        private readonly GlGetUniformLocationDelegate glGetUniformLocation;
        private readonly GlUniform1iDelegate glUniform1i;
        private int programId;

        public readonly int PositionLocation;
        public readonly int TexCoordLocation;
        public readonly int TextureLocation;
        public string CompileLog = "";

        public int Id { get { return programId; } }

        public DeadSignalOpenGlShaderProgram(DeadSignalOpenGlFunctionLoader loader, string vertexSource, string fragmentSource)
        {
            if (loader == null) throw new ArgumentNullException("loader");
            GlCreateShaderDelegate glCreateShader = loader.GetDelegate<GlCreateShaderDelegate>("glCreateShader");
            GlShaderSourceDelegate glShaderSource = loader.GetDelegate<GlShaderSourceDelegate>("glShaderSource");
            GlCompileShaderDelegate glCompileShader = loader.GetDelegate<GlCompileShaderDelegate>("glCompileShader");
            GlGetShaderivDelegate glGetShaderiv = loader.GetDelegate<GlGetShaderivDelegate>("glGetShaderiv");
            GlGetShaderInfoLogDelegate glGetShaderInfoLog = loader.GetDelegate<GlGetShaderInfoLogDelegate>("glGetShaderInfoLog");
            GlDeleteShaderDelegate glDeleteShader = loader.GetDelegate<GlDeleteShaderDelegate>("glDeleteShader");
            GlCreateProgramDelegate glCreateProgram = loader.GetDelegate<GlCreateProgramDelegate>("glCreateProgram");
            GlAttachShaderDelegate glAttachShader = loader.GetDelegate<GlAttachShaderDelegate>("glAttachShader");
            GlLinkProgramDelegate glLinkProgram = loader.GetDelegate<GlLinkProgramDelegate>("glLinkProgram");
            GlGetProgramivDelegate glGetProgramiv = loader.GetDelegate<GlGetProgramivDelegate>("glGetProgramiv");
            GlGetProgramInfoLogDelegate glGetProgramInfoLog = loader.GetDelegate<GlGetProgramInfoLogDelegate>("glGetProgramInfoLog");
            glDeleteProgram = loader.GetDelegate<GlDeleteProgramDelegate>("glDeleteProgram");
            glUseProgram = loader.GetDelegate<GlUseProgramDelegate>("glUseProgram");
            glGetAttribLocation = loader.GetDelegate<GlGetAttribLocationDelegate>("glGetAttribLocation");
            glGetUniformLocation = loader.GetDelegate<GlGetUniformLocationDelegate>("glGetUniformLocation");
            glUniform1i = loader.GetDelegate<GlUniform1iDelegate>("glUniform1i");

            int vertex = CompileShader(GL_VERTEX_SHADER, vertexSource, glCreateShader, glShaderSource, glCompileShader, glGetShaderiv, glGetShaderInfoLog, glDeleteShader);
            int fragment = 0;
            try
            {
                fragment = CompileShader(GL_FRAGMENT_SHADER, fragmentSource, glCreateShader, glShaderSource, glCompileShader, glGetShaderiv, glGetShaderInfoLog, glDeleteShader);
                programId = glCreateProgram();
                if (programId == 0) throw new InvalidOperationException("glCreateProgram returned 0.");
                glAttachShader(programId, vertex);
                glAttachShader(programId, fragment);
                glLinkProgram(programId);
                int[] linked = new int[1];
                glGetProgramiv(programId, GL_LINK_STATUS, linked);
                if (linked[0] == 0)
                {
                    string log = ReadProgramLog(programId, glGetProgramiv, glGetProgramInfoLog);
                    CompileLog = log;
                    throw new InvalidOperationException("OpenGL shader program link failed: " + log);
                }
            }
            finally
            {
                if (vertex != 0) glDeleteShader(vertex);
                if (fragment != 0) glDeleteShader(fragment);
            }

            PositionLocation = glGetAttribLocation(programId, "aPosition");
            TexCoordLocation = glGetAttribLocation(programId, "aTexCoord");
            TextureLocation = glGetUniformLocation(programId, "uTexture");
            if (PositionLocation < 0 || TexCoordLocation < 0 || TextureLocation < 0)
            {
                throw new InvalidOperationException("OpenGL shader attribute/uniform lookup failed.");
            }
        }

        public void Use()
        {
            glUseProgram(programId);
            glUniform1i(TextureLocation, 0);
        }

        public void Stop()
        {
            glUseProgram(0);
        }

        public int GetAttributeLocation(string name)
        {
            if (string.IsNullOrEmpty(name) || glGetAttribLocation == null || programId == 0) return -1;
            return glGetAttribLocation(programId, name);
        }

        public void Dispose()
        {
            if (programId == 0 || glDeleteProgram == null) return;
            glDeleteProgram(programId);
            programId = 0;
        }

        private int CompileShader(uint type, string source, GlCreateShaderDelegate glCreateShader, GlShaderSourceDelegate glShaderSource, GlCompileShaderDelegate glCompileShader, GlGetShaderivDelegate glGetShaderiv, GlGetShaderInfoLogDelegate glGetShaderInfoLog, GlDeleteShaderDelegate glDeleteShader)
        {
            int shader = glCreateShader(type);
            if (shader == 0) throw new InvalidOperationException("glCreateShader returned 0.");
            string[] sources = new string[] { source ?? "" };
            int[] lengths = new int[] { sources[0].Length };
            glShaderSource(shader, 1, sources, lengths);
            glCompileShader(shader);
            int[] compiled = new int[1];
            glGetShaderiv(shader, GL_COMPILE_STATUS, compiled);
            if (compiled[0] == 0)
            {
                string log = ReadShaderLog(shader, glGetShaderiv, glGetShaderInfoLog);
                glDeleteShader(shader);
                CompileLog = log;
                throw new InvalidOperationException("OpenGL shader compile failed: " + log);
            }
            return shader;
        }

        private static string ReadShaderLog(int shader, GlGetShaderivDelegate glGetShaderiv, GlGetShaderInfoLogDelegate glGetShaderInfoLog)
        {
            int[] length = new int[1];
            glGetShaderiv(shader, GL_INFO_LOG_LENGTH, length);
            if (length[0] <= 1) return "";
            StringBuilder builder = new StringBuilder(length[0]);
            int written;
            glGetShaderInfoLog(shader, length[0], out written, builder);
            return builder.ToString();
        }

        private static string ReadProgramLog(int program, GlGetProgramivDelegate glGetProgramiv, GlGetProgramInfoLogDelegate glGetProgramInfoLog)
        {
            int[] length = new int[1];
            glGetProgramiv(program, GL_INFO_LOG_LENGTH, length);
            if (length[0] <= 1) return "";
            StringBuilder builder = new StringBuilder(length[0]);
            int written;
            glGetProgramInfoLog(program, length[0], out written, builder);
            return builder.ToString();
        }

        [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate int GlCreateShaderDelegate(uint type);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate void GlShaderSourceDelegate(int shader, int count, string[] sources, int[] lengths);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate void GlCompileShaderDelegate(int shader);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate void GlGetShaderivDelegate(int shader, uint pname, int[] parameters);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate void GlGetShaderInfoLogDelegate(int shader, int maxLength, out int length, StringBuilder infoLog);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate void GlDeleteShaderDelegate(int shader);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate int GlCreateProgramDelegate();
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate void GlAttachShaderDelegate(int program, int shader);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate void GlLinkProgramDelegate(int program);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate void GlGetProgramivDelegate(int program, uint pname, int[] parameters);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate void GlGetProgramInfoLogDelegate(int program, int maxLength, out int length, StringBuilder infoLog);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate void GlUseProgramDelegate(int program);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate void GlDeleteProgramDelegate(int program);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate int GlGetAttribLocationDelegate(int program, string name);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate int GlGetUniformLocationDelegate(int program, string name);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate void GlUniform1iDelegate(int location, int value);
    }

    internal sealed class DeadSignalOpenGlShaderQuadRenderer : IDisposable
    {
        private const uint GL_TEXTURE_2D = DeadSignalOpenGlTexture.GL_TEXTURE_2D;
        private const uint GL_RGBA = DeadSignalOpenGlTexture.GL_RGBA;
        private const uint GL_UNSIGNED_BYTE = DeadSignalOpenGlTexture.GL_UNSIGNED_BYTE;
        private const uint GL_BLEND = 0x0BE2;
        private const uint GL_DEPTH_TEST = 0x0B71;
        private const uint GL_SRC_ALPHA = 0x0302;
        private const uint GL_ONE_MINUS_SRC_ALPHA = 0x0303;
        private const uint GL_ARRAY_BUFFER = 0x8892;
        private const uint GL_STATIC_DRAW = 0x88E4;
        private const uint GL_FLOAT = 0x1406;
        private const uint GL_TRIANGLES = 0x0004;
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

        public DeadSignalOpenGlShaderQuadRenderer(DeadSignalOpenGlFunctionLoader loader)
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

        public RectangleF RenderCentered(DeadSignalOpenGlTexture texture, int viewportWidth, int viewportHeight)
        {
            if (texture == null) throw new ArgumentNullException("texture");
            float scale = Math.Min(viewportWidth * 0.55f / texture.Width, viewportHeight * 0.65f / texture.Height);
            scale = Math.Max(1.0f, Math.Min(3.0f, scale));
            float drawWidth = texture.Width * scale;
            float drawHeight = texture.Height * scale;
            float x = (viewportWidth - drawWidth) * 0.5f;
            float y = (viewportHeight - drawHeight) * 0.5f;
            float x0 = ToNdcX(x, viewportWidth);
            float x1 = ToNdcX(x + drawWidth, viewportWidth);
            float y0 = ToNdcY(y, viewportHeight);
            float y1 = ToNdcY(y + drawHeight, viewportHeight);

            float[] vertices = new float[]
            {
                x0, y0, 0f, 0f,
                x1, y0, 1f, 0f,
                x1, y1, 1f, 1f,
                x0, y0, 0f, 0f,
                x1, y1, 1f, 1f,
                x0, y1, 0f, 1f
            };

            glDisable(GL_DEPTH_TEST);
            glEnable(GL_BLEND);
            glBlendFunc(GL_SRC_ALPHA, GL_ONE_MINUS_SRC_ALPHA);
            glActiveTexture(0x84C0);
            glBindTexture(GL_TEXTURE_2D, texture.Id);
            program.Use();
            glBindBuffer(GL_ARRAY_BUFFER, vertexBuffer);
            glBufferData(GL_ARRAY_BUFFER, new IntPtr(vertices.Length * sizeof(float)), vertices, GL_STATIC_DRAW);
            glEnableVertexAttribArray(program.PositionLocation);
            glEnableVertexAttribArray(program.TexCoordLocation);
            glVertexAttribPointer(program.PositionLocation, 2, GL_FLOAT, false, 16, IntPtr.Zero);
            glVertexAttribPointer(program.TexCoordLocation, 2, GL_FLOAT, false, 16, TexCoordOffset);
            glDrawArrays(GL_TRIANGLES, 0, 6);
            glDisableVertexAttribArray(program.PositionLocation);
            glDisableVertexAttribArray(program.TexCoordLocation);
            glBindBuffer(GL_ARRAY_BUFFER, 0);
            program.Stop();
            glBindTexture(GL_TEXTURE_2D, 0);
            return new RectangleF(x, y, drawWidth, drawHeight);
        }

        public Color ReadPixel(int x, int y)
        {
            byte[] pixel = new byte[4];
            glReadPixels(Math.Max(0, x), Math.Max(0, y), 1, 1, GL_RGBA, GL_UNSIGNED_BYTE, pixel);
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

    internal sealed class DeadSignalOpenGlShaderQuadProbeControl : Control
    {
        private readonly Bitmap probeBitmap;
        private readonly string sourcePath;
        private DeadSignalOpenGlContext context;
        private DeadSignalOpenGlTexture texture;
        private DeadSignalOpenGlShaderQuadRenderer renderer;

        public bool VSync = true;
        public bool TextureUploaded;
        public bool ShaderProgramReady;
        public bool VertexBufferReady;
        public bool QuadObserved;
        public int TextureId;
        public int ProgramId;
        public int VertexBufferId;
        public int RenderCount;
        public string Error = "";
        public Color CenterPixel = Color.Empty;
        public RectangleF LastQuadBounds = RectangleF.Empty;

        public DeadSignalOpenGlShaderQuadProbeControl(Bitmap probeBitmap, string sourcePath)
        {
            if (probeBitmap == null) throw new ArgumentNullException("probeBitmap");
            this.probeBitmap = new Bitmap(probeBitmap);
            this.sourcePath = sourcePath ?? "";
            SetStyle(ControlStyles.Opaque | ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint, true);
            BackColor = Color.Black;
        }

        public DeadSignalOpenGlStatus Status
        {
            get { return context != null ? context.Status : new DeadSignalOpenGlStatus(); }
        }

        public bool RenderShaderQuad()
        {
            if (IsDisposed || !IsHandleCreated || Width <= 0 || Height <= 0) return false;
            if (context == null) context = new DeadSignalOpenGlContext(this);
            string renderError;
            bool ok = context.Render(Color.FromArgb(8, 11, 24), VSync, delegate(DeadSignalOpenGlFunctionLoader loader, int width, int height)
            {
                if (texture == null)
                {
                    texture = new DeadSignalOpenGlTexture(loader, probeBitmap, sourcePath);
                    TextureId = texture.Id;
                    TextureUploaded = TextureId != 0;
                }
                if (renderer == null)
                {
                    renderer = new DeadSignalOpenGlShaderQuadRenderer(loader);
                    ProgramId = renderer.ProgramId;
                    VertexBufferId = renderer.VertexBufferId;
                    ShaderProgramReady = ProgramId != 0;
                    VertexBufferReady = VertexBufferId != 0;
                }
                LastQuadBounds = renderer.RenderCentered(texture, width, height);
                CenterPixel = renderer.ReadPixel(width / 2, height / 2);
                QuadObserved = CenterPixel.G >= 150 && CenterPixel.R >= 40 && CenterPixel.B >= 80;
                RenderCount++;
            }, out renderError);
            Error = renderError;
            return ok;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            RenderShaderQuad();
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
            if (disposing) probeBitmap.Dispose();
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
    }

    internal static class DeadSignalOpenGlShaderQuadProbe
    {
        public static void Run(string buildName)
        {
            string cleanBuild = string.IsNullOrWhiteSpace(buildName) ? "Client" : buildName.Trim();
            string root = AppDomain.CurrentDomain.BaseDirectory;
            string stamp = DateTime.UtcNow.ToString("yyyyMMdd_HHmmss", CultureInfo.InvariantCulture);
            string outputDir = Path.Combine(root, "diagnostics", "opengl_shader_quad_probe", "opengl_shader_quad_probe_" + SafeName(cleanBuild) + "_" + stamp);
            Directory.CreateDirectory(outputDir);
            string reportPath = Path.Combine(outputDir, "opengl_shader_quad_probe_report.md");

            DeadSignalTextureRegistry registry = DeadSignalTextureRegistry.Build();
            TextureRegistryEntry selected = SelectTexture(registry);
            if (selected == null) throw new InvalidOperationException("No loadable texture registry entry found for OpenGL shader quad probe.");
            string selectedPath = Path.GetFullPath(Path.Combine(registry.ClientRoot, selected.SourcePath.Replace('/', Path.DirectorySeparatorChar)));

            Bitmap probeBitmap = BuildProbeBitmap(selectedPath);
            string probePngPath = Path.Combine(outputDir, "opengl_shader_quad_source.png");
            probeBitmap.Save(probePngPath, ImageFormat.Png);

            bool rendered = false;
            Exception failure = null;
            DeadSignalOpenGlStatus finalStatus = new DeadSignalOpenGlStatus();
            bool textureUploaded = false;
            bool shaderReady = false;
            bool bufferReady = false;
            bool quadObserved = false;
            int textureId = 0;
            int programId = 0;
            int bufferId = 0;
            int renderCount = 0;
            Color centerPixel = Color.Empty;
            RectangleF bounds = RectangleF.Empty;

            using (probeBitmap)
            using (Form form = new Form())
            using (DeadSignalOpenGlShaderQuadProbeControl control = new DeadSignalOpenGlShaderQuadProbeControl(probeBitmap, selected.SourcePath))
            using (Timer timer = new Timer())
            {
                form.Text = cleanBuild + " OpenGL Shader Quad Probe";
                form.StartPosition = FormStartPosition.CenterScreen;
                form.ClientSize = new Size(720, 420);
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
                        if (ticks == 2) form.ClientSize = new Size(800, 450);
                        if (!control.RenderShaderQuad())
                        {
                            finalStatus = control.Status;
                            throw new InvalidOperationException("OpenGL shader quad render failed: " + control.Error);
                        }
                        rendered = true;
                        if (ticks >= 4)
                        {
                            timer.Stop();
                            finalStatus = control.Status;
                            textureUploaded = control.TextureUploaded;
                            shaderReady = control.ShaderProgramReady;
                            bufferReady = control.VertexBufferReady;
                            quadObserved = control.QuadObserved;
                            textureId = control.TextureId;
                            programId = control.ProgramId;
                            bufferId = control.VertexBufferId;
                            renderCount = control.RenderCount;
                            centerPixel = control.CenterPixel;
                            bounds = control.LastQuadBounds;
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
                        if (!control.RenderShaderQuad())
                        {
                            finalStatus = control.Status;
                            throw new InvalidOperationException("Initial OpenGL shader quad render failed: " + control.Error);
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

            bool passed = failure == null && rendered && textureUploaded && shaderReady && bufferReady && quadObserved && finalStatus.FunctionLoaderReady;
            using (StreamWriter writer = new StreamWriter(reportPath, false))
            {
                writer.WriteLine("# OpenGL Shader Quad Probe");
                writer.WriteLine();
                writer.WriteLine("Build: `" + cleanBuild + "`");
                writer.WriteLine("Date UTC: `" + DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture) + "`");
                writer.WriteLine("Result: `" + (passed ? "passed" : "failed") + "`");
                writer.WriteLine("Selected registry texture: `" + selected.SourcePath + "`");
                writer.WriteLine("Selected atlas group: `" + selected.AtlasGroup + "`");
                writer.WriteLine("Diagnostic source PNG: `" + probePngPath + "`");
                writer.WriteLine("Texture uploaded: `" + (textureUploaded ? "yes" : "no") + "`");
                writer.WriteLine("Shader program ready: `" + (shaderReady ? "yes" : "no") + "`");
                writer.WriteLine("Vertex buffer ready: `" + (bufferReady ? "yes" : "no") + "`");
                writer.WriteLine("Textured shader quad observed: `" + (quadObserved ? "yes" : "no") + "`");
                writer.WriteLine("Texture id: `" + textureId.ToString(CultureInfo.InvariantCulture) + "`");
                writer.WriteLine("Program id: `" + programId.ToString(CultureInfo.InvariantCulture) + "`");
                writer.WriteLine("Vertex buffer id: `" + bufferId.ToString(CultureInfo.InvariantCulture) + "`");
                writer.WriteLine("Render count: `" + renderCount.ToString(CultureInfo.InvariantCulture) + "`");
                writer.WriteLine("Center readback RGBA: `" + centerPixel.R.ToString(CultureInfo.InvariantCulture) + "," + centerPixel.G.ToString(CultureInfo.InvariantCulture) + "," + centerPixel.B.ToString(CultureInfo.InvariantCulture) + "," + centerPixel.A.ToString(CultureInfo.InvariantCulture) + "`");
                writer.WriteLine("Quad bounds: `" + bounds.X.ToString("0.0", CultureInfo.InvariantCulture) + "," + bounds.Y.ToString("0.0", CultureInfo.InvariantCulture) + " " + bounds.Width.ToString("0.0", CultureInfo.InvariantCulture) + "x" + bounds.Height.ToString("0.0", CultureInfo.InvariantCulture) + "`");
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
                throw new InvalidOperationException("OpenGL shader quad probe failed. Report: " + reportPath);
            }

            Console.WriteLine("OpenGL shader quad probe passed.");
            Console.WriteLine("Report: " + reportPath);
            Console.WriteLine("Texture: " + selected.SourcePath + ", program " + programId.ToString(CultureInfo.InvariantCulture) + ", buffer " + bufferId.ToString(CultureInfo.InvariantCulture));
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

        private static Bitmap BuildProbeBitmap(string sourcePath)
        {
            using (Bitmap source = new Bitmap(sourcePath))
            {
                Bitmap output = new Bitmap(128, 128, PixelFormat.Format32bppArgb);
                using (Graphics g = Graphics.FromImage(output))
                {
                    g.Clear(Color.FromArgb(255, 8, 11, 24));
                    g.InterpolationMode = InterpolationMode.NearestNeighbor;
                    Rectangle dest = Fit(source.Width, source.Height, new Rectangle(14, 14, 100, 100));
                    g.DrawImage(source, dest);
                    using (Pen border = new Pen(Color.FromArgb(255, 252, 192, 72), 4f)) g.DrawRectangle(border, 3, 3, 122, 122);
                    using (Brush marker = new SolidBrush(Color.FromArgb(255, 84, 238, 188))) g.FillRectangle(marker, 56, 56, 16, 16);
                }
                return output;
            }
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

        private static string SafeName(string value)
        {
            foreach (char c in Path.GetInvalidFileNameChars()) value = value.Replace(c, '_');
            return value.Replace(' ', '_');
        }
    }
}
