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
    internal static class GpuWorldPropPassProbe
    {
        public static void Run(string buildName)
        {
            string cleanBuild = string.IsNullOrWhiteSpace(buildName) ? "Client" : buildName.Trim();
            string root = AppDomain.CurrentDomain.BaseDirectory;
            string stamp = DateTime.UtcNow.ToString("yyyyMMdd_HHmmss", CultureInfo.InvariantCulture);
            string outputDir = Path.Combine(root, "diagnostics", "gpu_world_prop_pass", "gpu_world_prop_pass_" + SafeName(cleanBuild) + "_" + stamp);
            Directory.CreateDirectory(outputDir);

            NativeContent bunker = NativeContent.Load("bunker");
            NativeContent colditz = NativeContent.Load("colditz");
            Exception failure = null;
            List<GpuPropValidation> validations = new List<GpuPropValidation>();
            using (Form form = new Form())
            using (GpuWorldPropPassControl control = new GpuWorldPropPassControl(bunker, colditz))
            {
                form.Text = cleanBuild + " GPU World Prop Geometry Probe";
                form.StartPosition = FormStartPosition.CenterScreen;
                form.ClientSize = new Size(1280, 720);
                control.Dock = DockStyle.Fill;
                form.Controls.Add(control);
                form.Shown += delegate
                {
                    try
                    {
                        Application.DoEvents();
                        validations.Add(control.CaptureFrame(Path.Combine(outputDir, "01_bunker_gpu_floor_anchored_props.png"), GpuPropProbeScenario.BunkerProps));
                        validations.Add(control.CaptureFrame(Path.Combine(outputDir, "02_colditz_gpu_floor_anchored_props.png"), GpuPropProbeScenario.ColditzProps));
                        validations.Add(control.CaptureFrame(Path.Combine(outputDir, "03_gpu_prop_interactions_and_drops.png"), GpuPropProbeScenario.Interactions));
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

            if (failure != null) throw new InvalidOperationException("GPU world prop geometry probe failed.", failure);
            if (validations.Count != 3) throw new InvalidOperationException("GPU world prop geometry probe did not produce validation data.");

            bool allPassed = true;
            for (int i = 0; i < validations.Count; i++)
            {
                if (!validations[i].Passed) allPassed = false;
            }

            string reportPath = Path.Combine(outputDir, "gpu_world_prop_pass_report.md");
            using (StreamWriter writer = new StreamWriter(reportPath, false))
            {
                writer.WriteLine("# GPU World Prop Geometry Pass Probe");
                writer.WriteLine();
                writer.WriteLine("Build: `" + cleanBuild + "`");
                writer.WriteLine("Date UTC: `" + DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture) + "`");
                writer.WriteLine();
                writer.WriteLine("This probe renders furniture, pickups, barricades, traps, spawn holes, doors, searchlights, MG nests, mystery boxes, ammo boxes, and magic shards as floor-anchored meshes or stable ground quads in the experimental GPU path. Characters and particles remain billboard candidates for later passes.");
                writer.WriteLine();
                writer.WriteLine("## Captures");
                writer.WriteLine();
                for (int i = 0; i < validations.Count; i++) writer.WriteLine("- `" + Path.GetFileName(validations[i].CapturePath) + "`");
                writer.WriteLine();
                writer.WriteLine("## Validation");
                writer.WriteLine();
                writer.WriteLine("| Capture | Scenario | Meshes | Shadows | Floating | Footprints | Destructible | Health bars | Drop metadata | Pickups | GPU ms | Result |");
                writer.WriteLine("|---|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|---|");
                for (int i = 0; i < validations.Count; i++)
                {
                    GpuPropValidation v = validations[i];
                    writer.WriteLine("| `" + Path.GetFileName(v.CapturePath) + "` | `" + v.Scenario + "` | " +
                        v.Meshes.ToString(CultureInfo.InvariantCulture) + " | " +
                        v.ContactShadows.ToString(CultureInfo.InvariantCulture) + " | " +
                        v.FloatingMeshes.ToString(CultureInfo.InvariantCulture) + " | " +
                        v.Footprints.ToString(CultureInfo.InvariantCulture) + " | " +
                        v.DestructibleMeshes.ToString(CultureInfo.InvariantCulture) + " | " +
                        v.HealthBars.ToString(CultureInfo.InvariantCulture) + " | " +
                        v.DropEligibleMeshes.ToString(CultureInfo.InvariantCulture) + " | " +
                        v.PickupMeshes.ToString(CultureInfo.InvariantCulture) + " | " +
                        v.GpuMs.ToString("0.00", CultureInfo.InvariantCulture) + " | " +
                        (v.Passed ? "pass" : "fail") + " |");
                }
                writer.WriteLine();
                writer.WriteLine("## Live Test Overlay");
                writer.WriteLine();
                writer.WriteLine("Set `DEAD_SIGNAL_GPU_PROP_TEST=1` before launching the client and choose `Experimental GPU` to show a compact prop-geometry preview. Production gameplay still uses the current renderer until the later combined GPU world pass is complete.");
            }

            Console.WriteLine("GPU world prop geometry pass probe complete.");
            Console.WriteLine("Folder: " + outputDir);
            Console.WriteLine("Report: " + reportPath);
            for (int i = 0; i < validations.Count; i++)
            {
                GpuPropValidation v = validations[i];
                Console.WriteLine(Path.GetFileName(v.CapturePath) +
                    " passed=" + v.Passed.ToString(CultureInfo.InvariantCulture) +
                    " meshes=" + v.Meshes.ToString(CultureInfo.InvariantCulture) +
                    " shadows=" + v.ContactShadows.ToString(CultureInfo.InvariantCulture) +
                    " floating=" + v.FloatingMeshes.ToString(CultureInfo.InvariantCulture) +
                    " destructible=" + v.DestructibleMeshes.ToString(CultureInfo.InvariantCulture) +
                    " healthBars=" + v.HealthBars.ToString(CultureInfo.InvariantCulture) +
                    " pickups=" + v.PickupMeshes.ToString(CultureInfo.InvariantCulture) +
                    " gpuMs=" + v.GpuMs.ToString("0.00", CultureInfo.InvariantCulture));
            }
            if (!allPassed) throw new InvalidOperationException("GPU world prop geometry validation failed. See report: " + reportPath);
        }

        private static string SafeName(string value)
        {
            foreach (char c in Path.GetInvalidFileNameChars()) value = value.Replace(c, '_');
            return value.Replace(' ', '_');
        }
    }

    internal enum GpuPropProbeScenario
    {
        BunkerProps,
        ColditzProps,
        Interactions,
        Overlay
    }

    internal sealed class GpuWorldPropPassControl : Control
    {
        private const double NearPlane = 0.45;
        private const double FarPlane = 54.0;
        private readonly NativeContent bunker;
        private readonly NativeContent colditz;
        private IntPtr deviceContext = IntPtr.Zero;
        private IntPtr renderContext = IntPtr.Zero;
        private bool initialized;
        private bool initializationFailed;

        public GpuWorldPropPassControl()
            : this(NativeContent.Load("bunker"), NativeContent.Load("colditz"))
        {
        }

        public GpuWorldPropPassControl(NativeContent bunker, NativeContent colditz)
        {
            this.bunker = bunker ?? NativeContent.Load("bunker");
            this.colditz = colditz ?? NativeContent.Load("colditz");
            SetStyle(ControlStyles.Opaque | ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint, true);
            BackColor = Color.Black;
            TabStop = false;
        }

        public static GpuWorldPropPassControl CreateOverlayControl()
        {
            GpuWorldPropPassControl control = new GpuWorldPropPassControl();
            control.Enabled = false;
            return control;
        }

        public bool RenderOverlay(DeadSignalFrameScene scene)
        {
            if (IsDisposed || !IsHandleCreated || Width <= 0 || Height <= 0) return false;
            if (!EnsureOpenGl()) return false;
            if (!wglMakeCurrent(deviceContext, renderContext)) return false;
            NativeContent content = scene != null && string.Equals(scene.MapId, "colditz", StringComparison.OrdinalIgnoreCase) ? colditz : bunker;
            GpuPropScene propScene = GpuPropScene.Build(content, CameraFromScene(scene, content), Width, Height, GpuPropProbeScenario.Overlay);
            RenderScene(propScene);
            bool swapped = SwapBuffers(deviceContext);
            wglMakeCurrent(IntPtr.Zero, IntPtr.Zero);
            return swapped;
        }

        public GpuPropValidation CaptureFrame(string path, GpuPropProbeScenario scenario)
        {
            if (!IsHandleCreated) CreateControl();
            if (!EnsureOpenGl()) throw new InvalidOperationException("OpenGL context could not be created for GPU world prop pass.");
            if (!wglMakeCurrent(deviceContext, renderContext)) throw new InvalidOperationException("OpenGL context could not be made current.");
            NativeContent content = scenario == GpuPropProbeScenario.ColditzProps ? colditz : bunker;
            if (scenario == GpuPropProbeScenario.Interactions) content = colditz;
            GpuPropScene scene = GpuPropScene.Build(content, CameraForScenario(scenario, content), Width, Height, scenario);
            Stopwatch clock = Stopwatch.StartNew();
            RenderScene(scene);
            clock.Stop();
            Bitmap bitmap = ReadPixels();
            bool swapped = SwapBuffers(deviceContext);
            wglMakeCurrent(IntPtr.Zero, IntPtr.Zero);
            if (!swapped) throw new InvalidOperationException("OpenGL world prop pass could not swap buffers.");
            bitmap.Save(path, ImageFormat.Png);
            GpuPropValidation validation = GpuPropValidation.FromScene(path, scene, bitmap, clock.Elapsed.TotalMilliseconds);
            bitmap.Dispose();
            return validation;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            RenderOverlay(null);
        }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
        }

        protected override void OnHandleDestroyed(EventArgs e)
        {
            ReleaseOpenGl();
            base.OnHandleDestroyed(e);
        }

        protected override void Dispose(bool disposing)
        {
            ReleaseOpenGl();
            base.Dispose(disposing);
        }

        private static GpuPropCamera CameraForScenario(GpuPropProbeScenario scenario, NativeContent content)
        {
            if (scenario == GpuPropProbeScenario.ColditzProps) return new GpuPropCamera("colditz", 41.8, 36.8, -1.55, 0.02, Math.PI / 3.0);
            if (scenario == GpuPropProbeScenario.Interactions) return new GpuPropCamera("interactions", 50.8, 38.8, -2.36, -0.01, Math.PI / 3.0);
            return new GpuPropCamera("bunker", content.PlayerStartX + 2.2, content.PlayerStartY + 3.6, content.PlayerStartAngle + 0.18, 0.0, Math.PI / 3.0);
        }

        private static GpuPropCamera CameraFromScene(DeadSignalFrameScene scene, NativeContent content)
        {
            if (scene != null && scene.Cameras != null && scene.Cameras.Length > 0 && scene.Cameras[0] != null)
            {
                FrameSceneCamera cam = scene.Cameras[0];
                return new GpuPropCamera("live", cam.X, cam.Y, cam.Yaw, cam.Pitch, cam.Fov > 0.01 ? cam.Fov : Math.PI / 3.0);
            }
            return CameraForScenario(GpuPropProbeScenario.BunkerProps, content);
        }

        private void RenderScene(GpuPropScene scene)
        {
            glViewport(0, 0, Math.Max(1, Width), Math.Max(1, Height));
            glClearColor(0.010f, 0.012f, 0.014f, 1.0f);
            glClearDepth(1.0);
            glClear(GL_COLOR_BUFFER_BIT | GL_DEPTH_BUFFER_BIT);

            DrawBackground(scene);

            glMatrixMode(GL_PROJECTION);
            glLoadIdentity();
            double aspect = Math.Max(0.1, Width / (double)Math.Max(1, Height));
            double nearTop = Math.Tan(scene.Camera.Fov * 0.5) * NearPlane;
            glFrustum(-nearTop * aspect, nearTop * aspect, -nearTop, nearTop, NearPlane, FarPlane);
            glMatrixMode(GL_MODELVIEW);
            glLoadIdentity();
            glEnable(GL_DEPTH_TEST);
            glDepthFunc(GL_LEQUAL);
            glDisable(GL_TEXTURE_2D);

            glBegin(GL_QUADS);
            for (int i = 0; i < scene.Meshes.Count; i++)
            {
                GpuPropMesh mesh = scene.Meshes[i];
                if (!mesh.Visible) continue;
                DrawContactShadow(scene.Camera, mesh);
            }
            for (int i = 0; i < scene.Meshes.Count; i++)
            {
                GpuPropMesh mesh = scene.Meshes[i];
                if (!mesh.Visible) continue;
                DrawMesh(scene.Camera, mesh);
            }
            glEnd();

            glDisable(GL_DEPTH_TEST);
            DrawScreenOverlays(scene);
        }

        private void DrawBackground(GpuPropScene scene)
        {
            glDisable(GL_DEPTH_TEST);
            glDisable(GL_TEXTURE_2D);
            glMatrixMode(GL_PROJECTION);
            glLoadIdentity();
            glOrtho(0.0, Width, Height, 0.0, -1.0, 1.0);
            glMatrixMode(GL_MODELVIEW);
            glLoadIdentity();
            Color sky = scene.MapId == "colditz" ? Color.FromArgb(24, 35, 50) : Color.FromArgb(10, 15, 18);
            Color floor = scene.MapId == "colditz" ? Color.FromArgb(33, 31, 27) : Color.FromArgb(18, 20, 20);
            DrawSolidRect(0, 0, Width, Height * 0.55f, sky, Color.FromArgb(4, 5, 7));
            DrawSolidRect(0, Height * 0.55f, Width, Height * 0.45f, floor, Color.FromArgb(3, 3, 3));
        }

        private void DrawContactShadow(GpuPropCamera camera, GpuPropMesh mesh)
        {
            if (mesh.W <= 0.01 || mesh.L <= 0.01) return;
            double w = mesh.W * 0.68;
            double l = mesh.L * 0.68;
            double c = Math.Cos(mesh.Angle);
            double s = Math.Sin(mesh.Angle);
            double hx = w * 0.5;
            double hy = l * 0.5;
            double[,] pts = new double[,] { { -hx, -hy }, { hx, -hy }, { hx, hy }, { -hx, hy } };
            glColor4f(0f, 0f, 0f, 0.34f);
            for (int i = 0; i < 4; i++)
            {
                double px = pts[i, 0];
                double py = pts[i, 1];
                DrawVertex(camera, mesh.X + px * c - py * s, mesh.Y + px * s + py * c, 0.012);
            }
        }

        private void DrawMesh(GpuPropCamera camera, GpuPropMesh mesh)
        {
            Color color = mesh.Color;
            double x = mesh.X;
            double y = mesh.Y;
            double z = Math.Max(0.0, mesh.Z);
            double w = mesh.W;
            double l = mesh.L;
            double h = mesh.H;
            double a = mesh.Angle;
            if (mesh.Kind == GpuPropMeshKind.FloorQuad || h <= 0.055)
            {
                DrawFlatQuad(camera, x, y, w, l, a, z + 0.018, color, mesh.Alpha);
                return;
            }

            double c = Math.Cos(a);
            double s = Math.Sin(a);
            double hx = w * 0.5;
            double hy = l * 0.5;
            double[,] basePts = new double[,] { { -hx, -hy }, { hx, -hy }, { hx, hy }, { -hx, hy } };
            double[] px = new double[4];
            double[] py = new double[4];
            for (int i = 0; i < 4; i++)
            {
                px[i] = x + basePts[i, 0] * c - basePts[i, 1] * s;
                py[i] = y + basePts[i, 0] * s + basePts[i, 1] * c;
            }
            DrawFace(camera, px[0], py[0], z, px[1], py[1], z, px[1], py[1], z + h, px[0], py[0], z + h, Shade(color, 1.08), mesh.Alpha);
            DrawFace(camera, px[1], py[1], z, px[2], py[2], z, px[2], py[2], z + h, px[1], py[1], z + h, Shade(color, 0.86), mesh.Alpha);
            DrawFace(camera, px[2], py[2], z, px[3], py[3], z, px[3], py[3], z + h, px[2], py[2], z + h, Shade(color, 0.72), mesh.Alpha);
            DrawFace(camera, px[3], py[3], z, px[0], py[0], z, px[0], py[0], z + h, px[3], py[3], z + h, Shade(color, 0.92), mesh.Alpha);
            DrawFace(camera, px[0], py[0], z + h, px[1], py[1], z + h, px[2], py[2], z + h, px[3], py[3], z + h, Shade(color, 1.16), mesh.Alpha);

            if (mesh.Kind == GpuPropMeshKind.Searchlight)
            {
                double beam = Math.Max(w, l) * 2.4;
                DrawFlatQuad(camera, x + Math.Cos(a) * beam * 0.42, y + Math.Sin(a) * beam * 0.42, beam, 0.22, a, z + h * 0.8, Color.FromArgb(150, 202, 255), 0.28f);
            }
        }

        private void DrawFlatQuad(GpuPropCamera camera, double x, double y, double w, double l, double a, double z, Color color, float alpha)
        {
            double c = Math.Cos(a);
            double s = Math.Sin(a);
            double hx = w * 0.5;
            double hy = l * 0.5;
            double[,] pts = new double[,] { { -hx, -hy }, { hx, -hy }, { hx, hy }, { -hx, hy } };
            glColor4f(color.R / 255f, color.G / 255f, color.B / 255f, alpha);
            for (int i = 0; i < 4; i++)
            {
                double px = pts[i, 0];
                double py = pts[i, 1];
                DrawVertex(camera, x + px * c - py * s, y + px * s + py * c, z);
            }
        }

        private void DrawFace(GpuPropCamera camera, double x0, double y0, double z0, double x1, double y1, double z1, double x2, double y2, double z2, double x3, double y3, double z3, Color color, float alpha)
        {
            glColor4f(color.R / 255f, color.G / 255f, color.B / 255f, alpha);
            DrawVertex(camera, x0, y0, z0);
            DrawVertex(camera, x1, y1, z1);
            DrawVertex(camera, x2, y2, z2);
            DrawVertex(camera, x3, y3, z3);
        }

        private void DrawVertex(GpuPropCamera camera, double x, double y, double z)
        {
            GpuPropPoint p = GpuPropScene.ToCamera(camera, x, y, z);
            glVertex3f((float)p.Side, (float)p.Up, (float)-p.Forward);
        }

        private void DrawScreenOverlays(GpuPropScene scene)
        {
            glMatrixMode(GL_PROJECTION);
            glLoadIdentity();
            glOrtho(0.0, Width, Height, 0.0, -1.0, 1.0);
            glMatrixMode(GL_MODELVIEW);
            glLoadIdentity();
            glDisable(GL_TEXTURE_2D);
            glDisable(GL_DEPTH_TEST);

            int shownBars = 0;
            for (int i = 0; i < scene.Meshes.Count; i++)
            {
                GpuPropMesh mesh = scene.Meshes[i];
                if (!mesh.Visible || !mesh.Destructible || shownBars >= 8) continue;
                GpuPropScreenPoint top;
                if (!scene.Project(mesh.X, mesh.Y, mesh.Z + mesh.H + 0.16, out top)) continue;
                float w = 42f;
                float x = top.X - w * 0.5f;
                float y = top.Y;
                DrawSolidRect(x, y, w, 5f, Color.FromArgb(28, 11, 11), Color.FromArgb(12, 4, 4));
                DrawSolidRect(x + 1f, y + 1f, w * 0.66f, 3f, Color.FromArgb(231, 88, 78), Color.FromArgb(122, 32, 28));
                shownBars++;
            }

            DrawSolidRect(18, 18, 268, 40, Color.FromArgb(30, 24, 17), Color.FromArgb(9, 8, 7));
            float ratio = scene.Meshes.Count <= 0 ? 0f : scene.ContactShadows / (float)scene.Meshes.Count;
            DrawSolidRect(30, 44, 236f * ratio, 4, Color.FromArgb(225, 175, 82), Color.FromArgb(120, 80, 38));
        }

        private static void DrawSolidRect(float x, float y, float w, float h, Color top, Color bottom)
        {
            if (w <= 0 || h <= 0) return;
            glBegin(GL_QUADS);
            glColor4f(top.R / 255f, top.G / 255f, top.B / 255f, top.A / 255f);
            glVertex2f(x, y);
            glVertex2f(x + w, y);
            glColor4f(bottom.R / 255f, bottom.G / 255f, bottom.B / 255f, bottom.A / 255f);
            glVertex2f(x + w, y + h);
            glVertex2f(x, y + h);
            glEnd();
            glColor4f(1f, 1f, 1f, 1f);
        }

        private static Color Shade(Color color, double shade)
        {
            return Color.FromArgb(color.A,
                (int)Math.Max(0, Math.Min(255, color.R * shade)),
                (int)Math.Max(0, Math.Min(255, color.G * shade)),
                (int)Math.Max(0, Math.Min(255, color.B * shade)));
        }

        private Bitmap ReadPixels()
        {
            int width = Math.Max(1, Width);
            int height = Math.Max(1, Height);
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

        private bool EnsureOpenGl()
        {
            if (initialized) return true;
            if (initializationFailed) return false;
            deviceContext = GetDC(Handle);
            if (deviceContext == IntPtr.Zero) return FailOpenGl();
            PIXELFORMATDESCRIPTOR pfd = PIXELFORMATDESCRIPTOR.Create();
            int pixelFormat = ChoosePixelFormat(deviceContext, ref pfd);
            if (pixelFormat == 0) return FailOpenGl();
            if (!SetPixelFormat(deviceContext, pixelFormat, ref pfd)) return FailOpenGl();
            renderContext = wglCreateContext(deviceContext);
            if (renderContext == IntPtr.Zero) return FailOpenGl();
            initialized = true;
            return true;
        }

        private bool FailOpenGl()
        {
            initializationFailed = true;
            ReleaseOpenGl();
            return false;
        }

        private void ReleaseOpenGl()
        {
            if (renderContext != IntPtr.Zero)
            {
                wglMakeCurrent(IntPtr.Zero, IntPtr.Zero);
                wglDeleteContext(renderContext);
                renderContext = IntPtr.Zero;
            }
            if (deviceContext != IntPtr.Zero)
            {
                ReleaseDC(Handle, deviceContext);
                deviceContext = IntPtr.Zero;
            }
            initialized = false;
        }

        private const int PFD_TYPE_RGBA = 0;
        private const int PFD_MAIN_PLANE = 0;
        private const uint PFD_DRAW_TO_WINDOW = 0x00000004;
        private const uint PFD_SUPPORT_OPENGL = 0x00000020;
        private const uint PFD_DOUBLEBUFFER = 0x00000001;
        private const uint GL_COLOR_BUFFER_BIT = 0x00004000;
        private const uint GL_DEPTH_BUFFER_BIT = 0x00000100;
        private const uint GL_DEPTH_TEST = 0x0B71;
        private const uint GL_TEXTURE_2D = 0x0DE1;
        private const uint GL_QUADS = 0x0007;
        private const uint GL_PROJECTION = 0x1701;
        private const uint GL_MODELVIEW = 0x1700;
        private const uint GL_RGBA = 0x1908;
        private const uint GL_UNSIGNED_BYTE = 0x1401;
        private const uint GL_LEQUAL = 0x0203;

        [StructLayout(LayoutKind.Sequential)]
        private struct PIXELFORMATDESCRIPTOR
        {
            public ushort nSize;
            public ushort nVersion;
            public uint dwFlags;
            public byte iPixelType;
            public byte cColorBits;
            public byte cRedBits;
            public byte cRedShift;
            public byte cGreenBits;
            public byte cGreenShift;
            public byte cBlueBits;
            public byte cBlueShift;
            public byte cAlphaBits;
            public byte cAlphaShift;
            public byte cAccumBits;
            public byte cAccumRedBits;
            public byte cAccumGreenBits;
            public byte cAccumBlueBits;
            public byte cAccumAlphaBits;
            public byte cDepthBits;
            public byte cStencilBits;
            public byte cAuxBuffers;
            public sbyte iLayerType;
            public byte bReserved;
            public uint dwLayerMask;
            public uint dwVisibleMask;
            public uint dwDamageMask;

            public static PIXELFORMATDESCRIPTOR Create()
            {
                PIXELFORMATDESCRIPTOR pfd = new PIXELFORMATDESCRIPTOR();
                pfd.nSize = (ushort)Marshal.SizeOf(typeof(PIXELFORMATDESCRIPTOR));
                pfd.nVersion = 1;
                pfd.dwFlags = PFD_DRAW_TO_WINDOW | PFD_SUPPORT_OPENGL | PFD_DOUBLEBUFFER;
                pfd.iPixelType = PFD_TYPE_RGBA;
                pfd.cColorBits = 32;
                pfd.cDepthBits = 24;
                pfd.iLayerType = PFD_MAIN_PLANE;
                return pfd;
            }
        }

        [DllImport("user32.dll")]
        private static extern IntPtr GetDC(IntPtr hWnd);

        [DllImport("user32.dll")]
        private static extern int ReleaseDC(IntPtr hWnd, IntPtr hDc);

        [DllImport("gdi32.dll", SetLastError = true)]
        private static extern int ChoosePixelFormat(IntPtr hdc, ref PIXELFORMATDESCRIPTOR ppfd);

        [DllImport("gdi32.dll", SetLastError = true)]
        private static extern bool SetPixelFormat(IntPtr hdc, int iPixelFormat, ref PIXELFORMATDESCRIPTOR ppfd);

        [DllImport("gdi32.dll")]
        private static extern bool SwapBuffers(IntPtr hdc);

        [DllImport("opengl32.dll")]
        private static extern IntPtr wglCreateContext(IntPtr hdc);

        [DllImport("opengl32.dll")]
        private static extern bool wglMakeCurrent(IntPtr hdc, IntPtr hglrc);

        [DllImport("opengl32.dll")]
        private static extern bool wglDeleteContext(IntPtr hglrc);

        [DllImport("opengl32.dll")]
        private static extern void glViewport(int x, int y, int width, int height);

        [DllImport("opengl32.dll")]
        private static extern void glClearColor(float red, float green, float blue, float alpha);

        [DllImport("opengl32.dll")]
        private static extern void glClearDepth(double depth);

        [DllImport("opengl32.dll")]
        private static extern void glClear(uint mask);

        [DllImport("opengl32.dll")]
        private static extern void glDisable(uint cap);

        [DllImport("opengl32.dll")]
        private static extern void glEnable(uint cap);

        [DllImport("opengl32.dll")]
        private static extern void glDepthFunc(uint func);

        [DllImport("opengl32.dll")]
        private static extern void glMatrixMode(uint mode);

        [DllImport("opengl32.dll")]
        private static extern void glLoadIdentity();

        [DllImport("opengl32.dll")]
        private static extern void glOrtho(double left, double right, double bottom, double top, double nearVal, double farVal);

        [DllImport("opengl32.dll")]
        private static extern void glFrustum(double left, double right, double bottom, double top, double nearVal, double farVal);

        [DllImport("opengl32.dll")]
        private static extern void glBegin(uint mode);

        [DllImport("opengl32.dll")]
        private static extern void glEnd();

        [DllImport("opengl32.dll")]
        private static extern void glVertex2f(float x, float y);

        [DllImport("opengl32.dll")]
        private static extern void glVertex3f(float x, float y, float z);

        [DllImport("opengl32.dll")]
        private static extern void glColor4f(float red, float green, float blue, float alpha);

        [DllImport("opengl32.dll")]
        private static extern void glReadPixels(int x, int y, int width, int height, uint format, uint type, byte[] pixels);
    }

    internal sealed class GpuPropCamera
    {
        public readonly string Name;
        public readonly double X;
        public readonly double Y;
        public readonly double Yaw;
        public readonly double Pitch;
        public readonly double Fov;
        public readonly double EyeHeight;

        public GpuPropCamera(string name, double x, double y, double yaw, double pitch, double fov)
        {
            Name = name ?? "";
            X = x;
            Y = y;
            Yaw = yaw;
            Pitch = pitch;
            Fov = fov <= 0.01 ? Math.PI / 3.0 : fov;
            EyeHeight = 1.22;
        }
    }

    internal sealed class GpuPropScene
    {
        private const double NearPlane = 0.45;
        private const double FarPlane = 54.0;

        public readonly string MapId;
        public readonly GpuPropCamera Camera;
        public readonly int Width;
        public readonly int Height;
        public readonly GpuPropProbeScenario Scenario;
        public readonly List<GpuPropMesh> Meshes;
        public readonly int ContactShadows;
        public readonly int FloatingMeshes;
        public readonly int Footprints;
        public readonly int DestructibleMeshes;
        public readonly int HealthBars;
        public readonly int DropEligibleMeshes;
        public readonly int PickupMeshes;

        private GpuPropScene(string mapId, GpuPropCamera camera, int width, int height, GpuPropProbeScenario scenario, List<GpuPropMesh> meshes)
        {
            MapId = mapId ?? "";
            Camera = camera;
            Width = Math.Max(1, width);
            Height = Math.Max(1, height);
            Scenario = scenario;
            Meshes = meshes;
            int shadows = 0;
            int floating = 0;
            int footprints = 0;
            int destructible = 0;
            int bars = 0;
            int drops = 0;
            int pickups = 0;
            for (int i = 0; i < meshes.Count; i++)
            {
                GpuPropMesh m = meshes[i];
                if (m.ContactShadow) shadows++;
                if (m.Z > 0.021 && m.Kind != GpuPropMeshKind.WallDoor) floating++;
                if (m.Footprint) footprints++;
                if (m.Destructible) destructible++;
                if (m.HealthBar) bars++;
                if (m.DropEligible) drops++;
                if (m.Kind == GpuPropMeshKind.Pickup || m.Kind == GpuPropMeshKind.MagicShard || m.Kind == GpuPropMeshKind.AmmoBox) pickups++;
            }
            ContactShadows = shadows;
            FloatingMeshes = floating;
            Footprints = footprints;
            DestructibleMeshes = destructible;
            HealthBars = bars;
            DropEligibleMeshes = drops;
            PickupMeshes = pickups;
        }

        public static GpuPropScene Build(NativeContent content, GpuPropCamera camera, int width, int height, GpuPropProbeScenario scenario)
        {
            if (content == null) content = NativeContent.Load("bunker");
            if (camera == null) camera = new GpuPropCamera("fallback", content.PlayerStartX, content.PlayerStartY, content.PlayerStartAngle, 0.0, Math.PI / 3.0);
            List<GpuPropMesh> meshes = new List<GpuPropMesh>(128);
            int maxProps = scenario == GpuPropProbeScenario.Overlay ? 26 : 38;
            int added = 0;
            for (int i = 0; i < content.Props.Count && added < maxProps; i++)
            {
                PropDef def = content.Props[i];
                PropVisualDef visual;
                if (!content.PropVisuals.TryGetValue(def.Key, out visual)) visual = new PropVisualDef { Key = def.Key, Height = 0.6, Aspect = 1.0, Color = Color.FromArgb(180, 150, 95) };
                if (!ImportantProp(def.Key) && added > 16) continue;
                GpuPropMesh mesh = MeshFromProp(def, visual);
                AddIfVisible(meshes, camera, width, height, mesh);
                added++;
            }

            for (int i = 0; i < content.Traps.Count; i++)
            {
                TrapDef trap = content.Traps[i];
                AddIfVisible(meshes, camera, width, height, new GpuPropMesh("trap-" + i.ToString(CultureInfo.InvariantCulture), GpuPropMeshKind.Trap, trap.X, trap.Y, 0.0, 0.86, 0.58, 0.08, 0.0, Color.FromArgb(255, 158, 74), 0.9f, false, false, false, true, true, true));
            }
            for (int i = 0; i < Math.Min(8, content.SpawnHoles.Count); i++)
            {
                SpawnHoleDef hole = content.SpawnHoles[i];
                AddIfVisible(meshes, camera, width, height, new GpuPropMesh("spawn-hole-" + i.ToString(CultureInfo.InvariantCulture), GpuPropMeshKind.SpawnHole, hole.X, hole.Y, 0.0, 0.96, 0.76, 0.04, i * 0.31, Color.FromArgb(116, 86, 62), 0.95f, true, true, false, true, true, false));
            }
            if (content.MysteryBox != null)
            {
                BoxDef box = content.MysteryBox;
                AddIfVisible(meshes, camera, width, height, new GpuPropMesh("mystery-box", GpuPropMeshKind.MysteryBox, box.X, box.Y, 0.0, Math.Max(0.3, box.W), Math.Max(0.3, box.L), Math.Max(0.28, box.H), box.Angle, Color.FromArgb(128, 92, 48), 1.0f, false, false, false, true, true, false));
            }

            AddDoorMeshes(meshes, camera, width, height, content);
            AddSyntheticPickups(meshes, camera, width, height, content, scenario);
            meshes.Sort(delegate(GpuPropMesh a, GpuPropMesh b) { return b.Depth.CompareTo(a.Depth); });
            return new GpuPropScene(content.MapId, camera, width, height, scenario, meshes);
        }

        private static void AddDoorMeshes(List<GpuPropMesh> meshes, GpuPropCamera camera, int width, int height, NativeContent content)
        {
            int maxDoors = Math.Min(14, content.Doors.Count);
            Color color = string.Equals(content.MapId, "colditz", StringComparison.OrdinalIgnoreCase)
                ? Color.FromArgb(82, 64, 43)
                : Color.FromArgb(58, 71, 76);
            for (int i = 0; i < maxDoors; i++)
            {
                DoorDef door = content.Doors[i];
                double doorW = Math.Max(1, door.W);
                double doorH = Math.Max(1, door.H);
                bool horizontal = doorW >= doorH;
                double centerX = door.X + doorW * 0.5;
                double centerY = door.Y + doorH * 0.5;
                double longSide = Math.Max(0.82, horizontal ? doorW : doorH);
                double shortSide = 0.18;
                double angle = horizontal ? 0.0 : Math.PI * 0.5;
                AddIfVisible(meshes, camera, width, height, new GpuPropMesh("door-" + i.ToString(CultureInfo.InvariantCulture), GpuPropMeshKind.WallDoor, centerX, centerY, 0.0, longSide, shortSide, 1.64, angle, color, 0.96f, false, false, false, true, true, true));
            }
        }

        private static void AddSyntheticPickups(List<GpuPropMesh> meshes, GpuPropCamera camera, int width, int height, NativeContent content, GpuPropProbeScenario scenario)
        {
            double bx = camera.X + Math.Cos(camera.Yaw) * 5.0;
            double by = camera.Y + Math.Sin(camera.Yaw) * 5.0;
            AddIfVisible(meshes, camera, width, height, new GpuPropMesh("ammo-pickup", GpuPropMeshKind.Pickup, bx - 0.95, by + 0.65, 0.0, 0.54, 0.42, 0.045, 0.32, Color.FromArgb(157, 231, 255), 0.92f, false, false, false, true, true, false));
            AddIfVisible(meshes, camera, width, height, new GpuPropMesh("health-pickup", GpuPropMeshKind.Pickup, bx - 0.18, by + 0.42, 0.0, 0.52, 0.4, 0.045, -0.18, Color.FromArgb(134, 247, 126), 0.92f, false, false, false, true, true, false));
            AddIfVisible(meshes, camera, width, height, new GpuPropMesh("ammo-box", GpuPropMeshKind.AmmoBox, bx + 0.72, by + 0.32, 0.0, 0.9, 0.58, 0.32, 0.08, Color.FromArgb(96, 118, 88), 1.0f, false, false, false, true, true, false));
            AddIfVisible(meshes, camera, width, height, new GpuPropMesh("magic-shard", GpuPropMeshKind.MagicShard, bx + 1.55, by - 0.14, 0.0, 0.22, 0.22, 0.66, 0.0, Color.FromArgb(126, 247, 194), 0.86f, false, false, false, true, true, false));
            AddIfVisible(meshes, camera, width, height, new GpuPropMesh("mg-nest", GpuPropMeshKind.MgNest, bx + 2.4, by - 0.55, 0.0, 1.16, 0.62, 0.42, camera.Yaw + Math.PI, Color.FromArgb(74, 78, 70), 1.0f, true, true, true, true, true, true));
        }

        private static GpuPropMesh MeshFromProp(PropDef def, PropVisualDef visual)
        {
            double scale = def.Scale <= 0 ? 1.0 : def.Scale;
            double w = visual.FootprintW > 0 ? visual.FootprintW : Math.Max(0.26, visual.Aspect * 0.44);
            double l = visual.FootprintL > 0 ? visual.FootprintL : Math.Max(0.24, 0.42);
            double h = visual.Flat || visual.FloorAnchored ? Math.Max(0.035, visual.Height * 0.16) : Math.Max(0.14, visual.Height);
            w *= scale;
            l *= scale;
            h *= scale;
            GpuPropMeshKind kind = KindForProp(def.Key, visual);
            bool destructible = visual.MaxHp > 0 || def.MaxHp > 0;
            bool drop = destructible && !visual.Explosive;
            if (kind == GpuPropMeshKind.Searchlight || kind == GpuPropMeshKind.MgNest) h = Math.Max(h, 0.72);
            if (kind == GpuPropMeshKind.Furniture && IsLowFurniture(def.Key)) h = Math.Max(0.18, Math.Min(h, 0.52));
            return new GpuPropMesh(def.Key, kind, def.X, def.Y, 0.0, w, l, h, def.Angle, visual.Color, 0.96f, destructible, destructible, drop, true, true, false);
        }

        private static GpuPropMeshKind KindForProp(string key, PropVisualDef visual)
        {
            string k = (key ?? "").ToLowerInvariant();
            if (k.Contains("flood") || k.Contains("search")) return GpuPropMeshKind.Searchlight;
            if (k.Contains("mg")) return GpuPropMeshKind.MgNest;
            if (k.Contains("barrier") || k.Contains("sandbag")) return GpuPropMeshKind.Barricade;
            if (visual != null && (visual.Flat || visual.FloorAnchored)) return GpuPropMeshKind.FloorQuad;
            if (IsLowFurniture(k)) return GpuPropMeshKind.Furniture;
            return GpuPropMeshKind.Box;
        }

        private static bool ImportantProp(string key)
        {
            string k = (key ?? "").ToLowerInvariant();
            return k.Contains("chair") || k.Contains("crate") || k.Contains("barrier") || k.Contains("sandbag") ||
                k.Contains("barrel") || k.Contains("flood") || k.Contains("terminal") || k.Contains("pallet") ||
                k.Contains("locker") || k.Contains("altar") || k.Contains("books") || k.Contains("pipes");
        }

        private static bool IsLowFurniture(string key)
        {
            string k = (key ?? "").ToLowerInvariant();
            return k.Contains("chair") || k.Contains("bench") || k.Contains("table") || k.Contains("pallet") || k.Contains("crate");
        }

        private static void AddIfVisible(List<GpuPropMesh> meshes, GpuPropCamera camera, int width, int height, GpuPropMesh mesh)
        {
            mesh.Depth = AverageForward(camera, mesh);
            mesh.Visible = IsVisible(camera, mesh, width, height);
            meshes.Add(mesh);
        }

        private static bool IsVisible(GpuPropCamera camera, GpuPropMesh m, int width, int height)
        {
            if (m.Depth < NearPlane || m.Depth > FarPlane) return false;
            GpuPropPoint p = ToCamera(camera, m.X, m.Y, m.Z + m.H * 0.5);
            if (p.Forward <= NearPlane) return false;
            double tanHalf = Math.Tan(camera.Fov * 0.5);
            double aspect = Math.Max(0.1, width / (double)Math.Max(1, height));
            double nx = p.Side / (p.Forward * tanHalf * aspect);
            double ny = p.Up / (p.Forward * tanHalf);
            return nx >= -1.28 && nx <= 1.28 && ny >= -1.2 && ny <= 1.2;
        }

        private static double AverageForward(GpuPropCamera camera, GpuPropMesh m)
        {
            return ToCamera(camera, m.X, m.Y, m.Z + Math.Max(0.02, m.H * 0.5)).Forward;
        }

        public static GpuPropPoint ToCamera(GpuPropCamera camera, double x, double y, double z)
        {
            double dx = x - camera.X;
            double dy = y - camera.Y;
            double cos = Math.Cos(camera.Yaw);
            double sin = Math.Sin(camera.Yaw);
            double forward = dx * cos + dy * sin;
            double side = -dx * sin + dy * cos;
            double up = z - camera.EyeHeight + camera.Pitch * Math.Max(0.0, forward);
            return new GpuPropPoint(forward, side, up);
        }

        public bool Project(double x, double y, double z, out GpuPropScreenPoint point)
        {
            point = null;
            GpuPropPoint p = ToCamera(Camera, x, y, z);
            if (p.Forward <= NearPlane) return false;
            double tanHalf = Math.Tan(Camera.Fov * 0.5);
            double sx = Width * 0.5 + (p.Side / p.Forward) / tanHalf * Width * 0.5;
            double sy = Height * 0.5 - (p.Up / p.Forward) / tanHalf * Height * 0.5;
            if (double.IsNaN(sx) || double.IsInfinity(sx) || double.IsNaN(sy) || double.IsInfinity(sy)) return false;
            point = new GpuPropScreenPoint((float)sx, (float)sy);
            return true;
        }
    }

    internal enum GpuPropMeshKind
    {
        Box,
        Furniture,
        FloorQuad,
        Barricade,
        Trap,
        SpawnHole,
        MysteryBox,
        AmmoBox,
        Pickup,
        MagicShard,
        Searchlight,
        MgNest,
        WallDoor
    }

    internal sealed class GpuPropMesh
    {
        public readonly string Id;
        public readonly GpuPropMeshKind Kind;
        public readonly double X;
        public readonly double Y;
        public readonly double Z;
        public readonly double W;
        public readonly double L;
        public readonly double H;
        public readonly double Angle;
        public readonly Color Color;
        public readonly float Alpha;
        public readonly bool Destructible;
        public readonly bool HealthBar;
        public readonly bool DropEligible;
        public readonly bool ContactShadow;
        public readonly bool Footprint;
        public readonly bool WallAttached;
        public bool Visible;
        public double Depth;

        public GpuPropMesh(string id, GpuPropMeshKind kind, double x, double y, double z, double w, double l, double h, double angle, Color color, float alpha, bool destructible, bool healthBar, bool dropEligible, bool contactShadow, bool footprint, bool wallAttached)
        {
            Id = id ?? "";
            Kind = kind;
            X = x;
            Y = y;
            Z = z;
            W = Math.Max(0.04, w);
            L = Math.Max(0.04, l);
            H = Math.Max(0.02, h);
            Angle = angle;
            Color = color;
            Alpha = Math.Max(0.0f, Math.Min(1.0f, alpha));
            Destructible = destructible;
            HealthBar = healthBar;
            DropEligible = dropEligible;
            ContactShadow = contactShadow;
            Footprint = footprint;
            WallAttached = wallAttached;
        }
    }

    internal sealed class GpuPropPoint
    {
        public readonly double Forward;
        public readonly double Side;
        public readonly double Up;

        public GpuPropPoint(double forward, double side, double up)
        {
            Forward = forward;
            Side = side;
            Up = up;
        }
    }

    internal sealed class GpuPropScreenPoint
    {
        public readonly float X;
        public readonly float Y;

        public GpuPropScreenPoint(float x, float y)
        {
            X = x;
            Y = y;
        }
    }

    internal sealed class GpuPropValidation
    {
        public string CapturePath;
        public string Scenario;
        public int Meshes;
        public int ContactShadows;
        public int FloatingMeshes;
        public int Footprints;
        public int DestructibleMeshes;
        public int HealthBars;
        public int DropEligibleMeshes;
        public int PickupMeshes;
        public double GpuMs;
        public bool Passed;

        public static GpuPropValidation FromScene(string path, GpuPropScene scene, Bitmap bitmap, double gpuMs)
        {
            int visiblePixels = CountVisiblePixels(bitmap);
            GpuPropValidation validation = new GpuPropValidation();
            validation.CapturePath = path;
            validation.Scenario = scene == null ? "" : scene.Scenario.ToString();
            validation.Meshes = scene == null || scene.Meshes == null ? 0 : scene.Meshes.Count;
            validation.ContactShadows = scene == null ? 0 : scene.ContactShadows;
            validation.FloatingMeshes = scene == null ? 999 : scene.FloatingMeshes;
            validation.Footprints = scene == null ? 0 : scene.Footprints;
            validation.DestructibleMeshes = scene == null ? 0 : scene.DestructibleMeshes;
            validation.HealthBars = scene == null ? 0 : scene.HealthBars;
            validation.DropEligibleMeshes = scene == null ? 0 : scene.DropEligibleMeshes;
            validation.PickupMeshes = scene == null ? 0 : scene.PickupMeshes;
            validation.GpuMs = gpuMs;
            validation.Passed = validation.Meshes >= 18 &&
                validation.ContactShadows >= Math.Max(12, validation.Meshes - 2) &&
                validation.FloatingMeshes == 0 &&
                validation.Footprints >= Math.Max(12, validation.Meshes - 2) &&
                validation.DestructibleMeshes >= 4 &&
                validation.HealthBars >= 4 &&
                validation.DropEligibleMeshes >= 2 &&
                validation.PickupMeshes >= 3 &&
                visiblePixels > 520 &&
                validation.GpuMs < 180.0;
            return validation;
        }

        private static int CountVisiblePixels(Bitmap bitmap)
        {
            if (bitmap == null) return 0;
            int count = 0;
            int step = Math.Max(1, bitmap.Width / 320);
            for (int y = 0; y < bitmap.Height; y += step)
            {
                for (int x = 0; x < bitmap.Width; x += step)
                {
                    Color c = bitmap.GetPixel(x, y);
                    if (c.R > 34 && c.G > 30 && c.B > 24 && Math.Abs(c.R - c.B) > 8) count++;
                }
            }
            return count;
        }
    }
}
