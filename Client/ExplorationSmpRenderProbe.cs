using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;

namespace DeadSignalNative
{
    internal static class ExplorationSmpRenderProbe
    {
        private const int ProbeWidth = 960;
        private const int ProbeHeight = 540;
        private const double FovRadians = Math.PI / 3.0;
        private const double MaxDistance = 64.0;

        public static void Run(string label)
        {
            string slug = label != null && label.IndexOf("Local", StringComparison.OrdinalIgnoreCase) >= 0 ? "local" : "native";
            string outputDir = Path.Combine(Directory.GetCurrentDirectory(), "outputs", "diagnostics");
            Directory.CreateDirectory(outputDir);
            string outputPath = Path.Combine(outputDir, "exploration_smp_render_probe_" + slug + ".png");

            int faces;
            using (Bitmap bitmap = new Bitmap(ProbeWidth, ProbeHeight, PixelFormat.Format32bppArgb))
            {
                using (Graphics g = Graphics.FromImage(bitmap))
                {
                    g.SmoothingMode = SmoothingMode.None;
                    g.InterpolationMode = InterpolationMode.NearestNeighbor;
                    g.PixelOffsetMode = PixelOffsetMode.Half;
                    faces = RenderProbeScene(g, new Rectangle(0, 0, ProbeWidth, ProbeHeight));
                    DrawDeepWardenProbe(g);
                }
                bitmap.Save(outputPath, ImageFormat.Png);
            }

            int uniqueColors = CountUniqueColors(outputPath);
            if (faces < 80) throw new InvalidOperationException("Exploration SMP render probe drew too few block faces: " + faces.ToString(CultureInfo.InvariantCulture));
            if (uniqueColors < 28) throw new InvalidOperationException("Exploration SMP render probe produced too little material/color detail: " + uniqueColors.ToString(CultureInfo.InvariantCulture));

            Console.WriteLine(label + " Exploration SMP render probe passed. faces=" + faces.ToString(CultureInfo.InvariantCulture) + " uniqueColors=" + uniqueColors.ToString(CultureInfo.InvariantCulture) + " saved=" + outputPath);
        }

        private static void DrawDeepWardenProbe(Graphics g)
        {
            using (NativeAssets assets = NativeAssets.Load(NativeContent.Load("bunker")))
            {
                if (!assets.Has("smpDeepWardenBossSheet")) throw new InvalidOperationException("Exploration SMP Deep Warden boss art is missing from the render probe.");
                if (!assets.Has("smpDeepDiscoverySheet")) throw new InvalidOperationException("Exploration SMP deep discovery art is missing from the render probe.");
                if (!assets.Has("smpServerMeshSheet")) throw new InvalidOperationException("Exploration SMP server mesh art is missing from the render probe.");
                Rectangle panel = new Rectangle(708, 20, 232, 188);
                using (SolidBrush bg = new SolidBrush(Color.FromArgb(224, 7, 5, 12)))
                using (Pen edge = new Pen(Color.FromArgb(225, 151, 92, 232), 2f))
                using (SolidBrush text = new SolidBrush(Color.FromArgb(250, 236, 224, 255)))
                using (Font font = new Font("Consolas", 9f, FontStyle.Bold))
                {
                    g.FillRectangle(bg, panel);
                    g.DrawRectangle(edge, panel);
                    assets.DrawFrame(g, "smpDeepWardenBossSheet", 0, 4, 2, new RectangleF(panel.X + 8, panel.Y + 24, 112, 142), 1f);
                    assets.DrawFrame(g, "smpDeepWardenBossSheet", 7, 4, 2, new RectangleF(panel.X + 120, panel.Y + 88, 104, 70), 1f);
                    g.DrawString("Deep Warden + chamber seal", font, text, panel.X + 9, panel.Y + 6);
                }
                Rectangle discoveryPanel = new Rectangle(504, 430, 436, 90);
                using (SolidBrush discoveryBg = new SolidBrush(Color.FromArgb(224, 7, 5, 12)))
                using (Pen discoveryEdge = new Pen(Color.FromArgb(225, 104, 164, 255), 2f))
                using (SolidBrush discoveryText = new SolidBrush(Color.FromArgb(250, 225, 235, 255)))
                using (Font discoveryFont = new Font("Consolas", 8f, FontStyle.Bold))
                {
                    g.FillRectangle(discoveryBg, discoveryPanel);
                    g.DrawRectangle(discoveryEdge, discoveryPanel);
                    g.DrawString("Deep discovery cells 1-8", discoveryFont, discoveryText, discoveryPanel.X + 8, discoveryPanel.Y + 5);
                    for (int frame = 0; frame < 8; frame++)
                    {
                        assets.DrawFrame(g, "smpDeepDiscoverySheet", frame, 4, 2, new RectangleF(discoveryPanel.X + 8 + frame * 52, discoveryPanel.Y + 25, 48, 54), 1f);
                    }
                }
                Rectangle meshPanel = new Rectangle(708, 220, 232, 180);
                using (SolidBrush meshBg = new SolidBrush(Color.FromArgb(224, 5, 11, 13)))
                using (Pen meshEdge = new Pen(Color.FromArgb(225, 83, 214, 203), 2f))
                using (SolidBrush meshText = new SolidBrush(Color.FromArgb(250, 224, 255, 250)))
                using (Font meshFont = new Font("Consolas", 8f, FontStyle.Bold))
                {
                    g.FillRectangle(meshBg, meshPanel);
                    g.DrawRectangle(meshEdge, meshPanel);
                    g.DrawString("Master / worker / stale / region", meshFont, meshText, meshPanel.X + 8, meshPanel.Y + 5);
                    for (int frame = 0; frame < 4; frame++)
                    {
                        assets.DrawFrame(g, "smpServerMeshSheet", frame, 4, 1, new RectangleF(meshPanel.X + 6 + frame * 56, meshPanel.Y + 30, 52, 126), 1f);
                    }
                }
            }
        }

