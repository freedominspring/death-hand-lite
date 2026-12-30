using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Web.Script.Serialization;
using System.Windows.Forms;

namespace DeadSignalNative
{
    internal sealed class DeadSignalOpenGlProductionAtlasFrameStats
    {
        public int StaticUploads;
        public int DynamicUploads;
        public int LargeUploads;
        public int TotalUploads { get { return StaticUploads + DynamicUploads; } }

        public Dictionary<string, object> ToDictionary()
        {
            Dictionary<string, object> d = new Dictionary<string, object>();
            d["staticUploads"] = StaticUploads;
            d["dynamicUploads"] = DynamicUploads;
            d["largeUploads"] = LargeUploads;
            d["totalUploads"] = TotalUploads;
            return d;
        }
    }

    internal sealed class DeadSignalOpenGlProductionAtlasReport
    {
        public string BuildName = "";
        public string Schema = "dead_signal_opengl_production_atlas_v1";
        public int RegistryEntries;
        public int RegistryWarnings;
        public int StaticPageCount;
        public int ResidentStaticPages;
        public int DeferredStaticPages;
        public int DynamicAtlasCount;
        public int CoverageRequired;
        public int CoverageSatisfied;
        public bool CoverageOk;
        public bool AlphaCleanupOk;
        public bool UploadCadenceOk;
        public int ChromaPixelsCleared;
        public int EdgeBoxPixelsCleared;
        public int AlphaCleanupRiskBefore;
        public int AlphaCleanupRiskAfter;
        public int TextureIdCount;
        public int StaticUploadBytes;
        public int DynamicUploadBytes;
        public double BuildMs;
        public string Failure = "";
        public readonly List<string> CoverageLines = new List<string>();
        public readonly List<string> PageLines = new List<string>();
        public readonly List<string> DynamicLines = new List<string>();
        public readonly DeadSignalOpenGlProductionAtlasFrameStats WarmFrame = new DeadSignalOpenGlProductionAtlasFrameStats();
        public readonly DeadSignalOpenGlProductionAtlasFrameStats StableFrame = new DeadSignalOpenGlProductionAtlasFrameStats();
        public readonly DeadSignalOpenGlProductionAtlasFrameStats DirtyDynamicFrame = new DeadSignalOpenGlProductionAtlasFrameStats();

        public bool Passed
        {
            get { return string.IsNullOrEmpty(Failure) && CoverageOk && AlphaCleanupOk && UploadCadenceOk && TextureIdCount > 0; }
        }

        public Dictionary<string, object> ToDictionary()
        {
            Dictionary<string, object> d = new Dictionary<string, object>();
            d["schema"] = Schema;
            d["buildName"] = BuildName;
            d["registryEntries"] = RegistryEntries;
            d["registryWarnings"] = RegistryWarnings;
            d["staticPageCount"] = StaticPageCount;
            d["residentStaticPages"] = ResidentStaticPages;
            d["deferredStaticPages"] = DeferredStaticPages;
            d["dynamicAtlasCount"] = DynamicAtlasCount;
            d["coverageRequired"] = CoverageRequired;
            d["coverageSatisfied"] = CoverageSatisfied;
            d["coverageOk"] = CoverageOk;
            d["alphaCleanupOk"] = AlphaCleanupOk;
            d["uploadCadenceOk"] = UploadCadenceOk;
            d["chromaPixelsCleared"] = ChromaPixelsCleared;
            d["edgeBoxPixelsCleared"] = EdgeBoxPixelsCleared;
            d["alphaCleanupRiskBefore"] = AlphaCleanupRiskBefore;
            d["alphaCleanupRiskAfter"] = AlphaCleanupRiskAfter;
            d["textureIdCount"] = TextureIdCount;
            d["staticUploadBytes"] = StaticUploadBytes;
            d["dynamicUploadBytes"] = DynamicUploadBytes;
            d["buildMs"] = BuildMs;
            d["failure"] = Failure;
            d["passed"] = Passed;
            d["warmFrame"] = WarmFrame.ToDictionary();
            d["stableFrame"] = StableFrame.ToDictionary();
            d["dirtyDynamicFrame"] = DirtyDynamicFrame.ToDictionary();
            d["coverageLines"] = new List<string>(CoverageLines);
            d["pageLines"] = new List<string>(PageLines);
            d["dynamicLines"] = new List<string>(DynamicLines);
            return d;
        }
    }

    internal sealed class DeadSignalOpenGlProductionAtlasPage
    {
        public readonly string Group;
        public readonly int PageIndex;
        public int Width = 1;
        public int Height = 1;
        public readonly List<DeadSignalOpenGlProductionAtlasPlacement> Placements = new List<DeadSignalOpenGlProductionAtlasPlacement>();
        public DeadSignalOpenGlTexture Texture;
        public bool Uploaded { get { return Texture != null && Texture.Id != 0; } }

        public DeadSignalOpenGlProductionAtlasPage(string group, int pageIndex)
        {
            Group = group ?? "misc";
            PageIndex = Math.Max(0, pageIndex);
        }

