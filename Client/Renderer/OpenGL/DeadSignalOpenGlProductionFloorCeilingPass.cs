using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Windows.Forms;

namespace DeadSignalNative
{
    internal sealed class DeadSignalOpenGlProductionFloorValidation
    {
        public readonly string Label;
        public readonly string MapId;
        public readonly string CaptureName;
        public readonly int FloorQuads;
        public readonly int CeilingQuads;
        public readonly int SkyPixels;
        public readonly int BackdropQuads;
        public readonly int UniqueTextures;
        public readonly int TotalQuads;
        public readonly int Vertices;
        public readonly int BufferUploads;
        public readonly double GlRenderMs;
        public readonly double ReferenceMs;
        public readonly double MeanDelta;
        public readonly double MaxDelta;
        public readonly bool ClosedRoom;
        public readonly bool ExteriorView;
        public readonly bool Transition;
        public readonly bool SplitScreen;
        public readonly bool Passed;
        public readonly string Notes;

        public DeadSignalOpenGlProductionFloorValidation(string label, string mapId, string captureName, int floorQuads, int ceilingQuads, int skyPixels, int backdropQuads, int uniqueTextures, int totalQuads, int vertices, int bufferUploads, double glRenderMs, double referenceMs, double meanDelta, double maxDelta, bool closedRoom, bool exteriorView, bool transition, bool splitScreen, bool passed, string notes)
        {
            Label = label ?? "";
            MapId = mapId ?? "";
            CaptureName = captureName ?? "";
            FloorQuads = floorQuads;
            CeilingQuads = ceilingQuads;
            SkyPixels = skyPixels;
            BackdropQuads = backdropQuads;
            UniqueTextures = uniqueTextures;
            TotalQuads = totalQuads;
            Vertices = vertices;
            BufferUploads = bufferUploads;
            GlRenderMs = glRenderMs;
            ReferenceMs = referenceMs;
            MeanDelta = meanDelta;
            MaxDelta = maxDelta;
            ClosedRoom = closedRoom;
            ExteriorView = exteriorView;
            Transition = transition;
            SplitScreen = splitScreen;
            Passed = passed;
            Notes = notes ?? "";
        }
    }

    internal sealed class DeadSignalOpenGlProductionFloorStability
    {
        public readonly string Label;
        public readonly string MapId;
        public readonly string RoomId;
        public readonly bool FloorRow;
        public readonly int CheckedAnchors;
        public readonly int MatchedAnchors;
        public readonly bool Passed;

        public DeadSignalOpenGlProductionFloorStability(string label, string mapId, string roomId, bool floorRow, int checkedAnchors, int matchedAnchors)
        {
            Label = label ?? "";
            MapId = mapId ?? "";
            RoomId = roomId ?? "";
            FloorRow = floorRow;
            CheckedAnchors = checkedAnchors;
            MatchedAnchors = matchedAnchors;
            Passed = checkedAnchors > 0 && checkedAnchors == matchedAnchors;
        }
    }

    internal sealed class DeadSignalOpenGlProductionFloorCoverage
    {
        public int Captures;
        public int ClosedRoomCaptures;
        public int ClosedRoomCeilingCaptures;
        public int ExteriorSkyCaptures;
        public int TransitionCaptures;
        public int SplitCaptures;
        public int SplitSingleUploadCaptures;
        public int StabilityPairs;
        public int StabilityPassed;

        public bool Passed
        {
            get
            {
                return Captures >= 8 &&
                    ClosedRoomCaptures >= 4 &&
                    ClosedRoomCeilingCaptures >= ClosedRoomCaptures &&
                    ExteriorSkyCaptures >= 2 &&
                    TransitionCaptures >= 2 &&
                    SplitCaptures >= 1 &&
                    SplitSingleUploadCaptures >= SplitCaptures &&
                    StabilityPairs >= 3 &&
                    StabilityPassed >= StabilityPairs;
            }
        }
    }

    internal static class DeadSignalOpenGlProductionFloorCeilingProbe
    {
        private const int SingleWidth = 960;
        private const int SingleHeight = 540;
        private const int SplitWidth = 1280;
        private const int SplitHeight = 720;