        private static int RenderProbeScene(Graphics g, Rectangle view)
        {
            using (LinearGradientBrush sky = new LinearGradientBrush(new Rectangle(view.X, view.Y, view.Width, view.Height / 2), Color.FromArgb(38, 50, 64), Color.FromArgb(104, 130, 146), 90f))
            using (LinearGradientBrush haze = new LinearGradientBrush(new Rectangle(view.X, view.Y + view.Height / 2, view.Width, view.Height / 2), Color.FromArgb(78, 73, 61), Color.FromArgb(42, 38, 34), 90f))
            {
                g.FillRectangle(sky, view.X, view.Y, view.Width, view.Height / 2);
                g.FillRectangle(haze, view.X, view.Y + view.Height / 2, view.Width, view.Height / 2);
            }

            double cameraX = 3.35;
            double cameraZ = -3.75;
            string cameraBiome = ExplorationSmpWorld.BiomeForChunk(FloorDiv((int)Math.Floor(cameraX), ExplorationSmpWorld.ChunkSize), FloorDiv((int)Math.Floor(cameraZ), ExplorationSmpWorld.ChunkSize));
            double cameraY = ExplorationSmpWorld.SurfaceHeight((int)Math.Floor(cameraX), (int)Math.Floor(cameraZ), cameraBiome) + 2.35;
            double yaw = 0.72;
            int horizon = (int)Math.Round(view.Height * 0.53);
            double projection = view.Width / (2.0 * Math.Tan(FovRadians * 0.5));
            double cos = Math.Cos(yaw);
            double sin = Math.Sin(yaw);
            double halfTan = Math.Tan(FovRadians * 0.5);
            int centerX = (int)Math.Floor(cameraX);
            int centerZ = (int)Math.Floor(cameraZ);
            int radius = 28;
            List<ProbeFace> faces = new List<ProbeFace>(900);

            for (int wz = centerZ - radius; wz <= centerZ + radius; wz++)
            {
                for (int wx = centerX - radius; wx <= centerX + radius; wx++)
                {
                    double dx = wx + 0.5 - cameraX;
                    double dz = wz + 0.5 - cameraZ;
                    double forward = dx * cos + dz * sin;
                    if (forward <= 0.85 || forward > MaxDistance * 0.72) continue;
                    double side = -dx * sin + dz * cos;
                    if (Math.Abs(side) > forward * halfTan + 2.5) continue;

                    string biome = ExplorationSmpWorld.BiomeForChunk(FloorDiv(wx, ExplorationSmpWorld.ChunkSize), FloorDiv(wz, ExplorationSmpWorld.ChunkSize));
                    int topY = ExplorationSmpWorld.SurfaceHeight(wx, wz, biome);
                    int blockId = ExplorationSmpWorld.BaseBlockForWorld(wx, topY, wz, biome);
                    if (blockId == ExplorationSmpBlocks.Air) continue;

                    Color block = BlockColor(blockId, biome);
                    int seed = MaterialSeed(wx, topY, wz, blockId);
                    double distanceShade = Clamp(1.08 - forward / (MaxDistance * 0.78), 0.24, 1.05);
                    if (cameraY > topY + 0.65)
                    {
                        AddFace(faces, view, horizon, projection, cameraX, cameraY, cameraZ, yaw,
                            wx, topY + 1.0, wz,
                            wx + 1.0, topY + 1.0, wz,
                            wx + 1.0, topY + 1.0, wz + 1.0,
                            wx, topY + 1.0, wz + 1.0,
                            blockId, seed, block, distanceShade * 1.08, true);
                    }

                    AddVisibleSide(faces, view, horizon, projection, cameraX, cameraY, cameraZ, yaw, wx, wz, topY, blockId, seed, block, distanceShade);
                }
            }

            faces.Sort(delegate(ProbeFace a, ProbeFace b) { return b.Depth.CompareTo(a.Depth); });
            for (int i = 0; i < faces.Count; i++)
            {
                ProbeFace face = faces[i];
                using (SolidBrush brush = new SolidBrush(face.Color))
                using (Pen edge = new Pen(Color.FromArgb(face.EdgeAlpha, 0, 0, 0), 1f))
                {
                    g.FillPolygon(brush, face.Points);
                    g.DrawPolygon(edge, face.Points);
                }
                DrawMaterialDetail(g, face);
            }

            using (SolidBrush shade = new SolidBrush(Color.FromArgb(82, 0, 0, 0)))
            using (SolidBrush text = new SolidBrush(Color.FromArgb(242, 244, 223, 179)))
            using (Font font = new Font("Consolas", 11f, FontStyle.Bold))
            {
                g.FillRectangle(shade, 16, 16, 405, 50);
                g.DrawString("Exploration SMP render probe", font, text, 28, 24);
                g.DrawString("projected voxel faces with material detail", font, text, 28, 44);
            }

            return faces.Count;
        }

