using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace DeadSignalNative
{
    internal sealed class DeadSignalOpenGlWeaponOverlayBatchRenderer : IDisposable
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

        public DeadSignalOpenGlWeaponOverlayBatchRenderer(DeadSignalOpenGlFunctionLoader loader)
        {
            if (loader == null) throw new ArgumentNullException("loader");
            program = new DeadSignalOpenGlShaderProgram(loader, VertexShaderSource, FragmentShaderSource);
            colorLocation = program.GetAttributeLocation("aColor");
            if (colorLocation < 0) throw new InvalidOperationException("OpenGL weapon overlay shader color attribute lookup failed.");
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

        public void RenderBatch(DeadSignalOpenGlTexture texture, IList<GpuWeaponOverlayQuad> quads, RectangleF whiteSource, int viewportWidth, int viewportHeight)
        {
            if (texture == null) throw new ArgumentNullException("texture");
            if (quads == null) throw new ArgumentNullException("quads");
            if (quads.Count == 0) return;

            float[] vertices = new float[quads.Count * 6 * 8];
            int cursor = 0;
            for (int i = 0; i < quads.Count; i++)
            {
                GpuWeaponOverlayQuad quad = quads[i];
                RectangleF src = quad.UseWhiteSource ? whiteSource : quad.SourcePixels;
                float u0 = Clamp01(src.Left / Math.Max(1f, texture.Width));
                float u1 = Clamp01(src.Right / Math.Max(1f, texture.Width));
                float v0 = Clamp01(src.Top / Math.Max(1f, texture.Height));
                float v1 = Clamp01(src.Bottom / Math.Max(1f, texture.Height));

                AddVertex(vertices, ref cursor, quad.TopLeft, u0, v0, quad.TopLeftColor, viewportWidth, viewportHeight);
                AddVertex(vertices, ref cursor, quad.TopRight, u1, v0, quad.TopRightColor, viewportWidth, viewportHeight);
                AddVertex(vertices, ref cursor, quad.BottomRight, u1, v1, quad.BottomRightColor, viewportWidth, viewportHeight);
                AddVertex(vertices, ref cursor, quad.TopLeft, u0, v0, quad.TopLeftColor, viewportWidth, viewportHeight);
                AddVertex(vertices, ref cursor, quad.BottomRight, u1, v1, quad.BottomRightColor, viewportWidth, viewportHeight);
                AddVertex(vertices, ref cursor, quad.BottomLeft, u0, v1, quad.BottomLeftColor, viewportWidth, viewportHeight);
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
                    IntPtr target = data.Stride >= 0 ? IntPtr.Add(data.Scan0, y * data.Stride) : IntPtr.Add(data.Scan0, (height - 1 - y) * -data.Stride);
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

        private static void AddVertex(float[] vertices, ref int cursor, PointF point, float u, float v, Color color, int viewportWidth, int viewportHeight)
        {
            vertices[cursor++] = ToNdcX(point.X, viewportWidth);
            vertices[cursor++] = ToNdcY(point.Y, viewportHeight);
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

    internal sealed class DeadSignalOpenGlWeaponOverlayProbeControl : Control
    {
        private readonly GpuWeaponPassControl weaponSource = new GpuWeaponPassControl();
        private DeadSignalOpenGlContext context;
        private DeadSignalOpenGlTexture texture;
        private DeadSignalOpenGlWeaponOverlayBatchRenderer renderer;
        private Bitmap uploadAtlas;
        private RectangleF whiteSource = RectangleF.Empty;

        public bool VSync = true;
        public string Error = "";

        public DeadSignalOpenGlStatus Status
        {
            get { return context != null ? context.Status : new DeadSignalOpenGlStatus(); }
        }

        public DeadSignalOpenGlWeaponOverlayProbeControl()
        {
            SetStyle(ControlStyles.Opaque | ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint, true);
            BackColor = Color.Black;
            TabStop = false;
        }

        public DeadSignalOpenGlWeaponOverlayFrame CaptureFrame(GpuWeaponProbeScenario scenario)
        {
            if (!IsHandleCreated) CreateControl();
            if (context == null) context = new DeadSignalOpenGlContext(this);
            DeadSignalOpenGlWeaponOverlayFrame frame = null;
            string renderError;
            bool ok = context.Render(Color.FromArgb(7, 8, 10), VSync, delegate(DeadSignalOpenGlFunctionLoader loader, int width, int height)
            {
                if (uploadAtlas == null)
                {
                    using (Bitmap baseAtlas = weaponSource.CreateAtlasBitmapCopy())
                    {
                        uploadAtlas = BuildUploadAtlas(baseAtlas, out whiteSource);
                    }
                }
                if (texture == null) texture = new DeadSignalOpenGlTexture(loader, uploadAtlas, "weapon-overlay-atlas");
                if (renderer == null) renderer = new DeadSignalOpenGlWeaponOverlayBatchRenderer(loader);

                GpuWeaponOverlayScene scene = weaponSource.BuildOverlayScene(scenario, width, height);
                Stopwatch clock = Stopwatch.StartNew();
                renderer.RenderBatch(texture, scene.Quads, whiteSource, width, height);
                clock.Stop();
                Bitmap bitmap = renderer.ReadFrame(width, height);
                frame = new DeadSignalOpenGlWeaponOverlayFrame(scene, bitmap, texture.Id, renderer.ProgramId, renderer.VertexBufferId, renderer.LastQuadCount, renderer.LastVertexCount, renderer.LastFrameBufferUploads, clock.Elapsed.TotalMilliseconds);
            }, out renderError);
            Error = renderError;
            if (!ok) throw new InvalidOperationException("OpenGL weapon overlay render failed: " + renderError);
            if (frame == null || frame.Frame == null) throw new InvalidOperationException("OpenGL weapon overlay pass did not produce a frame.");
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
            if (disposing) weaponSource.Dispose();
            base.Dispose(disposing);
        }

        private void ReleaseContext()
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

        private static Bitmap BuildUploadAtlas(Bitmap source, out RectangleF whiteSource)
        {
            if (source == null) throw new ArgumentNullException("source");
            Bitmap output = new Bitmap(source.Width, source.Height + 4, PixelFormat.Format32bppPArgb);
            using (Graphics g = Graphics.FromImage(output))
            {
                g.CompositingMode = System.Drawing.Drawing2D.CompositingMode.SourceCopy;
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
    }

    internal sealed class DeadSignalOpenGlWeaponOverlayFrame
    {
        public readonly GpuWeaponOverlayScene Scene;
        public readonly Bitmap Frame;
        public readonly int TextureId;
        public readonly int ProgramId;
        public readonly int VertexBufferId;
        public readonly int QuadCount;
        public readonly int VertexCount;
        public readonly int BufferUploads;
        public readonly double GpuMs;

        public DeadSignalOpenGlWeaponOverlayFrame(GpuWeaponOverlayScene scene, Bitmap frame, int textureId, int programId, int vertexBufferId, int quadCount, int vertexCount, int bufferUploads, double gpuMs)
        {
            Scene = scene;
            Frame = frame;
            TextureId = textureId;
            ProgramId = programId;
            VertexBufferId = vertexBufferId;
            QuadCount = quadCount;
            VertexCount = vertexCount;
            BufferUploads = bufferUploads;
            GpuMs = gpuMs;
        }
    }

    internal static class DeadSignalOpenGlWeaponOverlayPassProbe
    {
        public static void Run(string buildName)
        {
            string cleanBuild = string.IsNullOrWhiteSpace(buildName) ? "Client" : buildName.Trim();
            string root = AppDomain.CurrentDomain.BaseDirectory;
            string stamp = DateTime.UtcNow.ToString("yyyyMMdd_HHmmss", CultureInfo.InvariantCulture);
            string outputDir = Path.Combine(root, "diagnostics", "opengl_weapon_overlay", SafeName(cleanBuild) + "_" + stamp);
            Directory.CreateDirectory(outputDir);

            Exception failure = null;
            List<GpuWeaponValidation> validations = new List<GpuWeaponValidation>();
            using (Form form = new Form())
            using (DeadSignalOpenGlWeaponOverlayProbeControl control = new DeadSignalOpenGlWeaponOverlayProbeControl())
            {
                form.Text = cleanBuild + " OpenGL Weapon Overlay Probe";
                form.StartPosition = FormStartPosition.CenterScreen;
                form.ClientSize = new Size(1280, 720);
                form.BackColor = Color.Black;
                form.FormBorderStyle = FormBorderStyle.FixedSingle;
                form.MaximizeBox = false;
                form.MinimizeBox = false;
                control.Dock = DockStyle.Fill;
                form.Controls.Add(control);
                form.Shown += delegate
                {
                    try
                    {
                        Application.DoEvents();
                        validations.Add(Capture(control, GpuWeaponProbeScenario.BunkerHipReloadSprint, Path.Combine(outputDir, "01_opengl_weapon_hip_reload_sprint.png")));
                        validations.Add(Capture(control, GpuWeaponProbeScenario.BunkerAdsAndSkins, Path.Combine(outputDir, "02_opengl_weapon_ads_card_skins_prompt.png")));
                        validations.Add(Capture(control, GpuWeaponProbeScenario.ColditzWeapons, Path.Combine(outputDir, "03_opengl_weapon_colditz_ww2_thompson.png")));
                        validations.Add(Capture(control, GpuWeaponProbeScenario.Actions, Path.Combine(outputDir, "04_opengl_weapon_knife_grenade_amulet.png")));
                        validations.Add(Capture(control, GpuWeaponProbeScenario.SplitScreenOverlays, Path.Combine(outputDir, "05_opengl_weapon_splitscreen_overlay_prompts.png")));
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

            if (failure != null) throw new InvalidOperationException("OpenGL weapon overlay pass probe failed.", failure);
            if (validations.Count == 0) throw new InvalidOperationException("OpenGL weapon overlay pass probe did not produce validation data.");

            bool allPassed = true;
            for (int i = 0; i < validations.Count; i++)
            {
                if (!validations[i].Passed) allPassed = false;
            }

            string reportPath = Path.Combine(outputDir, "opengl_weapon_overlay_report.md");
            using (StreamWriter writer = new StreamWriter(reportPath, false))
            {
                writer.WriteLine("# OpenGL Weapon Overlay Pass Probe");
                writer.WriteLine();
                writer.WriteLine("Build: `" + cleanBuild + "`");
                writer.WriteLine("Date UTC: `" + DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture) + "`");
                writer.WriteLine();
                writer.WriteLine("This Prompt 9 diagnostic probe renders first-person weapons and held items through the OpenGL shader/VBO batch path. It covers hip-fire, ADS alignment, recoil/sprint/reload poses, knife, grenade, amulet healing, trading-card pistol skins, out-of-ammo prompt blocks, and split-screen player-specific overlays. Use `--opengl-weapon-overlay-probe` for the stricter production gate.");
                writer.WriteLine();
                writer.WriteLine("## Validation");
                writer.WriteLine();
                writer.WriteLine("| Capture | Frames | ADS | Max ADS error | Quads | Vertices | Uploads | Prompt | Split | Card skin | Required art | Bad bg | GPU ms | Result |");
                writer.WriteLine("|---|---:|---:|---:|---:|---:|---:|---|---|---|---|---:|---:|---|");
                for (int i = 0; i < validations.Count; i++)
                {
                    GpuWeaponValidation v = validations[i];
                    writer.WriteLine("| `" + Path.GetFileName(v.CapturePath) + "` | " +
                        v.RenderedFrames.ToString(CultureInfo.InvariantCulture) + " | " +
                        v.AdsChecks.ToString(CultureInfo.InvariantCulture) + " | " +
                        v.MaxAdsError.ToString("0.000", CultureInfo.InvariantCulture) + " | " +
                        v.QuadCount.ToString(CultureInfo.InvariantCulture) + " | " +
                        v.VertexCount.ToString(CultureInfo.InvariantCulture) + " | " +
                        v.BufferUploads.ToString(CultureInfo.InvariantCulture) + " | " +
                        (v.HasOutOfAmmoPrompt ? "yes" : "no") + " | " +
                        (v.HasSplitView ? "yes" : "no") + " | " +
                        (v.CardSkinOk ? "pass" : "fail") + " | " +
                        (v.RequiredArtOk ? "pass" : "fail") + " | " +
                        v.BadBackgroundPixels.ToString(CultureInfo.InvariantCulture) + " | " +
                        v.GpuMs.ToString("0.00", CultureInfo.InvariantCulture) + " | " +
                        (v.Passed ? "pass" : "fail") + " |");
                }
            }

            Console.WriteLine("OpenGL weapon overlay pass probe complete.");
            Console.WriteLine("Folder: " + outputDir);
            Console.WriteLine("Report: " + reportPath);
            for (int i = 0; i < validations.Count; i++)
            {
                GpuWeaponValidation v = validations[i];
                Console.WriteLine(Path.GetFileName(v.CapturePath) +
                    " passed=" + v.Passed.ToString(CultureInfo.InvariantCulture) +
                    " frames=" + v.RenderedFrames.ToString(CultureInfo.InvariantCulture) +
                    " adsChecks=" + v.AdsChecks.ToString(CultureInfo.InvariantCulture) +
                    " quads=" + v.QuadCount.ToString(CultureInfo.InvariantCulture) +
                    " gpuMs=" + v.GpuMs.ToString("0.00", CultureInfo.InvariantCulture));
            }
            if (!allPassed) throw new InvalidOperationException("OpenGL weapon overlay pass validation failed. See report: " + reportPath);
        }

        private static GpuWeaponValidation Capture(DeadSignalOpenGlWeaponOverlayProbeControl control, GpuWeaponProbeScenario scenario, string path)
        {
            DeadSignalOpenGlWeaponOverlayFrame frame = control.CaptureFrame(scenario);
            frame.Frame.Save(path, ImageFormat.Png);
            GpuWeaponValidation validation = frame.Scene.Validation;
            GpuWeaponPassControl.FinalizeValidation(validation, frame.Frame, path, frame.GpuMs);
            validation.QuadCount = frame.QuadCount;
            validation.VertexCount = frame.VertexCount;
            validation.BufferUploads = frame.BufferUploads;
            validation.HasMelee = frame.Scene.HasMelee;
            validation.HasGrenade = frame.Scene.HasGrenade;
            validation.HasAmulet = frame.Scene.HasAmulet;
            validation.HasOutOfAmmoPrompt = frame.Scene.HasOutOfAmmoPrompt;
            validation.HasSplitView = frame.Scene.HasSplitView;
            validation.HasCardSkin = frame.Scene.HasCardSkin;
            validation.Passed = validation.Passed && validation.QuadCount >= validation.RenderedFrames + 8 && validation.VertexCount == validation.QuadCount * 6 && validation.BufferUploads == 1;
            if (scenario == GpuWeaponProbeScenario.Actions) validation.Passed = validation.Passed && validation.HasMelee && validation.HasGrenade && validation.HasAmulet;
            if (scenario == GpuWeaponProbeScenario.BunkerAdsAndSkins) validation.Passed = validation.Passed && validation.HasCardSkin && validation.HasOutOfAmmoPrompt;
            if (scenario == GpuWeaponProbeScenario.SplitScreenOverlays) validation.Passed = validation.Passed && validation.HasSplitView && validation.HasOutOfAmmoPrompt;
            frame.Frame.Dispose();
            return validation;
        }

        private static string SafeName(string value)
        {
            foreach (char c in Path.GetInvalidFileNameChars()) value = value.Replace(c, '_');
            return value.Replace(' ', '_');
        }
    }
}