        public string Key { get { return Group + "#" + PageIndex.ToString(CultureInfo.InvariantCulture); } }
        public bool IsLargeUpload { get { return (long)Width * (long)Height > 1024L * 1024L; } }
        public int UploadBytes { get { return (int)Math.Min(int.MaxValue, (long)Width * (long)Height * 4L); } }
    }

    internal sealed class DeadSignalOpenGlProductionAtlasPlacement
    {
        public readonly TextureRegistryEntry Entry;
        public readonly Rectangle Rect;

        public DeadSignalOpenGlProductionAtlasPlacement(TextureRegistryEntry entry, Rectangle rect)
        {
            Entry = entry;
            Rect = rect;
        }
    }

    internal sealed class DeadSignalOpenGlDynamicAtlas
    {
        public readonly string Key;
        public string Signature = "";
        public DeadSignalOpenGlTexture Texture;
        public int Width;
        public int Height;

        public DeadSignalOpenGlDynamicAtlas(string key)
        {
            Key = key ?? "";
        }

        public bool Uploaded { get { return Texture != null && Texture.Id != 0; } }
        public bool IsLargeUpload { get { return (long)Width * (long)Height > 1024L * 1024L; } }
        public int UploadBytes { get { return (int)Math.Min(int.MaxValue, (long)Math.Max(1, Width) * (long)Math.Max(1, Height) * 4L); } }
    }

    internal sealed class DeadSignalOpenGlProductionAtlasManager : IDisposable
    {
        private const int MaxPageWidth = 4096;
        private const int MaxPageHeight = 4096;
        private static readonly string[] RequiredCoverage = new[]
        {
            "bunker_world_textures",
            "colditz_textures",
            "weapons",
            "ui_icons",
            "cards",
            "pickups",
            "zombies",
            "soldiers",
            "players",
            "effects",
            "hud",
            "font_dynamic_text",
            "dynamic_profile_data",
            "dynamic_card_listings",
            "dynamic_chat",
            "dynamic_timers",
            "dynamic_leaderboards"
        };

        private static readonly string[] DynamicKeys = new[]
        {
            "font_dynamic_text",
            "dynamic_profile_data",
            "dynamic_card_listings",
            "dynamic_chat",
            "dynamic_timers",
            "dynamic_leaderboards"
        };

        private readonly DeadSignalOpenGlFunctionLoader loader;
        private readonly DeadSignalTextureRegistry registry;
        private readonly List<DeadSignalOpenGlProductionAtlasPage> staticPages = new List<DeadSignalOpenGlProductionAtlasPage>();
        private readonly Dictionary<string, DeadSignalOpenGlDynamicAtlas> dynamicAtlases = new Dictionary<string, DeadSignalOpenGlDynamicAtlas>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, int> coverage = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        private readonly DeadSignalOpenGlProductionAtlasReport report;
        private bool manifestBuilt;

        public DeadSignalOpenGlProductionAtlasManager(DeadSignalOpenGlFunctionLoader loader, DeadSignalTextureRegistry registry, string buildName)
        {
            if (loader == null) throw new ArgumentNullException("loader");
            if (registry == null) throw new ArgumentNullException("registry");
            this.loader = loader;
            this.registry = registry;
            report = new DeadSignalOpenGlProductionAtlasReport();
            report.BuildName = buildName ?? "";
            report.RegistryEntries = registry.Entries.Count;
            report.RegistryWarnings = registry.Warnings.Count;
        }

        public DeadSignalOpenGlProductionAtlasReport RunProbe()
        {
            Stopwatch clock = Stopwatch.StartNew();
            try
            {
                BuildManifest();
                ValidateCoverage();
                DeadSignalOpenGlProductionAtlasFrameStats warm = WarmRepresentativeStaticPages();
                CopyStats(warm, report.WarmFrame);
                DeadSignalOpenGlProductionAtlasFrameStats dynamicWarm = WarmDynamicAtlases(InitialDynamicSignatures());
                report.WarmFrame.DynamicUploads += dynamicWarm.DynamicUploads;
                report.WarmFrame.LargeUploads += dynamicWarm.LargeUploads;

                DeadSignalOpenGlProductionAtlasFrameStats stable = WarmRepresentativeStaticPages();
                DeadSignalOpenGlProductionAtlasFrameStats dynamicStable = WarmDynamicAtlases(InitialDynamicSignatures());
                CopyStats(stable, report.StableFrame);
                report.StableFrame.DynamicUploads += dynamicStable.DynamicUploads;
                report.StableFrame.LargeUploads += dynamicStable.LargeUploads;

                Dictionary<string, string> changed = InitialDynamicSignatures();
                changed["dynamic_timers"] = "timer:09:58|wave:3|block:599";
                DeadSignalOpenGlProductionAtlasFrameStats dirtyStatic = WarmRepresentativeStaticPages();
                DeadSignalOpenGlProductionAtlasFrameStats dirtyDynamic = WarmDynamicAtlases(changed);
                CopyStats(dirtyStatic, report.DirtyDynamicFrame);
                report.DirtyDynamicFrame.DynamicUploads += dirtyDynamic.DynamicUploads;
                report.DirtyDynamicFrame.LargeUploads += dirtyDynamic.LargeUploads;

                report.ResidentStaticPages = CountResidentStaticPages();
                report.DeferredStaticPages = Math.Max(0, report.StaticPageCount - report.ResidentStaticPages);
                report.DynamicAtlasCount = dynamicAtlases.Count;
                report.TextureIdCount = CountTextureIds();
                report.AlphaCleanupOk = report.AlphaCleanupRiskAfter == 0;
                report.UploadCadenceOk =
                    report.WarmFrame.StaticUploads > 0 &&
                    report.StableFrame.TotalUploads == 0 &&
                    report.StableFrame.LargeUploads == 0 &&
                    report.DirtyDynamicFrame.StaticUploads == 0 &&
                    report.DirtyDynamicFrame.DynamicUploads == 1 &&
                    report.DirtyDynamicFrame.LargeUploads == 0;
            }
            catch (Exception ex)
            {
                report.Failure = ex.GetType().Name + ": " + ex.Message;
            }
            finally
            {
                clock.Stop();
                report.BuildMs = clock.Elapsed.TotalMilliseconds;
            }
            return report;
        }