        private static void AddVisibleSide(List<ProbeFace> faces, Rectangle view, int horizon, double projection, double cameraX, double cameraY, double cameraZ, double yaw, int wx, int wz, int topY, int blockId, int seed, Color block, double distanceShade)
        {
            int east = ExplorationSmpWorld.SurfaceHeight(wx + 1, wz, ExplorationSmpWorld.BiomeForChunk(FloorDiv(wx + 1, ExplorationSmpWorld.ChunkSize), FloorDiv(wz, ExplorationSmpWorld.ChunkSize)));
            int west = ExplorationSmpWorld.SurfaceHeight(wx - 1, wz, ExplorationSmpWorld.BiomeForChunk(FloorDiv(wx - 1, ExplorationSmpWorld.ChunkSize), FloorDiv(wz, ExplorationSmpWorld.ChunkSize)));
            int south = ExplorationSmpWorld.SurfaceHeight(wx, wz + 1, ExplorationSmpWorld.BiomeForChunk(FloorDiv(wx, ExplorationSmpWorld.ChunkSize), FloorDiv(wz + 1, ExplorationSmpWorld.ChunkSize)));
            int north = ExplorationSmpWorld.SurfaceHeight(wx, wz - 1, ExplorationSmpWorld.BiomeForChunk(FloorDiv(wx, ExplorationSmpWorld.ChunkSize), FloorDiv(wz - 1, ExplorationSmpWorld.ChunkSize)));
            if (east < topY && cameraX > wx + 1.0) AddSide(faces, view, horizon, projection, cameraX, cameraY, cameraZ, yaw, wx + 1.0, wz, wx + 1.0, wz + 1.0, east, topY, blockId, seed ^ 0x11, block, distanceShade * 0.82);
            if (west < topY && cameraX < wx) AddSide(faces, view, horizon, projection, cameraX, cameraY, cameraZ, yaw, wx, wz + 1.0, wx, wz, west, topY, blockId, seed ^ 0x22, block, distanceShade * 0.68);
            if (south < topY && cameraZ > wz + 1.0) AddSide(faces, view, horizon, projection, cameraX, cameraY, cameraZ, yaw, wx + 1.0, wz + 1.0, wx, wz + 1.0, south, topY, blockId, seed ^ 0x33, block, distanceShade * 0.76);
            if (north < topY && cameraZ < wz) AddSide(faces, view, horizon, projection, cameraX, cameraY, cameraZ, yaw, wx, wz, wx + 1.0, wz, north, topY, blockId, seed ^ 0x44, block, distanceShade * 0.92);
        }

