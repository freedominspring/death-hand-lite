using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Text;
using System.Web.Script.Serialization;

namespace DeadSignalNative
{
    internal static class DirectionalActorSpriteTests
    {
        private static int checks;

#if DIRECTIONAL_ACTOR_SPRITE_ISOLATED_TESTS
        // Compile just this file and DirectionalActorSprites.cs with the above define
        // and references to System, System.Core, System.Drawing and System.Web.Extensions.
        private static int Main(string[] args)
        {
            try { Run(args.Length == 0 ? null : args[0]); return 0; }
            catch (Exception error) { Console.Error.WriteLine(error); return 1; }
        }
#endif

        internal static void Run(string root)
        {
            checks = 0;
            TestViewIndices();
            TestEmptyFallbacks();
            TestManifestValidation();
            TestManifestBounds();
            TestFrameValidation();
            TestWarmCacheAndLifetime();
            TestMissingFrameCache();
            TestIndependentRoots();
            if (root != null)
            {
                // Read-only metadata smoke check; real-art coverage/contact sheets are separate.
                using (var sprites = new DirectionalActorSprites(root))
                {
                    Require(sprites.Keys.Count <= DirectionalActorSprites.MaxActors, "Root metadata exceeded actor cap.");
                    Require(sprites.ResidentFrameCount == 0 && sprites.ResidentBytes == 0, "Constructor decoded root assets.");
                }
            }
            Console.WriteLine("Directional actor sprites PASS: " + checks +
                " checks; angle sectors, bounded metadata, safe paths, isolated PNGs, warming, stable borrows and disposal.");
        }

        private static void Require(bool condition, string message)
        {
            checks++;
            if (!condition) throw new InvalidOperationException(message);
        }

        private static DirectionalActorFrame Frame(DirectionalActorSprites sprites, string key, int direction)
        {
            DirectionalActorFrame frame;
            Require(sprites.TryFrame(key, direction, out frame) && frame != null, "Missing frame: " + key + "/" + direction);
            return frame;
        }

        private static void Miss(DirectionalActorSprites sprites, string key, int direction)
        {
            DirectionalActorFrame frame;
            Require(!sprites.TryFrame(key, direction, out frame) && frame == null, "Unsafe/missing frame did not fall back.");
        }

        private static object Actor(string key, string[] files)
        {
            return new { key = key, files = files };
        }

        private static string[] Paths(string key)
        {
            var files = new string[DirectionalActorSprites.DirectionCount];
            for (int i = 0; i < files.Length; i++) files[i] = "assets/" + key + "_d" + i + ".png";
            return files;
        }

        private static readonly Color[] Colors = {
            Color.Red, Color.Lime, Color.Blue, Color.Yellow, Color.Cyan, Color.Magenta, Color.White, Color.Orange
        };

        private sealed class Fixture : IDisposable
        {
            internal readonly string Root;
            internal readonly string ManifestPath;
            private readonly string temporaryRoot;

            internal Fixture()
            {
                temporaryRoot = Path.GetFullPath(Path.GetTempPath());
                Root = Path.Combine(temporaryRoot, "DirectionalActorSpriteTests-" + Guid.NewGuid().ToString("N"));
                Directory.CreateDirectory(Path.Combine(Root, "content"));
                Directory.CreateDirectory(Path.Combine(Root, "assets"));
                ManifestPath = Path.Combine(Root, "content", "directional_actor_sprites.json");
            }

            internal void Manifest(params object[] actors)
            {
                Text(new JavaScriptSerializer().Serialize(new { actors = actors }));
            }

            internal void Text(string text) { File.WriteAllText(ManifestPath, text, new UTF8Encoding(false)); }
            internal string Full(string relative) { return Path.Combine(Root, relative.Replace('/', Path.DirectorySeparatorChar)); }

            internal void Frames(string key)
            {
                string[] files = Paths(key);
                for (int i = 0; i < files.Length; i++)
                    Image(files[i], 256, 320, PixelFormat.Format32bppArgb, true, -1, Colors[i], ImageFormat.Png);
            }

