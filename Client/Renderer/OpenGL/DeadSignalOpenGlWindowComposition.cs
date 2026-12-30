using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Windows.Forms;

namespace DeadSignalNative
{
    internal sealed partial class DeadSignalOpenGlProductionPresentControl
    {
        private Bitmap windowOverlay;
        private DeadSignalOpenGlTexture windowOverlayTexture;
        private bool windowOverlayDirty;
        internal int WindowOverlayUploads { get; private set; }

        // Coordinates are relative to the full-client-sized child, not the internal render target.
        // Empty preserves the original game-only presentation used by existing probes.
        internal Rectangle GameplayViewport { get; set; }

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams parameters = base.CreateParams;
                parameters.ClassStyle = (parameters.ClassStyle & ~0x0080) | 0x0020; // CS_OWNDC, not CS_PARENTDC.
                return parameters;
            }
        }

        // Snapshot the UI-thread-owned raster. Reuse it until a footer/menu/size change marks it dirty.
        // Transparent pixels leave GPU gameplay intact; this is never a gameplay readback.
        internal void SetWindowOverlay(Bitmap overlay)
        {
            Bitmap snapshot = null;
            if (overlay != null)
            {
                snapshot = new Bitmap(overlay.Width, overlay.Height, PixelFormat.Format32bppPArgb);
                try
                {
                    using (Graphics graphics = Graphics.FromImage(snapshot))
                    {
                        graphics.CompositingMode = CompositingMode.SourceCopy;
                        graphics.DrawImageUnscaled(overlay, 0, 0);
                    }
                }
                catch { snapshot.Dispose(); throw; }
            }
            if (windowOverlay != null) windowOverlay.Dispose();
            windowOverlay = snapshot;
            windowOverlayDirty = true;
        }

        private RectangleF GameplayDestination(int sourceWidth, int sourceHeight)
        {
            Rectangle viewport = GameplayViewport.IsEmpty ? ClientRectangle :
                Rectangle.Intersect(ClientRectangle, GameplayViewport);
            if (viewport.Width <= 0 || viewport.Height <= 0) return RectangleF.Empty;
            RectangleF destination = AspectFit(sourceWidth, sourceHeight, viewport.Width, viewport.Height);
            destination.Offset(viewport.X, viewport.Y);
            return destination;
        }

        private void DrawWindowOverlay(DeadSignalOpenGlFunctionLoader loader, int width, int height)
        {
            if (windowOverlay == null)
            {
                if (windowOverlayTexture != null) windowOverlayTexture.Dispose();
                windowOverlayTexture = null;
                windowOverlayDirty = false;
                return;
            }
            if (windowOverlayTexture == null || windowOverlayTexture.Width != windowOverlay.Width ||
                windowOverlayTexture.Height != windowOverlay.Height)
            {
                if (windowOverlayTexture != null) windowOverlayTexture.Dispose();
                windowOverlayTexture = new DeadSignalOpenGlTexture(loader, windowOverlay, "window-capture-overlay");
                WindowOverlayUploads++;
                windowOverlayDirty = false;
            }
            else if (windowOverlayDirty)
            {
                windowOverlayTexture.Update(windowOverlay);
                WindowOverlayUploads++;
                windowOverlayDirty = false;
            }
            presenter.RenderTexture(windowOverlayTexture.Id, width, height,
                new RectangleF(0, 0, width, height), false, false, true, false);
        }

    }
}