        private static void AddSide(List<ProbeFace> faces, Rectangle view, int horizon, double projection, double cameraX, double cameraY, double cameraZ, double yaw, double x0, double z0, double x1, double z1, int lowerTop, int topY, int blockId, int seed, Color color, double shade)
        {
            double bottomY = Math.Max(lowerTop + 1.0, topY + 1.0 - 5.0);
            AddFace(faces, view, horizon, projection, cameraX, cameraY, cameraZ, yaw,
                x0, topY + 1.0, z0,
                x1, topY + 1.0, z1,
                x1, bottomY, z1,
                x0, bottomY, z0,
                blockId, seed, color, shade, false);
        }

        private static void AddFace(List<ProbeFace> faces, Rectangle view, int horizon, double projection, double cameraX, double cameraY, double cameraZ, double yaw, double x0, double y0, double z0, double x1, double y1, double z1, double x2, double y2, double z2, double x3, double y3, double z3, int blockId, int seed, Color color, double shade, bool top)
        {
            PointF p0, p1, p2, p3;
            double d0, d1, d2, d3;
            if (!TryProject(x0, y0, z0, view, horizon, projection, cameraX, cameraY, cameraZ, yaw, out p0, out d0)) return;
            if (!TryProject(x1, y1, z1, view, horizon, projection, cameraX, cameraY, cameraZ, yaw, out p1, out d1)) return;
            if (!TryProject(x2, y2, z2, view, horizon, projection, cameraX, cameraY, cameraZ, yaw, out p2, out d2)) return;
            if (!TryProject(x3, y3, z3, view, horizon, projection, cameraX, cameraY, cameraZ, yaw, out p3, out d3)) return;
            float minX = Math.Min(Math.Min(p0.X, p1.X), Math.Min(p2.X, p3.X));
            float maxX = Math.Max(Math.Max(p0.X, p1.X), Math.Max(p2.X, p3.X));
            float minY = Math.Min(Math.Min(p0.Y, p1.Y), Math.Min(p2.Y, p3.Y));
            float maxY = Math.Max(Math.Max(p0.Y, p1.Y), Math.Max(p2.Y, p3.Y));
            if (maxX < -96 || minX > view.Right + 96 || maxY < -160 || minY > view.Bottom + 160) return;
            double depth = (d0 + d1 + d2 + d3) * 0.25;
            int edgeAlpha = depth < 16.0 ? 82 : depth < 42.0 ? 50 : 28;
            faces.Add(new ProbeFace(new PointF[] { p0, p1, p2, p3 }, depth, ShadeColor(color, shade), edgeAlpha, top, blockId, seed));
        }

        private static bool TryProject(double x, double y, double z, Rectangle view, int horizon, double projection, double cameraX, double cameraY, double cameraZ, double yaw, out PointF point, out double forward)
        {
            double dx = x - cameraX;
            double dz = z - cameraZ;
            double cos = Math.Cos(yaw);
            double sin = Math.Sin(yaw);
            forward = dx * cos + dz * sin;
            if (forward <= 0.18)
            {
                point = PointF.Empty;
                return false;
            }
            double side = -dx * sin + dz * cos;
            point = new PointF((float)(view.Width * 0.5 + (side / forward) * projection), (float)(horizon - ((y - cameraY) * projection / forward)));
            return true;
        }