        private void BuildManifest()
        {
            if (manifestBuilt) return;
            List<string> groups = new List<string>(registry.Atlases.Keys);
            groups.Sort(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < groups.Count; i++)
            {
                string group = groups[i];
                List<TextureRegistryEntry> entries = EntriesForGroup(group);
                PackGroup(group, entries);
                coverage[group] = entries.Count;
            }
            for (int i = 0; i < DynamicKeys.Length; i++)
            {
                dynamicAtlases[DynamicKeys[i]] = new DeadSignalOpenGlDynamicAtlas(DynamicKeys[i]);
                coverage[DynamicKeys[i]] = 1;
            }
            report.StaticPageCount = staticPages.Count;
            manifestBuilt = true;
        }

        private List<TextureRegistryEntry> EntriesForGroup(string group)
        {
            List<TextureRegistryEntry> result = new List<TextureRegistryEntry>();
            for (int i = 0; i < registry.Entries.Count; i++)
            {
                TextureRegistryEntry entry = registry.Entries[i];
                if (entry == null || entry.Missing || entry.Width <= 0 || entry.Height <= 0) continue;
                if (string.Equals(entry.AtlasGroup, group, StringComparison.OrdinalIgnoreCase)) result.Add(entry);
            }
            result.Sort(delegate(TextureRegistryEntry a, TextureRegistryEntry b)
            {
                return string.Compare(a.SourcePath, b.SourcePath, StringComparison.OrdinalIgnoreCase);
            });
            return result;
        }

        private void PackGroup(string group, List<TextureRegistryEntry> entries)
        {
            DeadSignalOpenGlProductionAtlasPage page = new DeadSignalOpenGlProductionAtlasPage(group, CountPagesForGroup(group));
            int x = 0;
            int y = 0;
            int rowH = 0;
            const int padding = 2;
            for (int i = 0; i < entries.Count; i++)
            {
                TextureRegistryEntry entry = entries[i];
                int w = Math.Max(1, entry.Width);
                int h = Math.Max(1, entry.Height);
                bool oversized = w > MaxPageWidth || h > MaxPageHeight;
                if (oversized)
                {
                    if (page.Placements.Count > 0)
                    {
                        FinalizePage(page, y, rowH);
                        page = new DeadSignalOpenGlProductionAtlasPage(group, CountPagesForGroup(group));
                        x = 0;
                        y = 0;
                        rowH = 0;
                    }
                    page.Width = w;
                    page.Height = h;
                    page.Placements.Add(new DeadSignalOpenGlProductionAtlasPlacement(entry, new Rectangle(0, 0, w, h)));
                    FinalizePage(page, h, 0);
                    page = new DeadSignalOpenGlProductionAtlasPage(group, CountPagesForGroup(group));
                    continue;
                }
                if (x > 0 && x + w > MaxPageWidth)
                {
                    x = 0;
                    y += rowH + padding;
                    rowH = 0;
                }
                if (page.Placements.Count > 0 && y + h > MaxPageHeight)
                {
                    FinalizePage(page, y, rowH);
                    page = new DeadSignalOpenGlProductionAtlasPage(group, CountPagesForGroup(group));
                    x = 0;
                    y = 0;
                    rowH = 0;
                }
                page.Placements.Add(new DeadSignalOpenGlProductionAtlasPlacement(entry, new Rectangle(x, y, w, h)));
                x += w + padding;
                if (h > rowH) rowH = h;
                if (x > page.Width) page.Width = x;
            }
            if (page.Placements.Count > 0) FinalizePage(page, y, rowH);
        }

