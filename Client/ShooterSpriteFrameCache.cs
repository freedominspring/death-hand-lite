using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.CompilerServices;

namespace DeadSignalNative
{
    // CPU-only borrows: never retain these bitmaps in a recorded GPU frame.
    internal sealed class ShooterSpriteFrameCache : IDisposable
    {
        internal const long DefaultByteLimit = 32L * 1024 * 1024;
        internal const int DefaultEntryLimit = 64;
        internal const long DefaultPreparedByteLimit = 64L * 1024 * 1024;
        private readonly long byteLimit;
        private readonly int entryLimit;
        private readonly long preparedByteLimit;
        private readonly Dictionary<Key, LinkedListNode<Entry>> entries = new Dictionary<Key, LinkedListNode<Entry>>();
        private readonly LinkedList<Entry> recent = new LinkedList<Entry>();
        private object owner;
        private long revision;
        private long bytes;
        private readonly Dictionary<Bitmap, LinkedListNode<Prepared>> prepared = new Dictionary<Bitmap, LinkedListNode<Prepared>>();
        private readonly LinkedList<Prepared> preparedRecent = new LinkedList<Prepared>();
        private long preparedBytes;

        private sealed class Prepared
        {
            internal Bitmap Sheet, Image;
            internal Graphics Graphics;
            internal long Bytes;
        }

        private struct Key : IEquatable<Key>
        {
            internal Bitmap Sheet;
            internal Rectangle Source;
            public bool Equals(Key other) { return ReferenceEquals(Sheet, other.Sheet) && Source == other.Source; }
            public override bool Equals(object value) { return value is Key && Equals((Key)value); }
            public override int GetHashCode() { return RuntimeHelpers.GetHashCode(Sheet) ^ Source.GetHashCode(); }
        }

        private sealed class Entry
        {
            internal Key Key;
            internal Bitmap Image;
            internal Rectangle Source;
            internal long Bytes;
        }

        internal ShooterSpriteFrameCache() : this(DefaultByteLimit, DefaultEntryLimit) { }
        internal ShooterSpriteFrameCache(long byteLimit, int entryLimit) : this(byteLimit, entryLimit, DefaultPreparedByteLimit) { }
        internal ShooterSpriteFrameCache(long byteLimit, int entryLimit, long preparedByteLimit)
        {
            this.byteLimit = Math.Max(0, byteLimit);
            this.entryLimit = Math.Max(0, entryLimit);
            this.preparedByteLimit = Math.Max(0, preparedByteLimit);
        }

        internal long ResidentBytes { get { return bytes; } }
        internal int Count { get { return entries.Count; } }
        internal long PreparedBytes { get { return preparedBytes; } }
        internal int PreparedCount { get { return prepared.Count; } }

        internal void Synchronize(object assetOwner, long assetRevision)
        {
            if (ReferenceEquals(owner, assetOwner) && revision == assetRevision) return;
            Clear();
            owner = assetOwner;
            revision = assetRevision;
        }

        // These crops are only for unscaled alpha preparation, never transformed draws:
        // changing the source origin shifts GDI+'s fixed-point sampling under rotation.
        internal Bitmap GetFrame(Bitmap sheet, ref Rectangle source)
        {
            if (sheet == null || entryLimit == 0 || sheet.PixelFormat != PixelFormat.Format32bppPArgb ||
                source.Width <= 0 || source.Height <= 0 || source.X < 0 || source.Y < 0 ||
                source.Width > sheet.Width || source.Height > sheet.Height ||
                source.X > sheet.Width - source.Width || source.Y > sheet.Height - source.Height)
                return sheet;

            Key key = new Key { Sheet = sheet, Source = source };
            LinkedListNode<Entry> hit;
            if (entries.TryGetValue(key, out hit))
            {
                recent.Remove(hit);
                recent.AddLast(hit);
                source = hit.Value.Source;
                return hit.Value.Image;
            }

            int left = Math.Max(0, source.Left - 1);
            int top = Math.Max(0, source.Top - 1);
            int right = source.Right < sheet.Width ? source.Right + 1 : sheet.Width;
            int bottom = source.Bottom < sheet.Height ? source.Bottom + 1 : sheet.Height;
            Rectangle crop = Rectangle.FromLTRB(left, top, right, bottom);
            long cost = (long)crop.Width * crop.Height * 4;
            if (cost > byteLimit || (crop.Width == sheet.Width && crop.Height == sheet.Height)) return sheet;

            while (entries.Count >= entryLimit || bytes > byteLimit - cost) EvictFirst();
            Bitmap image = sheet.Clone(crop, PixelFormat.Format32bppPArgb);
            Entry entry = new Entry
            {
                Key = key,
                Image = image,
                Source = new Rectangle(source.X - left, source.Y - top, source.Width, source.Height),
                Bytes = cost
            };
            try { entries.Add(key, recent.AddLast(entry)); }
            catch { recent.Remove(entry); image.Dispose(); throw; }
            bytes += cost;
            source = entry.Source;
            return image;
        }

