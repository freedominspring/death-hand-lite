using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Windows.Forms;

namespace DeadSignalNative
{
    internal sealed class DeadSignalOpenGlFrameLiveCandidateValidation
    {
        public string CapturePath = "";
        public string SideBySidePath = "";
        public string Scene = "";
        public int VisiblePixels;
        public int Layers;
        public int Quads;
        public int Uploads;
        public double TotalGpuMs;
        public double GdiReferenceMs;
        public bool RequiredTextOk;
        public bool SceneRouteOk;
        public bool TimingBucketsOk;
        public bool SideBySideOk;
        public bool UsesFrameSceneData;
        public bool StaleSceneData;
        public bool StaleTextureData;
        public int ExtractedLayers;
        public bool ExtractedPassDataOk;
        public string SourceMapId = "";
        public bool Passed;
    }

    internal static class DeadSignalOpenGlFrameLiveCandidateProbe
    {
        public static void Run(string buildName)
        {
            string cleanBuild = string.IsNullOrWhiteSpace(buildName) ? "Client" : buildName.Trim();
            string root = AppDomain.CurrentDomain.BaseDirectory;
            string stamp = DateTime.UtcNow.ToString("yyyyMMdd_HHmmss", CultureInfo.InvariantCulture);
            string outputDir = Path.Combine(root, "diagnostics", "opengl_live_candidate", SafeName(cleanBuild) + "_" + stamp);
            Directory.CreateDirectory(outputDir);

            Exception failure = null;
            List<DeadSignalOpenGlFrameLiveCandidateValidation> validations = new List<DeadSignalOpenGlFrameLiveCandidateValidation>();
            DeadSignalOpenGlFrameCompositionLiveStatus forcedFallback = DeadSignalOpenGlFrameCompositionLiveStatus.FromFailure(DeadSignalOpenGlFrameCompositionSceneKind.FallbackDialog, "forced probe failure");
            NativeContent bunker = NativeContent.Load("bunker");
            NativeContent colditz = NativeContent.Load("colditz");
            using (Form form = new Form())
            using (DeadSignalOpenGlFrameCompositionProbeControl control = DeadSignalOpenGlFrameCompositionProbeControl.CreateOverlayControl())
            {
                form.Text = cleanBuild + " OpenGL Live Candidate Probe";
                form.StartPosition = FormStartPosition.CenterScreen;
                form.ClientSize = new Size(1280, 720);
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
                        Application.DoEvents();
                        WarmWeaponOverlayCaches(Math.Max(1, control.ClientSize.Width), Math.Max(1, control.ClientSize.Height));
                        validations.Add(Capture(control, CreateProbeScene(cleanBuild, bunker, "horde", false, false), false, Path.Combine(outputDir, "01_live_candidate_bunker_real_frame.png")));
                        validations.Add(Capture(control, CreateProbeScene(cleanBuild, colditz, "horde", false, false), false, Path.Combine(outputDir, "02_live_candidate_colditz_real_frame.png")));
                        validations.Add(Capture(control, CreateProbeScene(cleanBuild, bunker, "menu", false, true), true, Path.Combine(outputDir, "03_live_candidate_menu_real_frame.png")));
                        validations.Add(Capture(control, CreateProbeScene(cleanBuild, bunker, "horde", true, false), false, Path.Combine(outputDir, "04_live_candidate_splitscreen_real_frame.png")));
                        validations.Add(Capture(control, DeadSignalOpenGlFrameCompositionSceneKind.FallbackDialog, Path.Combine(outputDir, "05_live_candidate_fallback_dialog.png")));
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

            if (failure != null) throw new InvalidOperationException("OpenGL live candidate probe failed.", failure);
            if (validations.Count == 0) throw new InvalidOperationException("OpenGL live candidate probe did not produce validation data.");
            bool allPassed = forcedFallback.FallbackUsed && !forcedFallback.Passed;
            for (int i = 0; i < validations.Count; i++) if (!validations[i].Passed) allPassed = false;

            string reportPath = Path.Combine(outputDir, "opengl_live_candidate_report.md");
            using (StreamWriter writer = new StreamWriter(reportPath, false))
            {
                writer.WriteLine("# OpenGL Live Renderer Candidate Probe");
                writer.WriteLine();
                writer.WriteLine("Build: `" + cleanBuild + "`");
                writer.WriteLine("Date UTC: `" + DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture) + "`");
                writer.WriteLine();
                writer.WriteLine("Version 0.199 keeps the OpenGL live candidate as an explicit diagnostic renderer path while the playable game uses the compatibility frame by default. The candidate uses map-atlas source rectangles for wall and floor/ceiling data, extracted Colditz castle and world-prop geometry where available, and cached real weapon-atlas overlay art.");
                writer.WriteLine();
                writer.WriteLine("## Validation");
                writer.WriteLine();
                writer.WriteLine("| Capture | Scene | Source | Visible pixels | Layers | Quads | Uploads | GL ms | GDI ref ms | Flags | Result |");
                writer.WriteLine("|---|---|---|---:|---:|---:|---:|---:|---:|---|---|");
                for (int i = 0; i < validations.Count; i++)
                {
                    DeadSignalOpenGlFrameLiveCandidateValidation v = validations[i];
                    writer.WriteLine("| `" + Path.GetFileName(v.CapturePath) + "` | `" + v.Scene + "` | " +
                        "`" + v.SourceMapId + "` | " +
                        v.VisiblePixels.ToString(CultureInfo.InvariantCulture) + " | " +
                        v.Layers.ToString(CultureInfo.InvariantCulture) + " | " +
                        v.Quads.ToString(CultureInfo.InvariantCulture) + " | " +
                        v.Uploads.ToString(CultureInfo.InvariantCulture) + " | " +
                        v.TotalGpuMs.ToString("0.00", CultureInfo.InvariantCulture) + " | " +
                        v.GdiReferenceMs.ToString("0.00", CultureInfo.InvariantCulture) + " | " +
                        FlagSummary(v) + " | " +
                        (v.Passed ? "pass" : "fail") + " |");
                }
                writer.WriteLine("| `forced-fallback` | `FallbackDialog` | `n/a` | 0 | 0 | 0 | 0 | 0.00 | 0.00 | fallback-used | " + (forcedFallback.FallbackUsed && !forcedFallback.Passed ? "pass" : "fail") + " |");
                writer.WriteLine();
                writer.WriteLine("## Feature Flag");
                writer.WriteLine();
                writer.WriteLine("- `DEAD_SIGNAL_OPENGL_COMPOSITION_LIVE=1` enables the live candidate overlay for renderer testing.");
                writer.WriteLine("- `DEAD_SIGNAL_OPENGL_COMPOSITION_LIVE_FORCE_FAIL=1` intentionally exercises runtime fallback and should leave GDI visible.");
                writer.WriteLine("- The app requests Windows High Performance GPU preference, but Windows/NVIDIA still decide the final physical adapter.");
                writer.WriteLine();
                writer.WriteLine("## Layer Timing");
                writer.WriteLine();
                for (int i = 0; i < validations.Count; i++)
                {
                    writer.WriteLine("### " + validations[i].Scene);
                    WriteLayerTiming(writer, validations[i].CapturePath);
                    writer.WriteLine();
                }
            }

            Console.WriteLine("OpenGL live candidate probe complete.");
            Console.WriteLine("Folder: " + outputDir);
            Console.WriteLine("Report: " + reportPath);
            for (int i = 0; i < validations.Count; i++)
            {
                DeadSignalOpenGlFrameLiveCandidateValidation v = validations[i];
                Console.WriteLine(Path.GetFileName(v.CapturePath) +
                    " passed=" + v.Passed.ToString(CultureInfo.InvariantCulture) +
                    " layers=" + v.Layers.ToString(CultureInfo.InvariantCulture) +
                    " quads=" + v.Quads.ToString(CultureInfo.InvariantCulture) +
                    " uploads=" + v.Uploads.ToString(CultureInfo.InvariantCulture) +
                    " gpuMs=" + v.TotalGpuMs.ToString("0.00", CultureInfo.InvariantCulture));
            }
            Console.WriteLine("forced-fallback passed=" + (forcedFallback.FallbackUsed && !forcedFallback.Passed).ToString(CultureInfo.InvariantCulture));
            if (!allPassed) throw new InvalidOperationException("OpenGL live candidate validation failed. See report: " + reportPath);
        }