        private void FinalizePage(DeadSignalOpenGlProductionAtlasPage page, int y, int rowH)
        {
            page.Width = Math.Max(1, Math.Min(MaxPageWidth, page.Width));
            page.Height = Math.Max(1, y + rowH);
            staticPages.Add(page);
            report.PageLines.Add(page.Key + " entries=" + page.Placements.Count.ToString(CultureInfo.InvariantCulture) + " size=" + page.Width.ToString(CultureInfo.InvariantCulture) + "x" + page.Height.ToString(CultureInfo.InvariantCulture));
        }

        private int CountPagesForGroup(string group)
        {
            int count = 0;
            for (int i = 0; i < staticPages.Count; i++)
            {
                if (string.Equals(staticPages[i].Group, group, StringComparison.OrdinalIgnoreCase)) count++;
            }
            return count;
        }

        private void ValidateCoverage()
        {
            report.CoverageRequired = RequiredCoverage.Length;
            int satisfied = 0;
            for (int i = 0; i < RequiredCoverage.Length; i++)
            {
                string key = RequiredCoverage[i];
                int count;
                bool ok = coverage.TryGetValue(key, out count) && count > 0;
                if (ok) satisfied++;
                report.CoverageLines.Add(key + "=" + (ok ? "ok" : "missing") + " count=" + count.ToString(CultureInfo.InvariantCulture));
            }
            report.CoverageSatisfied = satisfied;
            report.CoverageOk = satisfied == report.CoverageRequired && report.RegistryWarnings == 0;
        }

        private DeadSignalOpenGlProductionAtlasFrameStats WarmRepresentativeStaticPages()
        {
            DeadSignalOpenGlProductionAtlasFrameStats stats = new DeadSignalOpenGlProductionAtlasFrameStats();
            HashSet<string> warmedGroups = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < staticPages.Count; i++)
            {
                DeadSignalOpenGlProductionAtlasPage page = staticPages[i];
                if (warmedGroups.Contains(page.Group)) continue;
                warmedGroups.Add(page.Group);
                UploadStaticPage(page, stats);
            }
            return stats;
        }

        private void UploadStaticPage(DeadSignalOpenGlProductionAtlasPage page, DeadSignalOpenGlProductionAtlasFrameStats stats)
        {
            if (page == null || page.Uploaded) return;
            using (Bitmap atlas = BuildStaticPageBitmap(page))
            {
                page.Texture = new DeadSignalOpenGlTexture(loader, atlas, "production-static-atlas:" + page.Key);
            }
            stats.StaticUploads++;
            if (page.IsLargeUpload) stats.LargeUploads++;
            report.StaticUploadBytes += page.UploadBytes;
        }

        private Bitmap BuildStaticPageBitmap(DeadSignalOpenGlProductionAtlasPage page)
        {
            Bitmap atlas = new Bitmap(Math.Max(1, page.Width), Math.Max(1, page.Height), PixelFormat.Format32bppPArgb);
            using (Graphics g = Graphics.FromImage(atlas))
            {
                g.CompositingMode = CompositingMode.SourceCopy;
                g.Clear(Color.Transparent);
                g.CompositingMode = CompositingMode.SourceOver;
                g.InterpolationMode = InterpolationMode.NearestNeighbor;
                g.PixelOffsetMode = PixelOffsetMode.Half;
                bool spriteLike = IsSpriteLikeGroup(page.Group);
                for (int i = 0; i < page.Placements.Count; i++)
                {
                    DeadSignalOpenGlProductionAtlasPlacement placement = page.Placements[i];
                    string full = Path.Combine(registry.ClientRoot, placement.Entry.SourcePath.Replace('/', Path.DirectorySeparatorChar));
                    if (!File.Exists(full)) continue;
                    using (Bitmap source = new Bitmap(full))
                    using (Bitmap clean = CleanSourceBitmap(source, spriteLike))
                    {
                        g.DrawImage(clean, placement.Rect);
                    }
                }
            }
            return atlas;
        }

        private Bitmap CleanSourceBitmap(Bitmap source, bool spriteLike)
        {
            Bitmap clean = new Bitmap(source.Width, source.Height, PixelFormat.Format32bppArgb);
            using (Graphics g = Graphics.FromImage(clean))
            {
                g.CompositingMode = CompositingMode.SourceCopy;
                g.DrawImage(source, 0, 0, source.Width, source.Height);
            }
            if (!spriteLike || clean.Width <= 0 || clean.Height <= 0) return clean;

            Rectangle rect = new Rectangle(0, 0, clean.Width, clean.Height);
            BitmapData data = clean.LockBits(rect, ImageLockMode.ReadWrite, PixelFormat.Format32bppArgb);
            try
            {
                int stride = data.Stride;
                int bytes = Math.Abs(stride) * clean.Height;
                byte[] pixels = new byte[bytes];
                Marshal.Copy(data.Scan0, pixels, 0, bytes);
                int greenCleared = ClearPureGreen(pixels, stride, clean.Width, clean.Height);
                int beforeRisk = DominantEdgeBoxRisk(pixels, stride, clean.Width, clean.Height);
                int boxCleared = ClearDominantEdgeBox(pixels, stride, clean.Width, clean.Height);
                int afterRisk = DominantEdgeBoxRisk(pixels, stride, clean.Width, clean.Height);
                report.ChromaPixelsCleared += greenCleared;
                report.EdgeBoxPixelsCleared += boxCleared;
                report.AlphaCleanupRiskBefore += beforeRisk;
                report.AlphaCleanupRiskAfter += afterRisk;
                Marshal.Copy(pixels, 0, data.Scan0, bytes);
            }
            finally
            {
                clean.UnlockBits(data);
            }
            return clean;
        }