        private static void DrawMaterialDetail(Graphics g, ProbeFace face)
        {
            if (face.Depth > 52.0 || !PolygonLargeEnough(face.Points)) return;
            GraphicsState state = g.Save();
            try
            {
                using (GraphicsPath path = new GraphicsPath())
                {
                    path.AddPolygon(face.Points);
                    g.SetClip(path, CombineMode.Intersect);
                    if (face.BlockId == ExplorationSmpBlocks.FuturistAlloy)
                    {
                        using (Pen p = new Pen(Color.FromArgb(96, 117, 229, 255), 1f))
                        {
                            DrawMaterialLine(g, p, face, 0.18, 0.32, 0.74, 0.32);
                            DrawMaterialLine(g, p, face, 0.42, 0.18, 0.42, 0.78);
                        }
                    }
                    else if (face.BlockId == ExplorationSmpBlocks.AlienCrystal)
                    {
                        using (Pen p = new Pen(Color.FromArgb(124, 255, 211, 255), 1.2f))
                        {
                            DrawMaterialLine(g, p, face, 0.28, 0.24, 0.36, 0.36);
                            DrawMaterialLine(g, p, face, 0.66, 0.58, 0.74, 0.70);
                        }
                    }
                    else if (face.BlockId == ExplorationSmpBlocks.Grass || face.BlockId == ExplorationSmpBlocks.ForestLoam || face.BlockId == ExplorationSmpBlocks.Dirt)
                    {
                        using (Pen p = new Pen(face.BlockId == ExplorationSmpBlocks.Dirt ? Color.FromArgb(74, 62, 42, 26) : Color.FromArgb(82, 223, 201, 109), 1f))
                        {
                            for (int i = 0; i < 4; i++)
                            {
                                double u = 0.16 + SeedUnit(face.MaterialSeed, i * 2 + 1) * 0.68;
                                double v = 0.18 + SeedUnit(face.MaterialSeed, i * 2 + 2) * 0.64;
                                DrawMaterialLine(g, p, face, u, v, Math.Min(0.94, u + 0.08), Math.Max(0.04, v - 0.03));
                            }
                        }
                    }
                    else
                    {
                        using (Pen p = new Pen(Color.FromArgb(face.BlockId == ExplorationSmpBlocks.Bedrock ? 116 : 76, 33, 30, 27), 1f))
                        using (Pen h = new Pen(Color.FromArgb(48, 245, 232, 198), 1f))
                        {
                            DrawMaterialLine(g, p, face, 0.18, 0.24, 0.36, 0.32);
                            DrawMaterialLine(g, p, face, 0.36, 0.32, 0.42, 0.52);
                            DrawMaterialLine(g, p, face, 0.62, 0.66, 0.82, 0.58);
                            if (face.Top) DrawMaterialLine(g, h, face, 0.1, 0.08, 0.9, 0.08);
                        }
                    }
                }
            }
            finally
            {
                g.Restore(state);
            }
        }

        private static Color BlockColor(int blockId, string biome)
        {
            if (blockId == ExplorationSmpBlocks.Grass) return BiomeColor(biome);
            if (blockId == ExplorationSmpBlocks.Dirt) return Color.FromArgb(115, 82, 54);
            if (blockId == ExplorationSmpBlocks.Stone) return Color.FromArgb(109, 113, 113);
            if (blockId == ExplorationSmpBlocks.ApocalypseConcrete) return Color.FromArgb(91, 96, 88);
            if (blockId == ExplorationSmpBlocks.CastleStone) return Color.FromArgb(137, 128, 109);
            if (blockId == ExplorationSmpBlocks.ForestLoam) return Color.FromArgb(84, 97, 55);
            if (blockId == ExplorationSmpBlocks.FuturistAlloy) return Color.FromArgb(88, 144, 176);
            if (blockId == ExplorationSmpBlocks.AlienCrystal) return Color.FromArgb(158, 97, 200);
            if (blockId == ExplorationSmpBlocks.Bedrock) return Color.FromArgb(36, 35, 39);
            return BiomeColor(biome);
        }

        private static Color BiomeColor(string biome)
        {
            if (string.Equals(biome, "zombie_apocalypse", StringComparison.OrdinalIgnoreCase)) return Color.FromArgb(95, 105, 72);
            if (string.Equals(biome, "oppressed_germany", StringComparison.OrdinalIgnoreCase)) return Color.FromArgb(121, 117, 93);
            if (string.Equals(biome, "river_valley", StringComparison.OrdinalIgnoreCase)) return Color.FromArgb(78, 128, 104);
            if (string.Equals(biome, "industrial_ruins", StringComparison.OrdinalIgnoreCase)) return Color.FromArgb(96, 94, 82);
            if (string.Equals(biome, "snowy_highlands", StringComparison.OrdinalIgnoreCase)) return Color.FromArgb(174, 184, 178);
            if (string.Equals(biome, "desert_outpost", StringComparison.OrdinalIgnoreCase)) return Color.FromArgb(158, 132, 82);
            if (string.Equals(biome, "futurist_zone", StringComparison.OrdinalIgnoreCase)) return Color.FromArgb(88, 144, 176);
            if (string.Equals(biome, "alien_crashlands", StringComparison.OrdinalIgnoreCase)) return Color.FromArgb(132, 88, 150);
            if (string.Equals(biome, "deep_dungeon", StringComparison.OrdinalIgnoreCase)) return Color.FromArgb(62, 58, 66);
            return Color.FromArgb(76, 126, 68);
        }

