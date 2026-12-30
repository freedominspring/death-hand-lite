using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Windows.Forms;

namespace DeadSignalNative
{
    internal sealed class DeadSignalOpenGlProductionStaticPropValidation
    {
        public readonly string MapId;
        public readonly string Label;
        public readonly string CapturePath;
        public readonly int Meshes;
        public readonly int ContactShadows;
        public readonly int FloatingMeshes;
        public readonly int Footprints;
        public readonly int Furniture;
        public readonly int Barricades;
        public readonly int FloorQuads;
        public readonly int Traps;
        public readonly int SpawnHoles;
        public readonly int MysteryBoxes;
        public readonly int AmmoBoxes;
        public readonly int Pickups;
        public readonly int MagicShards;
        public readonly int Searchlights;
        public readonly int MgNests;
        public readonly int WallDoors;
        public readonly int HealthBars;
        public readonly int DropEligibleMeshes;
        public readonly double GpuMs;
        public readonly bool Passed;

        public DeadSignalOpenGlProductionStaticPropValidation(string mapId, string label, string capturePath, GpuPropValidation validation, GpuPropScene scene)
        {
            MapId = mapId ?? "";
            Label = label ?? "";
            CapturePath = capturePath ?? "";
            Meshes = validation == null ? 0 : validation.Meshes;
            ContactShadows = validation == null ? 0 : validation.ContactShadows;
            FloatingMeshes = validation == null ? 999 : validation.FloatingMeshes;
            Footprints = validation == null ? 0 : validation.Footprints;
            HealthBars = validation == null ? 0 : validation.HealthBars;
            DropEligibleMeshes = validation == null ? 0 : validation.DropEligibleMeshes;
            GpuMs = validation == null ? 999.0 : validation.GpuMs;

            if (scene != null && scene.Meshes != null)
            {
                Furniture = CountKind(scene, GpuPropMeshKind.Furniture);
                Barricades = CountKind(scene, GpuPropMeshKind.Barricade);
                FloorQuads = CountKind(scene, GpuPropMeshKind.FloorQuad);
                Traps = CountKind(scene, GpuPropMeshKind.Trap);
                SpawnHoles = CountKind(scene, GpuPropMeshKind.SpawnHole);
                MysteryBoxes = CountKind(scene, GpuPropMeshKind.MysteryBox);
                AmmoBoxes = CountKind(scene, GpuPropMeshKind.AmmoBox);
                Pickups = CountKind(scene, GpuPropMeshKind.Pickup);
                MagicShards = CountKind(scene, GpuPropMeshKind.MagicShard);
                Searchlights = CountKind(scene, GpuPropMeshKind.Searchlight);
                MgNests = CountKind(scene, GpuPropMeshKind.MgNest);
                WallDoors = CountKind(scene, GpuPropMeshKind.WallDoor);
            }

            int anchoredCoverage = Furniture + Barricades + FloorQuads + Traps + SpawnHoles + MysteryBoxes + AmmoBoxes + Pickups + MagicShards + Searchlights + MgNests;
            bool broadCoverage = anchoredCoverage >= 12 && WallDoors >= 2 && ContactShadows >= Math.Max(12, Meshes - 2) && Footprints >= Math.Max(12, Meshes - 2);
            bool interactionCoverage = Traps >= 1 && SpawnHoles >= 1 && AmmoBoxes >= 1 && Pickups >= 2 && MagicShards >= 1 && MgNests >= 1;
            Passed = validation != null && validation.Passed && broadCoverage && interactionCoverage && FloatingMeshes == 0;
        }

        private static int CountKind(GpuPropScene scene, GpuPropMeshKind kind)
        {
            int count = 0;
            for (int i = 0; i < scene.Meshes.Count; i++)
            {
                if (scene.Meshes[i] != null && scene.Meshes[i].Kind == kind) count++;
            }
            return count;
        }
    }