        private static int ClearPureGreen(byte[] pixels, int stride, int width, int height)
        {
            int cleared = 0;
            for (int y = 0; y < height; y++)
            {
                int row = y * stride;
                for (int x = 0; x < width; x++)
                {
                    int p = row + x * 4;
                    byte b = pixels[p];
                    byte g = pixels[p + 1];
                    byte r = pixels[p + 2];
                    byte a = pixels[p + 3];
                    if (a > 0 && r < 40 && g > 210 && b < 60)
                    {
                        pixels[p] = 0;
                        pixels[p + 1] = 0;
                        pixels[p + 2] = 0;
                        pixels[p + 3] = 0;
                        cleared++;
                    }
                }
            }
            return cleared;
        }

        private static int DominantEdgeBoxRisk(byte[] pixels, int stride, int width, int height)
        {
            if (width < 8 || height < 8) return 0;
            int edge = Math.Max(1, width * 2 + height * 2 - 4);
            int white = 0;
            int black = 0;
            int green = 0;
            CountEdgeCandidates(pixels, stride, width, height, ref white, ref black, ref green);
            int dominant = Math.Max(green, Math.Max(white, black));
            return dominant > edge * 55 / 100 ? 1 : 0;
        }

        private static int ClearDominantEdgeBox(byte[] pixels, int stride, int width, int height)
        {
            if (width < 8 || height < 8) return 0;
            int white = 0;
            int black = 0;
            int green = 0;
            CountEdgeCandidates(pixels, stride, width, height, ref white, ref black, ref green);
            int edge = Math.Max(1, width * 2 + height * 2 - 4);
            int mode = 0;
            int dominant = green;
            if (white > dominant) { dominant = white; mode = 1; }
            if (black > dominant) { dominant = black; mode = 2; }
            if (dominant <= edge * 55 / 100) return 0;

            Queue<int> queue = new Queue<int>();
            bool[] visited = new bool[width * height];
            for (int x = 0; x < width; x++)
            {
                TryQueueEdge(pixels, stride, width, height, x, 0, mode, visited, queue);
                TryQueueEdge(pixels, stride, width, height, x, height - 1, mode, visited, queue);
            }
            for (int y = 1; y < height - 1; y++)
            {
                TryQueueEdge(pixels, stride, width, height, 0, y, mode, visited, queue);
                TryQueueEdge(pixels, stride, width, height, width - 1, y, mode, visited, queue);
            }

            int cleared = 0;
            int[] dx = new[] { 1, -1, 0, 0 };
            int[] dy = new[] { 0, 0, 1, -1 };
            while (queue.Count > 0)
            {
                int packed = queue.Dequeue();
                int x = packed % width;
                int y = packed / width;
                int p = y * stride + x * 4;
                pixels[p] = 0;
                pixels[p + 1] = 0;
                pixels[p + 2] = 0;
                pixels[p + 3] = 0;
                cleared++;
                for (int i = 0; i < 4; i++)
                {
                    int nx = x + dx[i];
                    int ny = y + dy[i];
                    if (nx < 0 || ny < 0 || nx >= width || ny >= height) continue;
                    int index = ny * width + nx;
                    if (visited[index]) continue;
                    int np = ny * stride + nx * 4;
                    if (!MatchesMode(pixels, np, mode)) continue;
                    visited[index] = true;
                    queue.Enqueue(index);
                }
            }
            return cleared;
        }

        private static void CountEdgeCandidates(byte[] pixels, int stride, int width, int height, ref int white, ref int black, ref int green)
        {
            for (int x = 0; x < width; x++)
            {
                CountCandidate(pixels, 0 * stride + x * 4, ref white, ref black, ref green);
                CountCandidate(pixels, (height - 1) * stride + x * 4, ref white, ref black, ref green);
            }
            for (int y = 1; y < height - 1; y++)
            {
                CountCandidate(pixels, y * stride + 0 * 4, ref white, ref black, ref green);
                CountCandidate(pixels, y * stride + (width - 1) * 4, ref white, ref black, ref green);
            }
        }

        private static void CountCandidate(byte[] pixels, int p, ref int white, ref int black, ref int green)
        {
            if (pixels[p + 3] < 240) return;
            if (MatchesMode(pixels, p, 0)) green++;
            else if (MatchesMode(pixels, p, 1)) white++;
            else if (MatchesMode(pixels, p, 2)) black++;
        }