            internal void Image(string relative, int width, int height, PixelFormat format, bool body, int edge,
                Color color, ImageFormat encoding)
            {
                using (var image = new Bitmap(width, height, format))
                {
                    using (var drawing = Graphics.FromImage(image))
                    {
                        drawing.Clear(Color.Transparent);
                        if (body)
                            using (var brush = new SolidBrush(color))
                                drawing.FillRectangle(brush, 80, 25, 96, 275);
                    }
                    if (body && System.Drawing.Image.IsAlphaPixelFormat(format))
                        image.SetPixel(128, 100, Color.FromArgb(128, color));
                    if (edge == 0) image.SetPixel(0, 100, color);
                    if (edge == 1) image.SetPixel(width - 1, 100, color);
                    if (edge == 2) image.SetPixel(100, 0, color);
                    if (edge == 3) image.SetPixel(100, height - 1, color);
                    image.Save(Full(relative), encoding);
                }
            }

            public void Dispose()
            {
                string full = Path.GetFullPath(Root);
                string prefix = temporaryRoot.TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
                if (!full.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) ||
                    !Path.GetFileName(full).StartsWith("DirectionalActorSpriteTests-", StringComparison.Ordinal))
                    throw new InvalidOperationException("Refusing to delete a non-fixture directory.");
                if (Directory.Exists(full)) Directory.Delete(full, true);
            }
        }

        private static int View(double bearing, double facing)
        {
            return DirectionalActorSprites.ViewIndex(Math.Cos(bearing), Math.Sin(bearing), 0, 0, facing);
        }

        private static void TestViewIndices()
        {
            double step = Math.PI / 4;
            foreach (double facing in new[] { -9 * Math.PI, -Math.PI, -Math.PI / 2, -.01, 0, .01, Math.PI / 2, Math.PI, 9 * Math.PI })
                for (int direction = 0; direction < 8; direction++)
                    foreach (double offset in new[] { -.49 * step, 0, .49 * step })
                    {
                        double bearing = facing + direction * step + offset;
                        Require(View(bearing, facing) == direction, "Positive/negative facing selected the wrong sector.");
                        Require(DirectionalActorSprites.ViewIndex(12 + Math.Cos(bearing) * 4,
                            -17 + Math.Sin(bearing) * 4, 12, -17, facing) == direction, "Translation changed the sector.");
                    }
            double epsilon = 1e-8;
            Require(View(step / 2 - epsilon, 0) == 0 && View(step / 2 + epsilon, 0) == 1, "Front/right boundary failed.");
            Require(View(-step / 2 - epsilon, 0) == 7 && View(-step / 2 + epsilon, 0) == 0, "Front/left boundary failed.");
            Require(View(Math.PI - epsilon, 0) == 4 && View(-Math.PI + epsilon, 0) == 4, "Back wrap failed.");
            for (int direction = 0; direction < 8; direction++)
                Require(View(direction * step, .2 + Math.PI * 200) == View(direction * step, .2), "Full-turn wrapping changed view.");
            foreach (double invalid in new[] { double.NaN, double.PositiveInfinity, double.NegativeInfinity })
            {
                Require(View(Math.PI / 2, invalid) == 2, "Nonfinite facing was not sanitized to zero.");
                Require(DirectionalActorSprites.ViewIndex(invalid, 1, 0, 0, 0) == 0, "Nonfinite viewer X was unsafe.");
                Require(DirectionalActorSprites.ViewIndex(1, invalid, 0, 0, 0) == 0, "Nonfinite viewer Y was unsafe.");
                Require(DirectionalActorSprites.ViewIndex(1, 0, invalid, 0, 0) == 0, "Nonfinite actor X was unsafe.");
                Require(DirectionalActorSprites.ViewIndex(1, 0, 0, invalid, 0) == 0, "Nonfinite actor Y was unsafe.");
            }
            Require(DirectionalActorSprites.ViewIndex(0, 0, 0, 0, Math.PI) == 0, "Coincident coordinates were unstable.");
            Require(DirectionalActorSprites.ViewIndex(5e-10, -5e-10, 0, 0, Math.PI) == 0, "Near-zero coordinates were unstable.");
            Require(DirectionalActorSprites.ViewIndex(0, 1e-6, 0, 0, 0) == 2, "Small nonzero displacement lost direction.");
            Require(DirectionalActorSprites.ViewIndex(double.MaxValue, double.MaxValue,
                -double.MaxValue, -double.MaxValue, 0) == 1, "Finite coordinate subtraction overflowed.");
            int large = View(0, double.MaxValue);
            Require(large >= 0 && large < 8, "Very large finite facing escaped sector range.");
        }

