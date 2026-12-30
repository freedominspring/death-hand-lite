using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;

namespace DeadSignalNative
{
    internal sealed class NativeAssets : IDisposable
    {
        private readonly Dictionary<string, Bitmap> images = new Dictionary<string, Bitmap>();
        private readonly Dictionary<string, string> imagePaths = new Dictionary<string, string>();
        private readonly HashSet<string> failedImages = new HashSet<string>();
        private readonly Dictionary<string, long> uiLastUse = new Dictionary<string, long>();
        private readonly int ownerThread = Thread.CurrentThread.ManagedThreadId;
        private Func<string, string, Bitmap> imageDecoder = DecodeImage;
        private bool disposed;
        internal DirectionalActorSprites Directions;
        private string directionalMapId;
        private int residentOnlyDepth;
        private long useSequence;
        public long Revision { get; private set; }
        internal const long DeferredUiBudgetBytes = 64L * 1024 * 1024;
        internal static readonly string[] DeathmatchWeaponKeys = {
            "weaponSheet", "weaponAdsSheet", "redDotHardware", "thompsonHipSprite", "thompsonAdsSprite",
            "thompsonFiringSprite", "thompsonReloadSheet",
            "beaconPose0", "beaconPose1", "beaconPose2", "beaconPose3", "beaconPose4", "beaconPose5",
            "redDotAds_bunker_pistol",
            "redDotAds_bunker_shotgun",
            "redDotAds_bunker_smg",
            "redDotAds_bunker_rifle",
            "redDotAds_bunker_ak47",
            "redDotAds_ww2_webley_mk_vi",
            "redDotAds_ww2_sten_mk_ii",
            "redDotAds_ww2_captured_mp40",
            "redDotAds_ww2_lee_enfield_no4",
            "redDotAds_ww2_captured_kar98k",
            "redDotAds_ww2_thompson_m1a1",
            "redDotAds_bunker_pistol_pink",
            "redDotAds_bunker_pistol_red"
        };
        private readonly Dictionary<string, Bitmap> smpFrameCache = new Dictionary<string, Bitmap>();
        private readonly Dictionary<string, LinkedListNode<string>> smpFrameNodes = new Dictionary<string, LinkedListNode<string>>();
        private readonly LinkedList<string> smpFrameUse = new LinkedList<string>();
        internal const long SmpFrameBudgetBytes = 32L * 1024 * 1024;
        internal const int SmpFrameLimit = 192;
        private long smpFrameBytes;
        private ImageAttributes smpHeldAttributes;
        private readonly Dictionary<Bitmap, Dictionary<Rectangle, Rectangle>> worldFrameBounds = new Dictionary<Bitmap, Dictionary<Rectangle, Rectangle>>();
        private readonly Dictionary<Bitmap, Dictionary<Rectangle, Rectangle>> enemyFrameBounds = new Dictionary<Bitmap, Dictionary<Rectangle, Rectangle>>();
        private int[] textureAtlasPixels;
        private int textureAtlasWidth;
        private int textureAtlasHeight;
        private Rectangle[] textureAtlasCells;
        private int[] textureAtlasCellX;
        private int[] textureAtlasCellY;
        private int[] textureAtlasCellW;
        private int[] textureAtlasCellH;

        public Bitmap this[string key]
        {
            get
            {
                CheckOwner();
                if (string.IsNullOrEmpty(key)) return null;
                Bitmap image;
                if (!images.TryGetValue(key, out image) && residentOnlyDepth == 0 && !failedImages.Contains(key))
                {
                    string path;
                    if (imagePaths.TryGetValue(key, out path))
                    {
                        image = imageDecoder(key, path);
                        if (image != null) { images[key] = image; Revision++; }
                        else failedImages.Add(key);
                    }
                }
                if (image != null && IsDeferredUi(key) && imagePaths.ContainsKey(key)) uiLastUse[key] = ++useSequence;
                return image;
            }
        }

        public static NativeAssets Load(NativeContent content)
        {
            NativeAssets assets = CreateDeferred(content);
            try { assets.WarmActiveAssets(); return assets; }
            catch { assets.Dispose(); throw; }
        }

        // All Bitmap access, including disposal, belongs to the creating UI thread.
        // Returned images are borrowed; UI images remain valid until TrimDeferredUiCache.
        public static NativeAssets CreateDeferred(NativeContent content)
        {
            return CreateDeferred(content, AppDomain.CurrentDomain.BaseDirectory, DecodeImage, true);
        }

        internal static NativeAssets CreateDeferred(NativeContent content, string root, Func<string, string, Bitmap> decoder, bool inputPrompts)
        {
            if (content == null) throw new ArgumentNullException("content");
            NativeAssets assets = new NativeAssets();
            assets.imageDecoder = decoder ?? DecodeImage;
            assets.Directions = new DirectionalActorSprites(root);
            assets.directionalMapId = content.MapId;
            if(inputPrompts) assets.imagePaths[IntegratedHip.Key] = Path.Combine(root,IntegratedHip.Path);
            assets.imagePaths["redDotAds_bunker_pistol"] = Path.Combine(root,"assets/weapons/red_dot/bunker_pistol_ads_ai.png");
            if (inputPrompts)
                foreach(string atlas in ArmoryFrames.Sheets)
                    assets.imagePaths[atlas]=Path.Combine(root, ArmoryFrames.Root, atlas+".png");
            foreach (KeyValuePair<string, string> pair in content.Assets)
                assets.imagePaths[pair.Key] = Path.Combine(root, pair.Value.Replace('/', Path.DirectorySeparatorChar));
            if (inputPrompts)
                foreach (string file in InputPromptImageFiles)
                {
                    string key = Path.GetFileNameWithoutExtension(file);
                    if (!assets.imagePaths.ContainsKey(key))
                        assets.imagePaths[key] = Path.Combine(root, "assets", "ui", "input_prompts", file);
                }
            return assets;
        }

        public static NativeAssets LoadSubset(NativeContent content, IEnumerable<string> keys)
        {
            if (content == null) throw new ArgumentNullException("content");
            if (keys == null) throw new ArgumentNullException("keys");
            NativeContent subset = new NativeContent();
            foreach (string key in keys)
            {
                string path;
                if (!string.IsNullOrEmpty(key) && content.Assets.TryGetValue(key, out path)) subset.Assets[key] = path;
            }
            NativeAssets assets = CreateDeferred(subset, AppDomain.CurrentDomain.BaseDirectory, DecodeImage, false);
            try
            {
                foreach (string key in subset.Assets.Keys) { Bitmap image = assets[key]; }
                assets.CacheTextureAtlas();
                return assets;
            }
            catch { assets.Dispose(); throw; }
        }

        public void ImportSubset(NativeAssets source, IEnumerable<string> keys)
        {
            CheckOwner();
            if (source == null) throw new ArgumentNullException("source");
            if (keys == null) throw new ArgumentNullException("keys");
            foreach (string key in keys)
            {
                Bitmap original = source[key];
                if (original != null) SetImage(key, original.Clone(new Rectangle(0, 0, original.Width, original.Height), PixelFormat.Format32bppPArgb));
            }
        }

        public bool ShouldPrewarm(string key)
        {
            return !string.IsNullOrEmpty(key) && !key.StartsWith("smp", StringComparison.OrdinalIgnoreCase) && !IsDeferredUi(key);
        }

        public void WarmActiveAssets()
        {
            CheckOwner();
            foreach (string key in imagePaths.Keys)
                if (ShouldPrewarm(key)) { Bitmap image = this[key]; }
            CacheTextureAtlas();
            if (Directions != null) Directions.WarmForMap(directionalMapId);
        }

        // Use around the legacy prewarmer, whose fixed secondary lists also touch UI art.
        public IDisposable ResidentOnlyPrewarmScope()
        {
            CheckOwner();
            residentOnlyDepth++;
            return new ResidentScope(this);
        }

        private sealed class ResidentScope : IDisposable
        {
            private NativeAssets owner;
            internal ResidentScope(NativeAssets owner) { this.owner = owner; }
            public void Dispose()
            {
                if (owner == null) return;
                owner.CheckOwner();
                owner.residentOnlyDepth--;
                owner = null;
            }
        }