    internal sealed class DeadSignalOpenGlProductionStaticCastleValidation
    {
        public readonly string Label;
        public readonly string CapturePath;
        public readonly int Meshes;
        public readonly int VisibleMeshes;
        public readonly int CulledMeshes;
        public readonly int Lod0Meshes;
        public readonly int Lod1Meshes;
        public readonly int Lod2Meshes;
        public readonly int TriangleCount;
        public readonly int VertexCount;
        public readonly int BufferUploads;
        public readonly int BackgroundTriangles;
        public readonly int MeshTriangles;
        public readonly int OversizedSegments;
        public readonly double LongestSegmentEdge;
        public readonly double MainGateScaleFactor;
        public double RelativeScaleError;
        public readonly bool RequiredTexturesOk;
        public readonly double GlMs;
        public bool Passed;

        public DeadSignalOpenGlProductionStaticCastleValidation(string label, string capturePath, DeadSignalOpenGlCastleProbeFrame frame, bool requiredTexturesOk, double glMs)
        {
            Label = label ?? "";
            CapturePath = capturePath ?? "";
            RequiredTexturesOk = requiredTexturesOk;
            GlMs = glMs;
            if (frame != null && frame.Scene != null)
            {
                GpuCastleScene scene = frame.Scene;
                Meshes = scene.Segments == null ? 0 : scene.Segments.Count;
                VisibleMeshes = scene.VisibleMeshes;
                CulledMeshes = scene.CulledMeshes;
                Lod0Meshes = scene.Lod0Meshes;
                Lod1Meshes = scene.Lod1Meshes;
                Lod2Meshes = scene.Lod2Meshes;
                MainGateScaleFactor = scene.MainGateScaleFactor;
                if (scene.Segments != null)
                {
                    int oversized;
                    LongestSegmentEdge = LongestEdge(scene.Segments, out oversized);
                    OversizedSegments = oversized;
                }
            }
            if (frame != null)
            {
                TriangleCount = frame.TriangleCount;
                VertexCount = frame.VertexCount;
                BufferUploads = frame.BufferUploads;
                BackgroundTriangles = frame.BackgroundTriangles;
                MeshTriangles = frame.MeshTriangles;
            }

            Passed = Meshes >= 80 &&
                VisibleMeshes >= 18 &&
                CulledMeshes >= 1 &&
                Lod0Meshes >= 12 &&
                Lod1Meshes >= 4 &&
                Lod2Meshes >= 1 &&
                TriangleCount > 0 &&
                VertexCount == TriangleCount * 3 &&
                BufferUploads == 1 &&
                MeshTriangles >= VisibleMeshes &&
                OversizedSegments == 0 &&
                MainGateScaleFactor > 100.0 &&
                RequiredTexturesOk &&
                GlMs < 180.0;
        }

        private static double LongestEdge(List<GpuCastleSegment> segments, out int oversized)
        {
            double longest = 0.0;
            oversized = 0;
            for (int i = 0; i < segments.Count; i++)
            {
                GpuCastleSegment s = segments[i];
                double a = Distance(s.X0, s.Y0, s.Z0, s.X1, s.Y1, s.Z1);
                double b = Distance(s.X1, s.Y1, s.Z1, s.X2, s.Y2, s.Z2);
                double c = Distance(s.X2, s.Y2, s.Z2, s.X3, s.Y3, s.Z3);
                double d = Distance(s.X3, s.Y3, s.Z3, s.X0, s.Y0, s.Z0);
                double local = Math.Max(Math.Max(a, b), Math.Max(c, d));
                if (local > longest) longest = local;
                if (local > 8.0) oversized++;
            }
            return longest;
        }

        private static double Distance(double x0, double y0, double z0, double x1, double y1, double z1)
        {
            double dx = x1 - x0;
            double dy = y1 - y0;
            double dz = z1 - z0;
            return Math.Sqrt(dx * dx + dy * dy + dz * dz);
        }
    }

    internal sealed class DeadSignalOpenGlProductionStaticWallBuyValidation
    {
        public readonly string MapId;
        public readonly int Total;
        public readonly int ValidWeapon;
        public readonly int AttachedToWall;
        public readonly int VisibleFromOpenCell;
        public readonly int ValidPanel;
        public readonly int NearInteractionAnchor;
        public readonly int Invalid;
        public readonly bool Passed;