        private static void TestEmptyFallbacks()
        {
            using (var fixture = new Fixture())
            {
                foreach (string root in new[] { fixture.Root, null, "", " ", "\0", Path.Combine(fixture.Root, "absent") })
                    using (var sprites = new DirectionalActorSprites(root))
                    {
                        Require(sprites.Keys.Count == 0 && sprites.ResidentFrameCount == 0 && sprites.ResidentBytes == 0,
                            "Missing/invalid metadata root was not safely empty.");
                        Miss(sprites, "player_guard", 0);
                        sprites.WarmForMap("bunker");
                        sprites.WarmSmp();
                    }
                fixture.Manifest(Actor("player_guard", Paths("player_guard")));
                string nested = Path.Combine(fixture.Root, "nested");
                Directory.CreateDirectory(nested);
                using (var sprites = new DirectionalActorSprites(nested))
                    Require(sprites.Keys.Count == 0, "Library searched outside the supplied root.");
            }
        }

        private static void TestManifestValidation()
        {
            using (var fixture = new Fixture())
            {
                string valid = new JavaScriptSerializer().Serialize(new { actors = new[] { Actor("valid", Paths("valid")) } });
                foreach (string malformed in new[] { "", "{", "null", "[]", "{}", "{\"actors\":null}",
                    "{\"actors\":{}}", "{\"actors\":[null]}", "{\"actors\":[1]}", "{\"actors\":[{}]}",
                    "{\"actors\":[{\"key\":1,\"files\":[]}]}" })
                {
                    fixture.Text(malformed);
                    EmptyManifest(fixture, "Malformed manifest registered keys.");
                }
                foreach (string key in new[] { null, "", " ", new string('x', 129) })
                {
                    fixture.Manifest(Actor("valid", Paths("valid")), Actor(key, Paths("bad")));
                    EmptyManifest(fixture, "Invalid key partially published metadata.");
                }
                foreach (int length in new[] { 0, 1, 7, 9 })
                {
                    var files = new string[length];
                    for (int i = 0; i < files.Length; i++) files[i] = "assets/a.png";
                    fixture.Manifest(Actor("bad", files));
                    EmptyManifest(fixture, "Manifest accepted a non-eight-frame actor.");
                }
                fixture.Manifest(Actor("valid", Paths("valid")), Actor("valid", Paths("other")));
                EmptyManifest(fixture, "Duplicate actor keys were accepted.");
                var values = new object[8];
                for (int i = 0; i < values.Length; i++) values[i] = i == 4 ? (object)123 : "assets/a.png";
                fixture.Manifest(new { key = "bad", files = values });
                EmptyManifest(fixture, "Non-string asset path was accepted.");

                foreach (string unsafePath in new[] { null, "", "../escape.png", "assets/../../escape.png",
                    "assets/../escape.png", "assets\\..\\escape.png", "/escape.png", "\\escape.png",
                    "C:\\escape.png", "C:escape.png", "\\\\server\\share\\escape.png", "https://host/a.png",
                    "assets/a.png:stream.png", "assets//a.png", "assets/./a.png", "assets/ a.png",
                    "assets /a.png", "assets./a.png", "assets/NUL.png", "assets/COM1.png", "assets/a.jpg" })
                {
                    string[] files = Paths("bad");
                    files[7] = unsafePath;
                    fixture.Manifest(Actor("valid", Paths("valid")), Actor("bad", files));
                    EmptyManifest(fixture, "Unsafe asset path was accepted: " + unsafePath);
                }
                fixture.Text(valid);
                using (var sprites = new DirectionalActorSprites(fixture.Root))
                {
                    Require(sprites.Keys.Count == 1 && sprites.Keys[0] == "valid", "Valid metadata was not registered lazily.");
                    Require(sprites.ResidentFrameCount == 0, "Metadata-only construction decoded images.");
                    bool readOnly = false;
                    try { sprites.Keys.Add("injected"); }
                    catch (NotSupportedException) { readOnly = true; }
                    Require(readOnly && sprites.Keys.Count == 1, "Keys exposed mutable registrations.");
                    Miss(sprites, null, 0);
                    Miss(sprites, "unknown", 0);
                    Miss(sprites, "valid", -1);
                    Miss(sprites, "valid", 8);
                    Miss(sprites, "valid", int.MaxValue);
                }
                File.WriteAllText(fixture.ManifestPath, valid, new UTF8Encoding(true));
                using (var sprites = new DirectionalActorSprites(fixture.Root))
                    Require(sprites.Keys.Count == 1, "UTF-8 BOM metadata was rejected.");
                byte[] invalidUtf8 = Encoding.UTF8.GetBytes(valid);
                invalidUtf8[0] = 255;
                File.WriteAllBytes(fixture.ManifestPath, invalidUtf8);
                EmptyManifest(fixture, "Invalid UTF-8 metadata was accepted.");
            }
        }

