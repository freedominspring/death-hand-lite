using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace DeadSignalNative
{
    internal sealed class DeadSignalOpenGlTexture : IDisposable
    {
        public const uint GL_TEXTURE_2D = 0x0DE1;
        public const uint GL_RGBA = 0x1908;
        public const uint GL_BGRA = 0x80E1;
        public const uint GL_UNSIGNED_BYTE = 0x1401;
        public const uint GL_TEXTURE_MIN_FILTER = 0x2801;
        public const uint GL_TEXTURE_MAG_FILTER = 0x2800;
        public const uint GL_TEXTURE_WRAP_S = 0x2802;
        public const uint GL_TEXTURE_WRAP_T = 0x2803;
        public const int GL_NEAREST = 0x2600;
        public const int GL_CLAMP_TO_EDGE = 0x812F;
        public const uint GL_UNPACK_ALIGNMENT = 0x0CF5;

        private readonly GlDeleteTexturesDelegate glDeleteTextures;
        private readonly GlBindTextureDelegate glBindTexture;
        private readonly GlTexImage2DDelegate glTexImage2D;
        private readonly GlTexSubImage2DDelegate glTexSubImage2D;
        private readonly GlPixelStoreiDelegate glPixelStorei;
        private int textureId;

        public readonly int Width;
        public readonly int Height;
        public readonly string SourcePath;

        public int Id { get { return textureId; } }

        public DeadSignalOpenGlTexture(DeadSignalOpenGlFunctionLoader loader, Bitmap source, string sourcePath)
        {
            if (loader == null) throw new ArgumentNullException("loader");
            if (source == null) throw new ArgumentNullException("source");
            Width = Math.Max(1, source.Width);
            Height = Math.Max(1, source.Height);
            SourcePath = sourcePath ?? "";

            GlGenTexturesDelegate glGenTextures = loader.GetDelegate<GlGenTexturesDelegate>("glGenTextures");
            glBindTexture = loader.GetDelegate<GlBindTextureDelegate>("glBindTexture");
            GlTexParameteriDelegate glTexParameteri = loader.GetDelegate<GlTexParameteriDelegate>("glTexParameteri");
            glTexImage2D = loader.GetDelegate<GlTexImage2DDelegate>("glTexImage2D");
            glTexSubImage2D = loader.GetDelegate<GlTexSubImage2DDelegate>("glTexSubImage2D");
            glPixelStorei = loader.GetDelegate<GlPixelStoreiDelegate>("glPixelStorei");
            glDeleteTextures = loader.GetDelegate<GlDeleteTexturesDelegate>("glDeleteTextures");

            int[] ids = new int[1];
            glGenTextures(1, ids);
            textureId = ids[0];
            if (textureId == 0) throw new InvalidOperationException("glGenTextures returned texture id 0.");

            glBindTexture(GL_TEXTURE_2D, textureId);
            glPixelStorei(GL_UNPACK_ALIGNMENT, 1);
            glTexParameteri(GL_TEXTURE_2D, GL_TEXTURE_MIN_FILTER, GL_NEAREST);
            glTexParameteri(GL_TEXTURE_2D, GL_TEXTURE_MAG_FILTER, GL_NEAREST);
            glTexParameteri(GL_TEXTURE_2D, GL_TEXTURE_WRAP_S, GL_CLAMP_TO_EDGE);
            glTexParameteri(GL_TEXTURE_2D, GL_TEXTURE_WRAP_T, GL_CLAMP_TO_EDGE);
            UploadBitmap(source, true);
            glBindTexture(GL_TEXTURE_2D, 0);
        }

        public void Update(Bitmap source)
        {
            if (source == null) throw new ArgumentNullException("source");
            if (source.Width != Width || source.Height != Height)
            {
                throw new InvalidOperationException("Texture update dimensions do not match existing OpenGL texture.");
            }
            glBindTexture(GL_TEXTURE_2D, textureId);
            glPixelStorei(GL_UNPACK_ALIGNMENT, 1);
            UploadBitmap(source, false);
            glBindTexture(GL_TEXTURE_2D, 0);
        }

        private void UploadBitmap(Bitmap source, bool createStorage)
        {
            Bitmap upload = null;
            Bitmap lockSource = source;
            PixelFormat format = source.PixelFormat;
            bool direct = format == PixelFormat.Format32bppArgb || format == PixelFormat.Format32bppPArgb;
            if (!direct)
            {
                upload = new Bitmap(Width, Height, PixelFormat.Format32bppArgb);
                using (Graphics g = Graphics.FromImage(upload))
                {
                    g.CompositingMode = System.Drawing.Drawing2D.CompositingMode.SourceCopy;
                    g.DrawImage(source, 0, 0, Width, Height);
                }
                lockSource = upload;
                format = PixelFormat.Format32bppArgb;
            }

            BitmapData data = lockSource.LockBits(new Rectangle(0, 0, Width, Height), ImageLockMode.ReadOnly, format);
            try
            {
                if (createStorage) glTexImage2D(GL_TEXTURE_2D, 0, (int)GL_RGBA, Width, Height, 0, GL_BGRA, GL_UNSIGNED_BYTE, data.Scan0);
                else glTexSubImage2D(GL_TEXTURE_2D, 0, 0, 0, Width, Height, GL_BGRA, GL_UNSIGNED_BYTE, data.Scan0);
            }
            finally
            {
                lockSource.UnlockBits(data);
                if (upload != null) upload.Dispose();
            }
        }

        public void Bind()
        {
            if (textureId != 0) glBindTexture(GL_TEXTURE_2D, textureId);
        }

        public void Dispose()
        {
            if (textureId == 0 || glDeleteTextures == null) return;
            int[] ids = new int[] { textureId };
            glDeleteTextures(1, ids);
            textureId = 0;
        }

        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        private delegate void GlGenTexturesDelegate(int n, int[] textures);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        private delegate void GlDeleteTexturesDelegate(int n, int[] textures);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        private delegate void GlBindTextureDelegate(uint target, int texture);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        private delegate void GlTexParameteriDelegate(uint target, uint pname, int param);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        private delegate void GlTexImage2DDelegate(uint target, int level, int internalFormat, int width, int height, int border, uint format, uint type, IntPtr pixels);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        private delegate void GlTexSubImage2DDelegate(uint target, int level, int xoffset, int yoffset, int width, int height, uint format, uint type, IntPtr pixels);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        private delegate void GlPixelStoreiDelegate(uint pname, int param);
    }

    internal sealed class DeadSignalOpenGlTexturedQuad
    {
        private const uint GL_TEXTURE_2D = DeadSignalOpenGlTexture.GL_TEXTURE_2D;
        private const uint GL_RGBA = DeadSignalOpenGlTexture.GL_RGBA;
        private const uint GL_UNSIGNED_BYTE = DeadSignalOpenGlTexture.GL_UNSIGNED_BYTE;
        private const uint GL_BLEND = 0x0BE2;
        private const uint GL_DEPTH_TEST = 0x0B71;
        private const uint GL_SRC_ALPHA = 0x0302;
        private const uint GL_ONE_MINUS_SRC_ALPHA = 0x0303;
        private const uint GL_PROJECTION = 0x1701;
        private const uint GL_MODELVIEW = 0x1700;
        private const uint GL_QUADS = 0x0007;

        private readonly GlEnableDelegate glEnable;
        private readonly GlDisableDelegate glDisable;
        private readonly GlBlendFuncDelegate glBlendFunc;
        private readonly GlMatrixModeDelegate glMatrixMode;
        private readonly GlLoadIdentityDelegate glLoadIdentity;
        private readonly GlOrthoDelegate glOrtho;
        private readonly GlColor4fDelegate glColor4f;
        private readonly GlBeginDelegate glBegin;
        private readonly GlEndDelegate glEnd;
        private readonly GlTexCoord2fDelegate glTexCoord2f;
        private readonly GlVertex2fDelegate glVertex2f;
        private readonly GlBindTextureDelegate glBindTexture;
        private readonly GlReadPixelsDelegate glReadPixels;

        public DeadSignalOpenGlTexturedQuad(DeadSignalOpenGlFunctionLoader loader)
        {
            glEnable = loader.GetDelegate<GlEnableDelegate>("glEnable");
            glDisable = loader.GetDelegate<GlDisableDelegate>("glDisable");
            glBlendFunc = loader.GetDelegate<GlBlendFuncDelegate>("glBlendFunc");
            glMatrixMode = loader.GetDelegate<GlMatrixModeDelegate>("glMatrixMode");
            glLoadIdentity = loader.GetDelegate<GlLoadIdentityDelegate>("glLoadIdentity");
            glOrtho = loader.GetDelegate<GlOrthoDelegate>("glOrtho");
            glColor4f = loader.GetDelegate<GlColor4fDelegate>("glColor4f");
            glBegin = loader.GetDelegate<GlBeginDelegate>("glBegin");
            glEnd = loader.GetDelegate<GlEndDelegate>("glEnd");
            glTexCoord2f = loader.GetDelegate<GlTexCoord2fDelegate>("glTexCoord2f");
            glVertex2f = loader.GetDelegate<GlVertex2fDelegate>("glVertex2f");
            glBindTexture = loader.GetDelegate<GlBindTextureDelegate>("glBindTexture");
            glReadPixels = loader.GetDelegate<GlReadPixelsDelegate>("glReadPixels");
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

            glDisable(GL_DEPTH_TEST);
            glEnable(GL_TEXTURE_2D);
            glEnable(GL_BLEND);
            glBlendFunc(GL_SRC_ALPHA, GL_ONE_MINUS_SRC_ALPHA);
            glMatrixMode(GL_PROJECTION);
            glLoadIdentity();
            glOrtho(0, viewportWidth, viewportHeight, 0, -1, 1);
            glMatrixMode(GL_MODELVIEW);
            glLoadIdentity();
            glColor4f(1f, 1f, 1f, 1f);
            texture.Bind();
            glBegin(GL_QUADS);
            glTexCoord2f(0f, 0f); glVertex2f(x, y);
            glTexCoord2f(1f, 0f); glVertex2f(x + drawWidth, y);
            glTexCoord2f(1f, 1f); glVertex2f(x + drawWidth, y + drawHeight);
            glTexCoord2f(0f, 1f); glVertex2f(x, y + drawHeight);
            glEnd();
            glBindTexture(GL_TEXTURE_2D, 0);
            glDisable(GL_TEXTURE_2D);
            return new RectangleF(x, y, drawWidth, drawHeight);
        }

        public Color ReadPixel(int x, int y)
        {
            byte[] pixel = new byte[4];
            glReadPixels(Math.Max(0, x), Math.Max(0, y), 1, 1, GL_RGBA, GL_UNSIGNED_BYTE, pixel);
            return Color.FromArgb(pixel[3], pixel[0], pixel[1], pixel[2]);
        }

        [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate void GlEnableDelegate(uint cap);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate void GlDisableDelegate(uint cap);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate void GlBlendFuncDelegate(uint sfactor, uint dfactor);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate void GlMatrixModeDelegate(uint mode);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate void GlLoadIdentityDelegate();
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate void GlOrthoDelegate(double left, double right, double bottom, double top, double zNear, double zFar);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate void GlColor4fDelegate(float red, float green, float blue, float alpha);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate void GlBeginDelegate(uint mode);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate void GlEndDelegate();
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate void GlTexCoord2fDelegate(float s, float t);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate void GlVertex2fDelegate(float x, float y);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate void GlBindTextureDelegate(uint target, int texture);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate void GlReadPixelsDelegate(int x, int y, int width, int height, uint format, uint type, byte[] pixels);
    }

    internal sealed class DeadSignalOpenGlTextureProbeControl : Control
    {
        private readonly Bitmap probeBitmap;
        private readonly string sourcePath;
        private DeadSignalOpenGlContext context;
        private DeadSignalOpenGlTexture texture;
        private DeadSignalOpenGlTexturedQuad quad;

        public bool VSync = true;
        public bool UploadObserved;
        public bool QuadObserved;
        public int TextureId;
        public int TextureWidth;
        public int TextureHeight;
        public int RenderCount;
        public string Error = "";
        public Color CenterPixel = Color.Empty;
        public RectangleF LastQuadBounds = RectangleF.Empty;

        public DeadSignalOpenGlTextureProbeControl(Bitmap probeBitmap, string sourcePath)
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

        public bool RenderTexture()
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
                    TextureWidth = texture.Width;
                    TextureHeight = texture.Height;
                    UploadObserved = TextureId != 0;
                }
                if (quad == null) quad = new DeadSignalOpenGlTexturedQuad(loader);
                LastQuadBounds = quad.RenderCentered(texture, width, height);
                CenterPixel = quad.ReadPixel(width / 2, height / 2);
                QuadObserved = CenterPixel.G >= 150 && CenterPixel.R >= 40 && CenterPixel.B >= 80;
                RenderCount++;
            }, out renderError);
            Error = renderError;
            return ok;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            RenderTexture();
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
            if (context != null && texture != null)
            {
                string cleanupError;
                context.RunWithCurrent(delegate(DeadSignalOpenGlFunctionLoader loader)
                {
                    texture.Dispose();
                    texture = null;
                }, out cleanupError);
            }
            if (context != null)
            {
                context.Dispose();
                context = null;
            }
        }
    }

    internal static class DeadSignalOpenGlTextureUploadProbe
    {
        public static void Run(string buildName)
        {
            string cleanBuild = string.IsNullOrWhiteSpace(buildName) ? "Client" : buildName.Trim();
            string root = AppDomain.CurrentDomain.BaseDirectory;
            string stamp = DateTime.UtcNow.ToString("yyyyMMdd_HHmmss", CultureInfo.InvariantCulture);
            string outputDir = Path.Combine(root, "diagnostics", "opengl_texture_upload_probe", "opengl_texture_upload_probe_" + SafeName(cleanBuild) + "_" + stamp);
            Directory.CreateDirectory(outputDir);
            string reportPath = Path.Combine(outputDir, "opengl_texture_upload_probe_report.md");

            DeadSignalTextureRegistry registry = DeadSignalTextureRegistry.Build();
            TextureRegistryEntry selected = SelectTexture(registry);
            if (selected == null) throw new InvalidOperationException("No loadable texture registry entry found for OpenGL texture upload probe.");
            string selectedPath = Path.GetFullPath(Path.Combine(registry.ClientRoot, selected.SourcePath.Replace('/', Path.DirectorySeparatorChar)));

            Bitmap probeBitmap = BuildProbeBitmap(selectedPath);
            string probePngPath = Path.Combine(outputDir, "opengl_texture_upload_source.png");
            probeBitmap.Save(probePngPath, ImageFormat.Png);

            bool rendered = false;
            Exception failure = null;
            DeadSignalOpenGlStatus finalStatus = new DeadSignalOpenGlStatus();
            bool uploadObserved = false;
            bool quadObserved = false;
            int textureId = 0;
            int textureWidth = probeBitmap.Width;
            int textureHeight = probeBitmap.Height;
            int renderCount = 0;
            Color centerPixel = Color.Empty;
            RectangleF bounds = RectangleF.Empty;

            using (probeBitmap)
            using (Form form = new Form())
            using (DeadSignalOpenGlTextureProbeControl control = new DeadSignalOpenGlTextureProbeControl(probeBitmap, selected.SourcePath))
            using (Timer timer = new Timer())
            {
                form.Text = cleanBuild + " OpenGL Texture Upload Probe";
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
                        if (!control.RenderTexture())
                        {
                            finalStatus = control.Status;
                            throw new InvalidOperationException("OpenGL texture render failed: " + control.Error);
                        }
                        rendered = true;
                        if (ticks >= 4)
                        {
                            timer.Stop();
                            finalStatus = control.Status;
                            uploadObserved = control.UploadObserved;
                            quadObserved = control.QuadObserved;
                            textureId = control.TextureId;
                            textureWidth = control.TextureWidth;
                            textureHeight = control.TextureHeight;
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
                        if (!control.RenderTexture())
                        {
                            finalStatus = control.Status;
                            throw new InvalidOperationException("Initial OpenGL texture render failed: " + control.Error);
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

            bool passed = failure == null && rendered && uploadObserved && quadObserved && finalStatus.FunctionLoaderReady;
            using (StreamWriter writer = new StreamWriter(reportPath, false))
            {
                writer.WriteLine("# OpenGL Texture Upload Probe");
                writer.WriteLine();
                writer.WriteLine("Build: `" + cleanBuild + "`");
                writer.WriteLine("Date UTC: `" + DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture) + "`");
                writer.WriteLine("Result: `" + (passed ? "passed" : "failed") + "`");
                writer.WriteLine("Selected registry texture: `" + selected.SourcePath + "`");
                writer.WriteLine("Selected atlas group: `" + selected.AtlasGroup + "`");
                writer.WriteLine("Diagnostic source PNG: `" + probePngPath + "`");
                writer.WriteLine("Texture uploaded: `" + (uploadObserved ? "yes" : "no") + "`");
                writer.WriteLine("Texture id: `" + textureId.ToString(CultureInfo.InvariantCulture) + "`");
                writer.WriteLine("Texture size: `" + textureWidth.ToString(CultureInfo.InvariantCulture) + "x" + textureHeight.ToString(CultureInfo.InvariantCulture) + "`");
                writer.WriteLine("Textured quad observed: `" + (quadObserved ? "yes" : "no") + "`");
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
                throw new InvalidOperationException("OpenGL texture upload probe failed. Report: " + reportPath);
            }

            Console.WriteLine("OpenGL texture upload probe passed.");
            Console.WriteLine("Report: " + reportPath);
            Console.WriteLine("Texture: " + selected.SourcePath + " -> " + textureWidth.ToString(CultureInfo.InvariantCulture) + "x" + textureHeight.ToString(CultureInfo.InvariantCulture));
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
