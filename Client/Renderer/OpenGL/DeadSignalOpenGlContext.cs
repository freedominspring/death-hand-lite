using System;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace DeadSignalNative
{
    internal sealed class DeadSignalOpenGlStatus
    {
        public bool Initialized;
        public bool Failed;
        public string Error = "";
        public string Vendor = "";
        public string Renderer = "";
        public string Version = "";
        public bool SwapControlAvailable;
        public bool VSyncRequested;
        public bool VSyncApplied;
        public int Width;
        public int Height;
        public int SwapCount;
        public bool FunctionLoaderReady;
        public int RequiredFunctionsLoaded;
        public int RequiredFunctionsMissing;
        public int OptionalFunctionsLoaded;
        public int OptionalFunctionsMissing;
        public string LoadedRequiredFunctions = "";
        public string MissingRequiredFunctions = "";
        public string MissingOptionalFunctions = "";
        public string LastGlError = "";
    }

    internal sealed class DeadSignalOpenGlContext : IDisposable
    {
        private readonly Control owner;
        private IntPtr deviceContext = IntPtr.Zero;
        private IntPtr renderContext = IntPtr.Zero;
        private bool initialized;
        private bool failed;
        private string error = "";
        private string vendor = "";
        private string renderer = "";
        private string version = "";
        private bool swapControlLoaded;
        private bool swapControlAvailable;
        private bool vSyncRequested;
        private bool vSyncApplied;
        private int swapCount;
        private WglSwapIntervalExt wglSwapIntervalEXT;
        private DeadSignalOpenGlFunctionLoader functions;
        private string lastGlError = "";

        public DeadSignalOpenGlContext(Control owner)
        {
            this.owner = owner;
        }

        public DeadSignalOpenGlStatus Status
        {
            get
            {
                DeadSignalOpenGlStatus status = new DeadSignalOpenGlStatus();
                status.Initialized = initialized;
                status.Failed = failed;
                status.Error = error;
                status.Vendor = vendor;
                status.Renderer = renderer;
                status.Version = version;
                status.SwapControlAvailable = swapControlAvailable;
                status.VSyncRequested = vSyncRequested;
                status.VSyncApplied = vSyncApplied;
                status.Width = owner != null ? owner.Width : 0;
                status.Height = owner != null ? owner.Height : 0;
                status.SwapCount = swapCount;
                status.LastGlError = lastGlError;
                if (functions != null)
                {
                    DeadSignalOpenGlFunctionStatus functionStatus = functions.Status;
                    status.FunctionLoaderReady = functionStatus.Ready;
                    status.RequiredFunctionsLoaded = functionStatus.RequiredLoaded;
                    status.RequiredFunctionsMissing = functionStatus.RequiredMissing;
                    status.OptionalFunctionsLoaded = functionStatus.OptionalLoaded;
                    status.OptionalFunctionsMissing = functionStatus.OptionalMissing;
                    status.LoadedRequiredFunctions = functionStatus.LoadedRequiredFunctions;
                    status.MissingRequiredFunctions = functionStatus.MissingRequiredFunctions;
                    status.MissingOptionalFunctions = functionStatus.MissingOptionalFunctions;
                }
                return status;
            }
        }

        public bool Clear(Color color, bool vSync)
        {
            string renderError;
            return Render(color, vSync, null, out renderError);
        }

        public bool Render(Color color, bool vSync, Action<DeadSignalOpenGlFunctionLoader, int, int> renderCallback, out string renderError)
        {
            renderError = "";
            if (!Ensure())
            {
                renderError = error;
                return false;
            }
            if (!MakeCurrent())
            {
                renderError = "wglMakeCurrent failed before render.";
                return Fail(renderError);
            }
            try
            {
                SetVSync(vSync);
                int width = Math.Max(1, owner.Width);
                int height = Math.Max(1, owner.Height);
                DeadSignalWglNative.glViewport(0, 0, width, height);
                DeadSignalWglNative.glClearColor(color.R / 255f, color.G / 255f, color.B / 255f, color.A / 255f);
                DeadSignalWglNative.glClear(DeadSignalWglNative.GL_COLOR_BUFFER_BIT);
                if (renderCallback != null) renderCallback(functions, width, height);
                if (functions != null)
                {
                    string glError = functions.DrainErrors("render");
                    if (!string.IsNullOrEmpty(glError))
                    {
                        lastGlError = glError;
                        error = glError;
                        renderError = glError;
                        return false;
                    }
                    lastGlError = "";
                }
                bool swapped = DeadSignalWglNative.SwapBuffers(deviceContext);
                if (swapped) swapCount++;
                else error = "SwapBuffers failed: " + Marshal.GetLastWin32Error().ToString(CultureInfo.InvariantCulture);
                renderError = error;
                return swapped;
            }
            catch (Exception ex)
            {
                renderError = "OpenGL render callback failed: " + ex.Message;
                error = renderError;
                return false;
            }
            finally
            {
                DoneCurrent();
            }
        }

        public bool RunWithCurrent(Action<DeadSignalOpenGlFunctionLoader> action, out string actionError)
        {
            actionError = "";
            if (action == null) return true;
            if (!Ensure())
            {
                actionError = error;
                return false;
            }
            if (!MakeCurrent())
            {
                actionError = "wglMakeCurrent failed before OpenGL action.";
                return Fail(actionError);
            }
            try
            {
                action(functions);
                if (functions != null)
                {
                    string glError = functions.DrainErrors("action");
                    if (!string.IsNullOrEmpty(glError))
                    {
                        lastGlError = glError;
                        error = glError;
                        actionError = glError;
                        return false;
                    }
                    lastGlError = "";
                }
                return true;
            }
            catch (Exception ex)
            {
                actionError = "OpenGL action failed: " + ex.Message;
                error = actionError;
                return false;
            }
            finally
            {
                DoneCurrent();
            }
        }

        public bool Ensure()
        {
            if (initialized) return true;
            if (failed) return false;
            if (owner == null || owner.IsDisposed || !owner.IsHandleCreated) return Fail("OpenGL owner control has no valid handle.");

            deviceContext = DeadSignalWglNative.GetDC(owner.Handle);
            if (deviceContext == IntPtr.Zero) return Fail("GetDC failed: " + Marshal.GetLastWin32Error().ToString(CultureInfo.InvariantCulture));

            DeadSignalWglNative.PIXELFORMATDESCRIPTOR pfd = DeadSignalWglNative.PIXELFORMATDESCRIPTOR.Create();
            int pixelFormat = DeadSignalWglNative.ChoosePixelFormat(deviceContext, ref pfd);
            if (pixelFormat == 0) return Fail("ChoosePixelFormat failed: " + Marshal.GetLastWin32Error().ToString(CultureInfo.InvariantCulture));
            if (!DeadSignalWglNative.SetPixelFormat(deviceContext, pixelFormat, ref pfd)) return Fail("SetPixelFormat failed: " + Marshal.GetLastWin32Error().ToString(CultureInfo.InvariantCulture));

            renderContext = DeadSignalWglNative.wglCreateContext(deviceContext);
            if (renderContext == IntPtr.Zero) return Fail("wglCreateContext failed.");

            if (!MakeCurrent()) return Fail("wglMakeCurrent failed after context creation.");
            try
            {
                vendor = GlString(DeadSignalWglNative.GL_VENDOR);
                renderer = GlString(DeadSignalWglNative.GL_RENDERER);
                version = GlString(DeadSignalWglNative.GL_VERSION);
                LoadSwapControl();
                functions = new DeadSignalOpenGlFunctionLoader();
                functions.Load();
                DeadSignalOpenGlFunctionStatus functionStatus = functions.Status;
                if (!functionStatus.Ready)
                {
                    return Fail("OpenGL function loader missing required functions: " + functionStatus.MissingRequiredFunctions);
                }
                lastGlError = functions.DrainErrors("initialization");
                if (!string.IsNullOrEmpty(lastGlError)) return Fail(lastGlError);
            }
            finally
            {
                DoneCurrent();
            }

            initialized = true;
            failed = false;
            error = "";
            return true;
        }

        private bool MakeCurrent()
        {
            return deviceContext != IntPtr.Zero && renderContext != IntPtr.Zero && DeadSignalWglNative.wglMakeCurrent(deviceContext, renderContext);
        }

        private static void DoneCurrent()
        {
            DeadSignalWglNative.wglMakeCurrent(IntPtr.Zero, IntPtr.Zero);
        }

        private bool SetVSync(bool enabled)
        {
            vSyncRequested = enabled;
            if (!swapControlLoaded) LoadSwapControl();
            if (!swapControlAvailable || wglSwapIntervalEXT == null)
            {
                vSyncApplied = false;
                return false;
            }
            vSyncApplied = wglSwapIntervalEXT(enabled ? 1 : 0);
            return vSyncApplied;
        }

        private void LoadSwapControl()
        {
            swapControlLoaded = true;
            IntPtr proc = DeadSignalWglNative.wglGetProcAddress("wglSwapIntervalEXT");
            if (!DeadSignalOpenGlFunctionLoader.IsUsableFunctionPointer(proc))
            {
                swapControlAvailable = false;
                wglSwapIntervalEXT = null;
                return;
            }
            wglSwapIntervalEXT = (WglSwapIntervalExt)Marshal.GetDelegateForFunctionPointer(proc, typeof(WglSwapIntervalExt));
            swapControlAvailable = wglSwapIntervalEXT != null;
        }

        private static string GlString(uint name)
        {
            IntPtr ptr = DeadSignalWglNative.glGetString(name);
            return ptr == IntPtr.Zero ? "" : (Marshal.PtrToStringAnsi(ptr) ?? "");
        }

        private bool Fail(string message)
        {
            error = message ?? "Unknown OpenGL failure.";
            failed = true;
            Release();
            return false;
        }

        public void Dispose()
        {
            Release();
        }

        private void Release()
        {
            if (renderContext != IntPtr.Zero)
            {
                DoneCurrent();
                DeadSignalWglNative.wglDeleteContext(renderContext);
                renderContext = IntPtr.Zero;
            }
            if (deviceContext != IntPtr.Zero && owner != null && owner.IsHandleCreated)
            {
                DeadSignalWglNative.ReleaseDC(owner.Handle, deviceContext);
                deviceContext = IntPtr.Zero;
            }
            initialized = false;
            swapControlLoaded = false;
            swapControlAvailable = false;
            wglSwapIntervalEXT = null;
            functions = null;
            lastGlError = "";
        }

        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        private delegate bool WglSwapIntervalExt(int interval);
    }

    internal class DeadSignalOpenGlClearControl : Control
    {
        private DeadSignalOpenGlContext context;

        public Color ClearColor = Color.FromArgb(5, 25, 36);
        public bool VSync = true;

        public DeadSignalOpenGlClearControl()
        {
            SetStyle(ControlStyles.Opaque | ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint, true);
            BackColor = Color.Black;
        }

        public DeadSignalOpenGlStatus Status
        {
            get
            {
                return context != null ? context.Status : new DeadSignalOpenGlStatus();
            }
        }

        public bool RenderClear()
        {
            if (IsDisposed || !IsHandleCreated || Width <= 0 || Height <= 0) return false;
            if (context == null) context = new DeadSignalOpenGlContext(this);
            return context.Clear(ClearColor, VSync);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            RenderClear();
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
            base.Dispose(disposing);
        }

        private void ReleaseContext()
        {
            if (context != null)
            {
                context.Dispose();
                context = null;
            }
        }
    }

    internal static class DeadSignalOpenGlProbe
    {
        public static void Run(string buildName)
        {
            string cleanBuild = string.IsNullOrWhiteSpace(buildName) ? "Client" : buildName.Trim();
            string root = AppDomain.CurrentDomain.BaseDirectory;
            string stamp = DateTime.UtcNow.ToString("yyyyMMdd_HHmmss", CultureInfo.InvariantCulture);
            string outputDir = Path.Combine(root, "diagnostics", "opengl_context_probe", "opengl_context_probe_" + SafeName(cleanBuild) + "_" + stamp);
            Directory.CreateDirectory(outputDir);
            string reportPath = Path.Combine(outputDir, "opengl_context_probe_report.md");

            bool clearObserved = false;
            bool resized = false;
            Exception failure = null;
            DeadSignalOpenGlStatus finalStatus = new DeadSignalOpenGlStatus();

            using (Form form = new Form())
            using (DeadSignalOpenGlClearControl control = new DeadSignalOpenGlClearControl())
            using (Timer timer = new Timer())
            {
                form.Text = cleanBuild + " OpenGL Context Probe";
                form.StartPosition = FormStartPosition.CenterScreen;
                form.ClientSize = new Size(640, 360);
                form.BackColor = Color.Black;
                form.FormBorderStyle = FormBorderStyle.FixedSingle;
                form.MaximizeBox = false;
                form.MinimizeBox = false;

                control.Dock = DockStyle.Fill;
                control.ClearColor = Color.FromArgb(4, 26, 38);
                control.VSync = true;
                form.Controls.Add(control);

                int ticks = 0;
                timer.Interval = 180;
                timer.Tick += delegate
                {
                    try
                    {
                        ticks++;
                        if (ticks == 1)
                        {
                            control.ClearColor = Color.FromArgb(36, 9, 16);
                            form.ClientSize = new Size(800, 450);
                            resized = true;
                        }
                        if (!control.RenderClear())
                        {
                            finalStatus = control.Status;
                            throw new InvalidOperationException("OpenGL clear failed: " + finalStatus.Error);
                        }
                        clearObserved = true;
                        if (ticks >= 4)
                        {
                            timer.Stop();
                            finalStatus = control.Status;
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
                        if (!control.RenderClear())
                        {
                            finalStatus = control.Status;
                            throw new InvalidOperationException("Initial OpenGL clear failed: " + finalStatus.Error);
                        }
                        clearObserved = true;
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

            bool loaderReady = finalStatus.FunctionLoaderReady && finalStatus.RequiredFunctionsMissing == 0;
            bool passed = failure == null && clearObserved && resized && finalStatus.SwapCount >= 2 && loaderReady;
            using (StreamWriter writer = new StreamWriter(reportPath, false))
            {
                writer.WriteLine("# OpenGL Context Probe");
                writer.WriteLine();
                writer.WriteLine("Build: `" + cleanBuild + "`");
                writer.WriteLine("Date UTC: `" + DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture) + "`");
                writer.WriteLine("Backend: `Win32 WGL/OpenGL child control`");
                writer.WriteLine("Result: `" + (passed ? "passed" : "failed") + "`");
                writer.WriteLine("Clear observed: `" + (clearObserved ? "yes" : "no") + "`");
                writer.WriteLine("Resize exercised: `" + (resized ? "yes" : "no") + "`");
                writer.WriteLine("Swap count: `" + finalStatus.SwapCount.ToString(CultureInfo.InvariantCulture) + "`");
                writer.WriteLine("OpenGL vendor: `" + finalStatus.Vendor + "`");
                writer.WriteLine("OpenGL renderer: `" + finalStatus.Renderer + "`");
                writer.WriteLine("OpenGL version: `" + finalStatus.Version + "`");
                writer.WriteLine("Function loader ready: `" + (finalStatus.FunctionLoaderReady ? "yes" : "no") + "`");
                writer.WriteLine("Required functions loaded: `" + finalStatus.RequiredFunctionsLoaded.ToString(CultureInfo.InvariantCulture) + "`");
                writer.WriteLine("Required functions missing: `" + finalStatus.RequiredFunctionsMissing.ToString(CultureInfo.InvariantCulture) + "`");
                writer.WriteLine("Optional functions loaded: `" + finalStatus.OptionalFunctionsLoaded.ToString(CultureInfo.InvariantCulture) + "`");
                writer.WriteLine("Optional functions missing: `" + finalStatus.OptionalFunctionsMissing.ToString(CultureInfo.InvariantCulture) + "`");
                if (!string.IsNullOrWhiteSpace(finalStatus.LoadedRequiredFunctions)) writer.WriteLine("Loaded required functions: `" + finalStatus.LoadedRequiredFunctions + "`");
                if (!string.IsNullOrWhiteSpace(finalStatus.MissingRequiredFunctions)) writer.WriteLine("Missing required functions: `" + finalStatus.MissingRequiredFunctions + "`");
                if (!string.IsNullOrWhiteSpace(finalStatus.MissingOptionalFunctions)) writer.WriteLine("Missing optional functions: `" + finalStatus.MissingOptionalFunctions + "`");
                if (!string.IsNullOrWhiteSpace(finalStatus.LastGlError)) writer.WriteLine("Last GL error check: `" + finalStatus.LastGlError.Replace("`", "'") + "`");
                writer.WriteLine("Swap control available: `" + (finalStatus.SwapControlAvailable ? "yes" : "no") + "`");
                writer.WriteLine("VSync requested: `" + (finalStatus.VSyncRequested ? "yes" : "no") + "`");
                writer.WriteLine("VSync applied: `" + (finalStatus.VSyncApplied ? "yes" : "no") + "`");
                if (!string.IsNullOrWhiteSpace(finalStatus.Error))
                {
                    writer.WriteLine("Last OpenGL error: `" + finalStatus.Error.Replace("`", "'") + "`");
                }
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
                throw new InvalidOperationException("OpenGL context probe did not satisfy paint/resize/swap/loader requirements. Report: " + reportPath);
            }

            Console.WriteLine("OpenGL context probe passed.");
            Console.WriteLine("Report: " + reportPath);
            Console.WriteLine("OpenGL: " + finalStatus.Vendor + " / " + finalStatus.Renderer + " / " + finalStatus.Version);
        }

        private static string SafeName(string value)
        {
            foreach (char c in Path.GetInvalidFileNameChars()) value = value.Replace(c, '_');
            return value.Replace(' ', '_');
        }
    }

    internal static class DeadSignalWglNative
    {
        public const int PFD_TYPE_RGBA = 0;
        public const int PFD_MAIN_PLANE = 0;
        public const uint PFD_DRAW_TO_WINDOW = 0x00000004;
        public const uint PFD_SUPPORT_OPENGL = 0x00000020;
        public const uint PFD_DOUBLEBUFFER = 0x00000001;
        public const uint GL_COLOR_BUFFER_BIT = 0x00004000;
        public const uint GL_VENDOR = 0x1F00;
        public const uint GL_RENDERER = 0x1F01;
        public const uint GL_VERSION = 0x1F02;

        [StructLayout(LayoutKind.Sequential)]
        public struct PIXELFORMATDESCRIPTOR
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
                pfd.cDepthBits = 0;
                pfd.cStencilBits = 0;
                pfd.iLayerType = PFD_MAIN_PLANE;
                return pfd;
            }
        }

        [DllImport("user32.dll")]
        public static extern IntPtr GetDC(IntPtr hWnd);

        [DllImport("user32.dll")]
        public static extern int ReleaseDC(IntPtr hWnd, IntPtr hDc);

        [DllImport("gdi32.dll", SetLastError = true)]
        public static extern int ChoosePixelFormat(IntPtr hdc, ref PIXELFORMATDESCRIPTOR ppfd);

        [DllImport("gdi32.dll", SetLastError = true)]
        public static extern bool SetPixelFormat(IntPtr hdc, int iPixelFormat, ref PIXELFORMATDESCRIPTOR ppfd);

        [DllImport("gdi32.dll", SetLastError = true)]
        public static extern bool SwapBuffers(IntPtr hdc);

        [DllImport("opengl32.dll")]
        public static extern IntPtr wglCreateContext(IntPtr hdc);

        [DllImport("opengl32.dll")]
        public static extern bool wglMakeCurrent(IntPtr hdc, IntPtr hglrc);

        [DllImport("opengl32.dll")]
        public static extern bool wglDeleteContext(IntPtr hglrc);

        [DllImport("opengl32.dll", CharSet = CharSet.Ansi)]
        public static extern IntPtr wglGetProcAddress(string procName);

        [DllImport("opengl32.dll")]
        public static extern void glViewport(int x, int y, int width, int height);

        [DllImport("opengl32.dll")]
        public static extern void glClearColor(float red, float green, float blue, float alpha);

        [DllImport("opengl32.dll")]
        public static extern void glClear(uint mask);

        [DllImport("opengl32.dll")]
        public static extern IntPtr glGetString(uint name);
    }
}