        private static void EmptyManifest(Fixture fixture, string message)
        {
            using (var sprites = new DirectionalActorSprites(fixture.Root))
            {
                Require(sprites.Keys.Count == 0 && sprites.ResidentFrameCount == 0 && sprites.ResidentBytes == 0, message);
                Miss(sprites, "valid", 0);
            }
        }

        private static void TestManifestBounds()
        {
            using (var fixture = new Fixture())
            {
                string valid = new JavaScriptSerializer().Serialize(new { actors = new[] { Actor("valid", Paths("valid")) } });
                fixture.Text(valid + new string(' ', DirectionalActorSprites.MaxMetadataBytes - Encoding.UTF8.GetByteCount(valid)));
                using (var sprites = new DirectionalActorSprites(fixture.Root))
                    Require(sprites.Keys.Count == 1, "Exact metadata byte limit was rejected.");
                fixture.Text(File.ReadAllText(fixture.ManifestPath) + " ");
                EmptyManifest(fixture, "Oversized metadata was accepted.");
                fixture.Text(valid.Substring(0, valid.Length - 1) + ",\"padding\":\"" +
                    new string('\u00e9', DirectionalActorSprites.MaxMetadataBytes / 2) + "\"}");
                Require(File.ReadAllText(fixture.ManifestPath).Length < DirectionalActorSprites.MaxMetadataBytes,
                    "Multibyte fixture did not distinguish byte and character limits.");
                EmptyManifest(fixture, "Metadata limit counted characters instead of bytes.");
                fixture.Text(valid.Substring(0, valid.Length - 1) + ",\"extra\":" + new string('[', 32) +
                    "0" + new string(']', 32) + "}");
                EmptyManifest(fixture, "Over-recursive metadata was accepted.");

                var actors = new object[DirectionalActorSprites.MaxActors];
                for (int i = 0; i < actors.Length; i++) actors[i] = Actor("actor_" + i, Paths("missing"));
                fixture.Manifest(actors);
                using (var sprites = new DirectionalActorSprites(fixture.Root))
                {
                    Require(sprites.Keys.Count == 128 && sprites.ResidentFrameCount == 0, "Exact actor/frame cap failed.");
                    Require(DirectionalActorSprites.MaxFrames == 1024 &&
                        DirectionalActorSprites.MaxResidentBytes == 320L * 1024 * 1024, "Resident memory cap changed.");
                }
                var excess = new object[actors.Length + 1];
                Array.Copy(actors, excess, actors.Length);
                excess[actors.Length] = Actor("excess", Paths("missing"));
                fixture.Manifest(excess);
                EmptyManifest(fixture, "Actor/frame caps allowed overflow.");
            }
        }