        public DeadSignalOpenGlProductionStaticWallBuyValidation(NativeContent content)
        {
            MapId = content == null ? "" : content.MapId;
            if (content == null || content.WallBuys == null)
            {
                Invalid = 999;
                Passed = false;
                return;
            }

            Total = content.WallBuys.Count;
            for (int i = 0; i < content.WallBuys.Count; i++)
            {
                WallBuyDef buy = content.WallBuys[i];
                bool weaponOk = buy != null && buy.Weapon >= 0 && buy.Weapon < content.Weapons.Count;
                bool attached = buy != null && content.IsInside(buy.CellX, buy.CellY) && content.BaseMap[buy.CellX, buy.CellY] > 0;
                bool visible = buy != null && OpenCellVisible(content, buy);
                bool panel = buy != null && buy.OffsetMin >= 0.0 && buy.OffsetMax <= 1.0 && buy.OffsetMax - buy.OffsetMin >= 0.38 && buy.Top >= 0.0 && buy.Bottom <= 1.0 && buy.Bottom - buy.Top >= 0.28;
                bool near = buy != null && NearAnchor(content, buy);
                if (weaponOk) ValidWeapon++;
                if (attached) AttachedToWall++;
                if (visible) VisibleFromOpenCell++;
                if (panel) ValidPanel++;
                if (near) NearInteractionAnchor++;
                if (!(weaponOk && attached && visible && panel && near)) Invalid++;
            }
            Passed = Total > 0 && Invalid == 0;
        }

        private static bool OpenCellVisible(NativeContent content, WallBuyDef buy)
        {
            int openX = buy.CellX;
            int openY = buy.CellY;
            if (buy.Side == 1)
            {
                if (string.Equals(buy.Face, "west", StringComparison.OrdinalIgnoreCase)) openX--;
                else if (string.Equals(buy.Face, "east", StringComparison.OrdinalIgnoreCase)) openX++;
                else return false;
            }
            else
            {
                if (string.Equals(buy.Face, "north", StringComparison.OrdinalIgnoreCase)) openY--;
                else if (string.Equals(buy.Face, "south", StringComparison.OrdinalIgnoreCase)) openY++;
                else return false;
            }
            return content.IsInside(openX, openY) && content.BaseMap[openX, openY] <= 0;
        }

        private static bool NearAnchor(NativeContent content, WallBuyDef buy)
        {
            double anchorX;
            double anchorY;
            if (!AnchorPoint(content, buy, out anchorX, out anchorY)) return false;
            double dx = buy.X - anchorX;
            double dy = buy.Y - anchorY;
            return Math.Sqrt(dx * dx + dy * dy) <= 1.65;
        }

        private static bool AnchorPoint(NativeContent content, WallBuyDef buy, out double x, out double y)
        {
            x = 0.0;
            y = 0.0;
            if (content == null || buy == null || !content.IsInside(buy.CellX, buy.CellY)) return false;
            double u = (buy.OffsetMin + buy.OffsetMax) * 0.5;
            if (u < 0.02) u = 0.02;
            if (u > 0.98) u = 0.98;
            if (buy.Side == 1)
            {
                if (string.Equals(buy.Face, "west", StringComparison.OrdinalIgnoreCase)) x = buy.CellX;
                else if (string.Equals(buy.Face, "east", StringComparison.OrdinalIgnoreCase)) x = buy.CellX + 1.0;
                else return false;
                y = buy.CellY + u;
                return true;
            }
            if (string.Equals(buy.Face, "north", StringComparison.OrdinalIgnoreCase)) y = buy.CellY;
            else if (string.Equals(buy.Face, "south", StringComparison.OrdinalIgnoreCase)) y = buy.CellY + 1.0;
            else return false;
            x = buy.CellX + u;
            return true;
        }
    }

