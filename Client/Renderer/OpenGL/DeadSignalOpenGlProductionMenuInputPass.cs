using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Windows.Forms;

namespace DeadSignalNative
{
    internal sealed class DeadSignalOpenGlProductionMenuInputValidation
    {
        public readonly string Label;
        public readonly bool FullscreenSmoke;
        public readonly DeadSignalOpenGlMenuInputSceneKind Kind;
        public readonly DeadSignalOpenGlMenuInputValidation Validation;

        public DeadSignalOpenGlProductionMenuInputValidation(string label, DeadSignalOpenGlMenuInputSceneKind kind, bool fullscreenSmoke, DeadSignalOpenGlMenuInputValidation validation)
        {
            Label = label ?? "";
            Kind = kind;
            FullscreenSmoke = fullscreenSmoke;
            Validation = validation ?? new DeadSignalOpenGlMenuInputValidation();
        }
    }

    internal sealed class DeadSignalOpenGlProductionMenuInputCoverage
    {
        public int Captures;
        public int PassedCaptures;
        public int FullscreenCaptures;
        public int CacheHitCaptures;
        public int TotalVisiblePixels;
        public int TotalTextQuads;
        public int TotalQuads;
        public int TotalVertices;
        public int TotalBufferUploads;
        public double MaxGpuMs;
        public bool HasControllerFocus;
        public bool HasMouseFocus;
        public bool HasHitTargets;
        public bool HasNavigationPrompts;
        public bool HasProfileSelection;
        public bool HasSettingsPanel;
        public bool HasTextEntry;
        public bool HasTradingCards;
        public bool HasCardStack;
        public bool HasMiningFarm;
        public bool HasMarketplace;
        public bool HasChatInput;
        public bool HasLobbyFriends;
        public bool HasServerDialog;

        public bool Passed
        {
            get
            {
                return Captures >= 7 &&
                    PassedCaptures == Captures &&
                    FullscreenCaptures >= 1 &&
                    CacheHitCaptures >= Captures - 1 &&
                    TotalVisiblePixels >= Captures * 9000 &&
                    TotalTextQuads >= 90 &&
                    TotalQuads >= 650 &&
                    TotalVertices == TotalQuads * 6 &&
                    TotalBufferUploads == Captures &&
                    HasControllerFocus &&
                    HasMouseFocus &&
                    HasHitTargets &&
                    HasNavigationPrompts &&
                    HasProfileSelection &&
                    HasSettingsPanel &&
                    HasTextEntry &&
                    HasTradingCards &&
                    HasCardStack &&
                    HasMiningFarm &&
                    HasMarketplace &&
                    HasChatInput &&
                    HasLobbyFriends &&
                    HasServerDialog;
            }
        }
    }