        // The returned image is a synchronous CPU borrow, valid until the next call.
        // Keep source coordinates unchanged while limiting color-matrix work to one frame.
        internal Bitmap Prepare(Bitmap sheet, Rectangle source, ImageAttributes alpha)
        {
            if (sheet == null || alpha == null || source.Width <= 0 || source.Height <= 0 ||
                source.X < 0 || source.Y < 0 || source.Width > sheet.Width || source.Height > sheet.Height ||
                source.X > sheet.Width - source.Width || source.Y > sheet.Height - source.Height ||
                sheet.PixelFormat != PixelFormat.Format32bppPArgb) return null;

            int width = source.Right < sheet.Width ? source.Right + 1 : sheet.Width;
            int height = source.Bottom < sheet.Height ? source.Bottom + 1 : sheet.Height;
            LinkedListNode<Prepared> node;
            prepared.TryGetValue(sheet, out node);
            if (node != null)
            {
                width = Math.Max(width, node.Value.Image.Width);
                height = Math.Max(height, node.Value.Image.Height);
            }
            long cost = (long)width * height * 4;
            if (cost > preparedByteLimit) return null;

            Rectangle local = source;
            Bitmap crop = GetFrame(sheet, ref local);
            if (ReferenceEquals(crop, sheet)) return null;
            if (node != null && (node.Value.Image.Width != width || node.Value.Image.Height != height))
            {
                EvictPrepared(node);
                node = null;
            }
            if (node == null)
            {
                while (prepared.Count >= entryLimit || preparedBytes > preparedByteLimit - cost) EvictPrepared(preparedRecent.First);
                Bitmap image = new Bitmap(width, height, PixelFormat.Format32bppPArgb);
                Graphics graphics = null;
                try
                {
                    graphics = Graphics.FromImage(image);
                    graphics.CompositingMode = CompositingMode.SourceCopy;
                    graphics.CompositingQuality = CompositingQuality.HighSpeed;
                    graphics.InterpolationMode = InterpolationMode.NearestNeighbor;
                    graphics.PixelOffsetMode = PixelOffsetMode.Half;
                    Prepared item = new Prepared { Sheet = sheet, Image = image, Graphics = graphics, Bytes = cost };
                    node = preparedRecent.AddLast(item);
                    prepared.Add(sheet, node);
                }
                catch
                {
                    if (node != null) preparedRecent.Remove(node);
                    if (graphics != null) graphics.Dispose();
                    image.Dispose();
                    throw;
                }
                preparedBytes += cost;
            }
            else
            {
                preparedRecent.Remove(node);
                preparedRecent.AddLast(node);
            }

            Rectangle dest = new Rectangle(source.X - local.X, source.Y - local.Y, crop.Width, crop.Height);
            node.Value.Graphics.DrawImage(crop, dest, 0, 0, crop.Width, crop.Height, GraphicsUnit.Pixel, alpha);
            return node.Value.Image;
        }

        private void EvictPrepared(LinkedListNode<Prepared> node)
        {
            Prepared item = node.Value;
            preparedRecent.Remove(node);
            prepared.Remove(item.Sheet);
            preparedBytes -= item.Bytes;
            item.Graphics.Dispose();
            item.Image.Dispose();
        }

        private void EvictFirst()
        {
            Entry entry = recent.First.Value;
            recent.RemoveFirst();
            entries.Remove(entry.Key);
            bytes -= entry.Bytes;
            entry.Image.Dispose();
        }

        internal void Clear()
        {
            while (recent.Count != 0) EvictFirst();
            while (preparedRecent.Count != 0) EvictPrepared(preparedRecent.First);
            owner = null;
            revision = 0;
        }

        public void Dispose() { Clear(); }
    }

#if !SHOOTER_SPRITE_ISOLATED_TESTS
    internal sealed partial class GameForm
    {
        private ShooterSpriteFrameCache zombieCpuFrames;

        private Bitmap ZombieCpuFrame(Bitmap sheet, Rectangle source, ImageAttributes alpha)
        {
            if (zombieCpuFrames == null)
            {
                zombieCpuFrames = new ShooterSpriteFrameCache();
                Disposed += delegate { zombieCpuFrames.Dispose(); };
            }
            zombieCpuFrames.Synchronize(assets, assets != null ? assets.Revision : 0);
            return zombieCpuFrames.Prepare(sheet, source, alpha);
        }
    }
#endif
}