    internal sealed class DeadSignalOpenGlProductionStaticCoverage
    {
        public int PropCaptures;
        public int PropCapturesPassed;
        public int CastleCaptures;
        public int CastleCapturesPassed;
        public int WallBuyMaps;
        public int WallBuyMapsPassed;
        public int TotalWallBuys;

        public bool Passed
        {
            get
            {
                return PropCaptures >= 3 &&
                    PropCapturesPassed == PropCaptures &&
                    CastleCaptures >= 3 &&
                    CastleCapturesPassed == CastleCaptures &&
                    WallBuyMaps >= 2 &&
                    WallBuyMapsPassed == WallBuyMaps &&
                    TotalWallBuys >= 8;
            }
        }
    }

    internal static class DeadSignalOpenGlProductionStaticGeometryProbe
    {
        private const int Width = 960;
        private const int Height = 540;

        public static void Run(string buildName)
        {
            string cleanBuild = string.IsNullOrWhiteSpace(buildName) ? "Client" : buildName.Trim();
            string root = AppDomain.CurrentDomain.BaseDirectory;
            string stamp = DateTime.UtcNow.ToString("yyyyMMdd_HHmmss", CultureInfo.InvariantCulture);
            string outputDir = Path.Combine(root, "diagnostics", "ogl_prod_static", "static_" + SafeName(cleanBuild) + "_" + stamp);
            Directory.CreateDirectory(outputDir);

            List<DeadSignalOpenGlProductionStaticPropValidation> propValidations = new List<DeadSignalOpenGlProductionStaticPropValidation>();
            List<DeadSignalOpenGlProductionStaticCastleValidation> castleValidations = new List<DeadSignalOpenGlProductionStaticCastleValidation>();
            List<DeadSignalOpenGlProductionStaticWallBuyValidation> wallBuyValidations = new List<DeadSignalOpenGlProductionStaticWallBuyValidation>();
            DeadSignalOpenGlStatus finalStatus = new DeadSignalOpenGlStatus();
            Exception failure = null;

            try
            {
                CaptureProps(cleanBuild, outputDir, propValidations);
                CaptureCastle(cleanBuild, outputDir, castleValidations, ref finalStatus);
                wallBuyValidations.Add(new DeadSignalOpenGlProductionStaticWallBuyValidation(NativeContent.Load("bunker")));
                wallBuyValidations.Add(new DeadSignalOpenGlProductionStaticWallBuyValidation(NativeContent.Load("colditz")));
            }
            catch (Exception ex)
            {
                failure = ex;
            }

            if (castleValidations.Count >= 2)
            {
                double scaleError = Math.Abs(castleValidations[0].MainGateScaleFactor - castleValidations[1].MainGateScaleFactor);
                double relativeScaleError = scaleError / Math.Max(1.0, Math.Abs(castleValidations[0].MainGateScaleFactor));
                for (int i = 0; i < castleValidations.Count; i++)
                {
                    castleValidations[i].RelativeScaleError = relativeScaleError;
                    castleValidations[i].Passed = castleValidations[i].Passed && relativeScaleError <= 0.06;
                }
            }

            DeadSignalOpenGlProductionStaticCoverage coverage = BuildCoverage(propValidations, castleValidations, wallBuyValidations);
            bool passed = failure == null && finalStatus.FunctionLoaderReady && coverage.Passed;
            string reportPath = Path.Combine(outputDir, "production_static_geometry_report.md");
            WriteReport(reportPath, cleanBuild, propValidations, castleValidations, wallBuyValidations, coverage, finalStatus, passed, failure);

            if (!passed)
            {
                if (failure != null) throw new InvalidOperationException("Production OpenGL static geometry probe failed. Report: " + reportPath, failure);
                throw new InvalidOperationException("Production OpenGL static geometry validation failed. Report: " + reportPath);
            }

            Console.WriteLine("Production OpenGL static geometry probe passed.");
            Console.WriteLine("Report: " + reportPath);
            Console.WriteLine("Prop captures: " + propValidations.Count.ToString(CultureInfo.InvariantCulture));
            Console.WriteLine("Castle captures: " + castleValidations.Count.ToString(CultureInfo.InvariantCulture));
        }