        private static Color ShadeColor(Color color, double shade)
        {
            double s = Clamp(shade, 0.0, 1.25);
            return Color.FromArgb(255, ClampByte(color.R * s), ClampByte(color.G * s), ClampByte(color.B * s));
        }

        private static int MaterialSeed(int x, int y, int z, int blockId)
        {
            unchecked
            {
                int hash = 17;
                hash = hash * 31 + x;
                hash = hash * 31 + y;
                hash = hash * 31 + z;
                hash = hash * 31 + blockId;
                hash ^= (hash << 13);
                hash ^= (hash >> 17);
                hash ^= (hash << 5);
                return hash;
            }
        }

        private static double SeedUnit(int seed, int salt)
        {
            unchecked
            {
                int x = seed ^ (salt * 1103515245);
                x ^= (x << 13);
                x ^= (x >> 17);
                x ^= (x << 5);
                return (x & 0x7fffffff) / 2147483647.0;
            }
        }

        private static bool PolygonLargeEnough(PointF[] points)
        {
            RectangleF bounds = PolygonBounds(points);
            return bounds.Width > 18.0 && bounds.Height > 12.0;
        }

        private static RectangleF PolygonBounds(PointF[] points)
        {
            float minX = points[0].X;
            float maxX = points[0].X;
            float minY = points[0].Y;
            float maxY = points[0].Y;
            for (int i = 1; i < points.Length; i++)
            {
                minX = Math.Min(minX, points[i].X);
                maxX = Math.Max(maxX, points[i].X);
                minY = Math.Min(minY, points[i].Y);
                maxY = Math.Max(maxY, points[i].Y);
            }
            return RectangleF.FromLTRB(minX, minY, maxX, maxY);
        }

        private static PointF FacePoint(PointF[] points, double u, double v)
        {
            PointF top = LerpPoint(points[0], points[1], u);
            PointF bottom = LerpPoint(points[3], points[2], u);
            return LerpPoint(top, bottom, v);
        }

        private static PointF LerpPoint(PointF a, PointF b, double t)
        {
            float f = (float)Clamp(t, 0.0, 1.0);
            return new PointF(a.X + (b.X - a.X) * f, a.Y + (b.Y - a.Y) * f);
        }

        private static void DrawMaterialLine(Graphics g, Pen pen, ProbeFace face, double u0, double v0, double u1, double v1)
        {
            g.DrawLine(pen, FacePoint(face.Points, u0, v0), FacePoint(face.Points, u1, v1));
        }

        private static int CountUniqueColors(string path)
        {
            HashSet<int> colors = new HashSet<int>();
            using (Bitmap bitmap = new Bitmap(path))
            {
                for (int y = 0; y < bitmap.Height; y += 5)
                {
                    for (int x = 0; x < bitmap.Width; x += 5)
                    {
                        colors.Add(bitmap.GetPixel(x, y).ToArgb());
                    }
                }
            }
            return colors.Count;
        }

        private static int FloorDiv(int value, int divisor)
        {
            if (divisor <= 0) return 0;
            int result = value / divisor;
            int remainder = value % divisor;
            if (remainder != 0 && ((remainder > 0) != (divisor > 0))) result--;
            return result;
        }

        private static double Clamp(double value, double min, double max)
        {
            if (value < min) return min;
            if (value > max) return max;
            return value;
        }

        private static int ClampByte(double value)
        {
            if (value < 0.0) return 0;
            if (value > 255.0) return 255;
            return (int)Math.Round(value);
        }

        private sealed class ProbeFace
        {
            public readonly PointF[] Points;
            public readonly double Depth;
            public readonly Color Color;
            public readonly int EdgeAlpha;
            public readonly bool Top;
            public readonly int BlockId;
            public readonly int MaterialSeed;

            public ProbeFace(PointF[] points, double depth, Color color, int edgeAlpha, bool top, int blockId, int materialSeed)
            {
                Points = points;
                Depth = depth;
                Color = color;
                EdgeAlpha = edgeAlpha;
                Top = top;
                BlockId = blockId;
                MaterialSeed = materialSeed;
            }
        }
    }
}
