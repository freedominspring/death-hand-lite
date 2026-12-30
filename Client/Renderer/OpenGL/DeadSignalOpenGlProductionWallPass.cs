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
    internal sealed class DeadSignalOpenGlProductionWallFeatureCoverage
    {
        public int Doors;
        public int DoorStates;
        public int WallWindows;
        public int WindowStates;
        public int WallBuys;
        public int Traps;
        public int TrapStates;
        public int ChamberRecords;
        public int ProjectedFeatureQuads;
        public int MissingAtlasSources;

        public bool HasFeatureData
        {
            get { return Doors > 0 && DoorStates >= Doors && WallWindows > 0 && WindowStates >= WallWindows && WallBuys > 0 && Traps > 0 && TrapStates >= Traps; }
        }

        public bool ChamberDataOk
        {
            get { return WallWindows == 0 || ChamberRecords >= WallWindows; }
        }

        public bool RenderingOk
        {
            get { return ProjectedFeatureQuads > 0 && MissingAtlasSources == 0; }
        }
    }

    internal sealed class DeadSignalOpenGlProductionWallCapture
    {
        public readonly GpuWallScene Scene;
        public readonly Bitmap Frame;
        public readonly int WallQuads;
        public readonly int FeatureQuads;
        public readonly int VertexCount;
        public readonly int BufferUploads;
        public readonly int MissingAtlasSources;

        public DeadSignalOpenGlProductionWallCapture(GpuWallScene scene, Bitmap frame, int wallQuads, int featureQuads, int vertexCount, int bufferUploads, int missingAtlasSources)
        {
            Scene = scene;
            Frame = frame;
            WallQuads = wallQuads;
            FeatureQuads = featureQuads;
            VertexCount = vertexCount;
            BufferUploads = bufferUploads;
            MissingAtlasSources = missingAtlasSources;
        }
    }

    internal sealed class DeadSignalOpenGlProductionWallValidation
    {
        public readonly string MapId;
        public readonly string WallCapturePath;
        public readonly string FeatureCapturePath;
        public readonly string ReferencePath;
        public readonly string DepthPath;
        public readonly GpuWallScene PrimaryScene;
        public readonly GpuWallTextureStability Stability;
        public readonly DeadSignalOpenGlProductionWallFeatureCoverage Coverage;
        public readonly double MeanColorDelta;
        public readonly double MaxColorDelta;
        public readonly bool Passed;

        public DeadSignalOpenGlProductionWallValidation(string mapId, string wallCapturePath, string featureCapturePath, string referencePath, string depthPath, GpuWallScene primaryScene, GpuWallTextureStability stability, DeadSignalOpenGlProductionWallFeatureCoverage coverage, double meanColorDelta, double maxColorDelta, bool passed)
        {
            MapId = mapId ?? "";
            WallCapturePath = wallCapturePath ?? "";
            FeatureCapturePath = featureCapturePath ?? "";
            ReferencePath = referencePath ?? "";
            DepthPath = depthPath ?? "";
            PrimaryScene = primaryScene;
            Stability = stability;
            Coverage = coverage;
            MeanColorDelta = meanColorDelta;
            MaxColorDelta = maxColorDelta;
            Passed = passed;
        }
    }

    internal sealed class DeadSignalOpenGlProductionWallProbeControl : Control
    {
        private readonly NativeContent content;
        private readonly NativeAssets assets;
        private DeadSignalOpenGlContext context;
        private DeadSignalOpenGlTexture texture;
        private DeadSignalOpenGlWallBatchRenderer renderer;
        private Bitmap uploadAtlas;
        private RectangleF whiteSource = RectangleF.Empty;

        public bool VSync = true;

        public DeadSignalOpenGlProductionWallProbeControl(NativeContent content, NativeAssets assets)
        {
            if (content == null) throw new ArgumentNullException("content");
            if (assets == null) throw new ArgumentNullException("assets");
            this.content = content;
            this.assets = assets;
            SetStyle(ControlStyles.Opaque | ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint, true);
            BackColor = Color.Black;
        }

        public DeadSignalOpenGlStatus Status
        {
            get { return context != null ? context.Status : new DeadSignalOpenGlStatus(); }
        }

        public DeadSignalOpenGlProductionWallCapture CaptureWallFrame(GpuWallCamera camera, bool includeWallFeatures)
        {
            if (IsDisposed || !IsHandleCreated || Width <= 0 || Height <= 0) throw new InvalidOperationException("OpenGL production wall probe control is not ready.");
            if (context == null) context = new DeadSignalOpenGlContext(this);
            DeadSignalOpenGlProductionWallCapture capture = null;
            string renderError;
            bool ok = context.Render(Color.FromArgb(6, 8, 12), VSync, delegate(DeadSignalOpenGlFunctionLoader loader, int width, int height)
            {
                if (uploadAtlas == null) uploadAtlas = BuildUploadAtlas(assets["textureAtlas"], out whiteSource);
                if (texture == null) texture = new DeadSignalOpenGlTexture(loader, uploadAtlas, "production-wall-textureAtlas+white");
                if (renderer == null) renderer = new DeadSignalOpenGlWallBatchRenderer(loader);

                GpuWallScene scene = GpuWallScene.Build(content, camera, width, height, 320);
                int featureQuads;
                int missingSources;
                List<DeadSignalOpenGlWallQuad> quads = BuildProductionWallQuads(scene, content, assets, whiteSource, camera, includeWallFeatures, out featureQuads, out missingSources);
                renderer.RenderBatch(texture, quads, width, height);
                Bitmap bitmap = renderer.ReadFrame(width, height);
                int wallQuads = Math.Max(0, quads.Count - 2 - featureQuads);
                capture = new DeadSignalOpenGlProductionWallCapture(scene, bitmap, wallQuads, featureQuads, renderer.LastVertexCount, renderer.LastFrameBufferUploads, missingSources);
            }, out renderError);
            if (!ok) throw new InvalidOperationException("Production OpenGL wall render failed: " + renderError);
            if (capture == null || capture.Frame == null) throw new InvalidOperationException("Production OpenGL wall pass did not produce a frame.");
            return capture;
        }

        protected override void OnHandleDestroyed(EventArgs e)
        {
            ReleaseContext();
            base.OnHandleDestroyed(e);
        }

        protected override void Dispose(bool disposing)
        {
            ReleaseContext();
            base.Dispose(disposing);
        }

        private void ReleaseContext()
        {
            if (context != null && (renderer != null || texture != null))
            {
                string cleanupError;
                context.RunWithCurrent(delegate(DeadSignalOpenGlFunctionLoader loader)
                {
                    if (renderer != null)
                    {
                        renderer.Dispose();
                        renderer = null;
                    }
                    if (texture != null)
                    {
                        texture.Dispose();
                        texture = null;
                    }
                }, out cleanupError);
            }
            if (uploadAtlas != null)
            {
                uploadAtlas.Dispose();
                uploadAtlas = null;
            }
            if (context != null)
            {
                context.Dispose();
                context = null;
            }
        }

        private static List<DeadSignalOpenGlWallQuad> BuildProductionWallQuads(GpuWallScene scene, NativeContent content, NativeAssets assets, RectangleF whiteSource, GpuWallCamera camera, bool includeWallFeatures, out int featureQuads, out int missingSources)
        {
            featureQuads = 0;
            missingSources = 0;
            List<DeadSignalOpenGlWallQuad> quads = new List<DeadSignalOpenGlWallQuad>(scene.Slices.Count + 64);
            quads.Add(new DeadSignalOpenGlWallQuad(new RectangleF(0f, 0f, scene.Width, Math.Max(1, scene.Horizon)), whiteSource, Color.FromArgb(255, 16, 20, 27), Color.FromArgb(255, 16, 20, 27), Color.FromArgb(255, 5, 7, 10), Color.FromArgb(255, 5, 7, 10)));
            quads.Add(new DeadSignalOpenGlWallQuad(new RectangleF(0f, scene.Horizon, scene.Width, Math.Max(1, scene.Height - scene.Horizon)), whiteSource, Color.FromArgb(255, 23, 21, 18), Color.FromArgb(255, 23, 21, 18), Color.FromArgb(255, 3, 3, 3), Color.FromArgb(255, 3, 3, 3)));

            for (int i = 0; i < scene.Slices.Count; i++)
            {
                GpuWallSlice slice = scene.Slices[i];
                if (slice.Width <= 0 || slice.Height <= 0) continue;
                RectangleF src = WallStrip(assets, slice.Texture, slice.TextureU);
                if (src == RectangleF.Empty)
                {
                    missingSources++;
                    continue;
                }
                int shade = Math.Max(0, Math.Min(255, (int)Math.Round(slice.Shade * 255.0)));
                Color color = Color.FromArgb(255, shade, shade, shade);
                quads.Add(new DeadSignalOpenGlWallQuad(new RectangleF(slice.X, slice.Y, slice.Width, slice.Height), src, color));
            }

            if (includeWallFeatures)
            {
                FrameSceneDetails details = FrameSceneDetails.FromContent(content, "production_wall", null, null, null, null, null, null, null, null, null, null);
                AddFeatureRecords(quads, details.Doors, scene, camera, assets, "door", 3, 0.95f, 1.18f, ref featureQuads, ref missingSources);
                AddFeatureRecords(quads, details.WallWindows, scene, camera, assets, "window", 10, 0.62f, 1.34f, ref featureQuads, ref missingSources);
                AddFeatureRecords(quads, details.WallBuys, scene, camera, assets, "wallbuy", 8, 0.58f, 1.20f, ref featureQuads, ref missingSources);
                AddFeatureRecords(quads, details.Traps, scene, camera, assets, "trap", 12, 0.46f, 1.00f, ref featureQuads, ref missingSources);
                AddFeatureRecords(quads, details.WallWindows, scene, camera, assets, "chamber", 11, 0.42f, 1.12f, ref featureQuads, ref missingSources);
            }
            return quads;
        }

        private static void AddFeatureRecords(List<DeadSignalOpenGlWallQuad> quads, FrameSceneRecord[] records, GpuWallScene scene, GpuWallCamera camera, NativeAssets assets, string kind, int texture, float scale, float aspect, ref int featureQuads, ref int missingSources)
        {
            if (records == null) return;
            for (int i = 0; i < records.Length; i++)
            {
                FrameSceneRecord record = records[i];
                double x = record.X + record.W * 0.5;
                double y = record.Y + record.H * 0.5;
                if (string.Equals(kind, "wallbuy", StringComparison.OrdinalIgnoreCase) || string.Equals(kind, "window", StringComparison.OrdinalIgnoreCase) || string.Equals(kind, "chamber", StringComparison.OrdinalIgnoreCase))
                {
                    x = record.X;
                    y = record.Y;
                }
                RectangleF dest;
                double depth;
                if (!ProjectFeature(scene, camera, x, y, scale, aspect, out dest, out depth)) continue;
                RectangleF src = assets.TextureAtlasRect(texture);
                if (src == RectangleF.Empty)
                {
                    missingSources++;
                    continue;
                }
                double shade = Math.Max(0.38, Math.Min(1.0, 1.12 - depth / 28.0));
                Color color = FeatureColor(kind, shade);
                quads.Add(new DeadSignalOpenGlWallQuad(dest, src, color));
                featureQuads++;
            }
        }

        private static bool ProjectFeature(GpuWallScene scene, GpuWallCamera camera, double x, double y, float scale, float aspect, out RectangleF dest, out double depth)
        {
            dest = RectangleF.Empty;
            double dx = x - camera.X;
            double dy = y - camera.Y;
            double cos = Math.Cos(camera.Yaw);
            double sin = Math.Sin(camera.Yaw);
            double forward = dx * cos + dy * sin;
            double side = -dx * sin + dy * cos;
            depth = forward;
            if (forward <= 0.12) return false;
            double tan = Math.Tan(camera.Fov * 0.5);
            if (tan <= 0.0001) return false;
            double nx = side / forward / tan;
            if (nx < -1.18 || nx > 1.18) return false;
            float screenX = (float)(scene.Width * (0.5 + nx * 0.5));
            float h = (float)Math.Max(8.0, Math.Min(140.0, scene.Height / Math.Max(0.3, forward) * scale));
            float w = Math.Max(6f, h * aspect);
            float screenY = scene.Horizon - h * 0.56f;
            dest = new RectangleF(screenX - w * 0.5f, screenY, w, h);
            return dest.Right >= -64f && dest.Left <= scene.Width + 64f && dest.Bottom >= -64f && dest.Top <= scene.Height + 64f;
        }

        private static Color FeatureColor(string kind, double shade)
        {
            int s = Math.Max(70, Math.Min(255, (int)Math.Round(shade * 255.0)));
            if (string.Equals(kind, "wallbuy", StringComparison.OrdinalIgnoreCase)) return Color.FromArgb(245, Math.Min(255, s + 22), Math.Min(255, s + 8), Math.Max(70, s - 60));
            if (string.Equals(kind, "window", StringComparison.OrdinalIgnoreCase)) return Color.FromArgb(220, Math.Max(70, s - 44), Math.Min(255, s + 8), Math.Min(255, s + 24));
            if (string.Equals(kind, "chamber", StringComparison.OrdinalIgnoreCase)) return Color.FromArgb(185, Math.Max(50, s - 78), Math.Max(55, s - 40), Math.Min(255, s + 18));
            if (string.Equals(kind, "trap", StringComparison.OrdinalIgnoreCase)) return Color.FromArgb(230, Math.Min(255, s + 18), Math.Max(50, s - 38), Math.Max(45, s - 56));
            return Color.FromArgb(235, s, s, s);
        }

        private static RectangleF WallStrip(NativeAssets assets, int texture, double u)
        {
            RectangleF tex = assets.TextureAtlasRect(texture);
            if (tex == RectangleF.Empty) return RectangleF.Empty;
            float stripX = tex.X + (float)Math.Max(0.0, Math.Min(0.999, u)) * tex.Width;
            stripX = Math.Max(tex.Left + 0.5f, Math.Min(tex.Right - 0.5f, stripX));
            return new RectangleF(stripX, tex.Y + 0.5f, 0f, Math.Max(1f, tex.Height - 1f));
        }

        private static Bitmap BuildUploadAtlas(Bitmap source, out RectangleF whiteSource)
        {
            if (source == null) throw new InvalidOperationException("Production wall pass requires a textureAtlas asset.");
            Bitmap output = new Bitmap(source.Width, source.Height + 4, PixelFormat.Format32bppArgb);
            using (Graphics g = Graphics.FromImage(output))
            {
                g.CompositingMode = CompositingMode.SourceCopy;
                g.InterpolationMode = InterpolationMode.NearestNeighbor;
                g.Clear(Color.Transparent);
                g.DrawImageUnscaled(source, 0, 0);
                using (Brush white = new SolidBrush(Color.White)) g.FillRectangle(white, 0, source.Height, 4, 4);
            }
            whiteSource = new RectangleF(1f, source.Height + 1f, 0f, 2f);
            return output;
        }
    }

    internal static class DeadSignalOpenGlProductionWallProbe
    {
        public static void Run(string buildName)
        {
            string cleanBuild = string.IsNullOrWhiteSpace(buildName) ? "Client" : buildName.Trim();
            string root = AppDomain.CurrentDomain.BaseDirectory;
            string stamp = DateTime.UtcNow.ToString("yyyyMMdd_HHmmss", CultureInfo.InvariantCulture);
            string outputDir = Path.Combine(root, "diagnostics", "opengl_production_walls", "opengl_production_walls_" + SafeName(cleanBuild) + "_" + stamp);
            Directory.CreateDirectory(outputDir);

            List<DeadSignalOpenGlProductionWallValidation> validations = new List<DeadSignalOpenGlProductionWallValidation>();
            DeadSignalOpenGlStatus finalStatus = new DeadSignalOpenGlStatus();
            Exception failure = null;
            string[] mapIds = new string[] { "bunker", "colditz" };

            for (int i = 0; i < mapIds.Length; i++)
            {
                string mapId = mapIds[i];
                try
                {
                    NativeContent content = NativeContent.Load(mapId);
                    using (NativeAssets assets = NativeAssets.Load(content))
                    using (Form form = new Form())
                    using (DeadSignalOpenGlProductionWallProbeControl control = new DeadSignalOpenGlProductionWallProbeControl(content, assets))
                    {
                        form.Text = cleanBuild + " Production OpenGL Walls - " + mapId;
                        form.StartPosition = FormStartPosition.CenterScreen;
                        form.ClientSize = new Size(960, 540);
                        form.BackColor = Color.Black;
                        form.FormBorderStyle = FormBorderStyle.FixedSingle;
                        form.MaximizeBox = false;
                        form.MinimizeBox = false;
                        control.Dock = DockStyle.Fill;
                        form.Controls.Add(control);

                        form.Shown += delegate
                        {
                            try
                            {
                                GpuWallCamera primaryCamera = new GpuWallCamera(mapId + "_primary", content.PlayerStartX, content.PlayerStartY, content.PlayerStartAngle, 0.0, Math.PI / 3.0);
                                GpuWallCamera shiftedCamera = new GpuWallCamera(mapId + "_shifted", content.PlayerStartX + 0.04, content.PlayerStartY + 0.02, content.PlayerStartAngle + 0.008, 0.0, Math.PI / 3.0);
                                GpuWallCamera featureCamera = FeatureCamera(content);
                                validations.Add(CaptureMap(outputDir, mapId, content, assets, control, primaryCamera, shiftedCamera, featureCamera));
                                finalStatus = control.Status;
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
                }
                catch (Exception ex)
                {
                    failure = ex;
                }
                if (failure != null) break;
            }

            string reportPath = Path.Combine(outputDir, "production_wall_report.md");
            bool passed = failure == null && validations.Count == 2 && finalStatus.FunctionLoaderReady;
            for (int i = 0; i < validations.Count; i++) passed = passed && validations[i].Passed;
            WriteReport(reportPath, cleanBuild, validations, finalStatus, passed, failure);
            if (!passed)
            {
                if (failure != null) throw new InvalidOperationException("Production OpenGL wall probe failed. Report: " + reportPath, failure);
                throw new InvalidOperationException("Production OpenGL wall validation failed. Report: " + reportPath);
            }

            Console.WriteLine("Production OpenGL wall probe passed.");
            Console.WriteLine("Report: " + reportPath);
            Console.WriteLine("Maps: bunker, colditz");
        }

        private static DeadSignalOpenGlProductionWallValidation CaptureMap(string outputDir, string mapId, NativeContent content, NativeAssets assets, DeadSignalOpenGlProductionWallProbeControl control, GpuWallCamera primaryCamera, GpuWallCamera shiftedCamera, GpuWallCamera featureCamera)
        {
            DeadSignalOpenGlProductionWallCapture primary = control.CaptureWallFrame(primaryCamera, false);
            DeadSignalOpenGlProductionWallCapture shifted = control.CaptureWallFrame(shiftedCamera, false);
            DeadSignalOpenGlProductionWallCapture features = control.CaptureWallFrame(featureCamera, true);
            string wallCapture = Path.Combine(outputDir, mapId + "_production_walls.png");
            string featureCapture = Path.Combine(outputDir, mapId + "_production_walls_features.png");
            string referencePath = Path.Combine(outputDir, mapId + "_compatibility_wall_reference.png");
            string depthPath = Path.Combine(outputDir, mapId + "_production_wall_depth.png");
            primary.Frame.Save(wallCapture, ImageFormat.Png);
            features.Frame.Save(featureCapture, ImageFormat.Png);
            using (Bitmap reference = GpuWallReferenceRenderer.Render(primary.Scene, assets))
            {
                reference.Save(referencePath, ImageFormat.Png);
                GpuWallImageDelta delta = GpuWallImageDelta.Compare(primary.Frame, reference);
                using (Bitmap depth = GpuWallReferenceRenderer.RenderDepth(primary.Scene)) depth.Save(depthPath, ImageFormat.Png);
                GpuWallTextureStability stability = GpuWallTextureStability.Compare(primary.Scene, shifted.Scene);
                DeadSignalOpenGlProductionWallFeatureCoverage coverage = FeatureCoverage(content, features);
                bool colorClose = delta.Mean <= 10.0 && delta.Max <= 250.0;
                bool structureReady = primary.Scene.DepthUsable && primary.WallQuads >= primary.Scene.Slices.Count && primary.BufferUploads == 1 && primary.MissingAtlasSources == 0;
                bool passed = colorClose && structureReady && stability.Passed && coverage.HasFeatureData && coverage.ChamberDataOk && coverage.RenderingOk;
                primary.Frame.Dispose();
                shifted.Frame.Dispose();
                features.Frame.Dispose();
                return new DeadSignalOpenGlProductionWallValidation(mapId, wallCapture, featureCapture, referencePath, depthPath, primary.Scene, stability, coverage, delta.Mean, delta.Max, passed);
            }
        }

        private static DeadSignalOpenGlProductionWallFeatureCoverage FeatureCoverage(NativeContent content, DeadSignalOpenGlProductionWallCapture featureCapture)
        {
            FrameSceneDetails details = FrameSceneDetails.FromContent(content, "production_wall", null, null, null, null, null, null, null, null, null, null);
            DeadSignalOpenGlProductionWallFeatureCoverage coverage = new DeadSignalOpenGlProductionWallFeatureCoverage();
            coverage.Doors = details.Doors.Length;
            coverage.DoorStates = CountKind(details.WorldStates, "door_state");
            coverage.WallWindows = details.WallWindows.Length;
            coverage.WindowStates = CountKind(details.WorldStates, "window_state");
            coverage.WallBuys = details.WallBuys.Length;
            coverage.Traps = details.Traps.Length;
            coverage.TrapStates = CountKind(details.WorldStates, "trap_state");
            coverage.ChamberRecords = CountChambers(details.WallWindows);
            coverage.ProjectedFeatureQuads = featureCapture != null ? featureCapture.FeatureQuads : 0;
            coverage.MissingAtlasSources = featureCapture != null ? featureCapture.MissingAtlasSources : 0;
            return coverage;
        }

        private static int CountKind(FrameSceneRecord[] records, string kind)
        {
            if (records == null) return 0;
            int count = 0;
            for (int i = 0; i < records.Length; i++)
            {
                if (records[i] != null && string.Equals(records[i].Kind, kind, StringComparison.OrdinalIgnoreCase)) count++;
            }
            return count;
        }

        private static int CountChambers(FrameSceneRecord[] records)
        {
            if (records == null) return 0;
            int count = 0;
            for (int i = 0; i < records.Length; i++)
            {
                FrameSceneRecord record = records[i];
                if (record == null || record.Meta == null) continue;
                object value;
                if (record.Meta.TryGetValue("chamberBack", out value) && value != null && !string.IsNullOrWhiteSpace(value.ToString())) count++;
            }
            return count;
        }

        private static GpuWallCamera FeatureCamera(NativeContent content)
        {
            double targetX = content.PlayerStartX + Math.Cos(content.PlayerStartAngle) * 4.0;
            double targetY = content.PlayerStartY + Math.Sin(content.PlayerStartAngle) * 4.0;
            if (content.WallBuys.Count > 0)
            {
                targetX = content.WallBuys[0].X;
                targetY = content.WallBuys[0].Y;
            }
            else if (content.WallWindows.Count > 0)
            {
                targetX = content.WallWindows[0].X;
                targetY = content.WallWindows[0].Y;
            }
            else if (content.Traps.Count > 0)
            {
                targetX = content.Traps[0].X;
                targetY = content.Traps[0].Y;
            }
            double yaw = Math.Atan2(targetY - content.PlayerStartY, targetX - content.PlayerStartX);
            return new GpuWallCamera((content.MapId ?? "map") + "_features", content.PlayerStartX, content.PlayerStartY, yaw, 0.0, Math.PI / 3.0);
        }

        private static void WriteReport(string reportPath, string buildName, List<DeadSignalOpenGlProductionWallValidation> validations, DeadSignalOpenGlStatus status, bool passed, Exception failure)
        {
            using (StreamWriter writer = new StreamWriter(reportPath, false))
            {
                writer.WriteLine("# Dead Signal Production OpenGL Wall Probe");
                writer.WriteLine();
                writer.WriteLine("Build: `" + buildName + "`");
                writer.WriteLine("Date UTC: `" + DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture) + "`");
                writer.WriteLine("Result: `" + (passed ? "passed" : "failed") + "`");
                writer.WriteLine();
                writer.WriteLine("This probe promotes the wall pass from diagnostic wall slices toward production readiness. It renders real Bunker and Colditz wall slices through OpenGL, verifies the compatibility wall reference, confirms texture-coordinate stability while moving, produces a reusable depth buffer, and checks that door states, wall-window chambers, wall buys, and trap panels are represented by frame-scene data and wall-attached feature quads.");
                writer.WriteLine();
                writer.WriteLine("| Map | Wall capture | Feature capture | Ray slices | Mean GL/GDI delta | Max GL/GDI delta | Depth | Stability | Feature quads | Missing atlas sources | Result |");
                writer.WriteLine("|---|---|---|---:|---:|---:|---|---|---:|---:|---|");
                for (int i = 0; i < validations.Count; i++)
                {
                    DeadSignalOpenGlProductionWallValidation v = validations[i];
                    writer.WriteLine("| `" + v.MapId + "` | `" + Path.GetFileName(v.WallCapturePath) + "` | `" + Path.GetFileName(v.FeatureCapturePath) + "` | " +
                        (v.PrimaryScene != null ? v.PrimaryScene.Slices.Count.ToString(CultureInfo.InvariantCulture) : "0") + " | " +
                        v.MeanColorDelta.ToString("0.00", CultureInfo.InvariantCulture) + " | " +
                        v.MaxColorDelta.ToString("0.00", CultureInfo.InvariantCulture) + " | " +
                        (v.PrimaryScene != null && v.PrimaryScene.DepthUsable ? "pass" : "fail") + " | " +
                        (v.Stability != null && v.Stability.Passed ? "pass" : "fail") + " | " +
                        v.Coverage.ProjectedFeatureQuads.ToString(CultureInfo.InvariantCulture) + " | " +
                        v.Coverage.MissingAtlasSources.ToString(CultureInfo.InvariantCulture) + " | " +
                        (v.Passed ? "pass" : "fail") + " |");
                }
                writer.WriteLine();
                writer.WriteLine("## Feature Data Coverage");
                writer.WriteLine();
                writer.WriteLine("| Map | Doors/state | Windows/state/chambers | Wall buys | Traps/state | Feature data | Chamber data | Rendering |");
                writer.WriteLine("|---|---:|---:|---:|---:|---|---|---|");
                for (int i = 0; i < validations.Count; i++)
                {
                    DeadSignalOpenGlProductionWallValidation v = validations[i];
                    DeadSignalOpenGlProductionWallFeatureCoverage c = v.Coverage;
                    writer.WriteLine("| `" + v.MapId + "` | " + c.Doors.ToString(CultureInfo.InvariantCulture) + "/" + c.DoorStates.ToString(CultureInfo.InvariantCulture) +
                        " | " + c.WallWindows.ToString(CultureInfo.InvariantCulture) + "/" + c.WindowStates.ToString(CultureInfo.InvariantCulture) + "/" + c.ChamberRecords.ToString(CultureInfo.InvariantCulture) +
                        " | " + c.WallBuys.ToString(CultureInfo.InvariantCulture) +
                        " | " + c.Traps.ToString(CultureInfo.InvariantCulture) + "/" + c.TrapStates.ToString(CultureInfo.InvariantCulture) +
                        " | " + (c.HasFeatureData ? "pass" : "fail") +
                        " | " + (c.ChamberDataOk ? "pass" : "fail") +
                        " | " + (c.RenderingOk ? "pass" : "fail") + " |");
                }
                writer.WriteLine();
                writer.WriteLine("## OpenGL");
                writer.WriteLine();
                writer.WriteLine("- Renderer: `" + status.Renderer + "`");
                writer.WriteLine("- Version: `" + status.Version + "`");
                writer.WriteLine("- Function loader ready: `" + (status.FunctionLoaderReady ? "yes" : "no") + "`");
                writer.WriteLine("- Optional functions loaded: `" + status.OptionalFunctionsLoaded.ToString(CultureInfo.InvariantCulture) + "`");
                writer.WriteLine("- Optional functions missing: `" + status.OptionalFunctionsMissing.ToString(CultureInfo.InvariantCulture) + "`");
                if (failure != null)
                {
                    writer.WriteLine();
                    writer.WriteLine("## Failure");
                    writer.WriteLine();
                    writer.WriteLine("```");
                    writer.WriteLine(failure.ToString());
                    writer.WriteLine("```");
                }
            }
        }

        private static string SafeName(string value)
        {
            foreach (char c in Path.GetInvalidFileNameChars()) value = value.Replace(c, '_');
            return value.Replace(' ', '_');
        }
    }
}
