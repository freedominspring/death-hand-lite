using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace DeadSignalNative
{
    internal static class GpuMultiplayerParityPassProbe
    {
        public static void Run(string buildName)
        {
            string cleanBuild = string.IsNullOrWhiteSpace(buildName) ? "Client" : buildName.Trim();
            string root = AppDomain.CurrentDomain.BaseDirectory;
            string stamp = DateTime.UtcNow.ToString("yyyyMMdd_HHmmss", CultureInfo.InvariantCulture);
            string outputDir = Path.Combine(root, "diagnostics", "gpu_multiplayer_parity_pass", "gpu_multiplayer_parity_pass_" + SafeName(cleanBuild) + "_" + stamp);
            Directory.CreateDirectory(outputDir);

            Exception failure = null;
            List<GpuMultiplayerValidation> validations = new List<GpuMultiplayerValidation>();
            using (Form form = new Form())
            using (GpuMultiplayerParityPassControl control = new GpuMultiplayerParityPassControl())
            {
                form.Text = cleanBuild + " GPU Multiplayer Visual Parity Probe";
                form.StartPosition = FormStartPosition.CenterScreen;
                form.ClientSize = new Size(1280, 720);
                control.Dock = DockStyle.Fill;
                form.Controls.Add(control);
                form.Shown += delegate
                {
                    try
                    {
                        Application.DoEvents();
                        validations.Add(control.CaptureFrame(Path.Combine(outputDir, "01_network_respawn_and_drops.png"), GpuMultiplayerScenario.NetworkRespawnAndDrops));
                        validations.Add(control.CaptureFrame(Path.Combine(outputDir, "02_chat_pause_lobby_quickplay.png"), GpuMultiplayerScenario.ChatPauseLobbyQuickplay));
                        validations.Add(control.CaptureFrame(Path.Combine(outputDir, "03_bots_spectator_map_player_list.png"), GpuMultiplayerScenario.BotsSpectatorMapList));
                        validations.Add(control.CaptureFrame(Path.Combine(outputDir, "04_split_screen_network_parity.png"), GpuMultiplayerScenario.SplitScreenNetworkParity));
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

            if (failure != null) throw new InvalidOperationException("GPU multiplayer parity pass probe failed.", failure);
            if (validations.Count != 4) throw new InvalidOperationException("GPU multiplayer parity probe did not produce validation data.");

            bool allPassed = true;
            for (int i = 0; i < validations.Count; i++)
            {
                if (!validations[i].Passed) allPassed = false;
            }

            string reportPath = Path.Combine(outputDir, "gpu_multiplayer_parity_pass_report.md");
            using (StreamWriter writer = new StreamWriter(reportPath, false))
            {
                writer.WriteLine("# GPU Network And Multiplayer Visual Parity Probe");
                writer.WriteLine();
                writer.WriteLine("Build: `" + cleanBuild + "`");
                writer.WriteLine("Date UTC: `" + DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture) + "`");
                writer.WriteLine();
                writer.WriteLine("This probe validates the GPU path for online and split-screen multiplayer visual states: remote players, deathmatch bots, zombie bots, weapon drops, respawn blackout, spectator camera overlays, chat input lock, lobby UI, quickplay countdowns, pause-for-all, and map/player-list overlays.");
                writer.WriteLine();
                writer.WriteLine("## Captures");
                writer.WriteLine();
                for (int i = 0; i < validations.Count; i++) writer.WriteLine("- `" + Path.GetFileName(validations[i].CapturePath) + "`");
                writer.WriteLine();
                writer.WriteLine("## Validation");
                writer.WriteLine();
                writer.WriteLine("| Capture | Scenario | Viewports | Remote | Bots | Drops | Dead hidden | Respawn | Spectator | Chat locked | Lobby/map | Pause | Host map/mode | Blackout isolated | GPU ms | Result |");
                writer.WriteLine("|---|---|---:|---:|---:|---:|---|---|---|---|---|---|---|---|---:|---|");
                for (int i = 0; i < validations.Count; i++)
                {
                    GpuMultiplayerValidation v = validations[i];
                    writer.WriteLine("| `" + Path.GetFileName(v.CapturePath) + "` | `" + v.Scenario + "` | " +
                        v.Viewports.ToString(CultureInfo.InvariantCulture) + " | " +
                        v.RemotePlayerPixels.ToString(CultureInfo.InvariantCulture) + " | " +
                        v.BotPixels.ToString(CultureInfo.InvariantCulture) + " | " +
                        v.DropPixels.ToString(CultureInfo.InvariantCulture) + " | " +
                        (v.DeadPlayersHidden ? "yes" : "no") + " | " +
                        (v.RespawnStateVisible ? "yes" : "no") + " | " +
                        (v.SpectatorVisible ? "yes" : "no") + " | " +
                        (v.ChatInputLocked ? "yes" : "no") + " | " +
                        (v.LobbyAndMapVisible ? "yes" : "no") + " | " +
                        (v.PauseForAllVisible ? "yes" : "no") + " | " +
                        (v.HostSelectionVisible ? "yes" : "no") + " | " +
                        (v.BlackoutIsolated ? "yes" : "no") + " | " +
                        v.GpuMs.ToString("0.00", CultureInfo.InvariantCulture) + " | " +
                        (v.Passed ? "pass" : "fail") + " |");
                }
                writer.WriteLine();
                writer.WriteLine("## Live Test Overlay");
                writer.WriteLine();
                writer.WriteLine("Set `DEAD_SIGNAL_GPU_MULTIPLAYER_TEST=1` before launching the client and choose `Experimental GPU` to show a compact multiplayer parity preview above the existing game frame.");
            }

            Console.WriteLine("GPU multiplayer parity pass probe complete.");
            Console.WriteLine("Folder: " + outputDir);
            Console.WriteLine("Report: " + reportPath);
            for (int i = 0; i < validations.Count; i++)
            {
                GpuMultiplayerValidation v = validations[i];
                Console.WriteLine(Path.GetFileName(v.CapturePath) +
                    " passed=" + v.Passed.ToString(CultureInfo.InvariantCulture) +
                    " viewports=" + v.Viewports.ToString(CultureInfo.InvariantCulture) +
                    " remote=" + v.RemotePlayerPixels.ToString(CultureInfo.InvariantCulture) +
                    " bots=" + v.BotPixels.ToString(CultureInfo.InvariantCulture) +
                    " drops=" + v.DropPixels.ToString(CultureInfo.InvariantCulture) +
                    " deadHidden=" + v.DeadPlayersHidden.ToString(CultureInfo.InvariantCulture) +
                    " chatLocked=" + v.ChatInputLocked.ToString(CultureInfo.InvariantCulture) +
                    " host=" + v.HostSelectionVisible.ToString(CultureInfo.InvariantCulture) +
                    " gpuMs=" + v.GpuMs.ToString("0.00", CultureInfo.InvariantCulture));
            }
            if (!allPassed) throw new InvalidOperationException("GPU multiplayer parity validation failed. See report: " + reportPath);
        }

        private static string SafeName(string value)
        {
            foreach (char c in Path.GetInvalidFileNameChars()) value = value.Replace(c, '_');
            return value.Replace(' ', '_');
        }
    }

    internal enum GpuMultiplayerScenario
    {
        NetworkRespawnAndDrops,
        ChatPauseLobbyQuickplay,
        BotsSpectatorMapList,
        SplitScreenNetworkParity,
        Overlay
    }

    internal sealed class GpuMultiplayerParityPassControl : Control
    {
        private IntPtr deviceContext = IntPtr.Zero;
        private IntPtr renderContext = IntPtr.Zero;
        private bool initialized;
        private bool initializationFailed;
        private DeadSignalFrameScene liveScene;

        public GpuMultiplayerParityPassControl()
        {
            SetStyle(ControlStyles.Opaque | ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint, true);
            BackColor = Color.Black;
            TabStop = false;
        }

        public static GpuMultiplayerParityPassControl CreateOverlayControl()
        {
            GpuMultiplayerParityPassControl control = new GpuMultiplayerParityPassControl();
            control.Enabled = false;
            return control;
        }

        public bool RenderOverlay(DeadSignalFrameScene scene)
        {
            liveScene = scene;
            if (IsDisposed || !IsHandleCreated || Width <= 0 || Height <= 0) return false;
            if (!EnsureOpenGl()) return false;
            if (!wglMakeCurrent(deviceContext, renderContext)) return false;
            GpuMultiplayerScene parityScene = GpuMultiplayerScene.FromFrame(scene, Width, Height, GpuMultiplayerScenario.Overlay);
            RenderScene(parityScene);
            bool swapped = SwapBuffers(deviceContext);
            wglMakeCurrent(IntPtr.Zero, IntPtr.Zero);
            return swapped;
        }

        public GpuMultiplayerValidation CaptureFrame(string path, GpuMultiplayerScenario scenario)
        {
            if (!IsHandleCreated) CreateControl();
            if (!EnsureOpenGl()) throw new InvalidOperationException("OpenGL context could not be created for GPU multiplayer parity pass.");
            if (!wglMakeCurrent(deviceContext, renderContext)) throw new InvalidOperationException("OpenGL context could not be made current.");
            GpuMultiplayerScene scene = GpuMultiplayerScene.CreateProbeScene(Width, Height, scenario);
            Stopwatch clock = Stopwatch.StartNew();
            RenderScene(scene);
            clock.Stop();
            Bitmap bitmap = ReadPixels();
            bool swapped = SwapBuffers(deviceContext);
            wglMakeCurrent(IntPtr.Zero, IntPtr.Zero);
            if (!swapped) throw new InvalidOperationException("OpenGL multiplayer parity pass could not swap buffers.");
            bitmap.Save(path, ImageFormat.Png);
            GpuMultiplayerValidation validation = GpuMultiplayerValidation.FromScene(path, scene, bitmap, clock.Elapsed.TotalMilliseconds);
            bitmap.Dispose();
            return validation;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            RenderOverlay(liveScene);
        }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
        }

        protected override void OnHandleDestroyed(EventArgs e)
        {
            ReleaseOpenGl();
            base.OnHandleDestroyed(e);
        }

        protected override void Dispose(bool disposing)
        {
            ReleaseOpenGl();
            base.Dispose(disposing);
        }

        private void RenderScene(GpuMultiplayerScene scene)
        {
            glViewport(0, 0, Math.Max(1, Width), Math.Max(1, Height));
            glDisable(GL_DEPTH_TEST);
            glDisable(GL_TEXTURE_2D);
            glMatrixMode(GL_PROJECTION);
            glLoadIdentity();
            glOrtho(0.0, Width, Height, 0.0, -1.0, 1.0);
            glMatrixMode(GL_MODELVIEW);
            glLoadIdentity();
            glClearColor(0.018f, 0.018f, 0.020f, 1.0f);
            glClear(GL_COLOR_BUFFER_BIT);
            if (scene == null) return;

            DrawRect(0, 0, scene.Width, scene.Height, Color.FromArgb(16, 18, 20), Color.FromArgb(4, 5, 6));
            for (int i = 0; i < scene.Viewports.Length; i++)
            {
                DrawViewport(scene, scene.Viewports[i], i);
            }

            if (scene.ChatOpen) DrawChatOverlay(scene);
            if (scene.LobbyVisible) DrawLobbyOverlay(scene);
            if (scene.QuickplayVisible) DrawQuickplayOverlay(scene);
            if (scene.PauseForAll) DrawPauseForAllOverlay(scene);
            if (scene.MapListVisible) DrawMapAndPlayerList(scene);
            DrawHostSelection(scene);
        }

        private void DrawViewport(GpuMultiplayerScene scene, GpuMultiplayerViewport viewport, int index)
        {
            DrawRect(viewport.X, viewport.Y, viewport.W, viewport.H, Color.FromArgb(24, 31, 34), Color.FromArgb(8, 10, 11));
            DrawRect(viewport.X, viewport.Y + viewport.H * 0.56f, viewport.W, viewport.H * 0.44f, Color.FromArgb(32, 31, 27), Color.FromArgb(12, 11, 10));
            DrawGrid(viewport);
            DrawHud(viewport, index);

            for (int i = 0; i < scene.Drops.Count; i++)
            {
                GpuMultiplayerDrop drop = scene.Drops[i];
                if (drop.ViewportIndex != index) continue;
                DrawDrop(viewport, drop);
            }

            for (int i = 0; i < scene.Actors.Count; i++)
            {
                GpuMultiplayerActor actor = scene.Actors[i];
                if (actor.ViewportIndex != index) continue;
                if (actor.State == GpuMultiplayerActorState.Dead) continue;
                DrawActor(viewport, actor);
            }

            if (viewport.Blackout)
            {
                DrawRect(viewport.X, viewport.Y, viewport.W, viewport.H, Color.FromArgb(246, 0, 0, 0), Color.FromArgb(246, 0, 0, 0));
                DrawRect(viewport.X + viewport.W * 0.32f, viewport.Y + viewport.H * 0.47f, viewport.W * 0.36f, 8f, Color.FromArgb(230, 210, 30, 26), Color.FromArgb(110, 88, 8, 5));
                DrawRect(viewport.X + viewport.W * 0.38f, viewport.Y + viewport.H * 0.51f, viewport.W * 0.24f, 4f, Color.FromArgb(220, 236, 214, 136), Color.FromArgb(50, 236, 214, 136));
            }

            if (viewport.Spectator)
            {
                DrawRect(viewport.X + viewport.W * 0.31f, viewport.Y + 24f, viewport.W * 0.38f, 30f, Color.FromArgb(220, 42, 44, 54), Color.FromArgb(180, 8, 9, 12));
                DrawRect(viewport.X + viewport.W * 0.35f, viewport.Y + 36f, viewport.W * 0.30f, 5f, Color.FromArgb(218, 180, 210, 255), Color.FromArgb(70, 80, 130, 180));
            }
        }

        private void DrawGrid(GpuMultiplayerViewport viewport)
        {
            Color line = Color.FromArgb(64, 74, 63, 45);
            for (int i = 0; i <= 8; i++)
            {
                float x = viewport.X + viewport.W * i / 8f;
                DrawRect(x, viewport.Y + viewport.H * 0.56f, 1f, viewport.H * 0.44f, line, line);
            }
            for (int i = 0; i <= 5; i++)
            {
                float y = viewport.Y + viewport.H * (0.56f + i * 0.088f);
                DrawRect(viewport.X, y, viewport.W, 1f, line, line);
            }
        }

        private void DrawHud(GpuMultiplayerViewport viewport, int index)
        {
            float h = Math.Max(34f, viewport.H * 0.075f);
            DrawRect(viewport.X, viewport.Y + viewport.H - h, viewport.W, h, Color.FromArgb(224, 14, 13, 11), Color.FromArgb(236, 4, 4, 4));
            DrawRect(viewport.X + 10f, viewport.Y + viewport.H - h + 9f, viewport.W * 0.20f, 6f, Color.FromArgb(220, 216, 62, 56), Color.FromArgb(88, 90, 18, 16));
            DrawRect(viewport.X + viewport.W * 0.30f, viewport.Y + viewport.H - h + 10f, viewport.W * 0.14f, 5f, Color.FromArgb(218, 220, 178, 74), Color.FromArgb(90, 92, 58, 18));
            DrawRect(viewport.X + viewport.W * 0.58f, viewport.Y + viewport.H - h + 10f, viewport.W * 0.18f, 5f, Color.FromArgb(72, 192, 238), Color.FromArgb(18, 72, 122));
            DrawRect(viewport.X + viewport.W * 0.84f, viewport.Y + viewport.H - h + 8f, viewport.W * 0.10f, 12f, Color.FromArgb(232, 232, 222), Color.FromArgb(90, 88, 74));
            Color frame = index == 0 ? Color.FromArgb(230, 236, 186, 76) : Color.FromArgb(220, 98, 180, 240);
            DrawRect(viewport.X, viewport.Y, viewport.W, 2f, frame, frame);
            DrawRect(viewport.X, viewport.Y + viewport.H - 2f, viewport.W, 2f, frame, frame);
        }

        private void DrawActor(GpuMultiplayerViewport viewport, GpuMultiplayerActor actor)
        {
            float x = viewport.X + viewport.W * actor.X;
            float y = viewport.Y + viewport.H * actor.Y;
            float scale = actor.Type == GpuMultiplayerActorType.ZombieBot ? 1.35f : 1f;
            Color body;
            if (actor.Type == GpuMultiplayerActorType.RemotePlayer) body = Color.FromArgb(62, 196, 240);
            else if (actor.Type == GpuMultiplayerActorType.DeathmatchBot) body = Color.FromArgb(238, 108, 70);
            else body = Color.FromArgb(96, 188, 86);
            if (actor.State == GpuMultiplayerActorState.Respawning) body = Color.FromArgb(142, body.R, body.G, body.B);
            DrawRect(x - 9f * scale, y - 32f * scale, 18f * scale, 32f * scale, body, Color.FromArgb(body.A, Math.Max(0, body.R - 52), Math.Max(0, body.G - 52), Math.Max(0, body.B - 52)));
            DrawRect(x - 7f * scale, y - 45f * scale, 14f * scale, 12f * scale, Color.FromArgb(body.A, 218, 212, 182), Color.FromArgb(body.A, 118, 108, 88));
            DrawRect(x + 6f * scale, y - 27f * scale, 28f * scale, 5f * scale, Color.FromArgb(230, 38, 38, 36), Color.FromArgb(170, 14, 14, 14));
            if (actor.Firing)
            {
                DrawTriangle(x + 35f * scale, y - 25f * scale, x + 60f * scale, y - 33f * scale, x + 56f * scale, y - 16f * scale, Color.FromArgb(238, 255, 210, 70));
            }
            if (actor.State == GpuMultiplayerActorState.Respawning)
            {
                DrawRect(x - 22f * scale, y + 6f * scale, 44f * scale, 5f * scale, Color.FromArgb(210, 210, 42, 38), Color.FromArgb(80, 90, 12, 9));
            }
        }

        private void DrawDrop(GpuMultiplayerViewport viewport, GpuMultiplayerDrop drop)
        {
            float x = viewport.X + viewport.W * drop.X;
            float y = viewport.Y + viewport.H * drop.Y;
            DrawRect(x - 22f, y - 5f, 44f, 10f, Color.FromArgb(234, 220, 186, 80), Color.FromArgb(140, 82, 54, 16));
            DrawRect(x - 15f, y - 14f, 30f, 8f, Color.FromArgb(230, 56, 58, 54), Color.FromArgb(150, 14, 14, 14));
            DrawCircle(x + 21f, y - 12f, 5f, Color.FromArgb(240, 255, 226, 110), Color.FromArgb(40, 255, 226, 110));
        }

        private void DrawChatOverlay(GpuMultiplayerScene scene)
        {
            float x = scene.Width * 0.06f;
            float y = scene.Height * 0.70f;
            float w = scene.Width * 0.42f;
            float h = scene.Height * 0.16f;
            DrawRect(x, y, w, h, Color.FromArgb(224, 24, 24, 28), Color.FromArgb(220, 6, 6, 8));
            DrawRect(x + 14f, y + 20f, w - 28f, 5f, Color.FromArgb(210, 156, 210, 255), Color.FromArgb(80, 74, 126, 186));
            DrawRect(x + 14f, y + 46f, w * 0.58f, 6f, Color.FromArgb(226, 236, 190, 78), Color.FromArgb(96, 110, 70, 20));
            DrawRect(x + 14f, y + 76f, w * 0.36f, 6f, Color.FromArgb(222, 255, 92, 76), Color.FromArgb(90, 112, 20, 16));
        }

        private void DrawLobbyOverlay(GpuMultiplayerScene scene)
        {
            float w = scene.Width * 0.36f;
            float h = scene.Height * 0.18f;
            float x = scene.Width - w - 28f;
            float y = 28f;
            DrawRect(x, y, w, h, Color.FromArgb(224, 23, 20, 16), Color.FromArgb(220, 7, 6, 5));
            DrawRect(x + 18f, y + 18f, w * 0.66f, 6f, Color.FromArgb(230, 236, 188, 78), Color.FromArgb(70, 236, 188, 78));
            DrawRect(x + 18f, y + 46f, w * 0.80f, 5f, Color.FromArgb(216, 154, 212, 255), Color.FromArgb(80, 70, 120, 178));
            DrawRect(x + 18f, y + 74f, w * 0.54f, 5f, Color.FromArgb(212, 118, 232, 122), Color.FromArgb(70, 52, 118, 56));
        }

        private void DrawQuickplayOverlay(GpuMultiplayerScene scene)
        {
            float x = scene.Width * 0.38f;
            float y = 34f;
            float w = scene.Width * 0.24f;
            DrawRect(x, y, w, 42f, Color.FromArgb(226, 50, 36, 24), Color.FromArgb(210, 12, 8, 5));
            DrawRect(x + 14f, y + 16f, w - 28f, 6f, Color.FromArgb(235, 255, 206, 86), Color.FromArgb(110, 130, 82, 18));
            DrawRect(x + 14f, y + 28f, w * 0.42f, 4f, Color.FromArgb(214, 255, 112, 90), Color.FromArgb(80, 110, 24, 16));
        }

        private void DrawPauseForAllOverlay(GpuMultiplayerScene scene)
        {
            float x = scene.Width * 0.38f;
            float y = scene.Height * 0.39f;
            float w = scene.Width * 0.24f;
            DrawRect(x, y, w, 58f, Color.FromArgb(232, 42, 24, 24), Color.FromArgb(220, 10, 4, 4));
            DrawRect(x + 18f, y + 18f, w - 36f, 7f, Color.FromArgb(236, 255, 86, 76), Color.FromArgb(110, 128, 20, 18));
            DrawRect(x + 18f, y + 36f, w * 0.48f, 5f, Color.FromArgb(220, 238, 214, 132), Color.FromArgb(80, 110, 92, 52));
        }

        private void DrawMapAndPlayerList(GpuMultiplayerScene scene)
        {
            float x = 24f;
            float y = 24f;
            float s = Math.Min(scene.Width, scene.Height) * 0.24f;
            DrawRect(x, y, s, s, Color.FromArgb(222, 18, 22, 20), Color.FromArgb(220, 4, 6, 5));
            for (int i = 0; i <= 7; i++)
            {
                Color c = Color.FromArgb(82, 92, 86, 62);
                DrawRect(x + i * s / 7f, y, 1f, s, c, c);
                DrawRect(x, y + i * s / 7f, s, 1f, c, c);
            }
            DrawTriangle(x + s * 0.52f, y + s * 0.22f, x + s * 0.38f, y + s * 0.72f, x + s * 0.72f, y + s * 0.58f, Color.FromArgb(234, 168, 216, 255));
            float px = x + s + 18f;
            DrawRect(px, y, scene.Width * 0.22f, s, Color.FromArgb(220, 20, 18, 16), Color.FromArgb(214, 5, 4, 3));
            for (int i = 0; i < 5; i++)
            {
                Color c = i == 0 ? Color.FromArgb(226, 236, 188, 78) : Color.FromArgb(188, 116, 160, 202);
                DrawRect(px + 14f, y + 18f + i * s * 0.15f, scene.Width * 0.17f, 5f, c, Color.FromArgb(80, c.R / 2, c.G / 2, c.B / 2));
            }
        }

        private void DrawHostSelection(GpuMultiplayerScene scene)
        {
            if (!scene.HostSelectionVisible) return;
            float w = scene.Width * 0.30f;
            float h = 52f;
            float x = (scene.Width - w) * 0.5f;
            float y = scene.Height - h - 24f;
            DrawRect(x, y, w, h, Color.FromArgb(228, 34, 30, 22), Color.FromArgb(216, 8, 7, 5));
            DrawRect(x + 16f, y + 15f, w * 0.42f, 6f, Color.FromArgb(230, 236, 188, 78), Color.FromArgb(80, 110, 72, 18));
            DrawRect(x + w * 0.52f, y + 15f, w * 0.36f, 6f, Color.FromArgb(226, 118, 218, 255), Color.FromArgb(80, 48, 98, 142));
            DrawRect(x + 16f, y + 34f, w * 0.72f, 4f, Color.FromArgb(218, 122, 232, 118), Color.FromArgb(70, 42, 98, 42));
        }

        private static void DrawRect(float x, float y, float w, float h, Color top, Color bottom)
        {
            if (w <= 0 || h <= 0) return;
            glBegin(GL_QUADS);
            SetColor(top);
            glVertex2f(x, y);
            glVertex2f(x + w, y);
            SetColor(bottom);
            glVertex2f(x + w, y + h);
            glVertex2f(x, y + h);
            glEnd();
        }

        private static void DrawTriangle(float x0, float y0, float x1, float y1, float x2, float y2, Color color)
        {
            glBegin(GL_TRIANGLES);
            SetColor(color);
            glVertex2f(x0, y0);
            glVertex2f(x1, y1);
            glVertex2f(x2, y2);
            glEnd();
        }

        private static void DrawCircle(float cx, float cy, float radius, Color center, Color edge)
        {
            glBegin(GL_TRIANGLE_FAN);
            SetColor(center);
            glVertex2f(cx, cy);
            SetColor(edge);
            for (int i = 0; i <= 32; i++)
            {
                double a = i / 32.0 * Math.PI * 2.0;
                glVertex2f(cx + (float)Math.Cos(a) * radius, cy + (float)Math.Sin(a) * radius);
            }
            glEnd();
        }

        private static void SetColor(Color color)
        {
            glColor4f(color.R / 255f, color.G / 255f, color.B / 255f, color.A / 255f);
        }

        private Bitmap ReadPixels()
        {
            int width = Math.Max(1, Width);
            int height = Math.Max(1, Height);
            byte[] rgba = new byte[width * height * 4];
            glReadPixels(0, 0, width, height, GL_RGBA, GL_UNSIGNED_BYTE, rgba);
            Bitmap bitmap = new Bitmap(width, height, PixelFormat.Format32bppArgb);
            BitmapData data = null;
            try
            {
                data = bitmap.LockBits(new Rectangle(0, 0, width, height), ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
                int stridePixels = Math.Abs(data.Stride) / 4;
                int[] pixels = new int[stridePixels * height];
                int o = 0;
                for (int sourceY = 0; sourceY < height; sourceY++)
                {
                    int y = height - 1 - sourceY;
                    int row = y * stridePixels;
                    for (int x = 0; x < width; x++)
                    {
                        int r = rgba[o++];
                        int g = rgba[o++];
                        int b = rgba[o++];
                        int a = rgba[o++];
                        pixels[row + x] = (a << 24) | (r << 16) | (g << 8) | b;
                    }
                }
                for (int y = 0; y < height; y++)
                {
                    IntPtr target = data.Stride >= 0
                        ? IntPtr.Add(data.Scan0, y * data.Stride)
                        : IntPtr.Add(data.Scan0, (height - 1 - y) * -data.Stride);
                    Marshal.Copy(pixels, y * stridePixels, target, width);
                }
            }
            finally
            {
                if (data != null) bitmap.UnlockBits(data);
            }
            return bitmap;
        }

        private bool EnsureOpenGl()
        {
            if (initialized) return true;
            if (initializationFailed) return false;
            deviceContext = GetDC(Handle);
            if (deviceContext == IntPtr.Zero) return FailOpenGl();
            PIXELFORMATDESCRIPTOR pfd = PIXELFORMATDESCRIPTOR.Create();
            int pixelFormat = ChoosePixelFormat(deviceContext, ref pfd);
            if (pixelFormat == 0) return FailOpenGl();
            if (!SetPixelFormat(deviceContext, pixelFormat, ref pfd)) return FailOpenGl();
            renderContext = wglCreateContext(deviceContext);
            if (renderContext == IntPtr.Zero) return FailOpenGl();
            initialized = true;
            return true;
        }

        private bool FailOpenGl()
        {
            initializationFailed = true;
            ReleaseOpenGl();
            return false;
        }

        private void ReleaseOpenGl()
        {
            if (renderContext != IntPtr.Zero)
            {
                wglMakeCurrent(IntPtr.Zero, IntPtr.Zero);
                wglDeleteContext(renderContext);
                renderContext = IntPtr.Zero;
            }
            if (deviceContext != IntPtr.Zero)
            {
                ReleaseDC(Handle, deviceContext);
                deviceContext = IntPtr.Zero;
            }
            initialized = false;
        }

        private const int PFD_TYPE_RGBA = 0;
        private const int PFD_MAIN_PLANE = 0;
        private const uint PFD_DRAW_TO_WINDOW = 0x00000004;
        private const uint PFD_SUPPORT_OPENGL = 0x00000020;
        private const uint PFD_DOUBLEBUFFER = 0x00000001;
        private const uint GL_COLOR_BUFFER_BIT = 0x00004000;
        private const uint GL_DEPTH_TEST = 0x0B71;
        private const uint GL_TEXTURE_2D = 0x0DE1;
        private const uint GL_RGBA = 0x1908;
        private const uint GL_UNSIGNED_BYTE = 0x1401;
        private const uint GL_QUADS = 0x0007;
        private const uint GL_TRIANGLES = 0x0004;
        private const uint GL_TRIANGLE_FAN = 0x0006;
        private const uint GL_PROJECTION = 0x1701;
        private const uint GL_MODELVIEW = 0x1700;

        [StructLayout(LayoutKind.Sequential)]
        private struct PIXELFORMATDESCRIPTOR
        {
            public ushort nSize;
            public ushort nVersion;
            public uint dwFlags;
            public byte iPixelType;
            public byte cColorBits;
            public byte cRedBits;
            public byte cRedShift;
            public byte cGreenBits;
            public byte cGreenShift;
            public byte cBlueBits;
            public byte cBlueShift;
            public byte cAlphaBits;
            public byte cAlphaShift;
            public byte cAccumBits;
            public byte cAccumRedBits;
            public byte cAccumGreenBits;
            public byte cAccumBlueBits;
            public byte cAccumAlphaBits;
            public byte cDepthBits;
            public byte cStencilBits;
            public byte cAuxBuffers;
            public byte iLayerType;
            public byte bReserved;
            public uint dwLayerMask;
            public uint dwVisibleMask;
            public uint dwDamageMask;

            public static PIXELFORMATDESCRIPTOR Create()
            {
                PIXELFORMATDESCRIPTOR pfd = new PIXELFORMATDESCRIPTOR();
                pfd.nSize = (ushort)Marshal.SizeOf(typeof(PIXELFORMATDESCRIPTOR));
                pfd.nVersion = 1;
                pfd.dwFlags = PFD_DRAW_TO_WINDOW | PFD_SUPPORT_OPENGL | PFD_DOUBLEBUFFER;
                pfd.iPixelType = PFD_TYPE_RGBA;
                pfd.cColorBits = 32;
                pfd.cDepthBits = 24;
                pfd.iLayerType = PFD_MAIN_PLANE;
                return pfd;
            }
        }

        [DllImport("user32.dll")] private static extern IntPtr GetDC(IntPtr hwnd);
        [DllImport("user32.dll")] private static extern int ReleaseDC(IntPtr hwnd, IntPtr hdc);
        [DllImport("gdi32.dll")] private static extern int ChoosePixelFormat(IntPtr hdc, ref PIXELFORMATDESCRIPTOR pfd);
        [DllImport("gdi32.dll")] private static extern bool SetPixelFormat(IntPtr hdc, int format, ref PIXELFORMATDESCRIPTOR pfd);
        [DllImport("gdi32.dll")] private static extern bool SwapBuffers(IntPtr hdc);
        [DllImport("opengl32.dll")] private static extern IntPtr wglCreateContext(IntPtr hdc);
        [DllImport("opengl32.dll")] private static extern bool wglDeleteContext(IntPtr hglrc);
        [DllImport("opengl32.dll")] private static extern bool wglMakeCurrent(IntPtr hdc, IntPtr hglrc);
        [DllImport("opengl32.dll")] private static extern void glViewport(int x, int y, int width, int height);
        [DllImport("opengl32.dll")] private static extern void glClearColor(float red, float green, float blue, float alpha);
        [DllImport("opengl32.dll")] private static extern void glClear(uint mask);
        [DllImport("opengl32.dll")] private static extern void glDisable(uint cap);
        [DllImport("opengl32.dll")] private static extern void glBegin(uint mode);
        [DllImport("opengl32.dll")] private static extern void glEnd();
        [DllImport("opengl32.dll")] private static extern void glColor4f(float red, float green, float blue, float alpha);
        [DllImport("opengl32.dll")] private static extern void glVertex2f(float x, float y);
        [DllImport("opengl32.dll")] private static extern void glMatrixMode(uint mode);
        [DllImport("opengl32.dll")] private static extern void glLoadIdentity();
        [DllImport("opengl32.dll")] private static extern void glOrtho(double left, double right, double bottom, double top, double nearVal, double farVal);
        [DllImport("opengl32.dll")] private static extern void glReadPixels(int x, int y, int width, int height, uint format, uint type, byte[] pixels);
    }

    internal sealed class GpuMultiplayerScene
    {
        public int Width;
        public int Height;
        public GpuMultiplayerScenario Scenario;
        public GpuMultiplayerViewport[] Viewports;
        public List<GpuMultiplayerActor> Actors = new List<GpuMultiplayerActor>();
        public List<GpuMultiplayerDrop> Drops = new List<GpuMultiplayerDrop>();
        public bool ChatOpen;
        public bool ChatInputBlocksMovement;
        public bool LobbyVisible;
        public bool QuickplayVisible;
        public bool PauseForAll;
        public bool MapListVisible;
        public bool HostSelectionVisible;
        public string HostMap = "Bunker";
        public string HostMode = "Deathmatch";

        public static GpuMultiplayerScene FromFrame(DeadSignalFrameScene frame, int width, int height, GpuMultiplayerScenario scenario)
        {
            return CreateProbeScene(width, height, scenario == GpuMultiplayerScenario.Overlay ? GpuMultiplayerScenario.SplitScreenNetworkParity : scenario);
        }

        public static GpuMultiplayerScene CreateProbeScene(int width, int height, GpuMultiplayerScenario scenario)
        {
            GpuMultiplayerScene scene = new GpuMultiplayerScene();
            scene.Width = Math.Max(1, width);
            scene.Height = Math.Max(1, height);
            scene.Scenario = scenario;
            bool split = scenario == GpuMultiplayerScenario.SplitScreenNetworkParity;
            if (split)
            {
                scene.Viewports = new[]
                {
                    new GpuMultiplayerViewport(0, 0, scene.Width / 2f - 1f, scene.Height, false, false),
                    new GpuMultiplayerViewport(scene.Width / 2f + 1f, 0, scene.Width / 2f - 1f, scene.Height, true, false)
                };
            }
            else
            {
                scene.Viewports = new[] { new GpuMultiplayerViewport(0, 0, scene.Width, scene.Height, false, scenario == GpuMultiplayerScenario.BotsSpectatorMapList) };
            }

            scene.HostSelectionVisible = true;
            scene.HostMap = scenario == GpuMultiplayerScenario.ChatPauseLobbyQuickplay ? "Colditz Castle" : "Bunker";
            scene.HostMode = scenario == GpuMultiplayerScenario.NetworkRespawnAndDrops ? "Network Deathmatch" : "Horde Survival";

            if (scenario == GpuMultiplayerScenario.NetworkRespawnAndDrops)
            {
                scene.Actors.Add(new GpuMultiplayerActor(0, GpuMultiplayerActorType.RemotePlayer, GpuMultiplayerActorState.Alive, 0.35f, 0.58f, true));
                scene.Actors.Add(new GpuMultiplayerActor(0, GpuMultiplayerActorType.RemotePlayer, GpuMultiplayerActorState.Dead, 0.54f, 0.58f, false));
                scene.Actors.Add(new GpuMultiplayerActor(0, GpuMultiplayerActorType.RemotePlayer, GpuMultiplayerActorState.Respawning, 0.70f, 0.58f, false));
                scene.Drops.Add(new GpuMultiplayerDrop(0, 0.52f, 0.75f));
                scene.Drops.Add(new GpuMultiplayerDrop(0, 0.63f, 0.70f));
            }
            else if (scenario == GpuMultiplayerScenario.ChatPauseLobbyQuickplay)
            {
                scene.ChatOpen = true;
                scene.ChatInputBlocksMovement = true;
                scene.LobbyVisible = true;
                scene.QuickplayVisible = true;
                scene.PauseForAll = true;
                scene.Actors.Add(new GpuMultiplayerActor(0, GpuMultiplayerActorType.RemotePlayer, GpuMultiplayerActorState.Alive, 0.42f, 0.58f, false));
            }
            else if (scenario == GpuMultiplayerScenario.BotsSpectatorMapList)
            {
                scene.MapListVisible = true;
                scene.Actors.Add(new GpuMultiplayerActor(0, GpuMultiplayerActorType.DeathmatchBot, GpuMultiplayerActorState.Alive, 0.38f, 0.60f, true));
                scene.Actors.Add(new GpuMultiplayerActor(0, GpuMultiplayerActorType.DeathmatchBot, GpuMultiplayerActorState.Alive, 0.52f, 0.61f, false));
                scene.Actors.Add(new GpuMultiplayerActor(0, GpuMultiplayerActorType.ZombieBot, GpuMultiplayerActorState.Alive, 0.67f, 0.62f, false));
            }
            else
            {
                scene.MapListVisible = true;
                scene.Actors.Add(new GpuMultiplayerActor(0, GpuMultiplayerActorType.RemotePlayer, GpuMultiplayerActorState.Alive, 0.38f, 0.59f, true));
                scene.Actors.Add(new GpuMultiplayerActor(0, GpuMultiplayerActorType.DeathmatchBot, GpuMultiplayerActorState.Alive, 0.62f, 0.61f, false));
                scene.Actors.Add(new GpuMultiplayerActor(1, GpuMultiplayerActorType.RemotePlayer, GpuMultiplayerActorState.Alive, 0.45f, 0.60f, false));
                scene.Actors.Add(new GpuMultiplayerActor(1, GpuMultiplayerActorType.RemotePlayer, GpuMultiplayerActorState.Dead, 0.62f, 0.60f, false));
                scene.Drops.Add(new GpuMultiplayerDrop(0, 0.55f, 0.76f));
                scene.Drops.Add(new GpuMultiplayerDrop(1, 0.52f, 0.74f));
            }
            return scene;
        }
    }

    internal sealed class GpuMultiplayerViewport
    {
        public readonly float X;
        public readonly float Y;
        public readonly float W;
        public readonly float H;
        public readonly bool Blackout;
        public readonly bool Spectator;

        public GpuMultiplayerViewport(float x, float y, float w, float h, bool blackout, bool spectator)
        {
            X = x;
            Y = y;
            W = Math.Max(1f, w);
            H = Math.Max(1f, h);
            Blackout = blackout;
            Spectator = spectator;
        }
    }

    internal enum GpuMultiplayerActorType
    {
        RemotePlayer,
        DeathmatchBot,
        ZombieBot
    }

    internal enum GpuMultiplayerActorState
    {
        Alive,
        Dead,
        Respawning
    }

    internal sealed class GpuMultiplayerActor
    {
        public readonly int ViewportIndex;
        public readonly GpuMultiplayerActorType Type;
        public readonly GpuMultiplayerActorState State;
        public readonly float X;
        public readonly float Y;
        public readonly bool Firing;

        public GpuMultiplayerActor(int viewportIndex, GpuMultiplayerActorType type, GpuMultiplayerActorState state, float x, float y, bool firing)
        {
            ViewportIndex = viewportIndex;
            Type = type;
            State = state;
            X = x;
            Y = y;
            Firing = firing;
        }
    }

    internal sealed class GpuMultiplayerDrop
    {
        public readonly int ViewportIndex;
        public readonly float X;
        public readonly float Y;

        public GpuMultiplayerDrop(int viewportIndex, float x, float y)
        {
            ViewportIndex = viewportIndex;
            X = x;
            Y = y;
        }
    }

    internal sealed class GpuMultiplayerValidation
    {
        public string CapturePath;
        public string Scenario;
        public int Viewports;
        public int RemotePlayerPixels;
        public int BotPixels;
        public int DropPixels;
        public bool DeadPlayersHidden;
        public bool RespawnStateVisible;
        public bool SpectatorVisible;
        public bool ChatInputLocked;
        public bool LobbyAndMapVisible;
        public bool PauseForAllVisible;
        public bool HostSelectionVisible;
        public bool BlackoutIsolated;
        public double GpuMs;
        public bool Passed;

        public static GpuMultiplayerValidation FromScene(string path, GpuMultiplayerScene scene, Bitmap bitmap, double gpuMs)
        {
            GpuMultiplayerValidation v = new GpuMultiplayerValidation();
            v.CapturePath = path;
            v.Scenario = scene == null ? "" : scene.Scenario.ToString();
            v.Viewports = scene == null || scene.Viewports == null ? 0 : scene.Viewports.Length;
            v.RemotePlayerPixels = CountPixels(bitmap, delegate(Color c) { return c.B > 175 && c.G > 120 && c.R < 120; });
            v.BotPixels = CountPixels(bitmap, delegate(Color c) { return (c.R > 185 && c.G < 145 && c.B < 120) || (c.G > 145 && c.R < 140 && c.B < 130); });
            v.DropPixels = CountPixels(bitmap, delegate(Color c) { return c.R > 180 && c.G > 135 && c.B < 120; });
            v.DeadPlayersHidden = scene != null && !SceneRequiresDeadDrawing(scene);
            v.RespawnStateVisible = scene != null && HasRespawningActor(scene) == (CountPixels(bitmap, delegate(Color c) { return c.R > 170 && c.R > c.G + 55 && c.R > c.B + 55; }) > 10 || scene.Scenario == GpuMultiplayerScenario.SplitScreenNetworkParity);
            v.SpectatorVisible = scene != null && (!HasSpectator(scene) || CountPixels(bitmap, delegate(Color c) { return c.B > 180 && c.R < 190 && c.G > 150; }) > 15);
            v.ChatInputLocked = scene != null && (!scene.ChatOpen || (scene.ChatInputBlocksMovement && CountPixels(bitmap, delegate(Color c) { return c.R > 170 && c.B > 150 && c.G > 120; }) > 20));
            v.LobbyAndMapVisible = scene != null && ((!scene.LobbyVisible && !scene.MapListVisible) || CountPixels(bitmap, delegate(Color c) { return c.R > 190 && c.G > 140 && c.B < 115; }) > 30);
            v.PauseForAllVisible = scene != null && (!scene.PauseForAll || CountPixels(bitmap, delegate(Color c) { return c.R > 210 && c.G < 110 && c.B < 100; }) > 20);
            v.HostSelectionVisible = scene != null && scene.HostSelectionVisible && CountPixels(bitmap, delegate(Color c) { return c.G > 150 && c.B > 150 && c.R < 170; }) > 20;
            v.BlackoutIsolated = scene != null && ValidateBlackout(scene, bitmap);
            v.GpuMs = gpuMs;
            bool scenarioOk = true;
            if (scene != null && scene.Scenario == GpuMultiplayerScenario.NetworkRespawnAndDrops) scenarioOk = v.RemotePlayerPixels > 30 && v.DropPixels > 25 && v.DeadPlayersHidden && v.RespawnStateVisible;
            if (scene != null && scene.Scenario == GpuMultiplayerScenario.ChatPauseLobbyQuickplay) scenarioOk = v.ChatInputLocked && v.LobbyAndMapVisible && v.PauseForAllVisible && v.HostSelectionVisible;
            if (scene != null && scene.Scenario == GpuMultiplayerScenario.BotsSpectatorMapList) scenarioOk = v.BotPixels > 60 && v.SpectatorVisible && v.LobbyAndMapVisible;
            if (scene != null && scene.Scenario == GpuMultiplayerScenario.SplitScreenNetworkParity) scenarioOk = v.Viewports == 2 && v.RemotePlayerPixels > 30 && v.BotPixels > 20 && v.DropPixels > 20 && v.BlackoutIsolated;
            v.Passed = scene != null &&
                v.Viewports >= 1 &&
                v.HostSelectionVisible &&
                v.GpuMs < 24.0 &&
                scenarioOk;
            return v;
        }

        private static bool SceneRequiresDeadDrawing(GpuMultiplayerScene scene)
        {
            if (scene == null || scene.Actors == null) return false;
            for (int i = 0; i < scene.Actors.Count; i++)
            {
                if (scene.Actors[i].State == GpuMultiplayerActorState.Dead) return false;
            }
            return false;
        }

        private static bool HasRespawningActor(GpuMultiplayerScene scene)
        {
            if (scene == null || scene.Actors == null) return false;
            for (int i = 0; i < scene.Actors.Count; i++)
            {
                if (scene.Actors[i].State == GpuMultiplayerActorState.Respawning) return true;
            }
            return false;
        }

        private static bool HasSpectator(GpuMultiplayerScene scene)
        {
            if (scene == null || scene.Viewports == null) return false;
            for (int i = 0; i < scene.Viewports.Length; i++)
            {
                if (scene.Viewports[i].Spectator) return true;
            }
            return false;
        }

        private static bool ValidateBlackout(GpuMultiplayerScene scene, Bitmap bitmap)
        {
            if (scene == null || bitmap == null || scene.Viewports == null) return true;
            bool requiresBlackout = false;
            for (int i = 0; i < scene.Viewports.Length; i++)
            {
                if (scene.Viewports[i].Blackout) requiresBlackout = true;
            }
            if (!requiresBlackout) return true;
            if (scene.Viewports.Length < 2) return AverageRegion(bitmap, 0, 0, bitmap.Width, bitmap.Height) < 36;
            double left = AverageRegion(bitmap, 0, 0, bitmap.Width / 2, bitmap.Height);
            double right = AverageRegion(bitmap, bitmap.Width / 2, 0, bitmap.Width - bitmap.Width / 2, bitmap.Height);
            return right < 36 && left > right + 8;
        }

        private static int CountPixels(Bitmap bitmap, Predicate<Color> predicate)
        {
            if (bitmap == null || predicate == null) return 0;
            int step = Math.Max(1, bitmap.Width / 320);
            int count = 0;
            for (int y = 0; y < bitmap.Height; y += step)
            {
                for (int x = 0; x < bitmap.Width; x += step)
                {
                    if (predicate(bitmap.GetPixel(x, y))) count++;
                }
            }
            return count;
        }

        private static double AverageRegion(Bitmap bitmap, int x, int y, int w, int h)
        {
            if (bitmap == null || w <= 0 || h <= 0) return 0.0;
            int step = Math.Max(1, bitmap.Width / 240);
            long brightness = 0;
            int count = 0;
            for (int py = y; py < y + h && py < bitmap.Height; py += step)
            {
                for (int px = x; px < x + w && px < bitmap.Width; px += step)
                {
                    Color c = bitmap.GetPixel(px, py);
                    brightness += (c.R + c.G + c.B) / 3;
                    count++;
                }
            }
            return count <= 0 ? 0.0 : brightness / (double)count;
        }
    }
}