        private static void TestFrameValidation()
        {
            using (var fixture = new Fixture())
            {
                fixture.Frames("good");
                fixture.Manifest(Actor("good", Paths("good")));
                using (var sprites = new DirectionalActorSprites(fixture.Root))
                {
                    for (int direction = 0; direction < 8; direction++)
                    {
                        DirectionalActorFrame frame = Frame(sprites, "good", direction);
                        Require(frame.Image.Width == 256 && frame.Image.Height == 320 &&
                            frame.Source == new Rectangle(0, 0, 256, 320), "Source was cropped, shared with neighbors or incorrectly sized.");
                        Require(frame.Image.PixelFormat == PixelFormat.Format32bppPArgb, "Cached frame was not premultiplied.");
                        Require(frame.FootFraction == 300.0 / 320.0 &&
                            frame.Source.Height * (1 - frame.FootFraction) == 20, "Authored foot/footer sizing changed.");
                        Require(frame.Image.GetPixel(128, 100).A == 128, "Fractional alpha was lost.");
                        Require(frame.Image.GetPixel(128, 150).ToArgb() == Colors[direction].ToArgb(), "Neighbor/direction pixels leaked.");
                        for (int x = 0; x < 256; x++)
                            Require(frame.Image.GetPixel(x, 0).A == 0 && frame.Image.GetPixel(x, 319).A == 0, "Horizontal gutter was opaque.");
                        for (int y = 0; y < 320; y++)
                            Require(frame.Image.GetPixel(0, y).A == 0 && frame.Image.GetPixel(255, y).A == 0, "Vertical gutter was opaque.");
                        Require(frame.Image.GetPixel(128, 299).A == 255 && frame.Image.GetPixel(128, 300).A == 0,
                            "Footline fixture was cut or stretched.");
                    }
                    Require(sprites.ResidentFrameCount == 8 && sprites.ResidentBytes == 8 * DirectionalActorSprites.BytesPerFrame,
                        "Resident frame bytes did not match owned surfaces.");
                }

                for (int edge = 0; edge < 4; edge++)
                {
                    fixture.Image("assets/bad_d0.png", 256, 320, PixelFormat.Format32bppArgb, true, edge, Color.Red, ImageFormat.Png);
                    RejectImage(fixture, "Opaque edge was accepted.");
                }
                fixture.Image("assets/bad_d0.png", 256, 320, PixelFormat.Format32bppArgb, false, -1, Color.Red, ImageFormat.Png);
                RejectImage(fixture, "Empty actor was accepted.");
                fixture.Image("assets/bad_d0.png", 256, 320, PixelFormat.Format24bppRgb, true, -1, Color.Red, ImageFormat.Png);
                RejectImage(fixture, "Opaque RGB backdrop was accepted.");
                foreach (Size size in new[] { new Size(512, 320), new Size(256, 321), new Size(255, 320), new Size(256, 319) })
                {
                    fixture.Image("assets/bad_d0.png", size.Width, size.Height, PixelFormat.Format32bppArgb, true, -1, Color.Red, ImageFormat.Png);
                    RejectImage(fixture, "Non-isolated PNG dimensions were accepted.");
                }
                fixture.Image("assets/bad_d0.png", 256, 320, PixelFormat.Format32bppArgb, true, -1, Color.Red, ImageFormat.Jpeg);
                RejectImage(fixture, "Renamed non-PNG image was accepted.");
                File.WriteAllText(fixture.Full("assets/bad_d0.png"), "not a PNG");
                RejectImage(fixture, "Corrupt PNG was accepted.");
                byte[] damaged = File.ReadAllBytes(fixture.Full(Paths("good")[0]));
                var truncated = new byte[33];
                Array.Copy(damaged, truncated, truncated.Length);
                File.WriteAllBytes(fixture.Full("assets/bad_d0.png"), truncated);
                RejectImage(fixture, "Header-only PNG did not safely fall back.");
                damaged[16] = 127;
                File.WriteAllBytes(fixture.Full("assets/bad_d0.png"), damaged);
                RejectImage(fixture, "Giant PNG IHDR was decoded.");
                using (var stream = new FileStream(fixture.Full("assets/bad_d0.png"), FileMode.Create))
                    stream.SetLength(DirectionalActorSprites.MaxImageBytes + 1);
                RejectImage(fixture, "Unbounded image file was accepted.");

                // Short silhouettes (including crawlers) retain the same isolated canvas and foot pivot.
                using (var image = new Bitmap(256, 320, PixelFormat.Format32bppArgb))
                using (var drawing = Graphics.FromImage(image))
                {
                    drawing.Clear(Color.Transparent);
                    drawing.FillRectangle(Brushes.Red, 30, 250, 196, 50);
                    image.Save(fixture.Full("assets/short_d0.png"), ImageFormat.Png);
                }
                string[] backslashes = Paths("short");
                backslashes[0] = backslashes[0].Replace('/', '\\');
                fixture.Manifest(Actor("short", backslashes));
                using (var sprites = new DirectionalActorSprites(fixture.Root))
                {
                    DirectionalActorFrame frame = Frame(sprites, "short", 0);
                    Require(frame.Source == new Rectangle(0, 0, 256, 320) && frame.FootFraction == .9375,
                        "Short actor was auto-cropped or given an inferred pivot.");
                }
            }
        }