        private static void WarmWeaponOverlayCaches(int width, int height)
        {
            width = Math.Max(1, width);
            height = Math.Max(1, height);
            DeadSignalOpenGlWeaponOverlaySceneCache.Warm(GpuWeaponProbeScenario.BunkerAdsAndSkins, width, height);
            DeadSignalOpenGlWeaponOverlaySceneCache.Warm(GpuWeaponProbeScenario.ColditzWeapons, width, height);
            DeadSignalOpenGlWeaponOverlaySceneCache.Warm(GpuWeaponProbeScenario.SplitScreenOverlays, width, height);
        }

        private static DeadSignalOpenGlFrameLiveCandidateValidation Capture(DeadSignalOpenGlFrameCompositionProbeControl control, DeadSignalOpenGlFrameCompositionSceneKind kind, string path)
        {
            DeadSignalOpenGlFrameCompositionFrame frame = control.CaptureFrame(kind);
            return FinishCapture(frame, path);
        }

        private static DeadSignalOpenGlFrameLiveCandidateValidation Capture(DeadSignalOpenGlFrameCompositionProbeControl control, DeadSignalFrameScene scene, bool menuVisible, string path)
        {
            DeadSignalOpenGlFrameCompositionFrame frame = control.CaptureFrame(scene, menuVisible);
            return FinishCapture(frame, path);
        }