        public static void Run(string buildName)
        {
            string cleanBuild = string.IsNullOrWhiteSpace(buildName) ? "Client" : buildName.Trim();
            string root = AppDomain.CurrentDomain.BaseDirectory;
            string stamp = DateTime.UtcNow.ToString("yyyyMMdd_HHmmss", CultureInfo.InvariantCulture);
            string outputDir = Path.Combine(root, "diagnostics", "ogl_prod_floor", "floor_" + SafeName(cleanBuild) + "_" + stamp);
            Directory.CreateDirectory(outputDir);

            List<DeadSignalOpenGlProductionFloorValidation> validations = new List<DeadSignalOpenGlProductionFloorValidation>();
            List<DeadSignalOpenGlProductionFloorStability> stabilities = new List<DeadSignalOpenGlProductionFloorStability>();
            DeadSignalOpenGlStatus finalStatus = new DeadSignalOpenGlStatus();
            Exception failure = null;

            try
            {
                CaptureBunker(cleanBuild, outputDir, validations, stabilities, ref finalStatus);
                CaptureColditz(cleanBuild, outputDir, validations, stabilities, ref finalStatus);
                CaptureSplit(cleanBuild, outputDir, validations, ref finalStatus);
            }
            catch (Exception ex)
            {
                failure = ex;
            }

            DeadSignalOpenGlProductionFloorCoverage coverage = BuildCoverage(validations, stabilities);
            bool passed = failure == null && finalStatus.FunctionLoaderReady && coverage.Passed;
            for (int i = 0; i < validations.Count; i++) passed = passed && validations[i].Passed;
            for (int i = 0; i < stabilities.Count; i++) passed = passed && stabilities[i].Passed;

            string reportPath = Path.Combine(outputDir, "production_floor_ceiling_report.md");
            using (StreamWriter writer = new StreamWriter(reportPath, false))
            {
                writer.WriteLine("# Dead Signal Production OpenGL Floors, Ceilings, Sky, And Transitions Probe");
                writer.WriteLine();
                writer.WriteLine("Build: `" + cleanBuild + "`");
                writer.WriteLine("Date UTC: `" + DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture) + "`");
                writer.WriteLine("Result: `" + (passed ? "passed" : "failed") + "`");
                writer.WriteLine();
                writer.WriteLine("This probe promotes the perspective floor, ceiling, and exterior sky path from diagnostic rendering toward production readiness. It uses `GpuFloorScene.Build`, world-space UVs, real texture-atlas source rectangles, split-screen viewports, and room-aware checks for Bunker mood lighting, Colditz closed-room ceilings, exterior sky/courtyard views, and outside-to-inside transitions.");
                writer.WriteLine();
                writer.WriteLine("## Captures");
                writer.WriteLine();
                writer.WriteLine("| Label | Map | Capture | Floor quads | Ceiling quads | Sky pixels | Backdrop quads | Textures | Total quads | Vertices | Buffer uploads | GL ms | Reference ms | Mean delta | Max delta | Tags | Result | Notes |");
                writer.WriteLine("|---|---|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|---|---|---|");
                for (int i = 0; i < validations.Count; i++) WriteValidationRow(writer, validations[i]);
                writer.WriteLine();
                writer.WriteLine("## Texture Stability");
                writer.WriteLine();
                writer.WriteLine("| Label | Map | Room | Plane | Anchors | Matched | Result |");
                writer.WriteLine("|---|---|---|---|---:|---:|---|");
                for (int i = 0; i < stabilities.Count; i++) WriteStabilityRow(writer, stabilities[i]);
                writer.WriteLine();
                writer.WriteLine("## Coverage");
                writer.WriteLine();
                writer.WriteLine("- Captures: `" + coverage.Captures.ToString(CultureInfo.InvariantCulture) + "`");
                writer.WriteLine("- Closed room captures: `" + coverage.ClosedRoomCaptures.ToString(CultureInfo.InvariantCulture) + "`");
                writer.WriteLine("- Closed room captures with ceilings: `" + coverage.ClosedRoomCeilingCaptures.ToString(CultureInfo.InvariantCulture) + "`");
                writer.WriteLine("- Exterior sky captures: `" + coverage.ExteriorSkyCaptures.ToString(CultureInfo.InvariantCulture) + "`");
                writer.WriteLine("- Transition captures: `" + coverage.TransitionCaptures.ToString(CultureInfo.InvariantCulture) + "`");
                writer.WriteLine("- Split-screen captures: `" + coverage.SplitCaptures.ToString(CultureInfo.InvariantCulture) + "`");
                writer.WriteLine("- Split-screen single-upload captures: `" + coverage.SplitSingleUploadCaptures.ToString(CultureInfo.InvariantCulture) + "`");
                writer.WriteLine("- Texture stability pairs: `" + coverage.StabilityPassed.ToString(CultureInfo.InvariantCulture) + "/" + coverage.StabilityPairs.ToString(CultureInfo.InvariantCulture) + "`");
                writer.WriteLine("- Coverage result: `" + (coverage.Passed ? "pass" : "fail") + "`");
                writer.WriteLine();
                writer.WriteLine("## OpenGL");
                writer.WriteLine();
                writer.WriteLine("- Renderer: `" + finalStatus.Renderer + "`");
                writer.WriteLine("- Version: `" + finalStatus.Version + "`");
                writer.WriteLine("- Function loader ready: `" + (finalStatus.FunctionLoaderReady ? "yes" : "no") + "`");
                writer.WriteLine("- Optional functions loaded: `" + finalStatus.OptionalFunctionsLoaded.ToString(CultureInfo.InvariantCulture) + "`");
                writer.WriteLine("- Optional functions missing: `" + finalStatus.OptionalFunctionsMissing.ToString(CultureInfo.InvariantCulture) + "`");
                if (!string.IsNullOrWhiteSpace(finalStatus.LastGlError)) writer.WriteLine("- Last GL error check: `" + finalStatus.LastGlError.Replace("`", "'") + "`");
                if (!string.IsNullOrWhiteSpace(finalStatus.Error)) writer.WriteLine("- Last OpenGL error: `" + finalStatus.Error.Replace("`", "'") + "`");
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

            if (!passed)
            {
                if (failure != null) throw new InvalidOperationException("Production OpenGL floor/ceiling probe failed. Report: " + reportPath, failure);
                throw new InvalidOperationException("Production OpenGL floor/ceiling validation failed. Report: " + reportPath);
            }

            Console.WriteLine("Production OpenGL floor/ceiling probe passed.");
            Console.WriteLine("Report: " + reportPath);
            Console.WriteLine("Captures: " + validations.Count.ToString(CultureInfo.InvariantCulture));
        }