    internal static class DeadSignalOpenGlProductionMenuInputProbe
    {
        public static void Run(string buildName)
        {
            string cleanBuild = string.IsNullOrWhiteSpace(buildName) ? "Client" : buildName.Trim();
            string root = AppDomain.CurrentDomain.BaseDirectory;
            string stamp = DateTime.UtcNow.ToString("yyyyMMdd_HHmmss", CultureInfo.InvariantCulture);
            string outputDir = Path.Combine(root, "diagnostics", "ogl_prod_menu_input", "menu_" + SafeName(cleanBuild) + "_" + stamp);
            Directory.CreateDirectory(outputDir);

            List<DeadSignalOpenGlProductionMenuInputValidation> validations = new List<DeadSignalOpenGlProductionMenuInputValidation>();
            DeadSignalOpenGlStatus finalStatus = new DeadSignalOpenGlStatus();
            Exception failure = null;

            using (Form form = BuildForm(cleanBuild + " Production OpenGL Menu And Input UI", 1280, 720))
            using (DeadSignalOpenGlMenuInputProbeControl control = new DeadSignalOpenGlMenuInputProbeControl())
            {
                control.Dock = DockStyle.Fill;
                control.VSync = true;
                form.Controls.Add(control);
                form.Shown += delegate
                {
                    try
                    {
                        DeadSignalOpenGlMenuInputFrame warmup = control.CaptureFrame(DeadSignalOpenGlMenuInputSceneKind.MainMenuNavigation);
                        if (warmup != null && warmup.Frame != null) warmup.Frame.Dispose();

                        validations.Add(Capture(outputDir, control, DeadSignalOpenGlMenuInputSceneKind.MainMenuNavigation, false, "01_main_menu_controller_mouse_targets"));
                        validations.Add(Capture(outputDir, control, DeadSignalOpenGlMenuInputSceneKind.ProfileSettingsControls, false, "02_profile_settings_text_entry"));
                        validations.Add(Capture(outputDir, control, DeadSignalOpenGlMenuInputSceneKind.TradingCardInventory, false, "03_trading_card_stack_browser"));
                        validations.Add(Capture(outputDir, control, DeadSignalOpenGlMenuInputSceneKind.MiningFarmMarketplace, false, "04_mining_marketplace_panels"));
                        validations.Add(Capture(outputDir, control, DeadSignalOpenGlMenuInputSceneKind.LobbyChatFriends, false, "05_lobby_chat_friends"));
                        validations.Add(Capture(outputDir, control, DeadSignalOpenGlMenuInputSceneKind.ServerErrorDialog, false, "06_server_error_dialog"));

                        form.ClientSize = new Size(1600, 900);
                        Application.DoEvents();
                        validations.Add(Capture(outputDir, control, DeadSignalOpenGlMenuInputSceneKind.ProfileSettingsControls, true, "07_fullscreen_profile_settings_readability"));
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

            DeadSignalOpenGlProductionMenuInputCoverage coverage = BuildCoverage(validations);
            string reportPath = Path.Combine(outputDir, "production_menu_input_report.md");
            bool passed = failure == null && finalStatus.FunctionLoaderReady && coverage.Passed;
            WriteReport(reportPath, cleanBuild, validations, coverage, finalStatus, passed, failure);

            if (!passed)
            {
                if (failure != null) throw new InvalidOperationException("Production OpenGL menu/input probe failed. Report: " + reportPath, failure);
                throw new InvalidOperationException("Production OpenGL menu/input validation failed. Report: " + reportPath);
            }

            Console.WriteLine("Production OpenGL menu/input probe passed.");
            Console.WriteLine("Report: " + reportPath);
            Console.WriteLine("Captures: " + validations.Count.ToString(CultureInfo.InvariantCulture));
        }

        private static DeadSignalOpenGlProductionMenuInputValidation Capture(string outputDir, DeadSignalOpenGlMenuInputProbeControl control, DeadSignalOpenGlMenuInputSceneKind kind, bool fullscreenSmoke, string label)
        {
            DeadSignalOpenGlMenuInputFrame frame = control.CaptureFrame(kind);
            string capturePath = Path.Combine(outputDir, label + "_gl.png");
            frame.Frame.Save(capturePath, ImageFormat.Png);
            DeadSignalOpenGlMenuInputValidation validation = BuildValidation(frame, capturePath);
            frame.Frame.Dispose();
            return new DeadSignalOpenGlProductionMenuInputValidation(label, kind, fullscreenSmoke, validation);
        }

        private static DeadSignalOpenGlProductionMenuInputCoverage BuildCoverage(List<DeadSignalOpenGlProductionMenuInputValidation> validations)
        {
            DeadSignalOpenGlProductionMenuInputCoverage coverage = new DeadSignalOpenGlProductionMenuInputCoverage();
            coverage.Captures = validations == null ? 0 : validations.Count;
            if (validations == null) return coverage;
            for (int i = 0; i < validations.Count; i++)
            {
                DeadSignalOpenGlProductionMenuInputValidation item = validations[i];
                if (item == null || item.Validation == null) continue;
                DeadSignalOpenGlMenuInputValidation v = item.Validation;
                if (v.Passed) coverage.PassedCaptures++;
                if (item.FullscreenSmoke) coverage.FullscreenCaptures++;
                if (v.TextAtlasCacheHit) coverage.CacheHitCaptures++;
                coverage.TotalVisiblePixels += v.VisiblePixels;
                coverage.TotalTextQuads += v.TextQuads;
                coverage.TotalQuads += v.QuadCount;
                coverage.TotalVertices += v.VertexCount;
                coverage.TotalBufferUploads += v.BufferUploads;
                if (v.GpuMs > coverage.MaxGpuMs) coverage.MaxGpuMs = v.GpuMs;
                coverage.HasControllerFocus = coverage.HasControllerFocus || v.HasControllerFocus;
                coverage.HasMouseFocus = coverage.HasMouseFocus || v.HasMouseFocus;
                coverage.HasHitTargets = coverage.HasHitTargets || v.HasHitTargets;
                coverage.HasNavigationPrompts = coverage.HasNavigationPrompts || v.HasNavigationPrompts;
                coverage.HasProfileSelection = coverage.HasProfileSelection || v.HasProfileSelection;
                coverage.HasSettingsPanel = coverage.HasSettingsPanel || v.HasSettingsPanel;
                coverage.HasTextEntry = coverage.HasTextEntry || v.HasTextEntry;
                coverage.HasTradingCards = coverage.HasTradingCards || v.HasTradingCards;
                coverage.HasCardStack = coverage.HasCardStack || v.HasCardStack;
                coverage.HasMiningFarm = coverage.HasMiningFarm || v.HasMiningFarm;
                coverage.HasMarketplace = coverage.HasMarketplace || v.HasMarketplace;
                coverage.HasChatInput = coverage.HasChatInput || v.HasChatInput;
                coverage.HasLobbyFriends = coverage.HasLobbyFriends || v.HasLobbyFriends;
                coverage.HasServerDialog = coverage.HasServerDialog || v.HasServerDialog;
            }
            return coverage;
        }

        private static DeadSignalOpenGlMenuInputValidation BuildValidation(DeadSignalOpenGlMenuInputFrame frame, string path)
        {
            DeadSignalOpenGlMenuInputScene scene = frame.Scene;
            DeadSignalOpenGlMenuInputValidation v = new DeadSignalOpenGlMenuInputValidation();
            v.CapturePath = path ?? "";
            v.Scene = frame.Kind.ToString();
            v.Width = frame.Frame.Width;
            v.Height = frame.Frame.Height;
            v.VisiblePixels = CountVisibleUiPixels(frame.Frame);
            v.TextQuads = scene.TextQuads;
            v.QuadCount = frame.QuadCount;
            v.VertexCount = frame.VertexCount;
            v.BufferUploads = frame.BufferUploads;
            v.GpuMs = frame.GpuMs;
            v.RequiredTextOk = scene.RequiredTextOk;
            v.TextAtlasCacheHit = frame.TextAtlasCacheHit;
            v.TextAtlasCacheHits = frame.TextAtlasCacheHits;
            v.TextAtlasCacheMisses = frame.TextAtlasCacheMisses;
            v.HasTextAtlasCache = scene.HasTextAtlasCache;
            v.HasControllerFocus = scene.HasControllerFocus;
            v.HasMouseFocus = scene.HasMouseFocus;
            v.HasHitTargets = scene.HasHitTargets;
            v.HasNavigationPrompts = scene.HasNavigationPrompts;
            v.HasProfileSelection = scene.HasProfileSelection;
            v.HasSettingsPanel = scene.HasSettingsPanel;
            v.HasTextEntry = scene.HasTextEntry;
            v.HasTradingCards = scene.HasTradingCards;
            v.HasCardStack = scene.HasCardStack;
            v.HasMiningFarm = scene.HasMiningFarm;
            v.HasMarketplace = scene.HasMarketplace;
            v.HasChatInput = scene.HasChatInput;
            v.HasLobbyFriends = scene.HasLobbyFriends;
            v.HasServerDialog = scene.HasServerDialog;

            int minTextQuads = frame.Kind == DeadSignalOpenGlMenuInputSceneKind.ServerErrorDialog ? 7 : 9;
            bool common = v.RequiredTextOk &&
                v.HasTextAtlasCache &&
                v.VisiblePixels > Math.Max(9000, v.Width * v.Height / 50) &&
                v.TextQuads >= minTextQuads &&
                v.QuadCount >= scene.MinQuads &&
                v.VertexCount == v.QuadCount * 6 &&
                v.BufferUploads == 1;
            bool sceneOk = true;
            if (frame.Kind == DeadSignalOpenGlMenuInputSceneKind.MainMenuNavigation) sceneOk = v.HasControllerFocus && v.HasMouseFocus && v.HasHitTargets && v.HasNavigationPrompts;
            else if (frame.Kind == DeadSignalOpenGlMenuInputSceneKind.ProfileSettingsControls) sceneOk = v.HasControllerFocus && v.HasMouseFocus && v.HasHitTargets && v.HasNavigationPrompts && v.HasProfileSelection && v.HasSettingsPanel && v.HasTextEntry;
            else if (frame.Kind == DeadSignalOpenGlMenuInputSceneKind.TradingCardInventory) sceneOk = v.HasTradingCards && v.HasCardStack && v.HasMarketplace && v.HasHitTargets && v.HasNavigationPrompts;
            else if (frame.Kind == DeadSignalOpenGlMenuInputSceneKind.MiningFarmMarketplace) sceneOk = v.HasMiningFarm && v.HasMarketplace && v.HasHitTargets && v.HasNavigationPrompts;
            else if (frame.Kind == DeadSignalOpenGlMenuInputSceneKind.LobbyChatFriends) sceneOk = v.HasLobbyFriends && v.HasChatInput && v.HasHitTargets && v.HasNavigationPrompts;
            else if (frame.Kind == DeadSignalOpenGlMenuInputSceneKind.ServerErrorDialog) sceneOk = v.HasServerDialog && v.HasHitTargets && v.HasNavigationPrompts && v.HasControllerFocus && v.HasMouseFocus;
            v.Passed = common && sceneOk;
            return v;
        }

        private static int CountVisibleUiPixels(Bitmap bitmap)
        {
            int count = 0;
            for (int y = 0; y < bitmap.Height; y += 2)
            {
                for (int x = 0; x < bitmap.Width; x += 2)
                {
                    Color c = bitmap.GetPixel(x, y);
                    if (c.R > 90 || c.G > 90 || c.B > 90) count += 4;
                }
            }
            return count;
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

        private static void WriteReport(string reportPath, string buildName, List<DeadSignalOpenGlProductionMenuInputValidation> validations, DeadSignalOpenGlProductionMenuInputCoverage coverage, DeadSignalOpenGlStatus status, bool passed, Exception failure)
        {
            using (StreamWriter writer = new StreamWriter(reportPath, false))
            {
                writer.WriteLine("# Dead Signal Production OpenGL Menu And Input UI Probe");
                writer.WriteLine();
                writer.WriteLine("Build: `" + buildName + "`");
                writer.WriteLine("Date UTC: `" + DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture) + "`");
                writer.WriteLine("Result: `" + (passed ? "passed" : "failed") + "`");
                writer.WriteLine();
                writer.WriteLine("This Prompt 11 probe promotes menu/input-facing UI toward the playable OpenGL renderer. It validates controller focus, mouse hit targets, navigation prompts, profile selection, settings/keybind controls, text entry, trading-card stack browsing, mining marketplace panels, lobby friends, chat input, server-error dialogs, cached text-atlas behavior, and fullscreen readability.");
                writer.WriteLine();
                writer.WriteLine("## Captures");
                writer.WriteLine();
                writer.WriteLine("| Capture | Scene | Fullscreen | UI pixels | Text | Quads | Vertices | Uploads | Cache | Required flags | GPU ms | Result |");
                writer.WriteLine("|---|---|---|---:|---:|---:|---:|---:|---|---|---:|---|");
                for (int i = 0; i < validations.Count; i++)
                {
                    DeadSignalOpenGlProductionMenuInputValidation item = validations[i];
                    DeadSignalOpenGlMenuInputValidation v = item.Validation;
                    string cache = (v.TextAtlasCacheHit ? "hit" : "miss") + " h=" + v.TextAtlasCacheHits.ToString(CultureInfo.InvariantCulture) + " m=" + v.TextAtlasCacheMisses.ToString(CultureInfo.InvariantCulture);
                    writer.WriteLine("| `" + Path.GetFileName(v.CapturePath) + "` | `" +
                        item.Kind.ToString() + "` | " +
                        (item.FullscreenSmoke ? "yes" : "no") + " | " +
                        v.VisiblePixels.ToString(CultureInfo.InvariantCulture) + " | " +
                        v.TextQuads.ToString(CultureInfo.InvariantCulture) + " | " +
                        v.QuadCount.ToString(CultureInfo.InvariantCulture) + " | " +
                        v.VertexCount.ToString(CultureInfo.InvariantCulture) + " | " +
                        v.BufferUploads.ToString(CultureInfo.InvariantCulture) + " | " +
                        cache + " | " +
                        RequiredFlagSummary(v) + " | " +
                        v.GpuMs.ToString("0.00", CultureInfo.InvariantCulture) + " | " +
                        (v.Passed ? "pass" : "fail") + " |");
                }
                writer.WriteLine();
                writer.WriteLine("## Coverage");
                writer.WriteLine();
                writer.WriteLine("- Captures passed: `" + coverage.PassedCaptures.ToString(CultureInfo.InvariantCulture) + "/" + coverage.Captures.ToString(CultureInfo.InvariantCulture) + "`");
                writer.WriteLine("- Fullscreen readability captures: `" + coverage.FullscreenCaptures.ToString(CultureInfo.InvariantCulture) + "`");
                writer.WriteLine("- Text-atlas cache-hit captures: `" + coverage.CacheHitCaptures.ToString(CultureInfo.InvariantCulture) + "`");
                writer.WriteLine("- Total UI pixels: `" + coverage.TotalVisiblePixels.ToString(CultureInfo.InvariantCulture) + "`");
                writer.WriteLine("- Total text quads: `" + coverage.TotalTextQuads.ToString(CultureInfo.InvariantCulture) + "`");
                writer.WriteLine("- Total quads/vertices/uploads: `" + coverage.TotalQuads.ToString(CultureInfo.InvariantCulture) + "/" + coverage.TotalVertices.ToString(CultureInfo.InvariantCulture) + "/" + coverage.TotalBufferUploads.ToString(CultureInfo.InvariantCulture) + "`");
                writer.WriteLine("- Max GPU ms: `" + coverage.MaxGpuMs.ToString("0.00", CultureInfo.InvariantCulture) + "`");
                writer.WriteLine("- Required coverage flags: `" + CoverageFlags(coverage) + "`");
                writer.WriteLine("- Function loader ready: `" + status.FunctionLoaderReady.ToString(CultureInfo.InvariantCulture) + "`");
                if (failure != null)
                {
                    writer.WriteLine();
                    writer.WriteLine("## Failure");
                    writer.WriteLine();
                    writer.WriteLine("```");
                    writer.WriteLine(failure.ToString());
                    writer.WriteLine("```");
                }
                writer.WriteLine();
                writer.WriteLine("## Result");
                writer.WriteLine();
                writer.WriteLine(passed ? "Prompt 11 menu/input production gate passed." : "Prompt 11 menu/input production gate failed.");
            }
        }

        private static string CoverageFlags(DeadSignalOpenGlProductionMenuInputCoverage c)
        {
            List<string> names = new List<string>();
            if (c.HasControllerFocus) names.Add("controller-focus");
            if (c.HasMouseFocus) names.Add("mouse-focus");
            if (c.HasHitTargets) names.Add("hit-targets");
            if (c.HasNavigationPrompts) names.Add("navigation");
            if (c.HasProfileSelection) names.Add("profiles");
            if (c.HasSettingsPanel) names.Add("settings");
            if (c.HasTextEntry) names.Add("text-entry");
            if (c.HasTradingCards) names.Add("cards");
            if (c.HasCardStack) names.Add("card-stack");
            if (c.HasMiningFarm) names.Add("mining");
            if (c.HasMarketplace) names.Add("market");
            if (c.HasChatInput) names.Add("chat");
            if (c.HasLobbyFriends) names.Add("friends");
            if (c.HasServerDialog) names.Add("server-dialog");
            return names.Count == 0 ? "none" : string.Join(", ", names.ToArray());
        }

        private static string RequiredFlagSummary(DeadSignalOpenGlMenuInputValidation v)
        {
            List<string> names = new List<string>();
            if (v.HasTextAtlasCache) names.Add("text-cache");
            if (v.HasControllerFocus) names.Add("controller-focus");
            if (v.HasMouseFocus) names.Add("mouse-focus");
            if (v.HasHitTargets) names.Add("hit-targets");
            if (v.HasNavigationPrompts) names.Add("navigation");
            if (v.HasProfileSelection) names.Add("profiles");
            if (v.HasSettingsPanel) names.Add("settings");
            if (v.HasTextEntry) names.Add("text-entry");
            if (v.HasTradingCards) names.Add("cards");
            if (v.HasCardStack) names.Add("card-stack");
            if (v.HasMiningFarm) names.Add("mining");
            if (v.HasMarketplace) names.Add("market");
            if (v.HasChatInput) names.Add("chat");
            if (v.HasLobbyFriends) names.Add("friends");
            if (v.HasServerDialog) names.Add("server-dialog");
            return names.Count == 0 ? "none" : string.Join(", ", names.ToArray());
        }

        private static string SafeName(string value)
        {
            foreach (char c in Path.GetInvalidFileNameChars()) value = value.Replace(c, '_');
            return value.Replace(' ', '_');
        }
    }
}