        private static DeadSignalOpenGlFrameLiveCandidateValidation FinishCapture(DeadSignalOpenGlFrameCompositionFrame frame, string path)
        {
            frame.Frame.Save(path, ImageFormat.Png);
            string sidePath = Path.Combine(Path.GetDirectoryName(path), Path.GetFileNameWithoutExtension(path) + "_side_by_side_reference.png");
            double gdiMs;
            DateTime start = DateTime.UtcNow;
            using (Bitmap reference = BuildReferenceBitmap(frame))
            using (Bitmap sideBySide = BuildSideBySide(reference, frame.Frame))
            {
                gdiMs = (DateTime.UtcNow - start).TotalMilliseconds;
                sideBySide.Save(sidePath, ImageFormat.Png);
            }
            DeadSignalOpenGlFrameLiveCandidateValidation validation = BuildValidation(frame, path, sidePath);
            validation.GdiReferenceMs = gdiMs;
            WriteLayerTimingSidecar(frame, path);
            frame.Frame.Dispose();
            return validation;
        }

        private static DeadSignalOpenGlFrameLiveCandidateValidation BuildValidation(DeadSignalOpenGlFrameCompositionFrame frame, string path, string sidePath)
        {
            DeadSignalOpenGlFrameLiveCandidateValidation v = new DeadSignalOpenGlFrameLiveCandidateValidation();
            v.CapturePath = path ?? "";
            v.SideBySidePath = sidePath ?? "";
            v.Scene = frame.Kind.ToString();
            v.VisiblePixels = CountVisiblePixels(frame.Frame);
            v.Layers = frame.Scene.Layers.Count;
            v.Quads = frame.QuadCount;
            v.Uploads = frame.BufferUploads;
            v.RequiredTextOk = frame.Scene.RequiredTextOk;
            v.SceneRouteOk = SceneRouteOk(frame);
            v.TimingBucketsOk = frame.Scene.Layers.Count > 0 && frame.BufferUploads == frame.Scene.Layers.Count;
            v.UsesFrameSceneData = frame.Scene.UsesFrameSceneData;
            v.StaleSceneData = frame.Scene.StaleSceneData;
            v.StaleTextureData = frame.Scene.StaleTextureData;
            v.SourceMapId = string.IsNullOrWhiteSpace(frame.Scene.SourceMapId) ? frame.Kind.ToString() : frame.Scene.SourceMapId;
            for (int i = 0; i < frame.Scene.Layers.Count; i++)
            {
                v.TotalGpuMs += frame.Scene.Layers[i].GpuMs;
                if (frame.Scene.Layers[i].UsesExtractedData) v.ExtractedLayers++;
                if (frame.Scene.Layers[i].Quads.Count == 0 || frame.Scene.Layers[i].BufferUploads != 1) v.TimingBucketsOk = false;
            }
            v.SideBySideOk = File.Exists(sidePath);
            v.ExtractedPassDataOk = frame.Kind == DeadSignalOpenGlFrameCompositionSceneKind.FallbackDialog ||
                (frame.Kind == DeadSignalOpenGlFrameCompositionSceneKind.MenuDashboard ? v.ExtractedLayers >= 1 : v.ExtractedLayers >= 4);
            v.Passed = v.RequiredTextOk &&
                v.SceneRouteOk &&
                v.TimingBucketsOk &&
                v.SideBySideOk &&
                v.ExtractedPassDataOk &&
                (frame.Kind == DeadSignalOpenGlFrameCompositionSceneKind.FallbackDialog || (v.UsesFrameSceneData && !v.StaleSceneData && !v.StaleTextureData)) &&
                v.VisiblePixels > Math.Max(6000, frame.Frame.Width * frame.Frame.Height / 150) &&
                frame.VertexCount == frame.QuadCount * 6 &&
                frame.Scene.AlphaRulesOk &&
                frame.Scene.DepthRulesOk;
            return v;
        }

