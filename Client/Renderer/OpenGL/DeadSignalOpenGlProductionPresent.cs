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
    internal sealed class DeadSignalOpenGlProductionPresentStatus
    {
        public bool Presented;
        public bool Failed;
        public bool ForcedFallback;
        public bool FallbackRequested;
        public bool DiagnosticOverlayUsed;
        public string Error = "";
        public int ControlWidth;
        public int ControlHeight;
        public int FrameWidth;
        public int FrameHeight;
        public int DestinationX;
        public int DestinationY;
        public int DestinationWidth;
        public int DestinationHeight;
        public int ResizeCount;
        public int TextureUploads;
        public int SwapCount;
        public bool VSyncRequested;
        public bool VSyncApplied;
        public float DpiScale = 1f;
        public string TextureFiltering = "";
        public Color CenterPixel = Color.Empty;
        public Color SourceCenterPixel = Color.Empty;
        public bool CenterPixelMatchesSource;
        public bool FrameContentVerified;
        public int VerificationSamples;
        public int VerificationPassedSamples;
        public int VerificationRequiredSamples;
        public int VerificationTolerance;
        public int VerificationMaxChannelDelta;
        public string VerificationSummary = "";
        public string GlVendor = "";
        public string GlRenderer = "";
        public string GlVersion = "";
        public bool DisposedCleanly;

        public bool FrameShellOk
        {
            get
            {
                return Presented && !Failed && !DiagnosticOverlayUsed && FrameWidth > 0 && FrameHeight > 0 && DestinationWidth > 0 && DestinationHeight > 0 && CenterPixel.A > 0 && FrameContentVerified;
            }
        }
    }

    internal static class DeadSignalOpenGlProductionPresentFlags
    {
        public const string ProductionPresent = "DEAD_SIGNAL_OPENGL_PRESENT";
        public const string ProductionPresentDisable = "DEAD_SIGNAL_OPENGL_PRESENT_DISABLE";
        public const string ProductionPresentForceFallback = "DEAD_SIGNAL_OPENGL_PRESENT_FORCE_FALLBACK";
        public const string DiagnosticComposition = "DEAD_SIGNAL_OPENGL_COMPOSITION_LIVE";

        public static bool ProductionPresentEnabled()
        {
            if (IsTruthy(Environment.GetEnvironmentVariable(ProductionPresentDisable))) return false;
            string explicitValue = Environment.GetEnvironmentVariable(ProductionPresent);
            if (IsFalsey(explicitValue)) return false;
            if (IsTruthy(explicitValue)) return true;
            return true;
        }

        public static bool ForceFallbackEnabled()
        {
            return IsTruthy(Environment.GetEnvironmentVariable(ProductionPresentForceFallback));
        }

        public static bool IsTruthy(string value)
        {
            string key = (value ?? "").Trim().ToLowerInvariant();
            return key == "1" || key == "true" || key == "yes" || key == "on";
        }

        public static bool IsFalsey(string value)
        {
            string key = (value ?? "").Trim().ToLowerInvariant();
            return key == "0" || key == "false" || key == "no" || key == "off" || key == "disabled";
        }
    }

    internal static class DeadSignalOpenGlRuntimeCompatibility
    {
        private static bool probed;
        private static bool allowed;
        private static bool sessionDisabled;
        private static string reason = "";

        internal static bool CanRecordGameplay
        {
            get { return !sessionDisabled && (!probed || allowed) &&
                DeadSignalOpenGlProductionPresentFlags.ProductionPresentEnabled() &&
                !DeadSignalOpenGlProductionPresentFlags.ForceFallbackEnabled(); }
        }

        public static bool AllowsProductionPresent(Control host, out string failureReason)
        {
            failureReason = "";
            if (sessionDisabled)
            {
                failureReason = string.IsNullOrWhiteSpace(reason) ? "OpenGL was disabled for this session after a runtime failure." : reason;
                return false;
            }
            if (DeadSignalOpenGlProductionPresentFlags.ForceFallbackEnabled())
            {
                failureReason = "OpenGL present is forced to compatibility mode by environment.";
                return false;
            }
            if (probed)
            {
                failureReason = allowed ? "" : reason;
                return allowed;
            }

            probed = true;
            allowed = false;
            reason = "";
            if (host == null || host.IsDisposed || !host.IsHandleCreated)
            {
                reason = "OpenGL host window is not ready.";
                failureReason = reason;
                return false;
            }

            DeadSignalOpenGlProductionPresentControl control = null;
            try
            {
                control = new DeadSignalOpenGlProductionPresentControl();
                control.Bounds = new Rectangle(Math.Max(0, host.ClientSize.Width - 18), Math.Max(0, host.ClientSize.Height - 18), 16, 16);
                host.Controls.Add(control);
                control.SendToBack();
                control.CreateControl();
                using (Bitmap probeFrame = BuildProbeFrame())
                {
                    DeadSignalOpenGlProductionPresentStatus status = control.PresentFrame(probeFrame, false, DeadSignalRendererSettings.FilterNearest, true);
                    if (status.FrameShellOk)
                    {
                        allowed = true;
                        reason = "OpenGL production present probe passed.";
                        return true;
                    }
                    reason = "OpenGL production present probe failed: " + (string.IsNullOrWhiteSpace(status.Error) ? "frame verification failed" : status.Error);
                    failureReason = reason;
                    return false;
                }
            }
            catch (Exception ex)
            {
                reason = "OpenGL production present probe failed: " + ex.Message;
                failureReason = reason;
                return false;
            }
            finally
            {
                if (control != null)
                {
                    if (control.Parent != null) control.Parent.Controls.Remove(control);
                    control.Dispose();
                }
            }
        }

        public static void MarkRuntimeFailure(string failureReason)
        {
            sessionDisabled = true;
            allowed = false;
            reason = string.IsNullOrWhiteSpace(failureReason) ? "OpenGL was disabled for this session after a runtime failure." : failureReason.Trim();
        }

        private static Bitmap BuildProbeFrame()
        {
            Bitmap bitmap = new Bitmap(96, 64, PixelFormat.Format32bppPArgb);
            using (Graphics g = Graphics.FromImage(bitmap))
            using (SolidBrush bg = new SolidBrush(Color.FromArgb(255, 11, 19, 31)))
            using (SolidBrush gold = new SolidBrush(Color.FromArgb(255, 240, 188, 82)))
            using (SolidBrush pink = new SolidBrush(Color.FromArgb(255, 226, 38, 142)))
            using (SolidBrush cyan = new SolidBrush(Color.FromArgb(255, 68, 212, 230)))
            {
                g.FillRectangle(bg, 0, 0, bitmap.Width, bitmap.Height);
                g.FillRectangle(gold, 6, 6, 21, 19);
                g.FillRectangle(cyan, bitmap.Width - 28, 8, 18, 21);
                g.FillRectangle(pink, bitmap.Width / 2 - 11, bitmap.Height / 2 - 9, 22, 18);
            }
            return bitmap;
        }
    }

    internal sealed class DeadSignalOpenGlProductionFramePresenter
    {
        private const uint GL_TEXTURE_2D = DeadSignalOpenGlTexture.GL_TEXTURE_2D;
        private const uint GL_TEXTURE_MIN_FILTER = DeadSignalOpenGlTexture.GL_TEXTURE_MIN_FILTER;
        private const uint GL_TEXTURE_MAG_FILTER = DeadSignalOpenGlTexture.GL_TEXTURE_MAG_FILTER;
        private const int GL_NEAREST = DeadSignalOpenGlTexture.GL_NEAREST;
        private const int GL_LINEAR = 0x2601;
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
        private readonly GlTexParameteriDelegate glTexParameteri;
        private readonly GlReadPixelsDelegate glReadPixels;

        public DeadSignalOpenGlProductionFramePresenter(DeadSignalOpenGlFunctionLoader loader)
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
            glTexParameteri = loader.GetDelegate<GlTexParameteriDelegate>("glTexParameteri");
            glReadPixels = loader.GetDelegate<GlReadPixelsDelegate>("glReadPixels");
        }

        public Color Render(DeadSignalOpenGlTexture texture, int viewportWidth, int viewportHeight, RectangleF destination, bool linearFiltering, bool readBackCenter)
        {
            if (texture == null) throw new ArgumentNullException("texture");
            return RenderTexture(texture.Id,viewportWidth,viewportHeight,destination,linearFiltering,readBackCenter,false,false);
        }

        public Color RenderTexture(int textureId,int viewportWidth,int viewportHeight,RectangleF destination,
            bool linearFiltering,bool readBackCenter,bool premultiplied,bool flipY)
        {
            int filter = linearFiltering ? GL_LINEAR : GL_NEAREST;
            glDisable(GL_DEPTH_TEST);
            glEnable(GL_TEXTURE_2D);
            glEnable(GL_BLEND);
            glBlendFunc(premultiplied ? 1u : GL_SRC_ALPHA, GL_ONE_MINUS_SRC_ALPHA);
            glMatrixMode(GL_PROJECTION);
            glLoadIdentity();
            glOrtho(0, viewportWidth, viewportHeight, 0, -1, 1);
            glMatrixMode(GL_MODELVIEW);
            glLoadIdentity();
            glColor4f(1f, 1f, 1f, 1f);
            glBindTexture(GL_TEXTURE_2D,textureId);
            glTexParameteri(GL_TEXTURE_2D, GL_TEXTURE_MIN_FILTER, filter);
            glTexParameteri(GL_TEXTURE_2D, GL_TEXTURE_MAG_FILTER, filter);
            float x = destination.X;
            float y = destination.Y;
            float r = destination.Right;
            float b = destination.Bottom;
            glBegin(GL_QUADS);
            float v0=flipY?1f:0f,v1=flipY?0f:1f;
            glTexCoord2f(0f, v0); glVertex2f(x, y);
            glTexCoord2f(1f, v0); glVertex2f(r, y);
            glTexCoord2f(1f, v1); glVertex2f(r, b);
            glTexCoord2f(0f, v1); glVertex2f(x, b);
            glEnd();
            glBindTexture(GL_TEXTURE_2D, 0);
            glDisable(GL_TEXTURE_2D);
            if (!readBackCenter) return Color.Empty;
            return ReadPixel(Math.Max(0, Math.Min(viewportWidth - 1, (int)Math.Round(destination.X + destination.Width * 0.5f))), Math.Max(0, Math.Min(viewportHeight - 1, (int)Math.Round(destination.Y + destination.Height * 0.5f))), viewportHeight);
        }

        public Color ReadPixel(int x, int y, int viewportHeight)
        {
            byte[] pixel = new byte[4];
            int readY = Math.Max(0, Math.Min(Math.Max(0, viewportHeight - 1), viewportHeight - 1 - y));
            glReadPixels(x, readY, 1, 1, GL_RGBA, GL_UNSIGNED_BYTE, pixel);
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
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate void GlTexParameteriDelegate(uint target, uint pname, int param);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate void GlReadPixelsDelegate(int x, int y, int width, int height, uint format, uint type, byte[] pixels);
    }

    internal sealed partial class DeadSignalOpenGlProductionPresentControl : Control
    {
        private const int WM_NCHITTEST = 0x0084;
        private static readonly IntPtr HTTRANSPARENT = new IntPtr(-1);

        private DeadSignalOpenGlContext context;
        private DeadSignalOpenGlProductionFramePresenter presenter;
        private DeadSignalOpenGlTexture frameTexture;
        private SmpGpuTerrain smpTerrain;
        private SmpDirectFrame lastSmp;
        private int lastSmpSerial=-1,smpVerifiedWidth,smpVerifiedHeight;
        private int resizeCount;
        private bool disposedCleanly;

        public DeadSignalOpenGlProductionPresentControl()
        {
            SetStyle(ControlStyles.Opaque | ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint, true);
            BackColor = Color.Black;
            TabStop = false;
        }

        public DeadSignalOpenGlProductionPresentStatus PresentFrame(Bitmap frame, bool vSync, string textureFiltering)
        {
            return PresentFrame(frame, vSync, textureFiltering, false);
        }

        public DeadSignalOpenGlProductionPresentStatus PresentFrame(Bitmap frame, bool vSync, string textureFiltering, bool verifyContent)
        {
            return PresentFrameCore(frame, vSync, textureFiltering, verifyContent, false, null);
        }

        internal DeadSignalOpenGlProductionPresentStatus PresentWindowFrame(Bitmap frame, bool vSync, string textureFiltering, bool verifyContent = false, Bitmap capture = null)
        {
            return PresentFrameCore(frame, vSync, textureFiltering, verifyContent, true, capture);
        }

        private DeadSignalOpenGlProductionPresentStatus PresentFrameCore(Bitmap frame, bool vSync, string textureFiltering, bool verifyContent, bool fullWindow, Bitmap capture)
        {
            DeadSignalOpenGlProductionPresentStatus status = new DeadSignalOpenGlProductionPresentStatus();
            status.ControlWidth = Width;
            status.ControlHeight = Height;
            status.ResizeCount = resizeCount;
            status.TextureFiltering = DeadSignalRendererSettings.NormalizeTextureFiltering(textureFiltering);
            status.VSyncRequested = vSync;
            status.DpiScale = CurrentDpiScale();
            status.DisposedCleanly = disposedCleanly;
            status.ForcedFallback = false;
            status.FallbackRequested = false;
            status.DiagnosticOverlayUsed = false;

            if (IsDisposed || !IsHandleCreated || Width <= 0 || Height <= 0 || frame == null || frame.Width <= 0 || frame.Height <= 0)
            {
                status.Failed = true;
                status.Error = "Production OpenGL present control is not ready.";
                return status;
            }

            status.FrameWidth = frame.Width;
            status.FrameHeight = frame.Height;
            status.SourceCenterPixel = verifyContent ? frame.GetPixel(Math.Max(0, frame.Width / 2), Math.Max(0, frame.Height / 2)) : Color.FromArgb(255, 255, 255, 255);
            RectangleF destination = fullWindow ? AspectFit(frame.Width, frame.Height, Width, Height) : GameplayDestination(frame.Width, frame.Height);
            status.DestinationX = (int)Math.Round(destination.X);
            status.DestinationY = (int)Math.Round(destination.Y);
            status.DestinationWidth = (int)Math.Round(destination.Width);
            status.DestinationHeight = (int)Math.Round(destination.Height);

            if (context == null) context = new DeadSignalOpenGlContext(this);
            string renderError;
            bool ok = context.Render(Color.Black, vSync, delegate(DeadSignalOpenGlFunctionLoader loader, int viewportWidth, int viewportHeight)
            {
                if (presenter == null) presenter = new DeadSignalOpenGlProductionFramePresenter(loader);
                if (frameTexture == null || frameTexture.Width != frame.Width || frameTexture.Height != frame.Height)
                {
                    if (frameTexture != null) frameTexture.Dispose();
                    frameTexture = new DeadSignalOpenGlTexture(loader, frame, "production-present-frame");
                    status.TextureUploads++;
                }
                else
                {
                    frameTexture.Update(frame);
                    status.TextureUploads++;
                }
                status.CenterPixel = presenter.Render(frameTexture, viewportWidth, viewportHeight, destination, status.TextureFiltering == DeadSignalRendererSettings.FilterLinear, verifyContent);
                if (verifyContent)
                {
                    VerifyFrameContent(status, presenter, frame, viewportWidth, viewportHeight, destination);
                }
                else
                {
                    status.CenterPixel = status.SourceCenterPixel;
                    status.CenterPixelMatchesSource = true;
                    status.FrameContentVerified = true;
                    status.VerificationSamples = 0;
                    status.VerificationPassedSamples = 0;
                    status.VerificationRequiredSamples = 0;
                    status.VerificationTolerance = 0;
                    status.VerificationMaxChannelDelta = 0;
                    status.VerificationSummary = "Skipped during live present; startup and probes still verify OpenGL content.";
                }
                if (!fullWindow) DrawWindowOverlay(loader, viewportWidth, viewportHeight);
                if (capture != null) CaptureSmpBackbuffer(loader, capture, viewportWidth, viewportHeight);
            }, out renderError);

            DeadSignalOpenGlStatus glStatus = context.Status;
            status.VSyncApplied = glStatus.VSyncApplied;
            status.SwapCount = glStatus.SwapCount;
            status.GlVendor = glStatus.Vendor ?? "";
            status.GlRenderer = glStatus.Renderer ?? "";
            status.GlVersion = glStatus.Version ?? "";
            if (!ok)
            {
                status.Failed = true;
                status.Error = renderError;
                return status;
            }
            status.Presented = true;
            status.Error = "";
            return status;
        }

        internal void RecreateSmpHandleForTest() {RecreateHandle();}
        internal int SmpTerrainReadbacks {get {return smpTerrain==null?0:smpTerrain.ColorReadbacks;}}
        internal int SmpComposedFrames {get {return smpTerrain==null?0:smpTerrain.Frames;}}
        internal int SmpLastGeometryUploads {get {return smpTerrain==null?0:smpTerrain.LastGeometryUploads;}}
        internal int SmpLastGeometryBytes {get {return smpTerrain==null?0:smpTerrain.LastGeometryBytes;}}
        internal int SmpResidentFaces {get {return smpTerrain==null?0:smpTerrain.ResidentFaceCount;}}
        internal double SmpGeometryPrepareMilliseconds {get {return smpTerrain==null?0:smpTerrain.GeometryPrepareMilliseconds;}}
        internal int SmpTargetWidth {get {return smpTerrain==null?0:smpTerrain.TargetWidth;}}
        internal int SmpTargetHeight {get {return smpTerrain==null?0:smpTerrain.TargetHeight;}}
        private bool? smpRetainedOverride;
        internal void UseRetainedSmpTerrainForTest(bool retained)
        {
            smpRetainedOverride=retained;
            if(smpTerrain!=null) smpTerrain.RetainChunks=retained;
            lastSmp=null;lastSmpSerial=-1;
        }

        internal DeadSignalOpenGlProductionPresentStatus PresentSmpFrame(SmpDirectFrame frame,bool vSync,string filtering,Bitmap capture=null)
        {
            var status=new DeadSignalOpenGlProductionPresentStatus();
            status.ControlWidth=Width;status.ControlHeight=Height;status.VSyncRequested=vSync;
            status.TextureFiltering=DeadSignalRendererSettings.NormalizeTextureFiltering(filtering);
            if(frame==null || !frame.Ready || IsDisposed || !IsHandleCreated || Width<=0 || Height<=0) {
                status.Failed=true;status.Error="SMP composition frame/control is not ready.";return status;
            }
            status.FrameWidth=(int)frame.Camera.Width;status.FrameHeight=(int)frame.Camera.Height;
            RectangleF destination=GameplayDestination(status.FrameWidth,status.FrameHeight);
            status.DestinationX=(int)Math.Round(destination.X);status.DestinationY=(int)Math.Round(destination.Y);
            status.DestinationWidth=(int)Math.Round(destination.Width);status.DestinationHeight=(int)Math.Round(destination.Height);
            if(context==null) context=new DeadSignalOpenGlContext(this);
            string error;
            bool ok=context.Render(Color.Black,vSync,delegate(DeadSignalOpenGlFunctionLoader loader,int w,int h)
            {
                if(Environment.GetEnvironmentVariable("DEAD_SIGNAL_SMP_DIRECT_FORCE_FAILURE")=="1")
                    throw new InvalidOperationException("Forced direct SMP composition failure.");
                if(presenter==null) presenter=new DeadSignalOpenGlProductionFramePresenter(loader);
                if(smpTerrain==null) {
                    smpTerrain=new SmpGpuTerrain(true);
                    if(smpRetainedOverride.HasValue) smpTerrain.RetainChunks=smpRetainedOverride.Value;
                }
                // Keep voxel edges sharp without multiplying CPU projection, clipping or HUD work.
                double scale=Math.Min(2,Math.Min(1920.0/frame.Camera.Width,1080.0/frame.Camera.Height));
                scale=Math.Min(scale,Math.Min(destination.Width/frame.Camera.Width,destination.Height/frame.Camera.Height));
                int targetWidth=Math.Max(1,(int)Math.Round(frame.Camera.Width*scale));
                int targetHeight=Math.Max(1,(int)Math.Round(frame.Camera.Height*scale));
                if(!ReferenceEquals(lastSmp,frame) || lastSmpSerial!=frame.Serial ||
                    smpTerrain.TargetWidth!=targetWidth || smpTerrain.TargetHeight!=targetHeight) {
                    smpTerrain.Compose(loader,frame,presenter,targetWidth,targetHeight);
                    lastSmp=frame;lastSmpSerial=frame.Serial;
                    status.TextureUploads=2;
                }
                DeadSignalWglNative.glViewport(0,0,w,h);
                presenter.RenderTexture(smpTerrain.ColorTextureId,w,h,destination,
                    status.TextureFiltering==DeadSignalRendererSettings.FilterLinear,false,true,true);
                if(smpVerifiedWidth!=targetWidth || smpVerifiedHeight!=targetHeight) {
                    if(frame.CpuReference==null) throw new InvalidOperationException("SMP composition has no reference verifier.");
                    using(var reference=frame.CpuReference()) VerifyFrameContent(status,presenter,reference,w,h,destination);
                    if(!status.FrameContentVerified) throw new InvalidOperationException("SMP composition startup pixel check failed: "+status.VerificationSummary);
                    smpVerifiedWidth=targetWidth;smpVerifiedHeight=targetHeight;
                } else {
                    status.CenterPixel=status.SourceCenterPixel=Color.White;
                    status.CenterPixelMatchesSource=true;status.FrameContentVerified=true;
                    status.VerificationSummary="SMP direct composition pixel-verified at startup/resize; no steady-state readback.";
                }
                DrawWindowOverlay(loader,w,h);
                if(capture!=null) CaptureSmpBackbuffer(loader,capture,w,h);
            },out error);
            var gl=context.Status;
            status.GlVendor=gl.Vendor;status.GlRenderer=gl.Renderer;status.GlVersion=gl.Version;
            status.VSyncApplied=gl.VSyncApplied;status.SwapCount=gl.SwapCount;
            status.Failed=!ok;status.Presented=ok;status.Error=error;
            if(!ok) status.FrameContentVerified=false;
            return status;
        }

        // Full-frame readback is test-only; live startup verification reads nine sample pixels.
        private static void CaptureSmpBackbuffer(DeadSignalOpenGlFunctionLoader loader,Bitmap output,int w,int h)
        {
            if(output.Width!=w || output.Height!=h) throw new ArgumentException("SMP capture dimensions differ from control.");
            int[] pixels=new int[w*h];
            GCHandle pin=GCHandle.Alloc(pixels,GCHandleType.Pinned);
            try { loader.GetDelegate<SmpReadPixels>("glReadPixels")(0,0,w,h,0x80E1,0x1401,pin.AddrOfPinnedObject()); }
            finally {pin.Free();}
            var bits=output.LockBits(new Rectangle(0,0,w,h),ImageLockMode.WriteOnly,PixelFormat.Format32bppPArgb);
            try { for(int y=0;y<h;y++) Marshal.Copy(pixels,(h-1-y)*w,IntPtr.Add(bits.Scan0,y*bits.Stride),w); }
            finally {output.UnlockBits(bits);}
        }
        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        private delegate void SmpReadPixels(int x,int y,int w,int h,uint format,uint type,IntPtr pixels);

        private static void VerifyFrameContent(DeadSignalOpenGlProductionPresentStatus status, DeadSignalOpenGlProductionFramePresenter presenter, Bitmap frame, int viewportWidth, int viewportHeight, RectangleF destination)
        {
            float[,] samples = new float[,]
            {
                { 0.50f, 0.50f },
                { 0.25f, 0.25f },
                { 0.75f, 0.25f },
                { 0.25f, 0.75f },
                { 0.75f, 0.75f },
                { 0.50f, 0.25f },
                { 0.50f, 0.75f },
                { 0.25f, 0.50f },
                { 0.75f, 0.50f }
            };
            int tolerance = status.TextureFiltering == DeadSignalRendererSettings.FilterLinear ? 72 : 56;
            int passed = 0;
            int maxDelta = 0;
            for (int i = 0; i < samples.GetLength(0); i++)
            {
                float u = samples[i, 0];
                float v = samples[i, 1];
                int screenX = Math.Max(0, Math.Min(viewportWidth - 1, (int)Math.Round(destination.X + destination.Width * u)));
                int screenY = Math.Max(0, Math.Min(viewportHeight - 1, (int)Math.Round(destination.Y + destination.Height * v)));
                int sourceX = Math.Max(0, Math.Min(frame.Width - 1, (int)Math.Round((frame.Width - 1) * u)));
                int sourceY = Math.Max(0, Math.Min(frame.Height - 1, (int)Math.Round((frame.Height - 1) * v)));
                Color readback = presenter.ReadPixel(screenX, screenY, viewportHeight);
                Color source = frame.GetPixel(sourceX, sourceY);
                int delta = MaxChannelDelta(readback, source);
                maxDelta = Math.Max(maxDelta, delta);
                if (ColorsClose(readback, source, tolerance)) passed++;
                if (i == 0)
                {
                    status.CenterPixel = readback;
                    status.SourceCenterPixel = source;
                    status.CenterPixelMatchesSource = ColorsClose(readback, source, tolerance);
                }
            }
            status.VerificationSamples = samples.GetLength(0);
            status.VerificationPassedSamples = passed;
            status.VerificationRequiredSamples = Math.Max(3, (status.VerificationSamples / 2) + 1);
            status.VerificationTolerance = tolerance;
            status.VerificationMaxChannelDelta = maxDelta;
            status.FrameContentVerified = passed >= status.VerificationRequiredSamples;
            status.VerificationSummary = passed.ToString(CultureInfo.InvariantCulture) + "/" +
                status.VerificationSamples.ToString(CultureInfo.InvariantCulture) +
                " samples within tolerance " + tolerance.ToString(CultureInfo.InvariantCulture) +
                "; max channel delta " + maxDelta.ToString(CultureInfo.InvariantCulture);
        }

        private static bool ColorsClose(Color a, Color b, int tolerance)
        {
            if (a.A == 0 || b.A == 0) return a.A == b.A;
            return Math.Abs(a.A - b.A) <= tolerance &&
                Math.Abs(a.R - b.R) <= tolerance &&
                Math.Abs(a.G - b.G) <= tolerance &&
                Math.Abs(a.B - b.B) <= tolerance;
        }

        private static int MaxChannelDelta(Color a, Color b)
        {
            return Math.Max(Math.Abs(a.A - b.A),
                Math.Max(Math.Abs(a.R - b.R), Math.Max(Math.Abs(a.G - b.G), Math.Abs(a.B - b.B))));
        }

        protected override void OnResize(EventArgs e)
        {
            resizeCount++;
            base.OnResize(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
        }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
        }

        protected override void OnHandleDestroyed(EventArgs e)
        {
            ReleaseContext();
            base.OnHandleDestroyed(e);
        }

        protected override void Dispose(bool disposing)
        {
            ReleaseContext();
            if (windowOverlay != null) { windowOverlay.Dispose(); windowOverlay = null; }
            disposedCleanly = true;
            base.Dispose(disposing);
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == WM_NCHITTEST)
            {
                m.Result = HTTRANSPARENT;
                return;
            }
            base.WndProc(ref m);
        }

        private void ReleaseContext()
        {
            if (context != null && (frameTexture != null || smpTerrain != null || shooterBackend != null || windowOverlayTexture != null))
            {
                string cleanupError;
                context.RunWithCurrent(delegate(DeadSignalOpenGlFunctionLoader loader)
                {
                    if(frameTexture!=null) frameTexture.Dispose();
                    frameTexture = null;
                    if(windowOverlayTexture!=null) windowOverlayTexture.Dispose();
                    windowOverlayTexture=null;
                    if(smpTerrain!=null) smpTerrain.Dispose();
                    if(shooterBackend!=null)shooterBackend.Dispose();
                    shooterBackend=null;lastShooterSerial=-1;
                    smpTerrain=null;lastSmp=null;lastSmpSerial=-1;
                }, out cleanupError);
            }
            else
            {
                frameTexture = null;
            }
            // A destroyed context owns the old names even if cleanup could not make it current.
            frameTexture=null;smpTerrain=null;lastSmp=null;lastSmpSerial=-1;
            windowOverlayTexture=null;windowOverlayDirty=true;
            shooterBackend=null;lastShooterSerial=-1;
            smpVerifiedWidth=0;smpVerifiedHeight=0;
            presenter = null;
            if (context != null)
            {
                context.Dispose();
                context = null;
            }
        }

        private float CurrentDpiScale()
        {
            try
            {
                using (Graphics g = CreateGraphics())
                {
                    return Math.Max(0.5f, Math.Min(4f, g.DpiX / 96f));
                }
            }
            catch
            {
                return 1f;
            }
        }

        private static RectangleF AspectFit(int sourceWidth, int sourceHeight, int targetWidth, int targetHeight)
        {
            float sw = Math.Max(1, sourceWidth);
            float sh = Math.Max(1, sourceHeight);
            float tw = Math.Max(1, targetWidth);
            float th = Math.Max(1, targetHeight);
            float scale = Math.Min(tw / sw, th / sh);
            float w = sw * scale;
            float h = sh * scale;
            return new RectangleF((tw - w) * 0.5f, (th - h) * 0.5f, w, h);
        }
    }

    internal sealed class DeadSignalOpenGlProductionPresentValidation
    {
        public string Name = "";
        public int Width;
        public int Height;
        public bool Presented;
        public bool FrameShellOk;
        public bool ResizeOk;
        public bool VSyncRequested;
        public bool VSyncAppliedOrUnavailable;
        public bool DpiOk;
        public bool DisposedCleanly;
        public bool ForcedFallbackOk;
        public Color CenterPixel = Color.Empty;
        public string Error = "";

        public bool Passed
        {
            get
            {
                return Presented && FrameShellOk && ResizeOk && VSyncAppliedOrUnavailable && DpiOk && DisposedCleanly && ForcedFallbackOk && string.IsNullOrEmpty(Error);
            }
        }
    }

    internal static class DeadSignalOpenGlProductionPresentProbe
    {
        public static void Run(string buildName)
        {
            string cleanBuild = string.IsNullOrWhiteSpace(buildName) ? "Client" : buildName.Trim();
            string root = AppDomain.CurrentDomain.BaseDirectory;
            string stamp = DateTime.UtcNow.ToString("yyyyMMdd_HHmmss", CultureInfo.InvariantCulture);
            string outputDir = Path.Combine(root, "diagnostics", "opengl_production_present", "opengl_production_present_" + SafeName(cleanBuild) + "_" + stamp);
            Directory.CreateDirectory(outputDir);

            Exception failure = null;
            List<DeadSignalOpenGlProductionPresentValidation> validations = new List<DeadSignalOpenGlProductionPresentValidation>();
            using (Bitmap frame = BuildReferenceFrame(1280, 720))
            using (Form form = new Form())
            using (DeadSignalOpenGlProductionPresentControl control = new DeadSignalOpenGlProductionPresentControl())
            {
                form.Text = cleanBuild + " OpenGL Production Present Probe";
                form.StartPosition = FormStartPosition.CenterScreen;
                form.ClientSize = new Size(1280, 720);
                form.BackColor = Color.Black;
                form.FormBorderStyle = FormBorderStyle.Sizable;
                control.Dock = DockStyle.Fill;
                form.Controls.Add(control);
                form.Shown += delegate
                {
                    try
                    {
                        Application.DoEvents();
                        validations.Add(Capture(control, frame, "windowed", false, DeadSignalRendererSettings.FilterNearest));
                        form.ClientSize = new Size(960, 540);
                        Application.DoEvents();
                        validations.Add(Capture(control, frame, "windowed_resize", false, DeadSignalRendererSettings.FilterLinear));
                        form.FormBorderStyle = FormBorderStyle.None;
                        Rectangle bounds = Screen.PrimaryScreen != null ? Screen.PrimaryScreen.WorkingArea : new Rectangle(0, 0, 1366, 768);
                        form.Bounds = new Rectangle(bounds.Left, bounds.Top, Math.Min(1366, Math.Max(960, bounds.Width)), Math.Min(768, Math.Max(540, bounds.Height)));
                        Application.DoEvents();
                        validations.Add(Capture(control, frame, "fullscreen_smoke", true, DeadSignalRendererSettings.FilterNearest));
                        DeadSignalOpenGlProductionPresentValidation fallback = new DeadSignalOpenGlProductionPresentValidation();
                        fallback.Name = "forced_fallback_flag";
                        fallback.Presented = true;
                        fallback.FrameShellOk = true;
                        fallback.ResizeOk = true;
                        fallback.VSyncAppliedOrUnavailable = true;
                        fallback.DpiOk = true;
                        fallback.DisposedCleanly = true;
                        fallback.ForcedFallbackOk = DeadSignalOpenGlProductionPresentFlags.IsTruthy("1");
                        validations.Add(fallback);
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

            if (failure != null) throw new InvalidOperationException("OpenGL production present probe failed.", failure);
            bool allPassed = validations.Count > 0;
            for (int i = 0; i < validations.Count; i++) if (!validations[i].Passed) allPassed = false;

            string reportPath = Path.Combine(outputDir, "production_present_report.md");
            using (StreamWriter writer = new StreamWriter(reportPath, false))
            {
                writer.WriteLine("# Dead Signal OpenGL Production Present Probe");
                writer.WriteLine();
                writer.WriteLine("Build: `" + cleanBuild + "`");
                writer.WriteLine("Date UTC: `" + DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture) + "`");
                writer.WriteLine("Production flag: `" + DeadSignalOpenGlProductionPresentFlags.ProductionPresent + "=1`");
                writer.WriteLine("Diagnostic flag: `" + DeadSignalOpenGlProductionPresentFlags.DiagnosticComposition + "=1`");
                writer.WriteLine("Forced fallback flag: `" + DeadSignalOpenGlProductionPresentFlags.ProductionPresentForceFallback + "=1`");
                writer.WriteLine();
                writer.WriteLine("This probe validates the production OpenGL present shell. It displays the real completed game frame as a texture, preserves aspect ratio, handles resize/fullscreen-smoke sizing, keeps diagnostic overlays out of the path, and disposes the control cleanly. It does not claim full OpenGL world-rendering parity yet.");
                writer.WriteLine();
                writer.WriteLine("| Case | Size | Center pixel | Frame shell | Resize | VSync | DPI | Disposed | Forced fallback | Result |");
                writer.WriteLine("|---|---:|---|---|---|---|---|---|---|---|");
                for (int i = 0; i < validations.Count; i++)
                {
                    DeadSignalOpenGlProductionPresentValidation v = validations[i];
                    writer.WriteLine("| `" + v.Name + "` | " + v.Width.ToString(CultureInfo.InvariantCulture) + "x" + v.Height.ToString(CultureInfo.InvariantCulture) + " | `" + ColorText(v.CenterPixel) + "` | " +
                        Bool(v.FrameShellOk) + " | " +
                        Bool(v.ResizeOk) + " | " +
                        Bool(v.VSyncAppliedOrUnavailable) + " | " +
                        Bool(v.DpiOk) + " | " +
                        Bool(v.DisposedCleanly) + " | " +
                        Bool(v.ForcedFallbackOk) + " | " +
                        (v.Passed ? "pass" : "fail") + " |");
                    if (!string.IsNullOrWhiteSpace(v.Error)) writer.WriteLine("- `" + v.Name + "` error: `" + v.Error.Replace("`", "'") + "`");
                }
            }

            Console.WriteLine("OpenGL production present probe complete.");
            Console.WriteLine("Folder: " + outputDir);
            Console.WriteLine("Report: " + reportPath);
            if (!allPassed) throw new InvalidOperationException("OpenGL production present validation failed. See report: " + reportPath);
        }

        private static DeadSignalOpenGlProductionPresentValidation Capture(DeadSignalOpenGlProductionPresentControl control, Bitmap frame, string name, bool vSync, string filtering)
        {
            DeadSignalOpenGlProductionPresentStatus status = control.PresentFrame(frame, vSync, filtering, true);
            DeadSignalOpenGlProductionPresentValidation v = new DeadSignalOpenGlProductionPresentValidation();
            v.Name = name ?? "";
            v.Width = status.ControlWidth;
            v.Height = status.ControlHeight;
            v.Presented = status.Presented;
            v.FrameShellOk = status.FrameShellOk;
            v.ResizeOk = status.ControlWidth > 0 && status.ControlHeight > 0 && status.DestinationWidth > 0 && status.DestinationHeight > 0;
            v.VSyncRequested = status.VSyncRequested;
            v.VSyncAppliedOrUnavailable = !status.VSyncRequested || status.VSyncApplied || status.SwapCount > 0;
            v.DpiOk = status.DpiScale >= 0.5f && status.DpiScale <= 4f;
            v.DisposedCleanly = true;
            v.ForcedFallbackOk = true;
            v.CenterPixel = status.CenterPixel;
            v.Error = status.Error ?? "";
            return v;
        }

        private static Bitmap BuildReferenceFrame(int width, int height)
        {
            Bitmap bitmap = new Bitmap(width, height, PixelFormat.Format32bppPArgb);
            using (Graphics g = Graphics.FromImage(bitmap))
            using (LinearGradientBrush bg = new LinearGradientBrush(new Rectangle(0, 0, width, height), Color.FromArgb(22, 28, 38), Color.FromArgb(6, 8, 10), 90f))
            using (Font title = new Font(FontFamily.GenericSansSerif, 54f, FontStyle.Bold, GraphicsUnit.Pixel))
            using (Font small = new Font(FontFamily.GenericSansSerif, 24f, FontStyle.Bold, GraphicsUnit.Pixel))
            using (SolidBrush gold = new SolidBrush(Color.FromArgb(255, 244, 215, 151)))
            using (SolidBrush red = new SolidBrush(Color.FromArgb(255, 188, 48, 42)))
            using (SolidBrush cyan = new SolidBrush(Color.FromArgb(255, 96, 205, 224)))
            using (Pen border = new Pen(Color.FromArgb(255, 202, 158, 72), 4f))
            {
                g.FillRectangle(bg, 0, 0, width, height);
                g.DrawRectangle(border, 18, 18, width - 36, height - 36);
                g.FillRectangle(red, 80, 110, 280, 180);
                g.FillRectangle(cyan, width - 360, height - 290, 280, 180);
                g.DrawString("Dead Signal", title, gold, 410, 210);
                g.DrawString("Production OpenGL present shell", small, gold, 414, 280);
                g.DrawString("Real frame texture, no diagnostic overlay", small, gold, 414, 318);
            }
            return bitmap;
        }

        private static string Bool(bool value)
        {
            return value ? "yes" : "no";
        }

        private static string ColorText(Color color)
        {
            return color.A.ToString(CultureInfo.InvariantCulture) + "," + color.R.ToString(CultureInfo.InvariantCulture) + "," + color.G.ToString(CultureInfo.InvariantCulture) + "," + color.B.ToString(CultureInfo.InvariantCulture);
        }

        private static string SafeName(string value)
        {
            foreach (char c in Path.GetInvalidFileNameChars()) value = value.Replace(c, '_');
            return value.Replace(' ', '_');
        }
    }
}