        private static void TryQueueEdge(byte[] pixels, int stride, int width, int height, int x, int y, int mode, bool[] visited, Queue<int> queue)
        {
            int index = y * width + x;
            if (visited[index]) return;
            int p = y * stride + x * 4;
            if (!MatchesMode(pixels, p, mode)) return;
            visited[index] = true;
            queue.Enqueue(index);
        }

        private static bool MatchesMode(byte[] pixels, int p, int mode)
        {
            byte b = pixels[p];
            byte g = pixels[p + 1];
            byte r = pixels[p + 2];
            byte a = pixels[p + 3];
            if (a < 220) return false;
            if (mode == 0) return r < 45 && g > 205 && b < 70;
            if (mode == 1) return r > 235 && g > 235 && b > 235;
            return r < 18 && g < 18 && b < 18;
        }

        private DeadSignalOpenGlProductionAtlasFrameStats WarmDynamicAtlases(Dictionary<string, string> signatures)
        {
            DeadSignalOpenGlProductionAtlasFrameStats stats = new DeadSignalOpenGlProductionAtlasFrameStats();
            for (int i = 0; i < DynamicKeys.Length; i++)
            {
                string key = DynamicKeys[i];
                string signature = "";
                signatures.TryGetValue(key, out signature);
                DeadSignalOpenGlDynamicAtlas atlas = dynamicAtlases[key];
                if (atlas.Uploaded && string.Equals(atlas.Signature, signature, StringComparison.Ordinal)) continue;
                if (atlas.Texture != null)
                {
                    atlas.Texture.Dispose();
                    atlas.Texture = null;
                }
                using (Bitmap bitmap = BuildDynamicBitmap(key, signature))
                {
                    atlas.Width = bitmap.Width;
                    atlas.Height = bitmap.Height;
                    atlas.Signature = signature ?? "";
                    atlas.Texture = new DeadSignalOpenGlTexture(loader, bitmap, "production-dynamic-atlas:" + key + ":" + atlas.Signature);
                }
                stats.DynamicUploads++;
                if (atlas.IsLargeUpload) stats.LargeUploads++;
                report.DynamicUploadBytes += atlas.UploadBytes;
                report.DynamicLines.Add(key + " signature=" + atlas.Signature + " size=" + atlas.Width.ToString(CultureInfo.InvariantCulture) + "x" + atlas.Height.ToString(CultureInfo.InvariantCulture));
            }
            return stats;
        }

        private static Dictionary<string, string> InitialDynamicSignatures()
        {
            Dictionary<string, string> d = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            d["font_dynamic_text"] = "font:v1|glyphs:core";
            d["dynamic_profile_data"] = "profile:Pilot|level:6|xp:9500";
            d["dynamic_card_listings"] = "cards:pink:1/5,red:60/1000|market:2";
            d["dynamic_chat"] = "chat:lobby:3|match:2";
            d["dynamic_timers"] = "timer:10:00|wave:3|block:600";
            d["dynamic_leaderboards"] = "leaderboard:global:10|friends:4";
            return d;
        }

        private static Bitmap BuildDynamicBitmap(string key, string signature)
        {
            Bitmap bitmap = new Bitmap(1024, 512, PixelFormat.Format32bppPArgb);
            using (Graphics g = Graphics.FromImage(bitmap))
            using (Font header = new Font(FontFamily.GenericSansSerif, 34f, FontStyle.Bold, GraphicsUnit.Pixel))
            using (Font body = new Font(FontFamily.GenericSansSerif, 22f, FontStyle.Bold, GraphicsUnit.Pixel))
            using (SolidBrush bg = new SolidBrush(Color.FromArgb(0, 0, 0, 0)))
            using (SolidBrush gold = new SolidBrush(Color.FromArgb(255, 255, 232, 172)))
            using (SolidBrush dim = new SolidBrush(Color.FromArgb(220, 185, 170, 135)))
            using (Pen line = new Pen(Color.FromArgb(210, 199, 157, 78), 3f))
            {
                g.CompositingMode = CompositingMode.SourceCopy;
                g.FillRectangle(bg, 0, 0, bitmap.Width, bitmap.Height);
                g.CompositingMode = CompositingMode.SourceOver;
                g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.SingleBitPerPixelGridFit;
                g.DrawRectangle(line, 8, 8, bitmap.Width - 16, bitmap.Height - 16);
                g.DrawString(key, header, gold, 28, 28);
                g.DrawString(signature ?? "", body, dim, new RectangleF(28, 92, 960, 140));
                g.DrawString("Dirty flag controlled atlas - stable until signature changes", body, gold, new RectangleF(28, 260, 960, 80));
            }
            return bitmap;
        }

        private static bool IsSpriteLikeGroup(string group)
        {
            if (string.IsNullOrEmpty(group)) return false;
            return !string.Equals(group, "bunker_world_textures", StringComparison.OrdinalIgnoreCase) &&
                !string.Equals(group, "colditz_textures", StringComparison.OrdinalIgnoreCase);
        }