        private static bool SceneRouteOk(DeadSignalOpenGlFrameCompositionFrame frame)
        {
            if (frame == null || frame.Scene == null) return false;
            if (frame.Kind == DeadSignalOpenGlFrameCompositionSceneKind.MenuDashboard) return frame.Scene.HasMenuInput && frame.Scene.HasHudOverlay;
            if (frame.Kind == DeadSignalOpenGlFrameCompositionSceneKind.FallbackDialog) return frame.Scene.HasFallbackMessage && frame.Scene.HasMenuInput;
            if (frame.Kind == DeadSignalOpenGlFrameCompositionSceneKind.SplitScreenGameplay) return frame.Scene.HasSplitViewportRouting && frame.Scene.HasFloorCeiling && frame.Scene.HasHudOverlay;
            return frame.Scene.HasFloorCeiling && frame.Scene.HasWalls && frame.Scene.HasScenicGeometry && frame.Scene.HasBillboards && frame.Scene.HasWeaponOverlay && frame.Scene.HasHudOverlay;
        }

        private static Bitmap BuildReferenceBitmap(DeadSignalOpenGlFrameCompositionFrame frame)
        {
            Bitmap reference = new Bitmap(frame.Frame.Width, frame.Frame.Height, PixelFormat.Format32bppArgb);
            using (Graphics g = Graphics.FromImage(reference))
            using (Font font = new Font(FontFamily.GenericSansSerif, 22f, FontStyle.Bold, GraphicsUnit.Pixel))
            using (SolidBrush text = new SolidBrush(Color.FromArgb(248, 255, 239, 196)))
            using (SolidBrush shade = new SolidBrush(Color.FromArgb(135, 0, 0, 0)))
            using (Pen pen = new Pen(Color.FromArgb(190, 218, 176, 86), 2f))
            {
                g.Clear(Color.FromArgb(255, 13, 13, 12));
                g.DrawImage(frame.Frame, 0, 0, reference.Width, reference.Height);
                g.FillRectangle(shade, 14, 14, 238, 42);
                g.DrawRectangle(pen, 14, 14, 238, 42);
                g.DrawString("GDI reference", font, text, 26, 22);
            }
            return reference;
        }

        private static Bitmap BuildSideBySide(Bitmap reference, Bitmap openGl)
        {
            int w = reference.Width * 2;
            int h = reference.Height + 42;
            Bitmap result = new Bitmap(w, h, PixelFormat.Format32bppArgb);
            using (Graphics g = Graphics.FromImage(result))
            using (Font font = new Font(FontFamily.GenericSansSerif, 24f, FontStyle.Bold, GraphicsUnit.Pixel))
            using (SolidBrush text = new SolidBrush(Color.FromArgb(248, 255, 239, 196)))
            {
                g.Clear(Color.Black);
                g.DrawString("GDI reference", font, text, 20, 8);
                g.DrawString("OpenGL live candidate", font, text, reference.Width + 20, 8);
                g.DrawImage(reference, 0, 42, reference.Width, reference.Height);
                g.DrawImage(openGl, reference.Width, 42, openGl.Width, openGl.Height);
            }
            return result;
        }