        private static bool IsDeferredUi(string key)
        {
            return key.StartsWith("input_", StringComparison.Ordinal) || key.StartsWith("arenaPreview_",StringComparison.Ordinal)
                || key == "pinkPistolCard" || key == "redPistolCard" || key == "redPistolPreview";
        }

        internal int ResidentImageCount { get { return images.Count; } }
        internal long ResidentUiBytes
        {
            get
            {
                long bytes = 0;
                foreach (string key in uiLastUse.Keys)
                {
                    Bitmap image;
                    if (images.TryGetValue(key, out image)) bytes += image.Width * (long)image.Height * 4;
                }
                return bytes;
            }
        }

        // A safe end-of-draw boundary, never inside a lookup: no live UI borrow is evicted.
        // The working set may exceed the budget while drawing; retention is bounded afterwards.
        public void TrimDeferredUiCache(long budgetBytes = DeferredUiBudgetBytes)
        {
            CheckOwner();
            long bytes = ResidentUiBytes;
            while (bytes > Math.Max(0, budgetBytes))
            {
                string oldest = null;
                long stamp = long.MaxValue;
                foreach (KeyValuePair<string, long> pair in uiLastUse)
                    if (pair.Value < stamp && imagePaths.ContainsKey(pair.Key)) { oldest = pair.Key; stamp = pair.Value; }
                if (oldest == null) break;
                Bitmap image = images[oldest];
                bytes -= image.Width * (long)image.Height * 4;
                images.Remove(oldest);
                uiLastUse.Remove(oldest);
                Revision++;
                image.Dispose();
            }
        }

        private void CheckOwner()
        {
            if (Thread.CurrentThread.ManagedThreadId != ownerThread) throw new InvalidOperationException("NativeAssets must be used on its owning UI thread.");
            if (disposed) throw new ObjectDisposedException("NativeAssets");
        }

        internal static Bitmap DecodePadButton(string button, string full)
        {
            return DecodeImage("input_controller_" + button, full);
        }

        internal static Bitmap DecodePrompt(string key, string full)
        {
            Bitmap image = DecodeImage(key, full);
            // Some of the original PNGs have a baked light chequer outside the rim.
            // Flood from the edges only, preserving white legends and highlights.
            if (image != null && !IsPadGlyph(key))
                ClearConnectedLightBackground(image, key == "input_controller_view");
            return image;
        }

        private static Bitmap DecodeImage(string key, string full)
        {
            if (!File.Exists(full)) return null;
            Bitmap prepared = null;
            try
            {
                using (Bitmap raw = new Bitmap(full))
                {
                    prepared = new Bitmap(raw.Width, raw.Height, PixelFormat.Format32bppPArgb);
                    using (Graphics g = Graphics.FromImage(prepared))
                    {
                        g.CompositingMode = CompositingMode.SourceCopy;
                        g.InterpolationMode = InterpolationMode.NearestNeighbor;
                        g.DrawImageUnscaled(raw, 0, 0);
                    }
                    ArmoryFrames.PrepareReloadFrames(key,prepared);
                    if (NeedsWeaponTransparencyCleanup(key)) ClearConnectedLightBackground(prepared);
                    if (NeedsChromaKeyTransparencyCleanup(key) || (key.StartsWith("input_", StringComparison.Ordinal) && !IsPadGlyph(key)))
                        ClearConnectedChromaBackground(prepared, key == "smpEnemyActionSheet" || key.StartsWith("thompson", StringComparison.OrdinalIgnoreCase));
                    if (NeedsLightBackgroundTransparencyCleanup(key))
                    {
                        ClearConnectedLightBackground(prepared);
                        Bitmap compact = CompactOpaqueBitmap(prepared, Math.Max(prepared.Width, prepared.Height), 12);
                        if (!object.ReferenceEquals(compact, prepared)) { prepared.Dispose(); prepared = compact; }
                    }
                    return prepared;
                }
            }
            catch (ArgumentException) { if (prepared != null) prepared.Dispose(); return null; }
            catch (IOException) { if (prepared != null) prepared.Dispose(); return null; }
            catch (UnauthorizedAccessException) { if (prepared != null) prepared.Dispose(); return null; }
            catch (ExternalException) { if (prepared != null) prepared.Dispose(); return null; }
            catch { if (prepared != null) prepared.Dispose(); throw; }
        }

        private static readonly string[] InputPromptImageFiles = new[]
        {
            "input_keycap_blank.png",
            "input_keyboard_wasd.png",
            "input_keyboard_arrows.png",
            "input_mouse_move.png",
            "input_mouse_left.png",
            "input_mouse_right.png",
            "input_controller_a.png",
            "input_controller_b.png",
            "input_controller_x.png",
            "input_controller_y.png",
            "input_controller_start.png",
            "input_controller_view.png",
            "input_controller_lb.png",
            "input_controller_rb.png",
            "input_controller_lt.png",
            "input_controller_rt.png",
            "input_controller_lstick.png",
            "input_controller_rstick.png",
            "input_controller_lstick_click.png",
            "input_controller_rstick_click.png",
            "input_controller_dpad.png",
            "input_controller_dpad_up.png",
            "input_controller_dpad_down.png",
            "input_controller_dpad_left.png",
            "input_controller_dpad_right.png",
            "input_controller_combo_view_dpad_up.png",
            "input_controller_combo_y_b.png",
            "input_warning_ammo_empty.png"
        };