        private int CountResidentStaticPages()
        {
            int count = 0;
            for (int i = 0; i < staticPages.Count; i++) if (staticPages[i].Uploaded) count++;
            return count;
        }

        private int CountTextureIds()
        {
            int count = 0;
            for (int i = 0; i < staticPages.Count; i++) if (staticPages[i].Uploaded) count++;
            foreach (DeadSignalOpenGlDynamicAtlas atlas in dynamicAtlases.Values) if (atlas.Uploaded) count++;
            return count;
        }

        private static void CopyStats(DeadSignalOpenGlProductionAtlasFrameStats source, DeadSignalOpenGlProductionAtlasFrameStats target)
        {
            target.StaticUploads = source.StaticUploads;
            target.DynamicUploads = source.DynamicUploads;
            target.LargeUploads = source.LargeUploads;
        }

        public void Dispose()
        {
            for (int i = 0; i < staticPages.Count; i++)
            {
                if (staticPages[i].Texture != null)
                {
                    staticPages[i].Texture.Dispose();
                    staticPages[i].Texture = null;
                }
            }
            foreach (DeadSignalOpenGlDynamicAtlas atlas in dynamicAtlases.Values)
            {
                if (atlas.Texture != null)
                {
                    atlas.Texture.Dispose();
                    atlas.Texture = null;
                }
            }
        }
    }

    internal sealed class DeadSignalOpenGlProductionAtlasProbeControl : Control
    {
        private DeadSignalOpenGlContext context;
        public string Error = "";

        public DeadSignalOpenGlProductionAtlasProbeControl()
        {
            SetStyle(ControlStyles.Opaque | ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint, true);
            BackColor = Color.Black;
            TabStop = false;
        }

        public DeadSignalOpenGlProductionAtlasReport CaptureReport(string buildName)
        {
            if (!IsHandleCreated) CreateControl();
            if (context == null) context = new DeadSignalOpenGlContext(this);
            DeadSignalOpenGlProductionAtlasReport report = null;
            string renderError;
            bool ok = context.Render(Color.FromArgb(2, 3, 5), false, delegate(DeadSignalOpenGlFunctionLoader loader, int width, int height)
            {
                DeadSignalTextureRegistry registry = DeadSignalTextureRegistry.Build();
                using (DeadSignalOpenGlProductionAtlasManager manager = new DeadSignalOpenGlProductionAtlasManager(loader, registry, buildName))
                {
                    report = manager.RunProbe();
                }
            }, out renderError);
            Error = renderError;
            if (!ok)
            {
                report = new DeadSignalOpenGlProductionAtlasReport();
                report.BuildName = buildName ?? "";
                report.Failure = "OpenGL context render failed: " + renderError;
            }
            if (report == null)
            {
                report = new DeadSignalOpenGlProductionAtlasReport();
                report.BuildName = buildName ?? "";
                report.Failure = "OpenGL production atlas probe did not produce a report.";
            }
            return report;
        }

        protected override void OnHandleDestroyed(EventArgs e)
        {
            if (context != null)
            {
                context.Dispose();
                context = null;
            }
            base.OnHandleDestroyed(e);
        }
    }

    internal static class DeadSignalOpenGlProductionAtlasProbe
    {
        public static void Run(string buildName)
        {
            string cleanBuild = string.IsNullOrWhiteSpace(buildName) ? "Client" : buildName.Trim();
            string root = AppDomain.CurrentDomain.BaseDirectory;
            string stamp = DateTime.UtcNow.ToString("yyyyMMdd_HHmmss", CultureInfo.InvariantCulture);
            string outputDir = Path.Combine(root, "diagnostics", "opengl_production_atlas", "opengl_production_atlas_" + SafeName(cleanBuild) + "_" + stamp);
            Directory.CreateDirectory(outputDir);

            DeadSignalOpenGlProductionAtlasReport report;
            using (DeadSignalOpenGlProductionAtlasProbeControl control = new DeadSignalOpenGlProductionAtlasProbeControl())
            {
                control.Width = 640;
                control.Height = 360;
                control.CreateControl();
                report = control.CaptureReport(cleanBuild);
            }

            JavaScriptSerializer serializer = new JavaScriptSerializer();
            serializer.MaxJsonLength = int.MaxValue;
            File.WriteAllText(Path.Combine(outputDir, "production_atlas_report.json"), serializer.Serialize(report.ToDictionary()));
            string reportPath = Path.Combine(outputDir, "production_atlas_report.md");
            using (StreamWriter writer = new StreamWriter(reportPath, false))
            {
                writer.WriteLine("# Dead Signal OpenGL Production Atlas Probe");
                writer.WriteLine();
                writer.WriteLine("Build: `" + cleanBuild + "`");
                writer.WriteLine("Date UTC: `" + DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture) + "`");
                writer.WriteLine("Schema: `" + report.Schema + "`");
                writer.WriteLine("Passed: `" + (report.Passed ? "yes" : "no") + "`");
                if (!string.IsNullOrEmpty(report.Failure)) writer.WriteLine("Failure: `" + report.Failure + "`");
                writer.WriteLine();
                writer.WriteLine("## Summary");
                writer.WriteLine();
                writer.WriteLine("| Metric | Value |");
                writer.WriteLine("|---|---:|");
                writer.WriteLine("| Registry entries | " + report.RegistryEntries.ToString(CultureInfo.InvariantCulture) + " |");
                writer.WriteLine("| Registry warnings | " + report.RegistryWarnings.ToString(CultureInfo.InvariantCulture) + " |");
                writer.WriteLine("| Static atlas pages in manifest | " + report.StaticPageCount.ToString(CultureInfo.InvariantCulture) + " |");
                writer.WriteLine("| Resident static pages warmed | " + report.ResidentStaticPages.ToString(CultureInfo.InvariantCulture) + " |");
                writer.WriteLine("| Deferred static pages | " + report.DeferredStaticPages.ToString(CultureInfo.InvariantCulture) + " |");
                writer.WriteLine("| Dynamic atlases | " + report.DynamicAtlasCount.ToString(CultureInfo.InvariantCulture) + " |");
                writer.WriteLine("| Coverage satisfied | " + report.CoverageSatisfied.ToString(CultureInfo.InvariantCulture) + " / " + report.CoverageRequired.ToString(CultureInfo.InvariantCulture) + " |");
                writer.WriteLine("| Texture IDs observed | " + report.TextureIdCount.ToString(CultureInfo.InvariantCulture) + " |");
                writer.WriteLine("| Static upload MB | " + (report.StaticUploadBytes / 1048576.0).ToString("0.0", CultureInfo.InvariantCulture) + " |");
                writer.WriteLine("| Dynamic upload MB | " + (report.DynamicUploadBytes / 1048576.0).ToString("0.0", CultureInfo.InvariantCulture) + " |");
                writer.WriteLine("| Chroma green pixels cleared | " + report.ChromaPixelsCleared.ToString(CultureInfo.InvariantCulture) + " |");
                writer.WriteLine("| Edge box pixels cleared | " + report.EdgeBoxPixelsCleared.ToString(CultureInfo.InvariantCulture) + " |");
                writer.WriteLine("| Alpha cleanup risks after cleanup | " + report.AlphaCleanupRiskAfter.ToString(CultureInfo.InvariantCulture) + " |");
                writer.WriteLine();
                writer.WriteLine("## Upload Cadence");
                writer.WriteLine();
                writer.WriteLine("| Frame | Static uploads | Dynamic uploads | Large uploads |");
                writer.WriteLine("|---|---:|---:|---:|");
                writer.WriteLine("| Warm frame | " + report.WarmFrame.StaticUploads.ToString(CultureInfo.InvariantCulture) + " | " + report.WarmFrame.DynamicUploads.ToString(CultureInfo.InvariantCulture) + " | " + report.WarmFrame.LargeUploads.ToString(CultureInfo.InvariantCulture) + " |");
                writer.WriteLine("| Stable frame | " + report.StableFrame.StaticUploads.ToString(CultureInfo.InvariantCulture) + " | " + report.StableFrame.DynamicUploads.ToString(CultureInfo.InvariantCulture) + " | " + report.StableFrame.LargeUploads.ToString(CultureInfo.InvariantCulture) + " |");
                writer.WriteLine("| Dirty timer frame | " + report.DirtyDynamicFrame.StaticUploads.ToString(CultureInfo.InvariantCulture) + " | " + report.DirtyDynamicFrame.DynamicUploads.ToString(CultureInfo.InvariantCulture) + " | " + report.DirtyDynamicFrame.LargeUploads.ToString(CultureInfo.InvariantCulture) + " |");
                writer.WriteLine();
                writer.WriteLine("Acceptance check: stable frames must not re-upload large rebuilt atlases, and a timer-only dirty flag must re-upload only the small timer atlas.");
                writer.WriteLine();
                writer.WriteLine("## Coverage");
                writer.WriteLine();
                for (int i = 0; i < report.CoverageLines.Count; i++) writer.WriteLine("- " + report.CoverageLines[i]);
                writer.WriteLine();
                writer.WriteLine("## Resident Page Samples");
                writer.WriteLine();
                for (int i = 0; i < Math.Min(32, report.PageLines.Count); i++) writer.WriteLine("- " + report.PageLines[i]);
                writer.WriteLine();
                writer.WriteLine("## Dynamic Atlases");
                writer.WriteLine();
                for (int i = 0; i < report.DynamicLines.Count; i++) writer.WriteLine("- " + report.DynamicLines[i]);
            }

            if (!report.Passed) throw new InvalidOperationException("OpenGL production atlas probe failed. See " + reportPath);
            Console.WriteLine("OpenGL production atlas probe complete.");
            Console.WriteLine("Folder: " + outputDir);
            Console.WriteLine("Report: " + reportPath);
        }

        private static string SafeName(string value)
        {
            foreach (char c in Path.GetInvalidFileNameChars()) value = value.Replace(c, '_');
            return value.Replace(' ', '_');
        }
    }
}