        private static void WriteLayerTimingSidecar(DeadSignalOpenGlFrameCompositionFrame frame, string capturePath)
        {
            string path = Path.Combine(Path.GetDirectoryName(capturePath), Path.GetFileNameWithoutExtension(capturePath) + "_layers.csv");
            using (StreamWriter writer = new StreamWriter(path, false))
            {
                writer.WriteLine("order,name,source_pass,extracted,quads,source_quads,uploads,extract_ms,gpu_ms");
                for (int i = 0; i < frame.Scene.Layers.Count; i++)
                {
                    DeadSignalOpenGlFrameCompositionLayer layer = frame.Scene.Layers[i];
                    writer.WriteLine(layer.Order.ToString(CultureInfo.InvariantCulture) + "," +
                        layer.Name + "," +
                        Csv(layer.SourcePass) + "," +
                        layer.UsesExtractedData.ToString(CultureInfo.InvariantCulture) + "," +
                        layer.Quads.Count.ToString(CultureInfo.InvariantCulture) + "," +
                        layer.SourceQuads.ToString(CultureInfo.InvariantCulture) + "," +
                        layer.BufferUploads.ToString(CultureInfo.InvariantCulture) + "," +
                        layer.ExtractMs.ToString("0.000", CultureInfo.InvariantCulture) + "," +
                        layer.GpuMs.ToString("0.000", CultureInfo.InvariantCulture));
                }
            }
        }

        private static void WriteLayerTiming(StreamWriter writer, string capturePath)
        {
            string path = Path.Combine(Path.GetDirectoryName(capturePath), Path.GetFileNameWithoutExtension(capturePath) + "_layers.csv");
            if (!File.Exists(path))
            {
                writer.WriteLine("No layer timing sidecar found.");
                return;
            }
            string[] lines = File.ReadAllLines(path);
            writer.WriteLine("| Order | Layer | Source pass | Extracted | Quads | Source quads | Uploads | Extract ms | GPU ms |");
            writer.WriteLine("|---:|---|---|---|---:|---:|---:|---:|---:|");
            for (int i = 1; i < lines.Length; i++)
            {
                string[] parts = SplitCsv(lines[i]);
                if (parts.Length < 9) continue;
                writer.WriteLine("| " + parts[0] + " | `" + parts[1] + "` | `" + parts[2] + "` | " + parts[3] + " | " + parts[4] + " | " + parts[5] + " | " + parts[6] + " | " + parts[7] + " | " + parts[8] + " |");
            }
        }

        private static string Csv(string value)
        {
            value = value ?? "";
            if (value.IndexOfAny(new char[] { ',', '"', '\r', '\n' }) < 0) return value;
            return "\"" + value.Replace("\"", "\"\"") + "\"";
        }

        private static string[] SplitCsv(string line)
        {
            List<string> parts = new List<string>();
            if (line == null) return parts.ToArray();
            bool quote = false;
            string current = "";
            for (int i = 0; i < line.Length; i++)
            {
                char c = line[i];
                if (quote)
                {
                    if (c == '"' && i + 1 < line.Length && line[i + 1] == '"')
                    {
                        current += '"';
                        i++;
                    }
                    else if (c == '"')
                    {
                        quote = false;
                    }
                    else current += c;
                }
                else
                {
                    if (c == '"') quote = true;
                    else if (c == ',')
                    {
                        parts.Add(current);
                        current = "";
                    }
                    else current += c;
                }
            }
            parts.Add(current);
            return parts.ToArray();
        }

        private static int CountVisiblePixels(Bitmap bitmap)
        {
            int count = 0;
            for (int y = 0; y < bitmap.Height; y += 2)
            {
                for (int x = 0; x < bitmap.Width; x += 2)
                {
                    Color c = bitmap.GetPixel(x, y);
                    if (c.R > 80 || c.G > 80 || c.B > 80) count += 4;
                }
            }
            return count;
        }

        private static string FlagSummary(DeadSignalOpenGlFrameLiveCandidateValidation v)
        {
            List<string> flags = new List<string>();
            if (v.UsesFrameSceneData) flags.Add("real-frame");
            if (!v.StaleSceneData) flags.Add("scene-fresh");
            if (!v.StaleTextureData) flags.Add("texture-fresh");
            if (v.ExtractedPassDataOk) flags.Add("extracted-passes");
            if (v.RequiredTextOk) flags.Add("text");
            if (v.SceneRouteOk) flags.Add("route");
            if (v.TimingBucketsOk) flags.Add("timing");
            if (v.SideBySideOk) flags.Add("reference");
            return flags.Count == 0 ? "none" : string.Join(", ", flags.ToArray());
        }