        private static void RejectImage(Fixture fixture, string message)
        {
            fixture.Manifest(Actor("bad", Paths("bad")));
            using (var sprites = new DirectionalActorSprites(fixture.Root))
            {
                Require(sprites.Keys.Count == 1, "Bad-image fixture had invalid metadata.");
                Miss(sprites, "bad", 0);
                Require(sprites.ResidentFrameCount == 0 && sprites.ResidentBytes == 0, message);
            }
        }

        private static void TestWarmCacheAndLifetime()
        {
            using (var fixture = new Fixture())
            {
                string[] names = { "bunker_guard", "colditz_guard", "player_guard", "smp_guard", "npc_guard", "other_guard" };
                var records = new object[names.Length];
                for (int i = 0; i < names.Length; i++)
                {
                    fixture.Frames(names[i]);
                    records[i] = Actor(names[i], Paths(names[i]));
                }
                fixture.Manifest(records);
                using (var modeOnly = new DirectionalActorSprites(fixture.Root))
                {
                    modeOnly.WarmForMap("unknown");
                    Require(modeOnly.ResidentFrameCount == 8, "Unknown map did not warm only player frames.");
                    modeOnly.WarmSmp();
                    Require(modeOnly.ResidentFrameCount == 24, "Fresh SMP warm loaded map-specific/unrelated frames.");
                }
                var sprites = new DirectionalActorSprites(fixture.Root);
                DirectionalActorFrame first = null, other = null;
                try
                {
                    Require(sprites.ResidentFrameCount == 0, "Library eagerly decoded all modes.");
                    first = Frame(sprites, "bunker_guard", 2);
                    Require(sprites.ResidentFrameCount == 1, "On-demand decode loaded unrelated frames.");
                    sprites.WarmForMap("bunker");
                    Require(sprites.ResidentFrameCount == 16, "Map warm missed players or loaded another map.");
                    sprites.WarmForMap("BUNKER");
                    sprites.WarmForMap(null);
                    sprites.WarmForMap("unknown");
                    Require(sprites.ResidentFrameCount == 16, "Unknown/repeated map warm grew the cache.");
                    sprites.WarmForMap("colditz");
                    Require(sprites.ResidentFrameCount == 24, "Second map warm evicted active borrows or missed frames.");
                    sprites.WarmSmp();
                    Require(sprites.ResidentFrameCount == 40, "SMP warm missed NPCs or warmed unrelated keys.");
                    sprites.WarmSmp();
                    Require(sprites.ResidentFrameCount == 40, "Repeated SMP warm grew the cache.");
                    other = Frame(sprites, "other_guard", 7);
                    Require(sprites.ResidentFrameCount == 41 && sprites.ResidentBytes == 41 * DirectionalActorSprites.BytesPerFrame &&
                        sprites.ResidentBytes <= DirectionalActorSprites.MaxResidentBytes, "Resident accounting exceeded the explicit cap.");
                    Require(!ReferenceEquals(first, other) && !ReferenceEquals(first.Image, other.Image), "Different files shared a frame.");

                    File.Delete(fixture.Full(Paths("bunker_guard")[2]));
                    for (int i = 0; i < 4096; i++)
                    {
                        DirectionalActorFrame hit = Frame(sprites, "bunker_guard", 2);
                        Require(ReferenceEquals(first, hit) && ReferenceEquals(first.Image, hit.Image), "Hot lookup allocated or decoded another frame.");
                    }
                    Require(sprites.ResidentFrameCount == 41, "Cached hot lookups changed frame residency.");
                    TestHotAllocations(sprites, first);
                    Require(first.Image.GetPixel(128, 150).B == 255, "Mode changes disposed a borrowed bitmap.");
                    sprites.Dispose();
                    RequireDisposed(first.Image);
                    RequireDisposed(other.Image);
                    Require(sprites.ResidentFrameCount == 0 && sprites.ResidentBytes == 0, "Dispose retained resident bytes.");
                    Miss(sprites, "bunker_guard", 2);
                    sprites.WarmForMap("bunker");
                    sprites.WarmSmp();
                    sprites.Dispose();
                    Require(sprites.ResidentFrameCount == 0, "Disposed library resurrected frames.");
                }
                finally { sprites.Dispose(); }
            }
        }