        private static void CaptureBunker(string cleanBuild, string outputDir, List<DeadSignalOpenGlProductionFloorValidation> validations, List<DeadSignalOpenGlProductionFloorStability> stabilities, ref DeadSignalOpenGlStatus finalStatus)
        {
            NativeContent content = NativeContent.Load("bunker");
            using (NativeAssets assets = NativeAssets.Load(content))
            using (Form form = BuildForm(cleanBuild + " Production OpenGL Floors - Bunker", SingleWidth, SingleHeight))
            using (DeadSignalOpenGlFloorPassProbeControl control = new DeadSignalOpenGlFloorPassProbeControl(content, assets))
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
                        GpuFloorCamera primary = CameraForRoom(content, "core", "bunker_core_primary", content.PlayerStartAngle, 0.0);
                        GpuFloorCamera shifted = new GpuFloorCamera("bunker_core_walk_turn", primary.X + 0.18, primary.Y + 0.10, primary.Yaw + 0.026, primary.Pitch + 2.0, primary.Fov);
                        CaptureResult a = CaptureSingle(outputDir, "bunker", control, assets, content, primary, "bunker_mood_primary", false, 6, 12, true, false, false, false, 500, 180);
                        CaptureResult b = CaptureSingle(outputDir, "bunker", control, assets, content, shifted, "bunker_walk_turn_stability", false, 6, 12, true, false, false, false, 500, 180);
                        validations.Add(a.Validation);
                        validations.Add(b.Validation);
                        RoomDef room = RoomById(content, "core");
                        stabilities.Add(ValidateAnchors("bunker_core_floor_walk_turn", "bunker", room, a.Scene, b.Scene, true));
                        stabilities.Add(ValidateAnchors("bunker_core_ceiling_walk_turn", "bunker", room, a.Scene, b.Scene, false));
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

        private static void CaptureColditz(string cleanBuild, string outputDir, List<DeadSignalOpenGlProductionFloorValidation> validations, List<DeadSignalOpenGlProductionFloorStability> stabilities, ref DeadSignalOpenGlStatus finalStatus)
        {
            NativeContent content = NativeContent.Load("colditz");
            using (NativeAssets assets = NativeAssets.Load(content))
            using (Form form = BuildForm(cleanBuild + " Production OpenGL Floors - Colditz", SingleWidth, SingleHeight))
            using (DeadSignalOpenGlFloorPassProbeControl control = new DeadSignalOpenGlFloorPassProbeControl(content, assets))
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
                        GpuFloorCamera chapel = CameraForRoom(content, "chapel", "colditz_chapel_closed", -Math.PI / 2.0, 0.0);
                        GpuFloorCamera quarters = CameraForRoom(content, "quarters", "colditz_quarters_closed", 0.0, 0.0);
                        GpuFloorCamera attic = CameraForRoom(content, "attic", "colditz_attic_roof_transition", Math.PI / 2.0, -4.0);
                        GpuFloorCamera inner = CameraForRoom(content, "inner", "colditz_inner_courtyard_sky", -Math.PI / 2.0, -14.0);
                        GpuFloorCamera outer = CameraForRoom(content, "outer", "colditz_outer_courtyard_sky", Math.PI, -12.0);
                        GpuFloorCamera gatehouse = CameraForRoom(content, "gatehouse", "colditz_gatehouse_transition", -Math.PI / 2.0, -1.0);

                        CaptureResult chapelResult = CaptureSingle(outputDir, "colditz", control, assets, content, chapel, "colditz_chapel_closed_ceiling", false, 6, 12, true, false, false, false, 500, 180);
                        CaptureResult quartersResult = CaptureSingle(outputDir, "colditz", control, assets, content, quarters, "colditz_quarters_closed_ceiling", false, 6, 12, true, false, false, false, 500, 180);
                        CaptureResult atticResult = CaptureSingle(outputDir, "colditz", control, assets, content, attic, "colditz_attic_roof_transition_ceiling", false, 6, 12, true, false, true, false, 500, 180);
                        CaptureResult innerResult = CaptureSingle(outputDir, "colditz", control, assets, content, inner, "colditz_inner_courtyard_exterior_sky", true, 6, 12, false, true, true, false, 500, 0);
                        CaptureResult outerResult = CaptureSingle(outputDir, "colditz", control, assets, content, outer, "colditz_outer_courtyard_exterior_sky", true, 6, 12, false, true, false, false, 500, 0);
                        CaptureResult gatehouseResult = CaptureSingle(outputDir, "colditz", control, assets, content, gatehouse, "colditz_gatehouse_inside_transition", false, 6, 12, true, false, true, false, 500, 180);

                        validations.Add(chapelResult.Validation);
                        validations.Add(quartersResult.Validation);
                        validations.Add(atticResult.Validation);
                        validations.Add(innerResult.Validation);
                        validations.Add(outerResult.Validation);
                        validations.Add(gatehouseResult.Validation);

                        stabilities.Add(ValidateAnchors("colditz_chapel_floor_walk_turn", "colditz", RoomById(content, "chapel"), chapelResult.Scene, OffsetScene(content, chapel, false), true));
                        stabilities.Add(ValidateAnchors("colditz_chapel_ceiling_walk_turn", "colditz", RoomById(content, "chapel"), chapelResult.Scene, OffsetScene(content, chapel, false), false));
                        stabilities.Add(ValidateAnchors("colditz_courtyard_floor_walk_turn", "colditz", RoomById(content, "inner"), innerResult.Scene, OffsetScene(content, inner, true), true));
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

        private static void CaptureSplit(string cleanBuild, string outputDir, List<DeadSignalOpenGlProductionFloorValidation> validations, ref DeadSignalOpenGlStatus finalStatus)
        {
            NativeContent content = NativeContent.Load("bunker");
            using (NativeAssets assets = NativeAssets.Load(content))
            using (Form form = BuildForm(cleanBuild + " Production OpenGL Split Floors", SplitWidth, SplitHeight))
            using (DeadSignalOpenGlFloorPassProbeControl control = new DeadSignalOpenGlFloorPassProbeControl(content, assets))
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
                        int half = Math.Max(1, control.Width / 2);
                        GpuFloorScene left = GpuFloorScene.Build(content, new GpuFloorCamera("split_left", content.PlayerStartX, content.PlayerStartY, content.PlayerStartAngle, 0.0, Math.PI / 3.0), half, control.Height, false, 6, 12);
                        GpuFloorScene right = GpuFloorScene.Build(content, new GpuFloorCamera("split_right", content.PlayerStartX + 1.25, content.PlayerStartY + 0.75, content.PlayerStartAngle + 0.35, 0.0, Math.PI / 3.0), control.Width - half, control.Height, false, 6, 12);
                        GpuFloorViewportScene[] scenes = new GpuFloorViewportScene[]
                        {
                            new GpuFloorViewportScene(left, 0, 0),
                            new GpuFloorViewportScene(right, half, 0)
                        };
                        validations.Add(CaptureScenes(outputDir, "bunker", control, assets, scenes, "split_screen_floor_sharp_single_upload", true, false, false, false, true, 1200, 360).Validation);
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

        private static CaptureResult CaptureSingle(string outputDir, string mapId, DeadSignalOpenGlFloorPassProbeControl control, NativeAssets assets, NativeContent content, GpuFloorCamera camera, string label, bool night, int rowStep, int colStep, bool closedRoom, bool exteriorView, bool transition, bool splitScreen, int minFloorQuads, int minCeilingQuads)
        {
            GpuFloorScene scene = GpuFloorScene.Build(content, camera, control.Width, control.Height, night, rowStep, colStep);
            GpuFloorViewportScene[] scenes = new GpuFloorViewportScene[] { new GpuFloorViewportScene(scene, 0, 0) };
            return CaptureScenes(outputDir, mapId, control, assets, scenes, label, false, closedRoom, exteriorView, transition, splitScreen, minFloorQuads, minCeilingQuads);
        }

        private static CaptureResult CaptureScenes(string outputDir, string mapId, DeadSignalOpenGlFloorPassProbeControl control, NativeAssets assets, GpuFloorViewportScene[] scenes, string label, bool divider, bool closedRoom, bool exteriorView, bool transition, bool splitScreen, int minFloorQuads, int minCeilingQuads)
        {
            Stopwatch glClock = Stopwatch.StartNew();
            DeadSignalOpenGlFloorProbeFrame frame = control.CaptureFrame(scenes, divider);
            glClock.Stop();
            string shortLabel = ShortName(label, 42);
            string capturePath = Path.Combine(outputDir, shortLabel + "_gl.png");
            string referencePath = Path.Combine(outputDir, shortLabel + "_ref.png");
            frame.Frame.Save(capturePath, ImageFormat.Png);

            Stopwatch refClock = Stopwatch.StartNew();
            Bitmap reference = scenes.Length == 1
                ? DeadSignalOpenGlFloorReferenceRenderer.Render(scenes[0].Scene, assets)
                : DeadSignalOpenGlFloorReferenceRenderer.RenderSplit(scenes, assets, control.Width, control.Height, divider);
            refClock.Stop();
            reference.Save(referencePath, ImageFormat.Png);

            GpuFloorImageDelta delta;
            using (frame.Frame)
            using (reference)
            using (Bitmap glCapture = new Bitmap(capturePath))
            {
                delta = GpuFloorImageDelta.Compare(glCapture, reference);
            }

            List<string> notes = new List<string>();
            bool hasFloor = frame.FloorQuads >= minFloorQuads;
            if (!hasFloor) notes.Add("floor-quads-low");
            bool closedRoomOk = !closedRoom || (frame.CeilingQuads >= minCeilingQuads && frame.SkyPixels == 0);
            if (!closedRoomOk) notes.Add("closed-room-ceiling-missing");
            bool exteriorOk = !exteriorView || (frame.SkyPixels > Math.Max(1, control.Width * control.Height / 8) && frame.BackdropQuads > 0);
            if (!exteriorOk) notes.Add("exterior-sky-missing");
            bool splitOk = !splitScreen || (frame.BufferUploads == 1 && frame.FloorQuads >= minFloorQuads && frame.CeilingQuads >= minCeilingQuads);
            if (!splitOk) notes.Add("split-screen-upload-or-density");
            bool closeEnough = delta.Mean < 42.0 && delta.Max < 252.0;
            if (!closeEnough) notes.Add("reference-delta-high");
            bool saneBatch = frame.BufferUploads == 1 && frame.VertexCount == frame.QuadCount * 6 && frame.QuadCount >= frame.FloorQuads + frame.CeilingQuads;
            if (!saneBatch) notes.Add("batch-state-invalid");
            bool enoughTextures = frame.UniqueTextures >= 2;
            if (!enoughTextures) notes.Add("texture-variety-low");
            bool passed = hasFloor && closedRoomOk && exteriorOk && splitOk && closeEnough && saneBatch && enoughTextures;
            if (notes.Count == 0) notes.Add("ok");

            DeadSignalOpenGlProductionFloorValidation validation = new DeadSignalOpenGlProductionFloorValidation(
                label,
                mapId,
                Path.GetFileName(capturePath),
                frame.FloorQuads,
                frame.CeilingQuads,
                frame.SkyPixels,
                frame.BackdropQuads,
                frame.UniqueTextures,
                frame.QuadCount,
                frame.VertexCount,
                frame.BufferUploads,
                glClock.Elapsed.TotalMilliseconds,
                refClock.Elapsed.TotalMilliseconds,
                delta.Mean,
                delta.Max,
                closedRoom,
                exteriorView,
                transition,
                splitScreen,
                passed,
                string.Join(",", notes.ToArray()));
            return new CaptureResult(validation, scenes.Length > 0 ? scenes[0].Scene : null);
        }

        private static DeadSignalOpenGlProductionFloorStability ValidateAnchors(string label, string mapId, RoomDef room, GpuFloorScene first, GpuFloorScene second, bool floorRow)
        {
            int checkedAnchors = 0;
            int matchedAnchors = 0;
            if (room != null && first != null && second != null)
            {
                for (int i = 0; i < 8; i++)
                {
                    double px = room.X + Math.Max(1.0, room.W * (0.18 + i * 0.08));
                    double py = room.Y + Math.Max(1.0, room.H * (0.22 + (i % 4) * 0.13));
                    if (px >= room.X + room.W - 0.8) px = room.X + room.W - 0.8;
                    if (py >= room.Y + room.H - 0.8) py = room.Y + room.H - 0.8;
                    bool skyA;
                    bool skyB;
                    int a = first.TextureForWorldPoint(px, py, floorRow, out skyA);
                    int b = second.TextureForWorldPoint(px, py, floorRow, out skyB);
                    if (a < 0 && !skyA) continue;
                    checkedAnchors++;
                    if (a == b && skyA == skyB) matchedAnchors++;
                }
            }
            return new DeadSignalOpenGlProductionFloorStability(label, mapId, room != null ? room.Id : "", floorRow, checkedAnchors, matchedAnchors);
        }

        private static GpuFloorScene OffsetScene(NativeContent content, GpuFloorCamera camera, bool night)
        {
            GpuFloorCamera shifted = new GpuFloorCamera(camera.Name + "_offset", camera.X + 0.18, camera.Y + 0.10, camera.Yaw + 0.026, camera.Pitch + 2.0, camera.Fov);
            return GpuFloorScene.Build(content, shifted, SingleWidth, SingleHeight, night, 6, 12);
        }

        private static DeadSignalOpenGlProductionFloorCoverage BuildCoverage(List<DeadSignalOpenGlProductionFloorValidation> validations, List<DeadSignalOpenGlProductionFloorStability> stabilities)
        {
            DeadSignalOpenGlProductionFloorCoverage coverage = new DeadSignalOpenGlProductionFloorCoverage();
            coverage.Captures = validations.Count;
            for (int i = 0; i < validations.Count; i++)
            {
                DeadSignalOpenGlProductionFloorValidation v = validations[i];
                if (v.ClosedRoom)
                {
                    coverage.ClosedRoomCaptures++;
                    if (v.CeilingQuads > 0 && v.SkyPixels == 0) coverage.ClosedRoomCeilingCaptures++;
                }
                if (v.ExteriorView && v.SkyPixels > 0 && v.BackdropQuads > 0) coverage.ExteriorSkyCaptures++;
                if (v.Transition) coverage.TransitionCaptures++;
                if (v.SplitScreen)
                {
                    coverage.SplitCaptures++;
                    if (v.BufferUploads == 1) coverage.SplitSingleUploadCaptures++;
                }
            }
            coverage.StabilityPairs = stabilities.Count;
            for (int i = 0; i < stabilities.Count; i++)
            {
                if (stabilities[i].Passed) coverage.StabilityPassed++;
            }
            return coverage;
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

        private static GpuFloorCamera CameraForRoom(NativeContent content, string id, string name, double yaw, double pitch)
        {
            RoomDef room = RoomById(content, id);
            if (room != null) return new GpuFloorCamera(name, room.X + room.W * 0.52, room.Y + room.H * 0.55, yaw, pitch, Math.PI / 3.0);
            return new GpuFloorCamera(name, content.PlayerStartX, content.PlayerStartY, content.PlayerStartAngle, pitch, Math.PI / 3.0);
        }

        private static RoomDef RoomById(NativeContent content, string id)
        {
            if (content == null) return null;
            for (int i = 0; i < content.Rooms.Count; i++)
            {
                RoomDef room = content.Rooms[i];
                if (string.Equals(room.Id, id, StringComparison.OrdinalIgnoreCase)) return room;
            }
            return null;
        }

        private static void WriteValidationRow(StreamWriter writer, DeadSignalOpenGlProductionFloorValidation v)
        {
            string tags = (v.ClosedRoom ? "closed " : "") + (v.ExteriorView ? "exterior " : "") + (v.Transition ? "transition " : "") + (v.SplitScreen ? "split" : "");
            writer.WriteLine("| `" + v.Label + "` | `" + v.MapId + "` | `" + v.CaptureName + "` | " +
                v.FloorQuads.ToString(CultureInfo.InvariantCulture) + " | " +
                v.CeilingQuads.ToString(CultureInfo.InvariantCulture) + " | " +
                v.SkyPixels.ToString(CultureInfo.InvariantCulture) + " | " +
                v.BackdropQuads.ToString(CultureInfo.InvariantCulture) + " | " +
                v.UniqueTextures.ToString(CultureInfo.InvariantCulture) + " | " +
                v.TotalQuads.ToString(CultureInfo.InvariantCulture) + " | " +
                v.Vertices.ToString(CultureInfo.InvariantCulture) + " | " +
                v.BufferUploads.ToString(CultureInfo.InvariantCulture) + " | " +
                v.GlRenderMs.ToString("0.00", CultureInfo.InvariantCulture) + " | " +
                v.ReferenceMs.ToString("0.00", CultureInfo.InvariantCulture) + " | " +
                v.MeanDelta.ToString("0.00", CultureInfo.InvariantCulture) + " | " +
                v.MaxDelta.ToString("0.00", CultureInfo.InvariantCulture) + " | `" +
                tags.Trim() + "` | " +
                (v.Passed ? "pass" : "fail") + " | `" + v.Notes.Replace("`", "'") + "` |");
        }

        private static void WriteStabilityRow(StreamWriter writer, DeadSignalOpenGlProductionFloorStability s)
        {
            writer.WriteLine("| `" + s.Label + "` | `" + s.MapId + "` | `" + s.RoomId + "` | `" + (s.FloorRow ? "floor" : "ceiling") + "` | " +
                s.CheckedAnchors.ToString(CultureInfo.InvariantCulture) + " | " +
                s.MatchedAnchors.ToString(CultureInfo.InvariantCulture) + " | " +
                (s.Passed ? "pass" : "fail") + " |");
        }

        private static string SafeName(string value)
        {
            foreach (char c in Path.GetInvalidFileNameChars()) value = value.Replace(c, '_');
            return value.Replace(' ', '_');
        }

        private static string ShortName(string value, int maxLength)
        {
            string safe = SafeName(value ?? "");
            maxLength = Math.Max(8, maxLength);
            if (safe.Length <= maxLength) return safe;
            return safe.Substring(0, maxLength);
        }

        private sealed class CaptureResult
        {
            public readonly DeadSignalOpenGlProductionFloorValidation Validation;
            public readonly GpuFloorScene Scene;

            public CaptureResult(DeadSignalOpenGlProductionFloorValidation validation, GpuFloorScene scene)
            {
                Validation = validation;
                Scene = scene;
            }
        }
    }
}