        private static bool NeedsWeaponTransparencyCleanup(string key)
        {
            return string.Equals(key, "weaponSheet", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(key, "weaponAdsSheet", StringComparison.OrdinalIgnoreCase);
        }

        private static bool NeedsChromaKeyTransparencyCleanup(string key)
        {
            return string.Equals(key, "amuletHealSheet", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(key, "amuletShardSprite", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(key, "thompsonHipSprite", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(key, "thompsonAdsSprite", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(key, "thompsonFiringSprite", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(key, "thompsonReloadSheet", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(key, "thompsonWallBuySprite", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(key, "corpseSheet", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(key, "knifeMeleeSheet", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(key, "smpToolSheet", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(key, "smpAmmoSheet", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(key, "smpNpcActivitySheet", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(key, "smpNpcScheduleMarkerSheet", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(key, "smpTownServiceSignSheet", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(key, "smpEnemySheet", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(key, "smpEnemyActionSheet", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(key, "smpDeepWardenBossSheet", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(key, "smpSpellActionSheet", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(key, "smpArcBoltActionSheet", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(key, "smpCurrencySheet", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(key, "smpRelicSheet", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(key, "smpBiomeClueSheet", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(key, "smpProspectSampleSheet", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(key, "smpBlueprintRouteSheet", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(key, "smpWeatherSheet", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(key, "smpBlueprintStudyBoardSheet", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(key, "smpSurvivalUtilitySheet", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(key, "smpPlacedUtilitySheet", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(key, "smpClaimBeaconSheet", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(key, "smpBlueprintLecternSheet", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(key, "smpTravelAnchorSheet", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(key, "smpFieldWorkbenchStationSheet", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(key, "smpGardenPlotSheet", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(key, "smpFieldForgeStationSheet", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(key, "smpFieldGunsmithStationSheet", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(key, "smpFieldScienceFabricatorStationSheet", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(key, "smpFieldArcaneAltarStationSheet", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(key, "smpFieldAmmoPressStationSheet", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(key, "smpFieldMedicalStationSheet", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(key, "smpFieldDressingActionSheet", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(key, "smpCampUtilityActionSheet", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(key, "smpBarricadeBuildActionSheet", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(key, "smpStorageCrateActionSheet", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(key, "smpCampLanternGlowSheet", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(key, "smpWaypointFlagBeaconSheet", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(key, "smpFieldBedrollRestSheet", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(key, "smpCookPotActionSheet", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(key, "smpWaterPurifierActionSheet", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(key, "smpRepairBenchActionSheet", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(key, "smpCoordinateTravelActionSheet", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(key, "smpBlueprintReadActionSheet", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(key, "smpCraftingStationActionSheet", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(key, "smpCraftingStationRequirementSheet", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(key, "smpCraftQualityBadgeSheet", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(key, "smpCampStatusBadgeSheet", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(key, "smpAttributeShrineSheet", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(key, "smpTownCivicSheet", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(key, "smpDiscoveryMarkerSheet", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(key, "smpDeepDiscoverySheet", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(key, "smpServerMeshSheet", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(key, "smpBlueprintArchiveSheet", StringComparison.OrdinalIgnoreCase);
        }

        internal static bool IsPadGlyph(string key)
        {
            switch(key) {
                case "input_controller_a": case "input_controller_b": case "input_controller_x":
                case "input_controller_y": case "input_controller_lt": case "input_controller_rt":
                    return true;
            }
            return false;
        }

        private static bool NeedsLightBackgroundTransparencyCleanup(string key)
        {
            return IsPadGlyph(key) || string.Equals(key, "amuletShardSprite", StringComparison.OrdinalIgnoreCase);
        }

        private static void ClearConnectedLightBackground(Bitmap bitmap, bool warmMatte = false)
        {
            if (bitmap == null || bitmap.Width <= 0 || bitmap.Height <= 0) return;
            int width = bitmap.Width;
            int height = bitmap.Height;
            Rectangle rect = new Rectangle(0, 0, width, height);
            BitmapData data = null;
            try
            {
                data = bitmap.LockBits(rect, ImageLockMode.ReadWrite, PixelFormat.Format32bppPArgb);
                int stridePixels = Math.Abs(data.Stride) / 4;
                int[] pixels = new int[stridePixels * height];
                for (int y = 0; y < height; y++)
                {
                    IntPtr source = data.Stride >= 0
                        ? IntPtr.Add(data.Scan0, y * data.Stride)
                        : IntPtr.Add(data.Scan0, (height - 1 - y) * -data.Stride);
                    Marshal.Copy(source, pixels, y * stridePixels, width);
                }

                bool[] visited = new bool[width * height];
                int[] queue = new int[width * height];
                int head = 0;
                int tail = 0;
                Action<int, int> enqueue = delegate(int x, int y)
                {
                    if (x < 0 || y < 0 || x >= width || y >= height) return;
                    int compact = y * width + x;
                    if (visited[compact]) return;
                    int argb = pixels[y * stridePixels + x];
                    // The View button has an amber glow baked onto the pale checker.
                    bool rim = warmMatte && ((argb >> 16) & 255) >= 210 &&
                        ((argb >> 8) & 255) >= 150 && (argb & 255) >= 95;
                    if (!rim && !IsLightBackgroundPixel(argb)) return;
                    visited[compact] = true;
                    queue[tail++] = compact;
                };

                for (int x = 0; x < width; x++)
                {
                    enqueue(x, 0);
                    enqueue(x, height - 1);
                }
                for (int y = 1; y < height - 1; y++)
                {
                    enqueue(0, y);
                    enqueue(width - 1, y);
                }

                while (head < tail)
                {
                    int compact = queue[head++];
                    int x = compact % width;
                    int y = compact / width;
                    pixels[y * stridePixels + x] = 0;
                    enqueue(x + 1, y);
                    enqueue(x - 1, y);
                    enqueue(x, y + 1);
                    enqueue(x, y - 1);
                }

                DespillChromaFringe(pixels, stridePixels, width, height);

                for (int y = 0; y < height; y++)
                {
                    IntPtr target = data.Stride >= 0
                        ? IntPtr.Add(data.Scan0, y * data.Stride)
                        : IntPtr.Add(data.Scan0, (height - 1 - y) * -data.Stride);
                    Marshal.Copy(pixels, y * stridePixels, target, width);
                }
            }
            catch
            {
            }
            finally
            {
                if (data != null) bitmap.UnlockBits(data);
            }
        }

        private static bool IsLightBackgroundPixel(int argb)
        {
            int a = (argb >> 24) & 255;
            if (a < 20) return true;
            int r = (argb >> 16) & 255;
            int g = (argb >> 8) & 255;
            int b = argb & 255;
            int max = Math.Max(r, Math.Max(g, b));
            int min = Math.Min(r, Math.Min(g, b));
            if (a > 190 && r >= 218 && g >= 218 && b >= 218 && max - min <= 54) return true;
            if (a > 190 && r >= 224 && g >= 232 && b >= 218 && max - min <= 66) return true;
            return false;
        }

        internal static void ClearConnectedChromaBackground(Bitmap bitmap, bool despill = false)
        {
            if (bitmap == null || bitmap.Width <= 0 || bitmap.Height <= 0) return;
            int width = bitmap.Width;
            int height = bitmap.Height;
            Rectangle rect = new Rectangle(0, 0, width, height);
            BitmapData data = null;
            try
            {
                data = bitmap.LockBits(rect, ImageLockMode.ReadWrite, PixelFormat.Format32bppPArgb);
                int stridePixels = Math.Abs(data.Stride) / 4;
                int[] pixels = new int[stridePixels * height];
                for (int y = 0; y < height; y++)
                {
                    IntPtr source = data.Stride >= 0
                        ? IntPtr.Add(data.Scan0, y * data.Stride)
                        : IntPtr.Add(data.Scan0, (height - 1 - y) * -data.Stride);
                    Marshal.Copy(source, pixels, y * stridePixels, width);
                }

                bool[] visited = new bool[width * height];
                int[] queue = new int[width * height];
                int head = 0;
                int tail = 0;
                Action<int, int> enqueue = delegate(int x, int y)
                {
                    if (x < 0 || y < 0 || x >= width || y >= height) return;
                    int compact = y * width + x;
                    if (visited[compact]) return;
                    int argb = pixels[y * stridePixels + x];
                    if (!IsChromaKeyPixel(argb)) return;
                    visited[compact] = true;
                    queue[tail++] = compact;
                };

                for (int x = 0; x < width; x++)
                {
                    enqueue(x, 0);
                    enqueue(x, height - 1);
                }
                for (int y = 1; y < height - 1; y++)
                {
                    enqueue(0, y);
                    enqueue(width - 1, y);
                }

                while (head < tail)
                {
                    int compact = queue[head++];
                    int x = compact % width;
                    int y = compact / width;
                    pixels[y * stridePixels + x] = 0;
                    enqueue(x + 1, y);
                    enqueue(x - 1, y);
                    enqueue(x, y + 1);
                    enqueue(x, y - 1);
                }

                if (despill)
                {
                    // This action atlas uses green only as a key, including enclosed gaps.
                    for (int i = 0; i < pixels.Length; i++)
                    {
                        int r = (pixels[i] >> 16) & 255, green = (pixels[i] >> 8) & 255, b = pixels[i] & 255;
                        if (green > 150 && green - r > 65 && green - b > 45) pixels[i] = 0;
                    }
                    DespillChromaFringe(pixels, stridePixels, width, height);
                    DespillChromaFringe(pixels, stridePixels, width, height);
                }

                for (int y = 0; y < height; y++)
                {
                    IntPtr target = data.Stride >= 0
                        ? IntPtr.Add(data.Scan0, y * data.Stride)
                        : IntPtr.Add(data.Scan0, (height - 1 - y) * -data.Stride);
                    Marshal.Copy(pixels, y * stridePixels, target, width);
                }
            }
            catch
            {
            }
            finally
            {
                if (data != null) bitmap.UnlockBits(data);
            }
        }

        private static bool IsChromaKeyPixel(int argb)
        {
            int a = (argb >> 24) & 255;
            if (a < 20) return true;
            int r = (argb >> 16) & 255;
            int g = (argb >> 8) & 255;
            int b = argb & 255;
            if (a > 120 && g > 150 && g - r > 65 && g - b > 45) return true;
            if (a > 120 && r > 155 && b > 145 && g < 120 && r - g > 55 && b - g > 45) return true;
            return false;
        }

        private static void DespillChromaFringe(int[] pixels, int stridePixels, int width, int height)
        {
            int[] adjusted = null;
            for (int y = 0; y < height; y++)
            {
                int row = y * stridePixels;
                for (int x = 0; x < width; x++)
                {
                    int argb = pixels[row + x];
                    int a = (argb >> 24) & 255;
                    if (a <= 20) continue;
                    if (!HasTransparentNeighbor(pixels, stridePixels, width, height, x, y)) continue;

                    int r = (argb >> 16) & 255;
                    int g = (argb >> 8) & 255;
                    int b = argb & 255;
                    if (g <= 74 || g - r <= 18 || g - b <= 16) continue;

                    if (adjusted == null)
                    {
                        adjusted = new int[pixels.Length];
                        Array.Copy(pixels, adjusted, pixels.Length);
                    }

                    if (g > 112 && g - r > 34 && g - b > 28)
                    {
                        adjusted[row + x] = 0;
                    }
                    else
                    {
                        int softenedGreen = Math.Min(g, Math.Max(r, b) + 6);
                        adjusted[row + x] = (a << 24) | (r << 16) | (softenedGreen << 8) | b;
                    }
                }
            }
            if (adjusted != null) Array.Copy(adjusted, pixels, pixels.Length);
        }

        private static bool HasTransparentNeighbor(int[] pixels, int stridePixels, int width, int height, int x, int y)
        {
            int left = Math.Max(0, x - 1);
            int right = Math.Min(width - 1, x + 1);
            int top = Math.Max(0, y - 1);
            int bottom = Math.Min(height - 1, y + 1);
            for (int ny = top; ny <= bottom; ny++)
            {
                int row = ny * stridePixels;
                for (int nx = left; nx <= right; nx++)
                {
                    if (nx == x && ny == y) continue;
                    if (((pixels[row + nx] >> 24) & 255) <= 20) return true;
                }
            }
            return false;
        }

        private static Bitmap CompactOpaqueBitmap(Bitmap bitmap, int maxSide, int padding)
        {
            if (bitmap == null || bitmap.Width <= 0 || bitmap.Height <= 0) return bitmap;
            Rectangle bounds = OpaqueBounds(bitmap, padding);
            if (bounds == Rectangle.Empty) return bitmap;
            int longest = Math.Max(bounds.Width, bounds.Height);
            double scale = longest > maxSide ? maxSide / (double)longest : 1.0;
            int targetW = Math.Max(1, (int)Math.Round(bounds.Width * scale));
            int targetH = Math.Max(1, (int)Math.Round(bounds.Height * scale));
            if (bounds.X == 0 && bounds.Y == 0 && bounds.Width == bitmap.Width && bounds.Height == bitmap.Height && Math.Abs(scale - 1.0) < 0.001) return bitmap;

            Bitmap compact = new Bitmap(targetW, targetH, PixelFormat.Format32bppPArgb);
            using (Graphics g = Graphics.FromImage(compact))
            {
                g.Clear(Color.Transparent);
                g.CompositingMode = CompositingMode.SourceCopy;
                g.InterpolationMode = scale < 0.999 ? InterpolationMode.HighQualityBicubic : InterpolationMode.NearestNeighbor;
                g.DrawImage(bitmap, new Rectangle(0, 0, targetW, targetH), bounds, GraphicsUnit.Pixel);
            }
            return compact;
        }

        internal static Rectangle OpaqueBounds(Bitmap bitmap, int padding, int minimumCoverage = 1)
        {
            int width = bitmap.Width;
            int height = bitmap.Height;
            Rectangle rect = new Rectangle(0, 0, width, height);
            BitmapData data = null;
            try
            {
                data = bitmap.LockBits(rect, ImageLockMode.ReadOnly, PixelFormat.Format32bppPArgb);
                int stridePixels = Math.Abs(data.Stride) / 4;
                int[] pixels = new int[stridePixels * height];
                for (int y = 0; y < height; y++)
                {
                    IntPtr source = data.Stride >= 0
                        ? IntPtr.Add(data.Scan0, y * data.Stride)
                        : IntPtr.Add(data.Scan0, (height - 1 - y) * -data.Stride);
                    Marshal.Copy(source, pixels, y * stridePixels, width);
                }

                int left = width;
                int top = height;
                int right = -1;
                int bottom = -1;
                // Ignore isolated flecks outside the prompt rim when fitting a small atlas cell.
                int[] column = minimumCoverage > 1 ? new int[width] : null;
                for (int y = 0; y < height; y++)
                {
                    int row = y * stridePixels;
                    int count = 0;
                    for (int x = 0; x < width; x++)
                    {
                        if (((pixels[row + x] >> 24) & 255) <= 24) continue;
                        count++;
                        if (column == null || ++column[x] == minimumCoverage)
                        {
                            if (x < left) left = x;
                            if (x > right) right = x;
                        }
                    }
                    if (count < minimumCoverage) continue;
                    if (y < top) top = y;
                    bottom = y;
                }
                if (right < left || bottom < top) return Rectangle.Empty;
                left = Math.Max(0, left - padding);
                top = Math.Max(0, top - padding);
                right = Math.Min(width - 1, right + padding);
                bottom = Math.Min(height - 1, bottom + padding);
                return Rectangle.FromLTRB(left, top, right + 1, bottom + 1);
            }
            catch
            {
                return Rectangle.Empty;
            }
            finally
            {
                if (data != null) bitmap.UnlockBits(data);
            }
        }

        public void Dispose()
        {
            if (disposed) return;
            CheckOwner();
            disposed = true;
            Revision++;
            ClearSmpFrames();
            if (Directions != null) Directions.Dispose();
            if (smpHeldAttributes != null) { smpHeldAttributes.Dispose(); smpHeldAttributes = null; }
            worldFrameBounds.Clear();
            enemyFrameBounds.Clear();
            foreach (Bitmap image in images.Values) image.Dispose();
            images.Clear();
            imagePaths.Clear();
            failedImages.Clear();
            uiLastUse.Clear();
            smpNpcSources = null;
            textureAtlasPixels = null;
            textureAtlasWidth = 0;
            textureAtlasHeight = 0;
            textureAtlasCells = null;
            textureAtlasCellX = null;
            textureAtlasCellY = null;
            textureAtlasCellW = null;
            textureAtlasCellH = null;
        }

        public bool Has(string key)
        {
            return this[key] != null;
        }

        internal void RegisterBoxArt(NativeContent bank)
        {
            foreach (string key in new[] { "weaponSheet", "weaponAdsSheet" })
            {
                imagePaths["box_" + key] = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, bank.Assets[key]);
                if (this["box_" + key] == null) throw new InvalidDataException("Missing box art: " + key);
            }
        }

        public void SetImage(string key, Bitmap image)
        {
            CheckOwner();
            if (string.IsNullOrWhiteSpace(key) || image == null) return;
            worldFrameBounds.Clear();
            enemyFrameBounds.Clear();
            if (key.StartsWith("smp", StringComparison.Ordinal) || key == "weaponSheet" || key == "weaponAdsSheet") { ClearSmpFrames(); smpNpcSources = null; }
            Bitmap old;
            if (images.TryGetValue(key, out old) && old != null && !object.ReferenceEquals(old, image))
            {
                old.Dispose();
            }
            images[key] = image;
            // Explicitly supplied images are owned, not reloadable UI cache entries.
            imagePaths.Remove(key);
            failedImages.Remove(key);
            uiLastUse.Remove(key);
            // Callers must retire all captures borrowing this image before mutating its pixels.
            ShooterCanvas.NoteChanged(image);
            Revision++;
            if (string.Equals(key, "textureAtlas", StringComparison.OrdinalIgnoreCase))
            {
                CacheTextureAtlas();
            }
        }

        public RectangleF TextureAtlasRect(int index)
        {
            Bitmap atlas = this["textureAtlas"];
            if (atlas == null) return RectangleF.Empty;
            Rectangle cell = TextureAtlasCell(index);
            if (cell == Rectangle.Empty) return RectangleF.Empty;
            return new RectangleF(cell.X, cell.Y, cell.Width, cell.Height);
        }

        public int SampleAtlasTiledArgb(int texIndex, double worldX, double worldY, double scale)
        {
            if (textureAtlasPixels == null || textureAtlasWidth <= 0 || textureAtlasHeight <= 0) return 0;
            if (textureAtlasCellX == null || textureAtlasCellX.Length == 0) return 0;
            int safe = texIndex < 0 ? 0 : texIndex >= textureAtlasCellX.Length ? textureAtlasCellX.Length - 1 : texIndex;
            int w = textureAtlasCellW[safe];
            int h = textureAtlasCellH[safe];
            if (w <= 0 || h <= 0) return 0;
            int sx = textureAtlasCellX[safe] + PositiveMod((int)Math.Floor(worldX * w * scale), w);
            int sy = textureAtlasCellY[safe] + PositiveMod((int)Math.Floor(worldY * h * scale), h);
            return textureAtlasPixels[sy * textureAtlasWidth + sx];
        }

        private Rectangle TextureAtlasCell(int index)
        {
            if (textureAtlasCells != null && textureAtlasCells.Length > 0)
            {
                int safe = Math.Max(0, Math.Min(textureAtlasCells.Length - 1, index));
                if (textureAtlasCellX != null && textureAtlasCellW != null && safe < textureAtlasCellX.Length)
                {
                    return new Rectangle(textureAtlasCellX[safe], textureAtlasCellY[safe], textureAtlasCellW[safe], textureAtlasCellH[safe]);
                }
                return textureAtlasCells[safe];
            }
            Bitmap atlas = this["textureAtlas"];
            if (atlas == null) return Rectangle.Empty;
            float cellW = atlas.Width / 4f;
            float cellH = atlas.Height / 12f;
            int col = Math.Max(0, index) % 4;
            int row = Math.Max(0, index) / 4;
            return Rectangle.Round(new RectangleF(col * cellW, row * cellH, cellW, cellH));
        }

        public Color SampleAtlasColor(int texIndex, double u, double v)
        {
            if (textureAtlasPixels == null || textureAtlasWidth <= 0 || textureAtlasHeight <= 0) return Color.Empty;
            RectangleF rect = TextureAtlasRect(texIndex);
            if (rect == RectangleF.Empty || rect.X >= textureAtlasWidth || rect.Y >= textureAtlasHeight) return Color.Empty;
            int rw = Math.Max(1, Math.Min((int)rect.Width, textureAtlasWidth - (int)rect.X));
            int rh = Math.Max(1, Math.Min((int)rect.Height, textureAtlasHeight - (int)rect.Y));
            int sx = (int)rect.X + PositiveMod((int)Math.Floor(u), rw);
            int sy = (int)rect.Y + PositiveMod((int)Math.Floor(v), rh);
            sx = Math.Max(0, Math.Min(textureAtlasWidth - 1, sx));
            sy = Math.Max(0, Math.Min(textureAtlasHeight - 1, sy));
            return Color.FromArgb(textureAtlasPixels[sy * textureAtlasWidth + sx]);
        }

        public void DrawAtlasStrip(Graphics g, int texIndex, float textureU, Rectangle dest, float alpha)
        {
            Bitmap atlas = this["textureAtlas"];
            if (atlas == null || dest.Width <= 0 || dest.Height <= 0) return;
            if (textureAtlasCellX != null && textureAtlasCellX.Length > 0)
            {
                int safe = texIndex < 0 ? 0 : texIndex >= textureAtlasCellX.Length ? textureAtlasCellX.Length - 1 : texIndex;
                int cellW = Math.Max(1, textureAtlasCellW[safe]);
                int cellH = Math.Max(1, textureAtlasCellH[safe]);
                int stripSourceX = textureAtlasCellX[safe] + (int)Math.Max(0, Math.Min(cellW - 1, textureU * cellW));
                int stripSourceY = textureAtlasCellY[safe];
                if (alpha >= 0.99f)
                {
                    g.DrawImage(atlas, dest, stripSourceX, stripSourceY, 1, cellH, GraphicsUnit.Pixel);
                    return;
                }
                using (ImageAttributesScope scope = new ImageAttributesScope(alpha))
                {
                    g.DrawImage(atlas, dest, stripSourceX, stripSourceY, 1, cellH, GraphicsUnit.Pixel, scope.Attributes);
                }
                return;
            }
            RectangleF rect = TextureAtlasRect(texIndex);
            if (rect == RectangleF.Empty) return;
            int sx = (int)Math.Max(rect.X, Math.Min(rect.Right - 1, rect.X + textureU * rect.Width));
            if (alpha >= 0.99f)
            {
                g.DrawImage(atlas, dest, sx, (int)rect.Y, 1, (int)rect.Height, GraphicsUnit.Pixel);
                return;
            }
            using (ImageAttributesScope scope = new ImageAttributesScope(alpha))
            {
                g.DrawImage(atlas, dest, sx, (int)rect.Y, 1, (int)rect.Height, GraphicsUnit.Pixel, scope.Attributes);
            }
        }

        public void DrawAtlasStrip(ShooterCanvas g, int texIndex, float textureU, Rectangle dest, float alpha)
        {
            if (!g.Recording) { DrawAtlasStrip((Graphics)g, texIndex, textureU, dest, alpha); return; }
            Bitmap atlas = this["textureAtlas"];
            if (atlas == null || dest.Width <= 0 || dest.Height <= 0) return;
            RectangleF source;
            if (textureAtlasCellX != null && textureAtlasCellX.Length > 0)
            {
                int safe = texIndex < 0 ? 0 : texIndex >= textureAtlasCellX.Length ? textureAtlasCellX.Length - 1 : texIndex;
                int cellW = Math.Max(1, textureAtlasCellW[safe]);
                int cellH = Math.Max(1, textureAtlasCellH[safe]);
                int sx = textureAtlasCellX[safe] + (int)Math.Max(0, Math.Min(cellW - 1, textureU * cellW));
                source = new RectangleF(sx, textureAtlasCellY[safe], 1, cellH);
            }
            else
            {
                RectangleF rect = TextureAtlasRect(texIndex);
                if (rect == RectangleF.Empty) return;
                int sx = (int)Math.Max(rect.X, Math.Min(rect.Right - 1, rect.X + textureU * rect.Width));
                source = new RectangleF(sx, (int)rect.Y, 1, (int)rect.Height);
            }
            g.DrawImageAlpha(atlas, dest, source, alpha >= 0.99f ? 1f : Math.Max(0f, Math.Min(1f, alpha)));
        }

        private Bitmap SmpFrameBitmap(string key, Bitmap image, Rectangle source, RectangleF dest)
        {
            int edge = 32;
            double needed = Math.Max(dest.Width, dest.Height);
            while (edge < needed && edge < Math.Max(source.Width, source.Height)) edge *= 2;
            string id = key + ":" + source.X + ":" + source.Y + ":" + source.Width + ":" + source.Height + ":" + edge;
            Bitmap cached;
            if (smpFrameCache.TryGetValue(id, out cached))
            {
                LinkedListNode<string> node = smpFrameNodes[id];
                smpFrameUse.Remove(node);
                smpFrameUse.AddLast(node);
                return cached;
            }
            double scale = Math.Min(1.0, edge / (double)Math.Max(source.Width, source.Height));
            int w = Math.Max(1, (int)Math.Ceiling(source.Width * scale)), h = Math.Max(1, (int)Math.Ceiling(source.Height * scale));
            long bytes = w * (long)h * 4;
            // Keep recently displayed frames warm instead of flushing the entire cache.
            while (smpFrameUse.Count > 0 && (smpFrameBytes + bytes > SmpFrameBudgetBytes || smpFrameCache.Count >= SmpFrameLimit))
            {
                string oldest = smpFrameUse.First.Value;
                Bitmap evicted = smpFrameCache[oldest];
                smpFrameBytes -= evicted.Width * (long)evicted.Height * 4;
                smpFrameUse.RemoveFirst();
                smpFrameNodes.Remove(oldest);
                smpFrameCache.Remove(oldest);
                evicted.Dispose();
            }
            cached = new Bitmap(w, h, PixelFormat.Format32bppPArgb);
            // Bilinear filtering must not sample the neighboring atlas cell.
            using (Bitmap isolated = image.Clone(source, PixelFormat.Format32bppPArgb))
            using (Graphics crop = Graphics.FromImage(cached))
            using (ImageAttributes attrs = new ImageAttributes())
            {
                crop.CompositingMode = CompositingMode.SourceCopy;
                crop.InterpolationMode = InterpolationMode.HighQualityBilinear;
                attrs.SetWrapMode(WrapMode.TileFlipXY);
                crop.DrawImage(isolated, new Rectangle(0, 0, w, h), 0, 0, isolated.Width, isolated.Height, GraphicsUnit.Pixel, attrs);
            }
            smpFrameCache[id] = cached;
            smpFrameNodes[id] = smpFrameUse.AddLast(id);
            smpFrameBytes += bytes;
            return cached;
        }

        private void ClearSmpFrames()
        {
            foreach (Bitmap image in smpFrameCache.Values) image.Dispose();
            smpFrameCache.Clear();
            smpFrameNodes.Clear();
            smpFrameUse.Clear();
            smpFrameBytes = 0;
        }

        internal static void SmpFrameCacheSelfTest()
        {
            using (NativeAssets cache = new NativeAssets())
            using (Bitmap source = new Bitmap(64, 32, PixelFormat.Format32bppPArgb))
            {
                using (Graphics g = Graphics.FromImage(source))
                {
                    g.Clear(Color.Red);
                    g.FillRectangle(Brushes.Blue, 32, 0, 32, 32);
                }
                Rectangle cell = new Rectangle(0, 0, 32, 32);
                RectangleF dest = new RectangleF(0, 0, 16, 16);
                Bitmap hot = cache.SmpFrameBitmap("smp-hot", source, cell, dest);
                for (int i = 0; i < 400; i++)
                {
                    if (!object.ReferenceEquals(hot, cache.SmpFrameBitmap("smp-hot", source, cell, dest)))
                        throw new InvalidOperationException("SMP frame cache flushed a hot frame.");
                    cache.SmpFrameBitmap("smp-cold-" + i, source, cell, dest);
                    if (cache.smpFrameCache.Count > SmpFrameLimit || cache.smpFrameBytes > SmpFrameBudgetBytes)
                        throw new InvalidOperationException("SMP frame cache count budget exceeded.");
                }
                if (hot.GetPixel(31, 16).ToArgb() != Color.Red.ToArgb())
                    throw new InvalidOperationException("SMP frame filtering sampled a neighboring atlas cell.");
                cache.ClearSmpFrames();
                using (Bitmap large = new Bitmap(1024, 1024, PixelFormat.Format32bppPArgb))
                {
                    cell = new Rectangle(0, 0, 1024, 1024);
                    dest = new RectangleF(0, 0, 1024, 1024);
                    hot = cache.SmpFrameBitmap("smp-large-hot", large, cell, dest);
                    for (int i = 0; i < 24; i++)
                    {
                        if (!object.ReferenceEquals(hot, cache.SmpFrameBitmap("smp-large-hot", large, cell, dest)))
                            throw new InvalidOperationException("SMP byte-budget eviction flushed a hot frame.");
                        cache.SmpFrameBitmap("smp-large-cold-" + i, large, cell, dest);
                        if (cache.smpFrameBytes > SmpFrameBudgetBytes || cache.smpFrameCache.Count != cache.smpFrameNodes.Count ||
                            cache.smpFrameNodes.Count != cache.smpFrameUse.Count)
                            throw new InvalidOperationException("SMP frame cache byte budget or LRU metadata diverged.");
                    }
                }
                cache.ClearSmpFrames();
                if (cache.smpFrameBytes != 0 || cache.smpFrameNodes.Count != 0 || cache.smpFrameUse.Count != 0)
                    throw new InvalidOperationException("SMP frame cache cleanup retained entries.");
            }
            Console.WriteLine("SMP frame cache: hot-frame retention, count/byte budgets, atlas isolation and cleanup PASS");
        }

        private Rectangle[] smpNpcSources;
        internal Rectangle SmpNpcSource(int frame)
        {
            Bitmap sheet=this["smpNpcWalkSheet"];
            if(sheet==null)return Rectangle.Empty;
            if(smpNpcSources==null) {
                smpNpcSources=new Rectangle[16];
                BitmapData bits=sheet.LockBits(new Rectangle(0,0,sheet.Width,sheet.Height),ImageLockMode.ReadOnly,PixelFormat.Format32bppPArgb);
                try {
                    int[] pixels=new int[sheet.Width*sheet.Height];
                    for(int y=0;y<sheet.Height;y++)Marshal.Copy(IntPtr.Add(bits.Scan0,y*bits.Stride),pixels,y*sheet.Width,sheet.Width);
                    for(int row=0;row<4;row++) {
                        int rowTop=row*sheet.Height/4,rowBottom=(row+1)*sheet.Height/4;
                        int top=rowBottom,bottom=-1;
                        for(int y=rowTop;y<rowBottom;y++)for(int x=0;x<sheet.Width;x++)
                            if((uint)pixels[y*sheet.Width+x]>>24>64){top=Math.Min(top,y);bottom=Math.Max(bottom,y);}
                        if(bottom<top){top=rowTop;bottom=rowBottom-1;}
                        for(int col=0;col<4;col++)smpNpcSources[row*4+col]=new Rectangle(col*sheet.Width/4,top,(col+1)*sheet.Width/4-col*sheet.Width/4,bottom-top+1);
                    }
                } finally {sheet.UnlockBits(bits);}
            }
            return smpNpcSources[Math.Max(0,Math.Min(15,frame))];
        }
        internal void DrawSmpNpc(Graphics g,int frame,float center,float feet,float height)
        {
            Rectangle source=SmpNpcSource(frame);if(source.IsEmpty)return;
            float width=height*source.Width/source.Height;
            RectangleF dest=new RectangleF(center-width*.5f,feet-height,width,height);
            Bitmap image=SmpFrameBitmap("smpNpcWalkSheet",this["smpNpcWalkSheet"],source,dest);
            g.DrawImage(image,Rectangle.Round(dest),0,0,image.Width,image.Height,GraphicsUnit.Pixel);
        }

        internal Rectangle WorldFrameBounds(Bitmap image, Rectangle source)
        {
            if (image == null || source.Width <= 0 || source.Height <= 0) return Rectangle.Empty;
            source.Intersect(new Rectangle(0, 0, image.Width, image.Height));
            if (source.IsEmpty) return Rectangle.Empty;
            Dictionary<Rectangle, Rectangle> cells;
            if (!worldFrameBounds.TryGetValue(image, out cells)) {
                cells = new Dictionary<Rectangle, Rectangle>(); worldFrameBounds.Add(image, cells);
            }
            Rectangle bounds;
            if (cells.TryGetValue(source, out bounds)) return bounds;
            int left = source.Width, top = source.Height, right = -1, bottom = -1;
            BitmapData data = image.LockBits(source, ImageLockMode.ReadOnly, PixelFormat.Format32bppPArgb);
            try {
                int[] line = new int[source.Width];
                for (int y = 0; y < source.Height; y++) {
                    Marshal.Copy(IntPtr.Add(data.Scan0, y * data.Stride), line, 0, line.Length);
                    for (int x = 0; x < line.Length; x++) if ((uint)line[x] >> 24 > 64) {
                        left = Math.Min(left, x); right = Math.Max(right, x);
                        top = Math.Min(top, y); bottom = Math.Max(bottom, y);
                    }
                }
            } finally { image.UnlockBits(data); }
            bounds = right < left ? Rectangle.Empty : new Rectangle(source.X + left, source.Y + top, right - left + 1, bottom - top + 1);
            cells.Add(source, bounds);
            return bounds;
        }

        internal Rectangle EnemyFrameBounds(Bitmap image, Rectangle source)
        {
            Rectangle opaque = WorldFrameBounds(image, source);
            if (opaque.IsEmpty) return opaque;
            Dictionary<Rectangle, Rectangle> cells;
            if (!enemyFrameBounds.TryGetValue(image, out cells)) {
                cells = new Dictionary<Rectangle, Rectangle>(); enemyFrameBounds.Add(image, cells);
            }
            Rectangle result;
            if (cells.TryGetValue(source, out result)) return result;
            // Some authored rows have a detached strip of the preceding pose.
            // Keep the largest vertically connected body band, not that strip.
            BitmapData data = image.LockBits(opaque, ImageLockMode.ReadOnly, PixelFormat.Format32bppPArgb);
            result = opaque;
            try {
                int[] line = new int[opaque.Width];
                int start = 0, end = 0, left = opaque.Width, right = -1, pixels = 0, best = 0, blanks = 0;
                int gap = Math.Max(2, Math.Min(12, source.Height / 40));
                for (int y = 0; y <= opaque.Height; y++) {
                    int count = 0, rowLeft = opaque.Width, rowRight = -1;
                    if (y < opaque.Height) {
                        Marshal.Copy(IntPtr.Add(data.Scan0, y * data.Stride), line, 0, line.Length);
                        for (int x = 0; x < line.Length; x++) if ((uint)line[x] >> 24 > 64) {
                            count++; rowLeft = Math.Min(rowLeft, x); rowRight = x;
                        }
                    }
                    if (count > 0) {
                        if (pixels == 0) start = y;
                        end = y; blanks = 0;
                        pixels += count; left = Math.Min(left, rowLeft); right = Math.Max(right, rowRight);
                    } else if (pixels > 0 && (++blanks > gap || y == opaque.Height)) {
                        if (pixels > best) {
                            best = pixels;
                            result = new Rectangle(opaque.X + left, opaque.Y + start, right - left + 1, end - start + 1);
                        }
                        pixels = 0; left = opaque.Width; right = -1; blanks = 0;
                    }
                }
            } finally { image.UnlockBits(data); }
            cells.Add(source, result);
            return result;
        }

        internal Rectangle FrameSource(string key, int frame, int columns, int rows)
        {
            Bitmap image = this[key];
            if (image == null || columns <= 0 || rows <= 0) return Rectangle.Empty;
            int safeFrame = Math.Max(0, Math.Min(columns * rows - 1, frame));
            int col = safeFrame % columns;
            int row = safeFrame / columns;
            Rectangle src = Rectangle.FromLTRB(col * image.Width / columns, row * image.Height / rows,
                (col + 1) * image.Width / columns, (row + 1) * image.Height / rows);
            if (key == "smpEnemyActionSheet")
            {
                // Authored row gutters in this AI source are not equidistant.
                double[] edges = { 0.0, 0.259, 0.513, 0.752, 1.0 };
                int top = (int)Math.Round(image.Height * edges[row]);
                int bottom = (int)Math.Round(image.Height * edges[row + 1]);
                src = Rectangle.FromLTRB(col * image.Width / 4, top, (col + 1) * image.Width / 4, bottom);
            }
            else if (key == "smpAdvancedHeldSheet" && columns == 4 && rows == 4)
            {
                // Split this authored 1254px sheet at its actual empty gutters.
                // Equal quarters include the preceding row's clipped forearms.
                double[] edges = { 0.0, 315.0 / 1254, 627.0 / 1254, 941.0 / 1254, 1.0 };
                src = Rectangle.FromLTRB(src.Left, (int)Math.Round(image.Height * edges[row]),
                    src.Right, (int)Math.Round(image.Height * edges[row + 1]));
            }
            return src;
        }

        internal RectangleF GroundedFrameDestination(string key, int frame, int columns, int rows, float center, float feet, float height)
        {
            Rectangle source = WorldFrameBounds(this[key], FrameSource(key, frame, columns, rows));
            if (source.IsEmpty || height < 1 || float.IsNaN(height) || float.IsInfinity(height)) return RectangleF.Empty;
            float width = height * source.Width / source.Height;
            return new RectangleF(center - width * .5f, feet - height, width, height);
        }

        internal void DrawGroundedFrame(Graphics g, string key, int frame, int columns, int rows, float center, float feet, float height, float alpha)
        {
            Bitmap image = this[key];
            Rectangle source = WorldFrameBounds(image, FrameSource(key, frame, columns, rows));
            RectangleF dest = GroundedFrameDestination(key, frame, columns, rows, center, feet, height);
            if (source.IsEmpty || dest.IsEmpty) return;
            DrawFrameImage(g, key, image, source, dest, alpha);
        }

        internal void DrawGroundedFrame(ShooterCanvas g, string key, int frame, int columns, int rows, float center, float feet, float height, float alpha)
        {
            if (!g.Recording) { DrawGroundedFrame((Graphics)g, key, frame, columns, rows, center, feet, height, alpha); return; }
            Bitmap image = this[key];
            Rectangle source = WorldFrameBounds(image, FrameSource(key, frame, columns, rows));
            RectangleF dest = GroundedFrameDestination(key, frame, columns, rows, center, feet, height);
            if (!source.IsEmpty && !dest.IsEmpty) g.DrawImageAlpha(image, dest, source, alpha, true);
        }

        public void DrawFrame(Graphics g, string key, int frame, int columns, int rows, RectangleF dest, float alpha)
        {
            Bitmap image = this[key];
            Rectangle src = FrameSource(key, frame, columns, rows);
            if (image == null || src.IsEmpty) return;
            DrawFrameImage(g, key, image, src, dest, alpha);
        }

        internal void DrawSmpHeldImage(Graphics g, string key, Rectangle source, RectangleF dest, Size viewport = default(Size))
        {
            Bitmap image = this[key];
            if (g == null || image == null || source.IsEmpty || dest.Width <= 0 || dest.Height <= 0) return;
            source.Intersect(new Rectangle(0, 0, image.Width, image.Height));
            if (source.IsEmpty) return;
            Rectangle target = Rectangle.Round(dest);
            if (target.Width <= 0 || target.Height <= 0) return;
            Rectangle visible = Rectangle.Intersect(target, Rectangle.Round(g.VisibleClipBounds));
            if (viewport.Width > 0 && viewport.Height > 0)
                visible.Intersect(new Rectangle(Point.Empty, viewport));
            if (visible.IsEmpty) return;
            // Isolate even the shared bunker atlas before filtering. SMP's
            // viewmodel must never borrow pixels from an adjacent pose.
            Bitmap isolated = SmpFrameBitmap("smpHeld:" + key, image, source, dest);
            if (smpHeldAttributes == null) {
                smpHeldAttributes = new ImageAttributes();
                smpHeldAttributes.SetWrapMode(WrapMode.TileFlipXY);
            }
            // Forearms intentionally continue beyond the screen. Do not resample
            // that invisible part of a large viewmodel on GDI's compatibility path.
            float sx = (visible.Left - target.Left) * isolated.Width / (float)target.Width;
            float sy = (visible.Top - target.Top) * isolated.Height / (float)target.Height;
            float sw = visible.Width * isolated.Width / (float)target.Width;
            float sh = visible.Height * isolated.Height / (float)target.Height;
            g.DrawImage(isolated, visible, sx, sy, sw, sh, GraphicsUnit.Pixel, smpHeldAttributes);
        }

        private void DrawFrameImage(Graphics g, string key, Bitmap image, Rectangle src, RectangleF dest, float alpha)
        {
            if (key.StartsWith("smp", StringComparison.Ordinal) && dest.Width > 0 && dest.Height > 0)
            {
                image = SmpFrameBitmap(key, image, src, dest);
                src = new Rectangle(0, 0, image.Width, image.Height);
            }
            if (alpha >= 0.99f)
            {
                g.DrawImage(image, Rectangle.Round(dest), src.X, src.Y, src.Width, src.Height, GraphicsUnit.Pixel);
                return;
            }
            using (ImageAttributesScope scope = new ImageAttributesScope(alpha))
            {
                g.DrawImage(image, Rectangle.Round(dest), src.X, src.Y, src.Width, src.Height, GraphicsUnit.Pixel, scope.Attributes);
            }
        }

        public void DrawHorizontalFrame(Graphics g, string key, int frame, int count, RectangleF dest, float alpha)
        {
            Bitmap image = this[key];
            if (image == null || count <= 0) return;
            int safeFrame = Math.Max(0, Math.Min(count - 1, frame));
            int sw = image.Width / count;
            Rectangle src = new Rectangle(safeFrame * sw, 0, sw, image.Height);
            if (alpha >= 0.99f)
            {
                g.DrawImage(image, Rectangle.Round(dest), src.X, src.Y, src.Width, src.Height, GraphicsUnit.Pixel);
                return;
            }
            using (ImageAttributesScope scope = new ImageAttributesScope(alpha))
            {
                g.DrawImage(image, Rectangle.Round(dest), src.X, src.Y, src.Width, src.Height, GraphicsUnit.Pixel, scope.Attributes);
            }
        }

        public void DrawHorizontalFrame(ShooterCanvas g, string key, int frame, int count, RectangleF dest, float alpha)
        {
            if (!g.Recording) { DrawHorizontalFrame((Graphics)g, key, frame, count, dest, alpha); return; }
            Bitmap image = this[key];
            if (image == null || count <= 0) return;
            int safeFrame = Math.Max(0, Math.Min(count - 1, frame));
            int sw = image.Width / count;
            Rectangle source = new Rectangle(safeFrame * sw, 0, sw, image.Height);
            g.DrawImageAlpha(image, Rectangle.Round(dest), source, alpha >= 0.99f ? 1f : Math.Max(0f, Math.Min(1f, alpha)));
        }

        public void DrawHorizontalFrameStrip(Graphics g, string key, int frame, int count, double localU, Rectangle dest, float alpha)
        {
            Bitmap image = this[key];
            if (image == null || count <= 0 || dest.Width <= 0 || dest.Height <= 0) return;
            int safeFrame = Math.Max(0, Math.Min(count - 1, frame));
            int sw = Math.Max(1, image.Width / count);
            localU = Math.Max(0.0, Math.Min(0.999, localU));
            int sx = safeFrame * sw + Math.Max(0, Math.Min(sw - 1, (int)Math.Floor(localU * sw)));
            if (alpha >= 0.99f)
            {
                g.DrawImage(image, dest, sx, 0, 1, image.Height, GraphicsUnit.Pixel);
                return;
            }
            using (ImageAttributesScope scope = new ImageAttributesScope(alpha))
            {
                g.DrawImage(image, dest, sx, 0, 1, image.Height, GraphicsUnit.Pixel, scope.Attributes);
            }
        }

        internal void CacheTextureAtlas()
        {
            Bitmap atlas = this["textureAtlas"];
            if (atlas == null || atlas.Width <= 0 || atlas.Height <= 0) return;
            using (Bitmap clone = new Bitmap(atlas.Width, atlas.Height, PixelFormat.Format32bppArgb))
            {
                using (Graphics g = Graphics.FromImage(clone))
                {
                    g.InterpolationMode = InterpolationMode.NearestNeighbor;
                    g.DrawImageUnscaled(atlas, 0, 0);
                }
                Rectangle rect = new Rectangle(0, 0, clone.Width, clone.Height);
                BitmapData data = null;
                try
                {
                    data = clone.LockBits(rect, ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
                    textureAtlasWidth = clone.Width;
                    textureAtlasHeight = clone.Height;
                    textureAtlasPixels = new int[textureAtlasWidth * textureAtlasHeight];
                    textureAtlasCells = new Rectangle[48];
                    textureAtlasCellX = new int[textureAtlasCells.Length];
                    textureAtlasCellY = new int[textureAtlasCells.Length];
                    textureAtlasCellW = new int[textureAtlasCells.Length];
                    textureAtlasCellH = new int[textureAtlasCells.Length];
                    int cellW = Math.Max(1, textureAtlasWidth / 4);
                    int cellH = Math.Max(1, textureAtlasHeight / 12);
                    for (int i = 0; i < textureAtlasCells.Length; i++)
                    {
                        int col = i % 4;
                        int row = i / 4;
                        Rectangle cell = new Rectangle(col * cellW, row * cellH, Math.Min(cellW, textureAtlasWidth - col * cellW), Math.Min(cellH, textureAtlasHeight - row * cellH));
                        textureAtlasCells[i] = cell;
                        textureAtlasCellX[i] = cell.X;
                        textureAtlasCellY[i] = cell.Y;
                        textureAtlasCellW[i] = cell.Width;
                        textureAtlasCellH[i] = cell.Height;
                    }
                    for (int y = 0; y < textureAtlasHeight; y++)
                    {
                        IntPtr source = data.Stride >= 0
                            ? IntPtr.Add(data.Scan0, y * data.Stride)
                            : IntPtr.Add(data.Scan0, (textureAtlasHeight - 1 - y) * -data.Stride);
                        Marshal.Copy(source, textureAtlasPixels, y * textureAtlasWidth, textureAtlasWidth);
                    }
                }
                catch
                {
                    textureAtlasPixels = null;
                    textureAtlasWidth = 0;
                    textureAtlasHeight = 0;
                    textureAtlasCells = null;
                    textureAtlasCellX = null;
                    textureAtlasCellY = null;
                    textureAtlasCellW = null;
                    textureAtlasCellH = null;
                }
                finally
                {
                    if (data != null) clone.UnlockBits(data);
                }
            }
        }

        private static int PositiveMod(int value, int divisor)
        {
            int result = value % divisor;
            return result < 0 ? result + divisor : result;
        }
    }

#if !PERFORMANCE_ASSET_ISOLATED_TESTS
    internal sealed partial class GameForm
    {
        // Replace only the load/swap/cache-clear prefix of LoadContentForCurrentMap.
        // No message pumping or worker access is allowed while old borrows are invalidated.
        private void F05InstallMapAssets(NativeContent nextContent)
        {
            if (InvokeRequired) throw new InvalidOperationException("Map assets must transition on the UI thread.");
            NativeAssets staged = NativeAssets.CreateDeferred(nextContent);
            try
            {
                ClearShooterCapture();
                assetOpaqueBounds.Clear();
                ClearPinkWeaponSkinCache();
                ClearPlayerSheetFrameCache();
                ClearCastleGeometryCache();
                ClearStaticMapLayerCaches();
                ClearSplitMapCoveredWorldCaches();
                cachedZombieReactionSheet = cachedZombieAttackSheet = cachedZombieVariantSheet = null;
                zombieFallbackAssetOwner = null;
                zombieSpriteSheetCacheSerial = -1;
                currentFrameScene = null;
                if (assets != null) assets.Dispose();
                assets = staged;
                content = nextContent;
            }
            catch { staged.Dispose(); throw; }
            // At this point no decoded old-map asset set overlaps the new one.
            // If allocation fails, the installed set still owns all partially loaded images.
            if (!liteRustHosted) assets.WarmActiveAssets();
        }

        private void F05PrewarmCurrentContent(string reason)
        {
            if (content == null || assets == null) return;
            if (liteRustHosted)
            {
                // The Rust host can render as textures are requested, without warming unrelated directions.
                assets.CacheTextureAtlas();
                PrepareDirectionalActorKeys();
                return;
            }
            Dictionary<string, string> original = content.Assets;
            Dictionary<string, string> active = new Dictionary<string, string>();
            foreach (KeyValuePair<string, string> pair in original)
                if (assets.ShouldPrewarm(pair.Key)) active[pair.Key] = pair.Value;
            content.Assets = active;
            try
            {
                using (assets.ResidentOnlyPrewarmScope()) PrewarmCurrentContent(reason);
                if (assets.Directions != null) assets.Directions.WarmForMap(content.MapId);
                PrepareDirectionalActorKeys();
                WarmDirectionalPlayerAimBodies();
                WarmDirectionalEnemyAimBodies();
                PrewarmWeaponOpticPoses();
            }
            finally { content.Assets = original; }
        }

        private void F05FinishAssetDraw()
        {
            // Recorded commands borrow source images across repaints. Also call this hook
            // immediately after retiring the old capture, before starting its replacement.
            if (assets != null && ShooterCanvas.Active == null && shooterDirectFrame == null) assets.TrimDeferredUiCache();
        }
    }
#endif

    internal sealed class ImageAttributesScope : IDisposable
    {
        public readonly System.Drawing.Imaging.ImageAttributes Attributes;

        public ImageAttributesScope(float alpha)
        {
            Attributes = new System.Drawing.Imaging.ImageAttributes();
            alpha = Math.Max(0f, Math.Min(1f, alpha));
            System.Drawing.Imaging.ColorMatrix matrix = new System.Drawing.Imaging.ColorMatrix();
            matrix.Matrix00 = 1f;
            matrix.Matrix11 = 1f;
            matrix.Matrix22 = 1f;
            matrix.Matrix33 = alpha;
            matrix.Matrix44 = 1f;
            Attributes.SetColorMatrix(matrix, System.Drawing.Imaging.ColorMatrixFlag.Default, System.Drawing.Imaging.ColorAdjustType.Bitmap);
        }

        public void Dispose()
        {
            Attributes.Dispose();
        }
    }
}