        private static void TestHotAllocations(DirectionalActorSprites sprites, DirectionalActorFrame expected)
        {
            // Allocation counters are absent on some framework runtimes; keep compilation portable.
            var method = typeof(GC).GetMethod("GetAllocatedBytesForCurrentThread", Type.EmptyTypes);
            if (method == null) return;
            var allocated = (Func<long>)Delegate.CreateDelegate(typeof(Func<long>), method);
            allocated();
            bool stable = true;
            long before = allocated();
            for (int i = 0; i < 4096; i++)
            {
                DirectionalActorFrame frame;
                stable &= sprites.TryFrame("bunker_guard", 2, out frame) && ReferenceEquals(expected, frame);
            }
            long after = allocated();
            Require(stable && before == after, "Warmed hot lookups allocated managed memory.");
        }

        private static void RequireDisposed(Bitmap image)
        {
            bool disposed = false;
            try { image.GetPixel(0, 0); }
            catch (ArgumentException) { disposed = true; }
            catch (ObjectDisposedException) { disposed = true; }
            Require(disposed, "Library lifetime did not dispose a borrowed bitmap.");
        }

        private static void TestMissingFrameCache()
        {
            using (var fixture = new Fixture())
            {
                fixture.Manifest(Actor("player_later", Paths("player_later")));
                using (var sprites = new DirectionalActorSprites(fixture.Root))
                {
                    Miss(sprites, "player_later", 0);
                    fixture.Frames("player_later");
                    Miss(sprites, "player_later", 0);
                    sprites.WarmForMap("bunker");
                    Require(sprites.ResidentFrameCount == 7, "Missing frame was retried in a live library.");
                    DirectionalActorFrame valid = Frame(sprites, "player_later", 1);
                    File.Delete(fixture.Full(Paths("player_later")[1]));
                    Require(ReferenceEquals(valid, Frame(sprites, "player_later", 1)), "File loss invalidated an active borrow.");
                }
                using (var fresh = new DirectionalActorSprites(fixture.Root))
                {
                    Frame(fresh, "player_later", 0);
                    Miss(fresh, "player_later", 1);
                    Require(fresh.ResidentFrameCount == 1, "Fresh-library missing fallback changed accounting.");
                }
            }
        }

        private static void TestIndependentRoots()
        {
            using (var first = new Fixture())
            using (var second = new Fixture())
            {
                first.Frames("player_guard");
                second.Image(Paths("player_guard")[0], 256, 320, PixelFormat.Format32bppArgb, true, -1, Color.Blue, ImageFormat.Png);
                first.Manifest(Actor("player_guard", Paths("player_guard")));
                second.Manifest(Actor("player_guard", Paths("player_guard")));
                using (var a = new DirectionalActorSprites(first.Root))
                using (var b = new DirectionalActorSprites(second.Root))
                {
                    DirectionalActorFrame fa = Frame(a, "player_guard", 0), fb = Frame(b, "player_guard", 0);
                    Require(!ReferenceEquals(fa.Image, fb.Image), "Independent roots borrowed shared runtime assets.");
                    Require(fa.Image.GetPixel(128, 150).R == 255 && fb.Image.GetPixel(128, 150).B == 255,
                        "Library loaded assets from another root.");
                    a.Dispose();
                    Require(fb.Image.GetPixel(128, 150).B == 255, "Disposing one library invalidated another.");
                    Miss(b, "player_guard", 1);
                }
            }
        }
    }
}