        private static void CaptureProps(string cleanBuild, string outputDir, List<DeadSignalOpenGlProductionStaticPropValidation> validations)
        {
            NativeContent bunker = NativeContent.Load("bunker");
            NativeContent colditz = NativeContent.Load("colditz");
            using (Form form = BuildForm(cleanBuild + " Production OpenGL Static Props", Width, Height))
            using (GpuWorldPropPassControl control = new GpuWorldPropPassControl(bunker, colditz))
            {
                control.Dock = DockStyle.Fill;
                form.Controls.Add(control);
                Exception failure = null;
                form.Shown += delegate
                {
                    try
                    {
                        validations.Add(CapturePropScenario(outputDir, "bunker", "bunker_props", bunker, control, GpuPropProbeScenario.BunkerProps));
                        validations.Add(CapturePropScenario(outputDir, "colditz", "colditz_props", colditz, control, GpuPropProbeScenario.ColditzProps));
                        validations.Add(CapturePropScenario(outputDir, "colditz", "colditz_interactions", colditz, control, GpuPropProbeScenario.Interactions));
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
                if (failure != null) throw failure;
            }
        }

        private static DeadSignalOpenGlProductionStaticPropValidation CapturePropScenario(string outputDir, string mapId, string label, NativeContent content, GpuWorldPropPassControl control, GpuPropProbeScenario scenario)
        {
            string path = Path.Combine(outputDir, label + "_gl.png");
            GpuPropValidation validation = control.CaptureFrame(path, scenario);
            GpuPropScene scene = GpuPropScene.Build(content, CameraForPropScenario(scenario, content), Width, Height, scenario);
            return new DeadSignalOpenGlProductionStaticPropValidation(mapId, label, path, validation, scene);
        }

        private static void CaptureCastle(string cleanBuild, string outputDir, List<DeadSignalOpenGlProductionStaticCastleValidation> validations, ref DeadSignalOpenGlStatus finalStatus)
        {
            NativeContent colditz = NativeContent.Load("colditz");
            using (NativeAssets assets = NativeAssets.Load(colditz))
            using (Form form = BuildForm(cleanBuild + " Production OpenGL Static Castle", 1280, 720))
            using (DeadSignalOpenGlCastleGeometryProbeControl control = new DeadSignalOpenGlCastleGeometryProbeControl(assets))
            {
                control.Dock = DockStyle.Fill;
                control.VSync = true;
                form.Controls.Add(control);
                Exception failure = null;
                DeadSignalOpenGlStatus capturedStatus = new DeadSignalOpenGlStatus();
                form.Shown += delegate
                {
                    try
                    {
                        DeadSignalOpenGlCastleProbeFrame warmup = control.CaptureFrame(GpuCastleProbeScenario.CourtyardBase);
                        if (warmup != null && warmup.Frame != null) warmup.Frame.Dispose();
                        validations.Add(CaptureCastleScenario(outputDir, "castle_courtyard", control, GpuCastleProbeScenario.CourtyardBase));
                        validations.Add(CaptureCastleScenario(outputDir, "castle_shifted", control, GpuCastleProbeScenario.ShiftedCamera));
                        validations.Add(CaptureCastleScenario(outputDir, "castle_lod", control, GpuCastleProbeScenario.LodAndCulling));
                        capturedStatus = control.Status;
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
                finalStatus = capturedStatus;
                if (failure != null) throw failure;
            }
        }

        private static DeadSignalOpenGlProductionStaticCastleValidation CaptureCastleScenario(string outputDir, string label, DeadSignalOpenGlCastleGeometryProbeControl control, GpuCastleProbeScenario scenario)
        {
            Stopwatch clock = Stopwatch.StartNew();
            DeadSignalOpenGlCastleProbeFrame frame = control.CaptureFrame(scenario);
            clock.Stop();
            string path = Path.Combine(outputDir, label + "_gl.png");
            frame.Frame.Save(path);
            using (frame.Frame)
            {
                return new DeadSignalOpenGlProductionStaticCastleValidation(label, path, frame, control.RequiredTexturesOk, clock.Elapsed.TotalMilliseconds);
            }
        }

        private static GpuPropCamera CameraForPropScenario(GpuPropProbeScenario scenario, NativeContent content)
        {
            if (scenario == GpuPropProbeScenario.ColditzProps) return new GpuPropCamera("colditz", 41.8, 36.8, -1.55, 0.02, Math.PI / 3.0);
            if (scenario == GpuPropProbeScenario.Interactions) return new GpuPropCamera("interactions", 50.8, 38.8, -2.36, -0.01, Math.PI / 3.0);
            return new GpuPropCamera("bunker", content.PlayerStartX + 2.2, content.PlayerStartY + 3.6, content.PlayerStartAngle + 0.18, 0.0, Math.PI / 3.0);
        }

        private static Form BuildForm(string title, int width, int height)
        {
            Form form = new Form();
            form.Text = title;
            form.StartPosition = FormStartPosition.CenterScreen;
            form.ClientSize = new Size(width, height);
            form.BackColor = Color.Black;
            form.FormBorderStyle = FormBorderStyle.FixedSingle;
            form.MaximizeBox = false;
            form.MinimizeBox = false;
            return form;
        }

        private static DeadSignalOpenGlProductionStaticCoverage BuildCoverage(List<DeadSignalOpenGlProductionStaticPropValidation> props, List<DeadSignalOpenGlProductionStaticCastleValidation> castles, List<DeadSignalOpenGlProductionStaticWallBuyValidation> wallBuys)
        {
            DeadSignalOpenGlProductionStaticCoverage coverage = new DeadSignalOpenGlProductionStaticCoverage();
            coverage.PropCaptures = props.Count;
            for (int i = 0; i < props.Count; i++) if (props[i].Passed) coverage.PropCapturesPassed++;
            coverage.CastleCaptures = castles.Count;
            for (int i = 0; i < castles.Count; i++) if (castles[i].Passed) coverage.CastleCapturesPassed++;
            coverage.WallBuyMaps = wallBuys.Count;
            for (int i = 0; i < wallBuys.Count; i++)
            {
                if (wallBuys[i].Passed) coverage.WallBuyMapsPassed++;
                coverage.TotalWallBuys += wallBuys[i].Total;
            }
            return coverage;
        }

        private static void WriteReport(string reportPath, string buildName, List<DeadSignalOpenGlProductionStaticPropValidation> props, List<DeadSignalOpenGlProductionStaticCastleValidation> castles, List<DeadSignalOpenGlProductionStaticWallBuyValidation> wallBuys, DeadSignalOpenGlProductionStaticCoverage coverage, DeadSignalOpenGlStatus status, bool passed, Exception failure)
        {
            using (StreamWriter writer = new StreamWriter(reportPath, false))
            {
                writer.WriteLine("# Dead Signal Production OpenGL Static Geometry Probe");
                writer.WriteLine();
                writer.WriteLine("Build: `" + buildName + "`");
                writer.WriteLine("Date UTC: `" + DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture) + "`");
                writer.WriteLine("Result: `" + (passed ? "passed" : "failed") + "`");
                writer.WriteLine();
                writer.WriteLine("This Prompt 7 probe verifies static world objects before they are promoted into the playable OpenGL frame path. It captures floor-anchored furniture, pickups, barricades, trap doors, spawn holes, mystery/ammo boxes, magic shards, searchlights, MG nests, wall doors, wall-buy anchors, and the Colditz castle scenic geometry. The gate fails if low props float, wall attachments lose their wall anchor, or the Colditz castle uses oversized/swimming scenic faces.");
                writer.WriteLine();
                writer.WriteLine("## Prop Captures");
                writer.WriteLine();
                writer.WriteLine("| Label | Map | Capture | Meshes | Shadows | Floating | Footprints | Furniture | Barricades | Floor quads | Traps | Spawn holes | Mystery | Ammo boxes | Pickups | Shards | Searchlights | MG | Doors | Health bars | Drop metadata | GPU ms | Result |");
                writer.WriteLine("|---|---|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|---|");
                for (int i = 0; i < props.Count; i++)
                {
                    DeadSignalOpenGlProductionStaticPropValidation p = props[i];
                    writer.WriteLine("| `" + p.Label + "` | `" + p.MapId + "` | `" + Path.GetFileName(p.CapturePath) + "` | " +
                        p.Meshes.ToString(CultureInfo.InvariantCulture) + " | " +
                        p.ContactShadows.ToString(CultureInfo.InvariantCulture) + " | " +
                        p.FloatingMeshes.ToString(CultureInfo.InvariantCulture) + " | " +
                        p.Footprints.ToString(CultureInfo.InvariantCulture) + " | " +
                        p.Furniture.ToString(CultureInfo.InvariantCulture) + " | " +
                        p.Barricades.ToString(CultureInfo.InvariantCulture) + " | " +
                        p.FloorQuads.ToString(CultureInfo.InvariantCulture) + " | " +
                        p.Traps.ToString(CultureInfo.InvariantCulture) + " | " +
                        p.SpawnHoles.ToString(CultureInfo.InvariantCulture) + " | " +
                        p.MysteryBoxes.ToString(CultureInfo.InvariantCulture) + " | " +
                        p.AmmoBoxes.ToString(CultureInfo.InvariantCulture) + " | " +
                        p.Pickups.ToString(CultureInfo.InvariantCulture) + " | " +
                        p.MagicShards.ToString(CultureInfo.InvariantCulture) + " | " +
                        p.Searchlights.ToString(CultureInfo.InvariantCulture) + " | " +
                        p.MgNests.ToString(CultureInfo.InvariantCulture) + " | " +
                        p.WallDoors.ToString(CultureInfo.InvariantCulture) + " | " +
                        p.HealthBars.ToString(CultureInfo.InvariantCulture) + " | " +
                        p.DropEligibleMeshes.ToString(CultureInfo.InvariantCulture) + " | " +
                        p.GpuMs.ToString("0.00", CultureInfo.InvariantCulture) + " | " +
                        (p.Passed ? "pass" : "fail") + " |");
                }
                writer.WriteLine();
                writer.WriteLine("## Colditz Castle Captures");
                writer.WriteLine();
                writer.WriteLine("| Label | Capture | Meshes | Visible | Culled | LOD0 | LOD1 | LOD2 | Triangles | Vertices | Uploads | Mesh triangles | Oversized segments | Longest edge | Gate scale | Scale drift | Textures | GL ms | Result |");
                writer.WriteLine("|---|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|---|---:|---|");
                for (int i = 0; i < castles.Count; i++)
                {
                    DeadSignalOpenGlProductionStaticCastleValidation c = castles[i];
                    writer.WriteLine("| `" + c.Label + "` | `" + Path.GetFileName(c.CapturePath) + "` | " +
                        c.Meshes.ToString(CultureInfo.InvariantCulture) + " | " +
                        c.VisibleMeshes.ToString(CultureInfo.InvariantCulture) + " | " +
                        c.CulledMeshes.ToString(CultureInfo.InvariantCulture) + " | " +
                        c.Lod0Meshes.ToString(CultureInfo.InvariantCulture) + " | " +
                        c.Lod1Meshes.ToString(CultureInfo.InvariantCulture) + " | " +
                        c.Lod2Meshes.ToString(CultureInfo.InvariantCulture) + " | " +
                        c.TriangleCount.ToString(CultureInfo.InvariantCulture) + " | " +
                        c.VertexCount.ToString(CultureInfo.InvariantCulture) + " | " +
                        c.BufferUploads.ToString(CultureInfo.InvariantCulture) + " | " +
                        c.MeshTriangles.ToString(CultureInfo.InvariantCulture) + " | " +
                        c.OversizedSegments.ToString(CultureInfo.InvariantCulture) + " | " +
                        c.LongestSegmentEdge.ToString("0.00", CultureInfo.InvariantCulture) + " | " +
                        c.MainGateScaleFactor.ToString("0.000", CultureInfo.InvariantCulture) + " | " +
                        (c.RelativeScaleError * 100.0).ToString("0.00", CultureInfo.InvariantCulture) + "% | " +
                        (c.RequiredTexturesOk ? "pass" : "fail") + " | " +
                        c.GlMs.ToString("0.00", CultureInfo.InvariantCulture) + " | " +
                        (c.Passed ? "pass" : "fail") + " |");
                }
                writer.WriteLine();
                writer.WriteLine("## Wall-Buy Anchors");
                writer.WriteLine();
                writer.WriteLine("| Map | Total | Valid weapons | Attached wall tile | Visible open face | Panel span | Near interaction anchor | Invalid | Result |");
                writer.WriteLine("|---|---:|---:|---:|---:|---:|---:|---:|---|");
                for (int i = 0; i < wallBuys.Count; i++)
                {
                    DeadSignalOpenGlProductionStaticWallBuyValidation w = wallBuys[i];
                    writer.WriteLine("| `" + w.MapId + "` | " +
                        w.Total.ToString(CultureInfo.InvariantCulture) + " | " +
                        w.ValidWeapon.ToString(CultureInfo.InvariantCulture) + " | " +
                        w.AttachedToWall.ToString(CultureInfo.InvariantCulture) + " | " +
                        w.VisibleFromOpenCell.ToString(CultureInfo.InvariantCulture) + " | " +
                        w.ValidPanel.ToString(CultureInfo.InvariantCulture) + " | " +
                        w.NearInteractionAnchor.ToString(CultureInfo.InvariantCulture) + " | " +
                        w.Invalid.ToString(CultureInfo.InvariantCulture) + " | " +
                        (w.Passed ? "pass" : "fail") + " |");
                }
                writer.WriteLine();
                writer.WriteLine("## Coverage");
                writer.WriteLine();
                writer.WriteLine("- Prop captures passed: `" + coverage.PropCapturesPassed.ToString(CultureInfo.InvariantCulture) + "/" + coverage.PropCaptures.ToString(CultureInfo.InvariantCulture) + "`");
                writer.WriteLine("- Castle captures passed: `" + coverage.CastleCapturesPassed.ToString(CultureInfo.InvariantCulture) + "/" + coverage.CastleCaptures.ToString(CultureInfo.InvariantCulture) + "`");
                writer.WriteLine("- Wall-buy maps passed: `" + coverage.WallBuyMapsPassed.ToString(CultureInfo.InvariantCulture) + "/" + coverage.WallBuyMaps.ToString(CultureInfo.InvariantCulture) + "`");
                writer.WriteLine("- Total wall buys checked: `" + coverage.TotalWallBuys.ToString(CultureInfo.InvariantCulture) + "`");
                writer.WriteLine("- Coverage result: `" + (coverage.Passed ? "pass" : "fail") + "`");
                writer.WriteLine();
                writer.WriteLine("## OpenGL");
                writer.WriteLine();
                writer.WriteLine("- Renderer: `" + status.Renderer + "`");
                writer.WriteLine("- Version: `" + status.Version + "`");
                writer.WriteLine("- Function loader ready: `" + (status.FunctionLoaderReady ? "yes" : "no") + "`");
                writer.WriteLine("- Optional functions loaded: `" + status.OptionalFunctionsLoaded.ToString(CultureInfo.InvariantCulture) + "`");
                writer.WriteLine("- Optional functions missing: `" + status.OptionalFunctionsMissing.ToString(CultureInfo.InvariantCulture) + "`");
                if (!string.IsNullOrWhiteSpace(status.LastGlError)) writer.WriteLine("- Last GL error check: `" + status.LastGlError.Replace("`", "'") + "`");
                if (!string.IsNullOrWhiteSpace(status.Error)) writer.WriteLine("- Last OpenGL error: `" + status.Error.Replace("`", "'") + "`");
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