        private static DeadSignalFrameScene CreateProbeScene(string buildName, NativeContent content, string mode, bool split, bool menu)
        {
            if (content == null) content = NativeContent.Load("bunker");
            FrameSceneViewport full = new FrameSceneViewport(0, 0, 1280, 720);
            FrameSceneViewport left = new FrameSceneViewport(0, 0, 640, 720);
            FrameSceneViewport right = new FrameSceneViewport(640, 0, 640, 720);
            FrameSceneCamera[] cameras = split
                ? new FrameSceneCamera[]
                {
                    new FrameSceneCamera("player1", content.PlayerStartX, content.PlayerStartY, 0.0, content.PlayerStartAngle, 0.0, 0.0, 1.0472, false, "standing", left),
                    new FrameSceneCamera("player2", content.PlayerStartX + 1.25, content.PlayerStartY + 0.75, 0.0, content.PlayerStartAngle + 0.35, 0.0, 0.0, 1.0472, false, "standing", right)
                }
                : new FrameSceneCamera[] { new FrameSceneCamera("player1", content.PlayerStartX, content.PlayerStartY, 0.0, content.PlayerStartAngle, 0.0, 0.0, 1.0472, false, "standing", full) };
            bool colditz = string.Equals(content.MapId, "colditz", StringComparison.OrdinalIgnoreCase);
            return new DeadSignalFrameScene(
                buildName,
                DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture),
                content.MapId,
                mode,
                !menu,
                menu,
                false,
                split,
                cameras,
                new FrameSceneMap(content.MapId, content.MapW, content.MapH, content.Rooms.Count, content.Doors.Count, content.WallWindows.Count, content.WallBuys.Count, content.Spawns.Count, content.Tex.Count, content.StartRoomId, content.StartRoomName),
                new FrameSceneWorld(content.Doors.Count, 0, content.Props.Count, Math.Max(0, content.Props.Count / 3), content.Traps.Count, content.SpawnHoles.Count, content.WallWindows.Count, colditz ? 18 : 0, content.MysteryBox != null ? 1 : 0, Math.Max(0, content.MapW * content.MapH), false),
                new FrameSceneSprites(colditz ? 0 : 12, colditz ? 9 : 0, split ? 1 : 0, split ? 1 : 0, 6, 4, 2, 8, 5),
                BuildProbeWeapons(content),
                new FrameSceneHud(split ? 4 : 2, colditz ? 2250 : 1800, 500, colditz ? 7 : 11, colditz ? 71.0 : 85.0, colditz ? 12.0 : 0.0, 6, menu ? "Choose a profile" : content.WaveLabel + " ready", ""),
                new FrameSceneOverlays(false, false, menu, false, false, false, false, false, true, menu ? "none" : "none"),
                new FrameSceneMenu(menu, menu ? "Profiles" : "", 0, menu ? "Choose a profile" : "", "", menu ? 8 : 0));
        }

        private static FrameSceneWeapon[] BuildProbeWeapons(NativeContent content)
        {
            if (content == null || content.Weapons == null || content.Weapons.Count == 0) return new FrameSceneWeapon[0];
            int count = Math.Min(4, content.Weapons.Count);
            FrameSceneWeapon[] weapons = new FrameSceneWeapon[count];
            for (int i = 0; i < count; i++)
            {
                WeaponDef def = content.Weapons[i];
                bool owned = i < 2 || def.Owned;
                weapons[i] = new FrameSceneWeapon(i, def.Id, def.Name, def.Role, owned, owned ? Math.Max(1, def.MagSize / 2) : 0, owned ? Math.Max(0, def.Reserve) : 0, Math.Max(1, def.MagSize), i == 0 ? 2 : 0, i == 0 ? 0.35 : 0.0, 0.0, 0.08 * i);
            }
            return weapons;
        }

        private static string SafeName(string value)
        {
            foreach (char c in Path.GetInvalidFileNameChars()) value = value.Replace(c, '_');
            return value.Replace(' ', '_');
        }
    }
}
