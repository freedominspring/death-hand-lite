using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;

namespace DeadSignalNative
{
    internal sealed partial class GameForm
    {
        private Bitmap captureMenuFrame;
        private Bitmap captureWindowOverlay;
        private int captureWindowOverlayRevision;
        private bool captureOverlayHadDiagnostics;
        private long captureOverlayLastDiagnostics;

        private Bitmap CaptureMenuFrame()
        {
            Size size = ClientSize;
            if (size.Width <= 0 || size.Height <= 0) return null;
            if (captureMenuFrame == null || captureMenuFrame.Size != size) {
                if (captureMenuFrame != null) captureMenuFrame.Dispose();
                captureMenuFrame = new Bitmap(size.Width, size.Height, PixelFormat.Format32bppPArgb);
            }
            using (System.Drawing.Graphics g = System.Drawing.Graphics.FromImage(captureMenuFrame)) {
                g.Clear(Color.Black);
                g.InterpolationMode = InterpolationMode.NearestNeighbor;
                if (frame != null) g.DrawImage(frame, gameRect);
                DrawHighResolutionMenu(g);
                DrawGameBrandingFooter(g);
                performance.DrawOverlay(g, CaptureDiagnosticsBounds());
            }
            return captureMenuFrame;
        }

        private Rectangle CaptureDiagnosticsBounds()
        {
            return new Rectangle(gameRect.X + 12, gameRect.Y + 12,
                Math.Max(1, gameRect.Width - 24), Math.Max(1, gameRect.Height - 24));
        }

        private Bitmap CaptureGameplayWindowOverlay()
        {
            Size size = ClientSize;
            if (size.Width <= 0 || size.Height <= 0) return null;
            bool diagnostics = performance != null && performance.Enabled;
            long now = System.Diagnostics.Stopwatch.GetTimestamp();
            bool resize = captureWindowOverlay == null || captureWindowOverlay.Size != size;
            bool refresh = resize || diagnostics != captureOverlayHadDiagnostics ||
                (diagnostics && (now - captureOverlayLastDiagnostics) * 1000.0 / System.Diagnostics.Stopwatch.Frequency >= 250);
            if (!refresh) return captureWindowOverlay;
            if (resize) {
                if (captureWindowOverlay != null) captureWindowOverlay.Dispose();
                captureWindowOverlay = new Bitmap(size.Width, size.Height, PixelFormat.Format32bppPArgb);
            }
            using (System.Drawing.Graphics g = System.Drawing.Graphics.FromImage(captureWindowOverlay)) {
                g.CompositingMode = CompositingMode.SourceCopy;
                g.Clear(Color.Transparent);
                g.CompositingMode = CompositingMode.SourceOver;
                DrawGameBrandingFooter(g);
                if (diagnostics) performance.DrawOverlay(g, CaptureDiagnosticsBounds());
            }
            captureOverlayHadDiagnostics = diagnostics;
            captureOverlayLastDiagnostics = now;
            captureWindowOverlayRevision++;
            return captureWindowOverlay;
        }

        private void DisposeCaptureWindowFrames()
        {
            if (captureMenuFrame != null) captureMenuFrame.Dispose();
            if (captureWindowOverlay != null) captureWindowOverlay.Dispose();
            captureMenuFrame = captureWindowOverlay = null;
        }
    }
}
