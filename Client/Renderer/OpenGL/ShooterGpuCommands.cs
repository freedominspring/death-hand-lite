using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace DeadSignalNative
{
    internal enum ShooterGpuBlendMode { SourceOver, SourceCopy, Opaque, Additive }

    // Points and scissors use top-left screen coordinates; UVs and SourceBounds use image pixels.
    // Arrays, images and optional matrices are borrowed until Compose returns. Never mutate them
    // during composition. A new image revision uploads the current bitmap, not a historical snapshot.
    internal sealed class ShooterGpuCommand
    {
        public Bitmap Image;
        public PointF[] Points;
        public PointF[] UvPixels;
        // Ordinary, straight-alpha Drawing.Color values; null means white, length 1 means uniform.
        public Color[] Colors;
        public Rectangle Scissor;
        public int Revision;
        public bool Linear;
        public ShooterGpuBlendMode BlendMode;
        // Null clamps to the complete bitmap. Set explicitly for atlas triangles; AddImage sets it.
        public RectangleF? SourceBounds;
        // Sparse animation sheets should upload only the visible cell, not evict whole atlases.
        public bool PreferSourceCrop;
        public Matrix Transform;
        public Matrix TextureTransform;
        // Ordered GPU-only pass. Runs in the target FBO with Scissor applied. The parent owns its
        // resources and disposes them with the presenter context current; never read back here.
        public Action<DeadSignalOpenGlFunctionLoader, int, int> Custom;
        public Action<DeadSignalOpenGlFunctionLoader, int, int, Matrix, Rectangle> CustomTransformed;
        // Stable method delegate; registered once on first execution and invoked at backend Dispose.
        public Action<DeadSignalOpenGlFunctionLoader> ReleaseCustom;
        internal Matrix OwnedTransform;
        public bool SourceCopy
        {
            get { return BlendMode == ShooterGpuBlendMode.SourceCopy; }
            set { BlendMode = value ? ShooterGpuBlendMode.SourceCopy : ShooterGpuBlendMode.SourceOver; }
        }

        internal ShooterGpuCommand Copy() { return (ShooterGpuCommand)MemberwiseClone(); }
    }

    internal sealed class ShooterGpuFrame
    {
        public int Width, Height;
        public readonly List<ShooterGpuCommand> Commands = new List<ShooterGpuCommand>(256);

        public ShooterGpuFrame() { }
        public ShooterGpuFrame(int width, int height) { Width = width; Height = height; }

        // Reset recording without releasing the list capacity or disposing any caller resources.
        public void Clear()
        {
            for (int i = 0; i < Commands.Count; i++) {
                var command = Commands[i];
                if (command != null && command.OwnedTransform != null) {
                    command.OwnedTransform.Dispose(); command.OwnedTransform = null;
                }
            }
            Commands.Clear();
        }
        public void Clear(Color color) { Clear(); AddClear(color); }

        public ShooterGpuCommand AddTriangles(Bitmap image, PointF[] points, PointF[] uvPixels,
            Color[] colors, Rectangle clip, int revision = 0, bool sourceCopy = false, bool linear = false)
        {
            Validate(points, uvPixels, colors, image != null);
            var command = new ShooterGpuCommand {
                Image = image, Points = points, UvPixels = uvPixels, Colors = colors,
                Scissor = clip, Revision = revision, SourceCopy = sourceCopy, Linear = linear
            };
            Commands.Add(command);
            return command;
        }

        // An ordered source-copy draw, including transparent clears. Unlike Clear(), preserves draws.
        public ShooterGpuCommand AddClear(Color color)
        {
            return AddClear(color, new Rectangle(0, 0, Width, Height));
        }

        public ShooterGpuCommand AddClear(Color color, Rectangle clip)
        {
            return AddTriangles(null, Quad(new RectangleF(clip.X, clip.Y, clip.Width, clip.Height)),
                null, new Color[] { color }, clip, 0, true);
        }

        public ShooterGpuCommand AddCustom(Action<DeadSignalOpenGlFunctionLoader, int, int> render, Rectangle clip,
            Action<DeadSignalOpenGlFunctionLoader> release = null)
        {
            if (render == null) throw new ArgumentNullException("render");
            var command = new ShooterGpuCommand { Custom = render, Scissor = clip, ReleaseCustom = release };
            Commands.Add(command);
            return command;
        }

        public ShooterGpuCommand AddCustom(Action<DeadSignalOpenGlFunctionLoader, int, int, Matrix, Rectangle> render,
            Rectangle clip, Matrix transform = null, Action<DeadSignalOpenGlFunctionLoader> release = null)
        {
            if (render == null) throw new ArgumentNullException("render");
            var command = new ShooterGpuCommand { CustomTransformed = render, Scissor = clip,
                Transform = transform, ReleaseCustom = release };
            Commands.Add(command);
            return command;
        }

        public ShooterGpuCommand AddImage(Bitmap image, RectangleF destination, RectangleF source,
            Rectangle clip, Matrix transform = null, Color? color = null, int revision = 0,
            bool sourceCopy = false, bool linear = false)
        {
            if (image == null) throw new ArgumentNullException("image");
            PointF[] points = Quad(destination);
            if (transform != null) transform.TransformPoints(points);
            var command = AddTriangles(image, points, Quad(source),
                color.HasValue ? new Color[] { color.Value } : null, clip, revision, sourceCopy, linear);
            command.SourceBounds = RectangleF.FromLTRB(Math.Min(source.Left, source.Right),
                Math.Min(source.Top, source.Bottom), Math.Max(source.Left, source.Right), Math.Max(source.Top, source.Bottom));
            return command;
        }

        // Bakes nonidentity screen transforms into a fresh point array. Identity appends share the
        // borrowed, immutable point array as well as image/UV/color references; commands stay distinct.
        // Axis-aligned viewport scissors are exact. For rotated/sheared viewport clips the parent
        // must polygon-clip triangles first; a GL scissor can only represent their bounding rectangle.
        public void Append(ShooterGpuFrame source, Matrix transform, Rectangle clip)
        {
            if (source == null) throw new ArgumentNullException("source");
            if (ReferenceEquals(source, this)) throw new ArgumentException("Cannot append a frame to itself.", "source");
            if (source.Commands.Count == 0) return;
            int needed = checked(Commands.Count + source.Commands.Count);
            if (Commands.Capacity < needed) Commands.Capacity = needed;
            float[] viewport = AffineElements(transform);
            Matrix lastMatrix = null;
            float[] lastElements = null;
            Rectangle sourceBounds = new Rectangle(0, 0, source.Width, source.Height);
            Rectangle lastClip = Rectangle.Empty, lastScissor = Rectangle.Empty;
            bool hasLastClip = false;
            Dictionary<Rectangle, Rectangle> scissors = null;
            for (int i = 0; i < source.Commands.Count; i++)
            {
                ShooterGpuCommand original = source.Commands[i];
                if (original == null) throw new ArgumentException("Null source command.", "source");
                var command = original.Copy();
                command.OwnedTransform = null;
                if (original.Custom != null && original.CustomTransformed == null && viewport != null)
                    throw new ArgumentException("Custom passes must encode their own viewport transform.", "transform");
                if (original.Points != null) {
                    float[] local = null;
                    if (original.Transform != null) {
                        if (ReferenceEquals(original.Transform, transform)) local = viewport;
                        else {
                            if (!ReferenceEquals(original.Transform, lastMatrix)) {
                                lastMatrix = original.Transform; lastElements = AffineElements(lastMatrix);
                            }
                            local = lastElements;
                        }
                    }
                    if (local != null || viewport != null) {
                        PointF[] points = new PointF[original.Points.Length];
                        for (int p = 0; p < points.Length; p++) {
                            PointF point = original.Points[p];
                            // Preserve the two original transform/rounding steps, not a combined matrix.
                            if (local != null) point = AffinePoint(point.X, point.Y, local);
                            if (viewport != null) point = AffinePoint(point.X, point.Y, viewport);
                            points[p] = point;
                        }
                        command.Points = points;
                    }
                }
                command.Transform = null;
                if (original.CustomTransformed != null && (original.Transform != null || transform != null)) {
                    command.OwnedTransform = original.Transform == null ? new Matrix() : original.Transform.Clone();
                    if (transform != null) command.OwnedTransform.Multiply(transform, MatrixOrder.Append);
                    command.Transform = command.OwnedTransform;
                }
                if (!hasLastClip || original.Scissor != lastClip) {
                    if (hasLastClip && scissors == null) {
                        scissors = new Dictionary<Rectangle, Rectangle>(16);
                        scissors.Add(lastClip, lastScissor);
                    }
                    Rectangle value;
                    if (scissors == null || !scissors.TryGetValue(original.Scissor, out value)) {
                        value = Rectangle.Intersect(clip, TransformClip(Rectangle.Intersect(original.Scissor, sourceBounds), viewport));
                        if (scissors != null && scissors.Count < 64) scissors.Add(original.Scissor, value);
                    }
                    lastClip = original.Scissor; lastScissor = value; hasLastClip = true;
                }
                command.Scissor = lastScissor;
                Commands.Add(command);
            }
        }

        internal static void Validate(PointF[] points, PointF[] uv, Color[] colors, bool textured)
        {
            if (points == null) throw new ArgumentNullException("points");
            if (points.Length % 3 != 0) throw new ArgumentException("Points must contain complete triangles.", "points");
            if ((textured && uv == null) || (uv != null && uv.Length != points.Length))
                throw new ArgumentException("UV count must match the textured vertices.", "uvPixels");
            if (colors != null && colors.Length != 1 && colors.Length != points.Length)
                throw new ArgumentException("Colors must be null, uniform, or one per vertex.", "colors");
        }

        private static PointF[] Quad(RectangleF r)
        {
            return new PointF[] { new PointF(r.Left, r.Top), new PointF(r.Right, r.Top),
                new PointF(r.Right, r.Bottom), new PointF(r.Left, r.Top),
                new PointF(r.Right, r.Bottom), new PointF(r.Left, r.Bottom) };
        }

        private static float[] AffineElements(Matrix matrix)
        {
            if (matrix == null) return null;
            float[] m = matrix.Elements;
            return m[0] == 1 && m[1] == 0 && m[2] == 0 && m[3] == 1 && m[4] == 0 && m[5] == 0 ? null : m;
        }

        private static PointF AffinePoint(float x, float y, float[] m)
        {
            // Match GDI+'s downward rounding at each float operation without changing the thread's
            // floating-point mode. Round-to-nearest can move transformed points by one ULP.
            float a = AffineRoundDown((double)x * m[0]), b = AffineRoundDown((double)y * m[2]);
            float c = AffineRoundDown((double)x * m[1]), d = AffineRoundDown((double)y * m[3]);
            return new PointF(AffineAddDown(AffineAddDown(a, b), m[4]),
                AffineAddDown(AffineAddDown(c, d), m[5]));
        }

        private static float AffineAddDown(float a, float b)
        {
            double sum = (double)a + b;
            float rounded = AffineRoundDown(sum);
            // Float inputs can round back to a float boundary in double precision only when the
            // sum is exact or the smaller term is lost. Preserve a lost negative rotation term.
            if (((sum == a && b < 0) || (sum == b && a < 0)) && !float.IsInfinity(rounded))
                return AffinePreviousFloat(rounded);
            return rounded;
        }

        private static float AffineRoundDown(double value)
        {
            float rounded = (float)value;
            if (rounded <= value || double.IsNaN(value)) return rounded;
            return AffinePreviousFloat(rounded);
        }

        private static float AffinePreviousFloat(float rounded)
        {
            FloatBits bits = new FloatBits { Value = rounded };
            bits.Bits = rounded == 0 ? unchecked((int)0x80000001) : rounded > 0 ? bits.Bits - 1 : bits.Bits + 1;
            return bits.Value;
        }

        [StructLayout(LayoutKind.Explicit)]
        private struct FloatBits
        {
            [FieldOffset(0)] internal float Value;
            [FieldOffset(0)] internal int Bits;
        }

        private static Rectangle TransformClip(Rectangle clip, float[] transform)
        {
            if (clip.Width <= 0 || clip.Height <= 0) return Rectangle.Empty;
            if (transform == null) return clip;
            float x = clip.X, y = clip.Y, r = x + clip.Width, b = y + clip.Height;
            PointF a = AffinePoint(x, y, transform), c = AffinePoint(r, y, transform);
            PointF d = AffinePoint(r, b, transform), e = AffinePoint(x, b, transform);
            float left = Math.Min(Math.Min(a.X, c.X), Math.Min(d.X, e.X));
            float right = Math.Max(Math.Max(a.X, c.X), Math.Max(d.X, e.X));
            float top = Math.Min(Math.Min(a.Y, c.Y), Math.Min(d.Y, e.Y));
            float bottom = Math.Max(Math.Max(a.Y, c.Y), Math.Max(d.Y, e.Y));
            return Rectangle.FromLTRB((int)Math.Floor(left), (int)Math.Floor(top),
                (int)Math.Ceiling(right), (int)Math.Ceiling(bottom));
        }
    }

    // One backend per presenter GL context. Compose and Dispose require that context current.
    // Usage inside RunWithCurrent: backend.Compose(loader, frame); then
    // presenter.RenderTexture(backend.ColorTextureId, windowW, windowH, destination,
    //     linearFiltering, false, true, true); // premultiplied=true, FBO flipY=true; no readback.
    // Compose restores the previous FBO and viewport. It owns no window or caller Bitmap.
    internal sealed class ShooterGpuBackend : IDisposable
    {
        private const uint Texture2D = 0x0DE1, ArrayBuffer = 0x8892, Framebuffer = 0x8D40;
        private const int FloatsPerVertex = 13, Stride = FloatsPerVertex * 4;
        private DeadSignalOpenGlFunctionLoader api;
        private DeadSignalOpenGlShaderProgram program;
        private int framebuffer, colorTexture, whiteTexture, vertexBuffer, width, height;
        private int colorAttribute, boundsAttribute, viewportUniform;
        private bool disposed;
        private long serial, cacheBytes;
        private float[] vertices = new float[4096 * FloatsPerVertex];
        private int[] uploadPixels = new int[0];
        private readonly List<Batch> batches = new List<Batch>(256);
        private readonly Dictionary<Bitmap, Size> frameImageSizes = new Dictionary<Bitmap, Size>();
        private readonly Dictionary<TextureKey, TextureEntry> textures =
            new Dictionary<TextureKey, TextureEntry>(new TextureIdentity());
        private readonly LinkedList<TextureEntry> lru = new LinkedList<TextureEntry>();
        private readonly HashSet<Action<DeadSignalOpenGlFunctionLoader>> customReleases =
            new HashSet<Action<DeadSignalOpenGlFunctionLoader>>();

        public int MaxCachedTextures = 256;
        public long MaxCachedTextureBytes = 128L * 1024 * 1024;
        public int MaxUnusedFrames = 180;
        // Large sheets use lossless integer crops of SourceBounds. Ordinary atlases retain one
        // shared texture across all source rectangles; no per-wall-strip bitmap clones are made.
        public int AtlasCropThreshold = 8192;
        public int ColorTextureId { get { return colorTexture; } }
        public int Width { get { return width; } }
        public int Height { get { return height; } }
        public int CachedTextureCount { get { return textures.Count; } }
        public long CachedTextureBytes { get { return cacheBytes; } }
        public int LastDrawCalls { get; private set; }
        public int LastVertexCount { get; private set; }
        public int LastGeometryUploads { get; private set; }
        public int LastTextureUploads { get; private set; }
        internal long LastTextureUploadBytes { get; private set; }
        internal long LastLargestTextureUploadBytes { get; private set; }
        public int LastTextureEvictions { get; private set; }
        public int LastTextureCropUploads { get; private set; }
        public int LastImageDimensionQueries { get; private set; }
        public int Frames { get; private set; }
        public int MaxTextureSize { get; private set; }

        private GenObjects genBuffers, genTextures, genFramebuffers;
        private DeleteObjects deleteBuffers, deleteTextures, deleteFramebuffers;
        private BindObject bindBuffer, bindTexture, bindFramebuffer;
        private BufferData bufferData;
        private TextureImage textureImage;
        private TextureSubImage textureSubImage;
        private TextureParameter textureParameter;
        private PixelStore pixelStore;
        private AttachTexture attachTexture;
        private CheckFramebuffer checkFramebuffer;
        private Capability enable, disable, activeTexture, useProgram, blendEquation;
        private BlendFunction blendFunc;
        private AttributeArray enableAttribute;
        private AttributePointer attributePointer;
        private DrawArrays drawArrays;
        private GetUniform getUniform;
        private Uniform2 uniform2;
        private Scissor scissor;

        public void Compose(DeadSignalOpenGlFunctionLoader loader, ShooterGpuFrame frame)
        {
            if (disposed) throw new ObjectDisposedException("ShooterGpuBackend");
            if (loader == null) throw new ArgumentNullException("loader");
            if (frame == null) throw new ArgumentNullException("frame");
            if (frame.Width <= 0 || frame.Height <= 0) throw new ArgumentOutOfRangeException("frame", "Frame dimensions must be positive.");
            if (api != null && !ReferenceEquals(api, loader))
                throw new InvalidOperationException("Dispose the shooter backend before changing GL contexts/loaders.");
            LastDrawCalls = LastVertexCount = LastGeometryUploads = LastTextureUploads = LastTextureEvictions = 0;
            LastTextureCropUploads = 0;
            LastTextureUploadBytes = LastLargestTextureUploadBytes = 0;
            LastImageDimensionQueries = 0;
            frameImageSizes.Clear();
            int oldFramebuffer, oldBuffer, oldProgram, oldUnpackBuffer;
            glGetIntegerv(0x8CA6, out oldFramebuffer);
            glGetIntegerv(0x8894, out oldBuffer);
            glGetIntegerv(0x8B8D, out oldProgram);
            glGetIntegerv(0x88EF, out oldUnpackBuffer);
            // GL 2.1 compatibility stacks preserve viewport, blend, masks, scissor, texture and
            // unpack state, plus vertex attributes. FBO/program/buffer bindings are restored below.
            glPushAttrib(0x000FFFFF);
            glPushClientAttrib(0x00000003);
            try
            {
                if (program == null) Initialize(loader);
                Prepare(frame);
                activeTexture(0x84C0);
                bindBuffer(0x88EC, 0); // No ambient pixel-unpack buffer may reinterpret bitmap pointers.
                pixelStore(0x0CF5, 4); pixelStore(0x0CF2, 0); pixelStore(0x0CF3, 0); pixelStore(0x0CF4, 0);
                Resize(frame.Width, frame.Height);
                bindFramebuffer(Framebuffer, framebuffer);
                DeadSignalWglNative.glViewport(0, 0, width, height);
                SetDrawState();
                disable(0x0C11);
                DeadSignalWglNative.glClearColor(0, 0, 0, 0);
                DeadSignalWglNative.glClear(0x00004000);
                if (LastVertexCount > 0) {
                    bufferData(ArrayBuffer, new IntPtr(checked(LastVertexCount * Stride)), vertices, 0x88E0);
                    LastGeometryUploads++;
                }
                enable(0x0C11);
                serial++;
                for (int i = 0; i < batches.Count; i++) Draw(batches[i]);
                TrimCache();
                Frames++;
            }
            finally
            {
                if (bindFramebuffer != null) bindFramebuffer(Framebuffer, oldFramebuffer);
                if (useProgram != null) useProgram((uint)oldProgram);
                if (bindBuffer != null) bindBuffer(ArrayBuffer, oldBuffer);
                glPopClientAttrib();
                if (bindBuffer != null) bindBuffer(0x88EC, oldUnpackBuffer);
                glPopAttrib();
                // Do not retain caller commands/images through the transient batch list.
                batches.Clear();
                frameImageSizes.Clear();
            }
        }

        internal void ReadColor(IntPtr pixels)
        {
            if (disposed || framebuffer == 0) throw new InvalidOperationException("Compose before reading shooter pixels.");
            int oldFramebuffer, oldPackBuffer;
            glGetIntegerv(0x8CA6, out oldFramebuffer);
            glGetIntegerv(0x88ED, out oldPackBuffer);
            glPushClientAttrib(1);
            try
            {
                bindFramebuffer(Framebuffer, framebuffer);
                bindBuffer(0x88EB, 0);
                pixelStore(0x0D05, 4); pixelStore(0x0D02, 0); pixelStore(0x0D03, 0); pixelStore(0x0D04, 0);
                glReadPixels(0, 0, width, height, 0x80E1, 0x1401, pixels);
            }
            finally
            {
                bindFramebuffer(Framebuffer, oldFramebuffer);
                glPopClientAttrib();
                bindBuffer(0x88EB, oldPackBuffer);
            }
        }

        [DllImport("opengl32.dll")]
        private static extern void glReadPixels(int x, int y, int w, int h, uint format, uint type, IntPtr pixels);

        private void Prepare(ShooterGpuFrame frame)
        {
            batches.Clear();
            int count = 0;
            Rectangle target = new Rectangle(0, 0, frame.Width, frame.Height);
            for (int i = 0; i < frame.Commands.Count; i++)
            {
                ShooterGpuCommand c = frame.Commands[i];
                if (c == null) throw new ArgumentException("Frame contains a null command.", "frame");
                Rectangle clip = Rectangle.Intersect(c.Scissor, target);
                if (c.Custom != null || c.CustomTransformed != null) {
                    if (clip.Width > 0 && clip.Height > 0) batches.Add(new Batch { Custom = c.Custom,
                        CustomTransformed = c.CustomTransformed, Transform = c.Transform, ReleaseCustom = c.ReleaseCustom, Clip = clip });
                    continue;
                }
                ShooterGpuFrame.Validate(c.Points, c.UvPixels, c.Colors, c.Image != null);
                if (c.BlendMode < ShooterGpuBlendMode.SourceOver || c.BlendMode > ShooterGpuBlendMode.Additive)
                    throw new ArgumentOutOfRangeException("frame", "Unknown blend mode.");
                if (clip.Width <= 0 || clip.Height <= 0 || c.Points.Length == 0) continue;
                int needed = checked((count + c.Points.Length) * FloatsPerVertex);
                if (needed > vertices.Length) Array.Resize(ref vertices, Math.Max(needed, checked(vertices.Length * 2)));
                Size imageSize = FrameImageSize(c.Image);
                Rectangle region = TextureRegion(c, imageSize);
                Pack(c, count, region, imageSize);
                int last = batches.Count - 1;
                if (last >= 0 && batches[last].Matches(c, clip, region)) {
                    Batch merged = batches[last];
                    // Solid triangles never sample the bound texture. Adopt the first atlas without
                    // moving any vertices, then retain that atlas across intervening solid overlays.
                    if (merged.Image == null && c.Image != null) {
                        merged.Image = c.Image; merged.Revision = c.Revision; merged.Region = region;
                    }
                    merged.Count += c.Points.Length; batches[last] = merged;
                } else batches.Add(new Batch { Image = c.Image, Revision = c.Revision, Linear = c.Linear,
                    Blend = c.BlendMode, Clip = clip, Region = region, First = count, Count = c.Points.Length });
                count += c.Points.Length;
            }
            LastVertexCount = count;
        }

        private Size FrameImageSize(Bitmap image)
        {
            if (image == null) return new Size(1, 1);
            Size size;
            if (!frameImageSizes.TryGetValue(image, out size)) {
                // Image dimensions cross into GDI+. Read once per distinct image, not four
                // times for every wall/castle/sprite command. Never retain across frames.
                size = new Size(image.Width, image.Height);
                frameImageSizes.Add(image, size);
                LastImageDimensionQueries++;
            }
            return size;
        }

        private Rectangle TextureRegion(ShooterGpuCommand command, Size imageSize)
        {
            if (command.Image == null) return new Rectangle(0, 0, 1, 1);
            int w = imageSize.Width, h = imageSize.Height;
            Rectangle region = new Rectangle(0, 0, w, h);
            int threshold = Math.Min(MaxTextureSize, Math.Max(1, AtlasCropThreshold));
            if ((command.PreferSourceCrop || w > threshold || h > threshold) && command.SourceBounds.HasValue) {
                RectangleF source = command.SourceBounds.Value;
                if (!Finite(source.Left) || !Finite(source.Top) || !Finite(source.Right) || !Finite(source.Bottom))
                    throw new ArgumentException("SourceBounds must be finite.");
                float left = Math.Max(0, source.Left), top = Math.Max(0, source.Top);
                float right = Math.Min(w, source.Right), bottom = Math.Min(h, source.Bottom);
                if (right <= left || bottom <= top) throw new ArgumentException("SourceBounds must intersect the image.");
                // Outward rounding preserves the original texel grid and bilinear edge samples.
                region = Rectangle.FromLTRB((int)Math.Floor(left), (int)Math.Floor(top),
                    (int)Math.Ceiling(right), (int)Math.Ceiling(bottom));
            }
            if (region.Width > MaxTextureSize || region.Height > MaxTextureSize)
                throw new InvalidOperationException("Shooter source region " + region.Width + "x" + region.Height
                    + " exceeds GL_MAX_TEXTURE_SIZE=" + MaxTextureSize
                    + ". Set SourceBounds to the sprite frame or use the CPU fallback; atlases are never downscaled.");
            return region;
        }

        private void Pack(ShooterGpuCommand c, int first, Rectangle region, Size imageSize)
        {
            float iw = imageSize.Width, ih = imageSize.Height;
            RectangleF bounds = c.SourceBounds ?? new RectangleF(0, 0, iw, ih);
            if (!Finite(bounds.Left) || !Finite(bounds.Top) || !Finite(bounds.Right) || !Finite(bounds.Bottom))
                throw new ArgumentException("SourceBounds must be finite.");
            float left = Math.Max(0, bounds.Left), top = Math.Max(0, bounds.Top);
            float right = Math.Min(iw, bounds.Right), bottom = Math.Min(ih, bounds.Bottom);
            if (right <= left || bottom <= top) throw new ArgumentException("SourceBounds must intersect the image.");
            float minU = (Math.Min(left + 0.5f, (left + right) * 0.5f) - region.X) / region.Width;
            float maxU = (Math.Max(right - 0.5f, (left + right) * 0.5f) - region.X) / region.Width;
            float minV = (Math.Min(top + 0.5f, (top + bottom) * 0.5f) - region.Y) / region.Height;
            float maxV = (Math.Max(bottom - 0.5f, (top + bottom) * 0.5f) - region.Y) / region.Height;
            float[] transform = c.Transform == null ? null : c.Transform.Elements;
            float[] textureTransform = c.TextureTransform == null ? null : c.TextureTransform.Elements;
            int at = first * FloatsPerVertex;
            for (int i = 0; i < c.Points.Length; i++)
            {
                PointF p = Transform(c.Points[i], transform);
                PointF uv = c.UvPixels == null ? new PointF(0.5f, 0.5f) : Transform(c.UvPixels[i], textureTransform);
                if (!Finite(p.X) || !Finite(p.Y) || !Finite(uv.X) || !Finite(uv.Y))
                    throw new ArgumentException("Vertex coordinates must be finite.");
                Color color = c.Colors == null ? Color.White : c.Colors[c.Colors.Length == 1 ? 0 : i];
                float alpha = color.A / 255f;
                vertices[at++] = p.X; vertices[at++] = p.Y;
                vertices[at++] = (uv.X - region.X) / region.Width; vertices[at++] = (uv.Y - region.Y) / region.Height;
                vertices[at++] = c.Image == null ? 0f : 1f;
                vertices[at++] = color.R / 255f * alpha; vertices[at++] = color.G / 255f * alpha;
                vertices[at++] = color.B / 255f * alpha; vertices[at++] = alpha;
                vertices[at++] = minU; vertices[at++] = minV; vertices[at++] = maxU; vertices[at++] = maxV;
            }
        }

        private static PointF Transform(PointF p, float[] m)
        {
            return m == null ? p : new PointF(p.X * m[0] + p.Y * m[2] + m[4], p.X * m[1] + p.Y * m[3] + m[5]);
        }
        private static bool Finite(float f) { return !float.IsNaN(f) && !float.IsInfinity(f); }

        private void Draw(Batch batch)
        {
            if (batch.Custom != null || batch.CustomTransformed != null) {
                if (batch.ReleaseCustom != null) customReleases.Add(batch.ReleaseCustom);
                scissor(batch.Clip.X, height - batch.Clip.Bottom, batch.Clip.Width, batch.Clip.Height);
                try {
                    if (batch.CustomTransformed != null) batch.CustomTransformed(api, width, height, batch.Transform, batch.Clip);
                    else batch.Custom(api, width, height);
                }
                finally { SetDrawState(); }
                return;
            }
            TextureEntry entry = batch.Image == null ? null : GetTexture(batch.Image, batch.Revision, batch.Region);
            bindTexture(Texture2D, entry == null ? whiteTexture : entry.Id);
            int filter = batch.Linear ? 0x2601 : 0x2600;
            textureParameter(Texture2D, 0x2801, filter); textureParameter(Texture2D, 0x2800, filter);
            if (batch.Blend == ShooterGpuBlendMode.SourceCopy || batch.Blend == ShooterGpuBlendMode.Opaque) disable(0x0BE2);
            else { enable(0x0BE2); blendFunc(1, batch.Blend == ShooterGpuBlendMode.Additive ? 1u : 0x0303u); }
            scissor(batch.Clip.X, height - batch.Clip.Bottom, batch.Clip.Width, batch.Clip.Height);
            drawArrays(0x0004, batch.First, batch.Count);
            LastDrawCalls++;
            // Oversized and excess entries may be removed now: the queued GL draw retains storage.
            TrimCache();
        }

        private TextureEntry GetTexture(Bitmap image, int revision, Rectangle region)
        {
            TextureKey key = new TextureKey { Image = image, Region = region };
            TextureEntry entry;
            if (textures.TryGetValue(key, out entry))
            {
                if (entry.Revision != revision) { Upload(entry, image, false); entry.Revision = revision; }
                entry.LastFrame = serial;
                lru.Remove(entry.Node); lru.AddLast(entry.Node);
                return entry;
            }
            entry = new TextureEntry { Key = key, Revision = revision, LastFrame = serial,
                Bytes = checked((long)region.Width * region.Height * 4) };
            genTextures(1, out entry.Id);
            if (entry.Id == 0) throw new InvalidOperationException("Shooter texture allocation failed.");
            try {
                bindTexture(Texture2D, entry.Id); TextureParameters();
                Upload(entry, image, true);
            } catch { deleteTextures(1, ref entry.Id); throw; }
            entry.Node = lru.AddLast(entry); textures.Add(key, entry); cacheBytes += entry.Bytes;
            return entry;
        }

        private void Upload(TextureEntry entry, Bitmap image, bool allocate)
        {
            Bitmap converted = null;
            Bitmap source = image;
            PixelFormat format = image.PixelFormat;
            Rectangle region = entry.Key.Region;
            bool cropped = region != new Rectangle(0, 0, image.Width, image.Height);
            try
            {
                if (format != PixelFormat.Format32bppArgb && format != PixelFormat.Format32bppPArgb) {
                    converted = new Bitmap(region.Width, region.Height, PixelFormat.Format32bppPArgb);
                    using (Graphics g = Graphics.FromImage(converted)) {
                        g.CompositingMode = CompositingMode.SourceCopy;
                        g.InterpolationMode = InterpolationMode.NearestNeighbor;
                        g.PixelOffsetMode = PixelOffsetMode.Half;
                        g.DrawImage(image, new Rectangle(0, 0, region.Width, region.Height), region, GraphicsUnit.Pixel);
                    }
                    source = converted; format = PixelFormat.Format32bppPArgb;
                    region = new Rectangle(0, 0, converted.Width, converted.Height);
                }
                int w = region.Width, h = region.Height;
                BitmapData bits = source.LockBits(region, ImageLockMode.ReadOnly, format);
                try
                {
                    bindTexture(Texture2D, entry.Id);
                    if (format == PixelFormat.Format32bppPArgb && bits.Stride == checked(w * 4))
                        UploadPointer(w, h, bits.Scan0, allocate);
                    else {
                        int count = checked(w * h);
                        if (uploadPixels.Length < count) Array.Resize(ref uploadPixels, count);
                        for (int y = 0; y < h; y++) Marshal.Copy(IntPtr.Add(bits.Scan0, checked(y * bits.Stride)), uploadPixels, y * w, w);
                        if (format == PixelFormat.Format32bppArgb) for (int i = 0; i < count; i++) {
                            uint pixel = (uint)uploadPixels[i], alpha = pixel >> 24;
                            uint r = (((pixel >> 16) & 255) * alpha + 127) / 255;
                            uint g = (((pixel >> 8) & 255) * alpha + 127) / 255;
                            uint b = ((pixel & 255) * alpha + 127) / 255;
                            uploadPixels[i] = (int)((alpha << 24) | (r << 16) | (g << 8) | b);
                        }
                        GCHandle pin = GCHandle.Alloc(uploadPixels, GCHandleType.Pinned);
                        try { UploadPointer(w, h, pin.AddrOfPinnedObject(), allocate); }
                        finally { pin.Free(); }
                    }
                }
                finally { source.UnlockBits(bits); }
                LastTextureUploads++;
                long uploadedBytes = (long)region.Width * region.Height * 4;
                LastTextureUploadBytes += uploadedBytes;
                LastLargestTextureUploadBytes = Math.Max(LastLargestTextureUploadBytes, uploadedBytes);
                if (cropped) LastTextureCropUploads++;
            }
            finally { if (converted != null) converted.Dispose(); }
        }

        private void UploadPointer(int w, int h, IntPtr pixels, bool allocate)
        {
            if (allocate) textureImage(Texture2D, 0, 0x8058, w, h, 0, 0x80E1, 0x1401, pixels);
            else textureSubImage(Texture2D, 0, 0, 0, w, h, 0x80E1, 0x1401, pixels);
        }

        private void TrimCache()
        {
            while (lru.First != null) {
                TextureEntry entry = lru.First.Value;
                if (textures.Count <= Math.Max(0, MaxCachedTextures) && cacheBytes <= Math.Max(0, MaxCachedTextureBytes)
                    && serial - entry.LastFrame <= Math.Max(0, MaxUnusedFrames)) break;
                lru.RemoveFirst(); textures.Remove(entry.Key); cacheBytes -= entry.Bytes;
                deleteTextures(1, ref entry.Id); LastTextureEvictions++;
            }
        }

        private void Initialize(DeadSignalOpenGlFunctionLoader loader)
        {
            api = loader;
            genBuffers = api.GetDelegate<GenObjects>("glGenBuffers"); genTextures = api.GetDelegate<GenObjects>("glGenTextures");
            genFramebuffers = api.GetDelegate<GenObjects>("glGenFramebuffers");
            deleteBuffers = api.GetDelegate<DeleteObjects>("glDeleteBuffers"); deleteTextures = api.GetDelegate<DeleteObjects>("glDeleteTextures");
            deleteFramebuffers = api.GetDelegate<DeleteObjects>("glDeleteFramebuffers");
            bindBuffer = api.GetDelegate<BindObject>("glBindBuffer"); bindTexture = api.GetDelegate<BindObject>("glBindTexture");
            bindFramebuffer = api.GetDelegate<BindObject>("glBindFramebuffer"); bufferData = api.GetDelegate<BufferData>("glBufferData");
            textureImage = api.GetDelegate<TextureImage>("glTexImage2D"); textureSubImage = api.GetDelegate<TextureSubImage>("glTexSubImage2D");
            textureParameter = api.GetDelegate<TextureParameter>("glTexParameteri"); pixelStore = api.GetDelegate<PixelStore>("glPixelStorei");
            attachTexture = api.GetDelegate<AttachTexture>("glFramebufferTexture2D");
            checkFramebuffer = api.GetDelegate<CheckFramebuffer>("glCheckFramebufferStatus");
            enable = api.GetDelegate<Capability>("glEnable"); disable = api.GetDelegate<Capability>("glDisable");
            activeTexture = api.GetDelegate<Capability>("glActiveTexture"); useProgram = api.GetDelegate<Capability>("glUseProgram");
            blendFunc = api.GetDelegate<BlendFunction>("glBlendFunc");
            // The shared loader already resolves core FBO names through their EXT aliases.
            // BlendEquation is not in its inventory, so resolve this GL 1.4+ entry locally.
            IntPtr equation = DeadSignalWglNative.wglGetProcAddress("glBlendEquation");
            if (!DeadSignalOpenGlFunctionLoader.IsUsableFunctionPointer(equation)) equation = DeadSignalWglNative.wglGetProcAddress("glBlendEquationEXT");
            if (!DeadSignalOpenGlFunctionLoader.IsUsableFunctionPointer(equation)) throw new InvalidOperationException("glBlendEquation unavailable.");
            blendEquation = (Capability)Marshal.GetDelegateForFunctionPointer(equation, typeof(Capability));
            enableAttribute = api.GetDelegate<AttributeArray>("glEnableVertexAttribArray");
            attributePointer = api.GetDelegate<AttributePointer>("glVertexAttribPointer"); drawArrays = api.GetDelegate<DrawArrays>("glDrawArrays");
            getUniform = api.GetDelegate<GetUniform>("glGetUniformLocation"); uniform2 = api.GetDelegate<Uniform2>("glUniform2f");
            scissor = api.GetDelegate<Scissor>("glScissor");
            int maximum;
            glGetIntegerv(0x0D33, out maximum);
            MaxTextureSize = maximum;
            var shader = new DeadSignalOpenGlShaderProgram(api, VertexSource, FragmentSource);
            try {
                colorAttribute = shader.GetAttributeLocation("aColor"); boundsAttribute = shader.GetAttributeLocation("aBounds");
                viewportUniform = getUniform(shader.Id, "uViewport");
                if (colorAttribute < 0 || boundsAttribute < 0 || viewportUniform < 0)
                    throw new InvalidOperationException("Shooter shader locations missing.");
                genBuffers(1, out vertexBuffer); genTextures(1, out colorTexture);
                genTextures(1, out whiteTexture); genFramebuffers(1, out framebuffer);
                if (vertexBuffer == 0 || colorTexture == 0 || whiteTexture == 0 || framebuffer == 0)
                    throw new InvalidOperationException("Shooter GL object allocation failed.");
                activeTexture(0x84C0); bindBuffer(0x88EC, 0);
                pixelStore(0x0CF5, 4); pixelStore(0x0CF2, 0); pixelStore(0x0CF3, 0); pixelStore(0x0CF4, 0);
                bindTexture(Texture2D, whiteTexture); TextureParameters();
                int[] white = new int[] { -1 };
                GCHandle pin = GCHandle.Alloc(white, GCHandleType.Pinned);
                try { UploadPointer(1, 1, pin.AddrOfPinnedObject(), true); } finally { pin.Free(); }
                program = shader;
            }
            catch { shader.Dispose(); ReleaseObjects(); throw; }
        }

        private void SetAttribute(int location, int size, int offset)
        {
            enableAttribute(location); attributePointer(location, size, 0x1406, 0, Stride, new IntPtr(offset));
        }

        private void SetDrawState()
        {
            bindFramebuffer(Framebuffer, framebuffer);
            glDrawBuffer(0x8CE0); glReadBuffer(0x8CE0);
            DeadSignalWglNative.glViewport(0, 0, width, height);
            disable(0x0B71); disable(0x0B44); disable(0x0BD0); disable(0x0B90);
            disable(0x0BC0); disable(0x0BF2); disable(0x809D);
            for (uint plane = 0x3000; plane < 0x3006; plane++) disable(plane);
            glColorMask(1, 1, 1, 1); glPolygonMode(0x0408, 0x1B02);
            blendEquation(0x8006);
            activeTexture(0x84C0); bindBuffer(0x88EC, 0);
            pixelStore(0x0CF5, 4); pixelStore(0x0CF2, 0); pixelStore(0x0CF3, 0); pixelStore(0x0CF4, 0);
            program.Use(); uniform2(viewportUniform, width, height);
            bindBuffer(ArrayBuffer, vertexBuffer);
            SetAttribute(program.PositionLocation, 2, 0); SetAttribute(program.TexCoordLocation, 3, 8);
            SetAttribute(colorAttribute, 4, 20); SetAttribute(boundsAttribute, 4, 36);
            enable(0x0C11);
        }

        private void Resize(int w, int h)
        {
            if (w == width && h == height) return;
            if (w > MaxTextureSize || h > MaxTextureSize) throw new ArgumentOutOfRangeException("frame", "Frame exceeds GL_MAX_TEXTURE_SIZE.");
            bindTexture(Texture2D, colorTexture); TextureParameters();
            textureImage(Texture2D, 0, 0x8058, w, h, 0, 0x80E1, 0x1401, IntPtr.Zero);
            bindFramebuffer(Framebuffer, framebuffer);
            attachTexture(Framebuffer, 0x8CE0, Texture2D, colorTexture, 0);
            glDrawBuffer(0x8CE0); glReadBuffer(0x8CE0);
            uint status = checkFramebuffer(Framebuffer);
            if (status != 0x8CD5) throw new InvalidOperationException("Shooter framebuffer incomplete: 0x" + status.ToString("X"));
            width = w; height = h;
        }

        private void TextureParameters()
        {
            textureParameter(Texture2D, 0x2801, 0x2600); textureParameter(Texture2D, 0x2800, 0x2600);
            textureParameter(Texture2D, 0x2802, 0x812F); textureParameter(Texture2D, 0x2803, 0x812F);
        }

        private void ReleaseObjects()
        {
            foreach (TextureEntry entry in textures.Values) deleteTextures(1, ref entry.Id);
            textures.Clear(); lru.Clear(); cacheBytes = 0;
            if (vertexBuffer != 0) { deleteBuffers(1, ref vertexBuffer); vertexBuffer = 0; }
            if (framebuffer != 0) { deleteFramebuffers(1, ref framebuffer); framebuffer = 0; }
            if (colorTexture != 0) { deleteTextures(1, ref colorTexture); colorTexture = 0; }
            if (whiteTexture != 0) { deleteTextures(1, ref whiteTexture); whiteTexture = 0; }
            if (program != null) { program.Dispose(); program = null; }
            width = height = 0;
        }

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            Exception error = null;
            foreach (var release in customReleases) {
                try { release(api); } catch (Exception ex) { if (error == null) error = ex; }
            }
            customReleases.Clear();
            try { ReleaseObjects(); }
            finally { batches.Clear(); vertices = new float[0]; uploadPixels = new int[0]; }
            if (error != null) throw new InvalidOperationException("Shooter custom pass cleanup failed.", error);
        }

        private struct Batch
        {
            internal Action<DeadSignalOpenGlFunctionLoader, int, int> Custom;
            internal Action<DeadSignalOpenGlFunctionLoader, int, int, Matrix, Rectangle> CustomTransformed;
            internal Action<DeadSignalOpenGlFunctionLoader> ReleaseCustom;
            internal Matrix Transform;
            internal Bitmap Image;
            internal int Revision, First, Count;
            internal bool Linear;
            internal Rectangle Clip, Region;
            internal ShooterGpuBlendMode Blend;
            internal bool Matches(ShooterGpuCommand c, Rectangle clip, Rectangle region)
            {
                if (Custom != null || CustomTransformed != null || Linear != c.Linear || Blend != c.BlendMode || Clip != clip)
                    return false;
                return Image == null || c.Image == null || (ReferenceEquals(Image, c.Image) && Revision == c.Revision && Region == region);
            }
        }

        private sealed class TextureEntry
        {
            internal TextureKey Key;
            internal int Id, Revision;
            internal long Bytes, LastFrame;
            internal LinkedListNode<TextureEntry> Node;
        }

        private struct TextureKey
        {
            internal Bitmap Image;
            internal Rectangle Region;
        }

        private sealed class TextureIdentity : IEqualityComparer<TextureKey>
        {
            public bool Equals(TextureKey a, TextureKey b) { return ReferenceEquals(a.Image, b.Image) && a.Region == b.Region; }
            public int GetHashCode(TextureKey key) { return unchecked(RuntimeHelpers.GetHashCode(key.Image) * 397 ^ key.Region.GetHashCode()); }
        }

        private const string VertexSource = @"#version 120
attribute vec2 aPosition;
attribute vec3 aTexCoord;
attribute vec4 aColor, aBounds;
uniform vec2 uViewport;
varying vec3 vUv;
varying vec4 vColor, vBounds;
void main() {
    gl_Position = vec4(aPosition.x * 2.0 / uViewport.x - 1.0, 1.0 - aPosition.y * 2.0 / uViewport.y, 0.0, 1.0);
    vUv = aTexCoord; vColor = aColor; vBounds = aBounds;
}";
        private const string FragmentSource = @"#version 120
uniform sampler2D uTexture;
varying vec3 vUv;
varying vec4 vColor, vBounds;
void main() {
    vec4 texel = vec4(1.0);
    if (vUv.z > 0.5) texel = texture2D(uTexture, clamp(vUv.xy, vBounds.xy, vBounds.zw));
    gl_FragColor = texel * vColor;
}";

        [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate void GenObjects(int count, out int value);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate void DeleteObjects(int count, ref int value);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate void BindObject(uint target, int value);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate void BufferData(uint target, IntPtr size, float[] data, uint usage);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate void TextureImage(uint target, int level, int format, int w, int h, int border, uint sourceFormat, uint type, IntPtr data);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate void TextureSubImage(uint target, int level, int x, int y, int w, int h, uint format, uint type, IntPtr data);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate void TextureParameter(uint target, uint name, int value);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate void PixelStore(uint name, int value);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate void AttachTexture(uint target, uint attachment, uint textureTarget, int texture, int level);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate uint CheckFramebuffer(uint target);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate void Capability(uint value);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate void BlendFunction(uint source, uint destination);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate void AttributeArray(int index);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate void AttributePointer(int index, int size, uint type, byte normalized, int stride, IntPtr offset);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate void DrawArrays(uint mode, int first, int count);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate int GetUniform(int program, string name);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate void Uniform2(int location, float x, float y);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate void Scissor(int x, int y, int width, int height);
        [DllImport("opengl32.dll")] private static extern void glGetIntegerv(uint name, out int value);
        [DllImport("opengl32.dll")] private static extern void glPushAttrib(uint mask);
        [DllImport("opengl32.dll")] private static extern void glPopAttrib();
        [DllImport("opengl32.dll")] private static extern void glPushClientAttrib(uint mask);
        [DllImport("opengl32.dll")] private static extern void glPopClientAttrib();
        [DllImport("opengl32.dll")] private static extern void glColorMask(byte r, byte g, byte b, byte a);
        [DllImport("opengl32.dll")] private static extern void glPolygonMode(uint face, uint mode);
        [DllImport("opengl32.dll")] private static extern void glDrawBuffer(uint buffer);
        [DllImport("opengl32.dll")] private static extern void glReadBuffer(uint buffer);
    }
}
