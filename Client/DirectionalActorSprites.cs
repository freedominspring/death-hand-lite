using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Security;
using System.Text;
using System.Web.Script.Serialization;

namespace DeadSignalNative
{
    internal sealed class DirectionalActorFrame
    {
        internal readonly Bitmap Image;
        internal readonly Rectangle Source;
        internal readonly double FootFraction = 300.0 / 320.0;

        internal DirectionalActorFrame(Bitmap image)
        {
            Image = image;
            Source = new Rectangle(0, 0, 256, 320);
        }
    }

    // Frames are borrowed, including by recorded GPU commands. Only Dispose releases them.
    internal sealed class DirectionalActorSprites : IDisposable
    {
        internal const int FrameWidth = 256, FrameHeight = 320, DirectionCount = 8;
        internal const int MaxActors = 128, MaxFrames = 1024, MaxMetadataBytes = 256 * 1024;
        internal const int MaxImageBytes = 1024 * 1024;
        internal const long BytesPerFrame = (long)FrameWidth * FrameHeight * 4;
        internal const long MaxResidentBytes = MaxFrames * BytesPerFrame;
        private readonly object gate = new object();
        private readonly string clientRoot;
        private readonly Dictionary<string, Actor> actors = new Dictionary<string, Actor>(StringComparer.Ordinal);
        private readonly ReadOnlyCollection<string> keys;
        private int residentFrameCount;
        private long residentBytes;
        private bool disposed;

        private sealed class Actor
        {
            internal readonly string[] Paths;
            internal readonly DirectionalActorFrame[] Frames = new DirectionalActorFrame[DirectionCount];
            internal readonly bool[] Attempted = new bool[DirectionCount];
            internal Actor(string[] paths) { Paths = paths; }
        }

        internal DirectionalActorSprites(string root)
        {
            try
            {
                if (!string.IsNullOrWhiteSpace(root))
                {
                    clientRoot = Path.GetFullPath(root);
                    ReadManifest();
                }
            }
            catch (Exception error)
            {
                if (!IsLoadFailure(error)) throw;
                actors.Clear();
            }
            var names = new List<string>(actors.Keys);
            names.Sort(StringComparer.Ordinal);
            keys = names.AsReadOnly();
        }

        internal IList<string> Keys { get { return keys; } }
        internal int ResidentFrameCount { get { lock (gate) return residentFrameCount; } }
        internal long ResidentBytes { get { lock (gate) return residentBytes; } }

        internal bool TryFrame(string key, int direction, out DirectionalActorFrame frame)
        {
            frame = null;
            if (key == null || direction < 0 || direction >= DirectionCount) return false;
            lock (gate)
            {
                Actor actor;
                if (disposed || !actors.TryGetValue(key, out actor)) return false;
                frame = LoadFrame(actor, direction);
                return frame != null;
            }
        }

        internal void WarmForMap(string mapId)
        {
            string prefix = string.Equals(mapId, "bunker", StringComparison.OrdinalIgnoreCase) ? "bunker_" :
                string.Equals(mapId, "colditz", StringComparison.OrdinalIgnoreCase) ? "colditz_" : null;
            Warm(prefix, "player_");
        }

        internal void WarmSmp() { Warm("smp_", "npc_"); }

        private void Warm(string firstPrefix, string secondPrefix)
        {
            lock (gate)
            {
                if (disposed) return;
                foreach (KeyValuePair<string, Actor> item in actors)
                {
                    if ((firstPrefix == null || !item.Key.StartsWith(firstPrefix, StringComparison.Ordinal)) &&
                        !item.Key.StartsWith(secondPrefix, StringComparison.Ordinal)) continue;
                    for (int direction = 0; direction < DirectionCount; direction++)
                        LoadFrame(item.Value, direction);
                }
            }
        }

        // Positive horizontal yaw turns to the actor's right, as in the game camera basis.
        internal static int ViewIndex(double viewerX, double viewerY, double actorX, double actorY, double facing)
        {
            if (!Finite(viewerX) || !Finite(viewerY) || !Finite(actorX) || !Finite(actorY)) return 0;
            double dx = viewerX - actorX, dy = viewerY - actorY;
            if (!Finite(dx) || !Finite(dy))
            {
                dx = viewerX * .5 - actorX * .5;
                dy = viewerY * .5 - actorY * .5;
            }
            if (Math.Abs(dx) <= 1e-9 && Math.Abs(dy) <= 1e-9) return 0;
            double angle = Math.Atan2(dy, dx) - (Finite(facing) ? facing % (Math.PI * 2) : 0);
            return ((int)Math.Floor(angle / (Math.PI / 4) + .5)) & 7;
        }

