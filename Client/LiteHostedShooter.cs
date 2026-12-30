using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace DeadSignalNative
{
    // The Rust window still owns presentation. Compose into the game's existing offscreen
    // GPU framebuffer; read it back once for the existing pixel transport, without a second swap.
    internal sealed class LiteHostedShooter : IDisposable
    {
        private Control surface;
        private DeadSignalOpenGlContext context;
        private ShooterGpuBackend backend;
        private int[] readback;
        private int lastSerial = -1;
        internal bool Disabled { get; private set; }
        internal bool DrewFrame { get { return !Disabled && lastSerial >= 0; } }

        internal bool TryDraw(ShooterDirectFrame frame, Bitmap target)
        {
            if (Disabled) return false;
            if (lastSerial == frame.Serial) return true;
            if (context == null)
            {
                surface = new Control();
                IntPtr handle = surface.Handle;
                context = new DeadSignalOpenGlContext(surface);
                backend = new ShooterGpuBackend();
            }

            string error;
            if (!context.RunWithCurrent(delegate(DeadSignalOpenGlFunctionLoader loader)
            {
                if (Environment.GetEnvironmentVariable("DEAD_SIGNAL_SHOOTER_FORCE_FAILURE") == "1")
                    throw new InvalidOperationException("Forced shooter GPU failure.");
                backend.Compose(loader, frame.Commands);
                int width = backend.Width, height = backend.Height;
                if (width != target.Width || height != target.Height)
                    throw new InvalidOperationException("Unexpected hosted shooter framebuffer size.");
                if (readback == null || readback.Length != width * height) readback = new int[width * height];
                var pin = GCHandle.Alloc(readback, GCHandleType.Pinned);
                try { backend.ReadColor(pin.AddrOfPinnedObject()); }
                finally { pin.Free(); }
                var bits = target.LockBits(new Rectangle(0, 0, width, height),
                    ImageLockMode.WriteOnly, PixelFormat.Format32bppPArgb);
                try
                {
                    for (int row = 0; row < height; row++)
                        Marshal.Copy(readback, (height - 1 - row) * width, IntPtr.Add(bits.Scan0, row * bits.Stride), width);
                }
                finally { target.UnlockBits(bits); }
            }, out error))
            {
                Disabled = true;
                DeadSignalRendererSettings.ReportFallbackDiagnostic("lite_host_gameplay", error, null);
                Dispose();
                return false;
            }
            if (lastSerial < 0)
                System.Diagnostics.Trace.WriteLine("Lite hosted world OpenGL: " + context.Status.Renderer);
            lastSerial = frame.Serial;
            return true;
        }

        public void Dispose()
        {
            if (context != null)
            {
                string error;
                if (backend != null) context.RunWithCurrent(delegate { backend.Dispose(); }, out error);
                context.Dispose();
                context = null;
            }
            backend = null;
            if (surface != null) { surface.Dispose(); surface = null; }
            readback = null;
        }
    }
}