        private static bool Finite(double value) { return !double.IsNaN(value) && !double.IsInfinity(value); }

        private void ReadManifest()
        {
            string path = Path.Combine(clientRoot, "content", "directional_actor_sprites.json");
            if (!NoReparsePoints(path)) return;
            byte[] bytes;
            using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
                bytes = ReadBounded(stream, MaxMetadataBytes);
            if (bytes == null) return;
            int start = bytes.Length >= 3 && bytes[0] == 239 && bytes[1] == 187 && bytes[2] == 191 ? 3 : 0;
            string text = new UTF8Encoding(false, true).GetString(bytes, start, bytes.Length - start);
            var serializer = new JavaScriptSerializer { MaxJsonLength = MaxMetadataBytes, RecursionLimit = 16 };
            var manifest = serializer.DeserializeObject(text) as Dictionary<string, object>;
            object value;
            if (manifest == null || !manifest.TryGetValue("actors", out value)) return;
            var list = value as object[];
            if (list == null || list.Length > MaxActors || list.Length * DirectionCount > MaxFrames) return;

            // Publish metadata atomically: a malformed later entry cannot leave partial registrations.
            var pending = new Dictionary<string, Actor>(StringComparer.Ordinal);
            foreach (object entry in list)
            {
                var item = entry as Dictionary<string, object>;
                object keyValue, filesValue;
                if (item == null || !item.TryGetValue("key", out keyValue) ||
                    !item.TryGetValue("files", out filesValue)) return;
                string key = keyValue as string;
                var files = filesValue as object[];
                if (string.IsNullOrWhiteSpace(key) || key.Length > 128 || pending.ContainsKey(key) ||
                    files == null || files.Length != DirectionCount) return;
                var paths = new string[DirectionCount];
                for (int i = 0; i < paths.Length; i++)
                    if (!TryAssetPath(files[i] as string, out paths[i])) return;
                pending.Add(key, new Actor(paths));
            }
            foreach (KeyValuePair<string, Actor> item in pending) actors.Add(item.Key, item.Value);
        }

        private bool TryAssetPath(string relative, out string path)
        {
            path = null;
            if (string.IsNullOrWhiteSpace(relative) || relative.Length > 512 ||
                Path.IsPathRooted(relative) || !relative.EndsWith(".png", StringComparison.OrdinalIgnoreCase)) return false;
            string[] parts = relative.Replace('\\', '/').Split('/');
            foreach (string part in parts)
            {
                if (part.Length == 0 || part == "." || part == ".." ||
                    part.Trim() != part || part.EndsWith(".", StringComparison.Ordinal) ||
                    part.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 || part.IndexOf(':') >= 0) return false;
                string name = part.Split('.')[0];
                if (string.Equals(name, "CON", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(name, "PRN", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(name, "AUX", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(name, "NUL", StringComparison.OrdinalIgnoreCase) ||
                    (name.Length == 4 && name[3] >= '1' && name[3] <= '9' &&
                     (name.StartsWith("COM", StringComparison.OrdinalIgnoreCase) ||
                      name.StartsWith("LPT", StringComparison.OrdinalIgnoreCase)))) return false;
            }
            string full = Path.GetFullPath(Path.Combine(clientRoot, string.Join(Path.DirectorySeparatorChar.ToString(), parts)));
            string prefix = clientRoot.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar;
            if (!full.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) return false;
            path = full;
            return true;
        }

        private bool NoReparsePoints(string path)
        {
            string root = clientRoot.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            for (string current = path; current != null; current = Path.GetDirectoryName(current))
            {
                if ((File.GetAttributes(current) & FileAttributes.ReparsePoint) != 0) return false;
                if (string.Equals(current.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar),
                    root, StringComparison.OrdinalIgnoreCase)) return true;
            }
            return false;
        }

        private static byte[] ReadBounded(Stream stream, int limit)
        {
            long length = stream.Length;
            if (length <= 0 || length > limit) return null;
            byte[] bytes = new byte[(int)length];
            int read = 0;
            while (read < bytes.Length)
            {
                int count = stream.Read(bytes, read, bytes.Length - read);
                if (count == 0) return null;
                read += count;
            }
            return stream.ReadByte() == -1 ? bytes : null;
        }

        private DirectionalActorFrame LoadFrame(Actor actor, int direction)
        {
            if (actor.Attempted[direction]) return actor.Frames[direction];
            // Remember misses too; installing/replacing assets requires a new library instance.
            actor.Attempted[direction] = true;
            if (residentFrameCount >= MaxFrames || residentBytes > MaxResidentBytes - BytesPerFrame) return null;
            Bitmap image = null;
            try
            {
                string path = actor.Paths[direction];
                if (!NoReparsePoints(path)) return null;
                byte[] bytes;
                using (var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
                    bytes = ReadBounded(file, MaxImageBytes);
                if (!IsFramePng(bytes)) return null;
                using (var stream = new MemoryStream(bytes, false))
                using (var raw = new Bitmap(stream))
                {
                    if (raw.Width != FrameWidth || raw.Height != FrameHeight ||
                        raw.RawFormat.Guid != ImageFormat.Png.Guid) return null;
                    image = new Bitmap(FrameWidth, FrameHeight, PixelFormat.Format32bppPArgb);
                    using (var drawing = Graphics.FromImage(image))
                    {
                        drawing.CompositingMode = CompositingMode.SourceCopy;
                        drawing.DrawImageUnscaled(raw, 0, 0);
                    }
                }
                NativeAssets.ClearConnectedChromaBackground(image, true);
                if (!HasTransparentEdgesAndBody(image)) return null;
                var frame = new DirectionalActorFrame(image);
                actor.Frames[direction] = frame;
                residentFrameCount++;
                residentBytes += BytesPerFrame;
                image = null;
                return frame;
            }
            catch (Exception error)
            {
                // GDI+ also reports invalid/corrupt image data as OutOfMemoryException.
                if (!IsLoadFailure(error) && !(error is OutOfMemoryException) && !(error is ExternalException)) throw;
                return null;
            }
            finally { if (image != null) image.Dispose(); }
        }

        private static bool IsFramePng(byte[] bytes)
        {
            // Inspect IHDR before decoding so an oversized PNG cannot allocate a giant bitmap.
            return bytes != null && bytes.Length >= 33 &&
                bytes[0] == 137 && bytes[1] == 80 && bytes[2] == 78 && bytes[3] == 71 &&
                bytes[4] == 13 && bytes[5] == 10 && bytes[6] == 26 && bytes[7] == 10 &&
                BigEndian(bytes, 8) == 13 && bytes[12] == 73 && bytes[13] == 72 &&
                bytes[14] == 68 && bytes[15] == 82 &&
                BigEndian(bytes, 16) == FrameWidth && BigEndian(bytes, 20) == FrameHeight;
        }

        private static uint BigEndian(byte[] bytes, int offset)
        {
            return ((uint)bytes[offset] << 24) | ((uint)bytes[offset + 1] << 16) |
                ((uint)bytes[offset + 2] << 8) | bytes[offset + 3];
        }

        private static bool HasTransparentEdgesAndBody(Bitmap image)
        {
            BitmapData bits = image.LockBits(new Rectangle(0, 0, FrameWidth, FrameHeight),
                ImageLockMode.ReadOnly, PixelFormat.Format32bppPArgb);
            try
            {
                byte[] row = new byte[FrameWidth * 4];
                bool body = false;
                for (int y = 0; y < FrameHeight; y++)
                {
                    Marshal.Copy(IntPtr.Add(bits.Scan0, y * bits.Stride), row, 0, row.Length);
                    for (int x = 0; x < FrameWidth; x++)
                    {
                        int alpha = row[x * 4 + 3];
                        if (alpha != 0 && (x == 0 || x == FrameWidth - 1 || y == 0 || y == FrameHeight - 1))
                            return false;
                        body |= alpha != 0;
                    }
                }
                return body;
            }
            finally { image.UnlockBits(bits); }
        }

        private static bool IsLoadFailure(Exception error)
        {
            return error is IOException || error is UnauthorizedAccessException || error is SecurityException ||
                error is ArgumentException || error is InvalidOperationException || error is NotSupportedException ||
                error is FormatException || error is OverflowException;
        }

        public void Dispose()
        {
            lock (gate)
            {
                if (disposed) return;
                disposed = true;
                foreach (Actor actor in actors.Values)
                    for (int i = 0; i < actor.Frames.Length; i++)
                    {
                        DirectionalActorFrame frame = actor.Frames[i];
                        if (frame != null) { frame.Image.Dispose(); actor.Frames[i] = null; }
                    }
                actors.Clear();
                residentFrameCount = 0;
                residentBytes = 0;
            }
        }
    }
}
