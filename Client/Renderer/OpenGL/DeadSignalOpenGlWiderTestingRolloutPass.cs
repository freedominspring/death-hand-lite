using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text;

namespace DeadSignalNative
{
    internal sealed class DeadSignalOpenGlWiderTestingCheck
    {
        public string Area = "";
        public string Name = "";
        public bool Passed;
        public string Detail = "";

        public DeadSignalOpenGlWiderTestingCheck(string area, string name, bool passed, string detail)
        {
            Area = area;
            Name = name;
            Passed = passed;
            Detail = detail;
        }
    }

    internal sealed class DeadSignalOpenGlWiderTestingStep
    {
        public string Name = "";
        public string Command = "";
        public string Purpose = "";
        public bool Required;

        public DeadSignalOpenGlWiderTestingStep(string name, string command, string purpose, bool required)
        {
            Name = name;
            Command = command;
            Purpose = purpose;
            Required = required;
        }
    }

    internal static class DeadSignalOpenGlWiderTestingRolloutProbe
    {
        public static void Run(string buildName)
        {
            string cleanBuild = string.IsNullOrWhiteSpace(buildName) ? "Client" : buildName.Trim();
            string root = AppDomain.CurrentDomain.BaseDirectory;
            string stamp = DateTime.UtcNow.ToString("yyyyMMdd_HHmmss", CultureInfo.InvariantCulture);
            string outputDir = Path.Combine(root, "diagnostics", "opengl_wider_testing_rollout", "wider_testing_" + SafeName(cleanBuild) + "_" + stamp);
            Directory.CreateDirectory(outputDir);

            List<DeadSignalOpenGlWiderTestingStep> steps = BuildSteps();
            List<DeadSignalOpenGlWiderTestingCheck> checks = BuildChecks(root);
            string reportPath = Path.Combine(outputDir, "opengl_wider_testing_rollout_report.md");
            string manifestPath = Path.Combine(outputDir, "opengl_wider_testing_manifest.json");
            string testerChecklistPath = Path.Combine(outputDir, "tester_checklist.md");
            string rollbackPath = Path.Combine(outputDir, "rollback_quick_reference.txt");

            WriteReport(reportPath, cleanBuild, steps, checks);
            WriteManifest(manifestPath, cleanBuild, steps, checks);
            WriteTesterChecklist(testerChecklistPath, cleanBuild, steps);
            WriteRollbackReference(rollbackPath);

            bool passed = true;
            for (int i = 0; i < checks.Count; i++) if (!checks[i].Passed) passed = false;

            Console.WriteLine("OpenGL wider-testing rollout probe complete.");
            Console.WriteLine("Folder: " + outputDir);
            Console.WriteLine("Report: " + reportPath);
            Console.WriteLine("Manifest: " + manifestPath);
            Console.WriteLine("Tester checklist: " + testerChecklistPath);
            Console.WriteLine("Rollback: " + rollbackPath);
            for (int i = 0; i < checks.Count; i++)
            {
                DeadSignalOpenGlWiderTestingCheck check = checks[i];
                Console.WriteLine(check.Area + " / " + check.Name + " passed=" + check.Passed.ToString(CultureInfo.InvariantCulture));
            }
            if (!passed) throw new InvalidOperationException("OpenGL wider-testing rollout gate failed. See report: " + reportPath);
        }

        private static List<DeadSignalOpenGlWiderTestingStep> BuildSteps()
        {
            List<DeadSignalOpenGlWiderTestingStep> steps = new List<DeadSignalOpenGlWiderTestingStep>();
            steps.Add(new DeadSignalOpenGlWiderTestingStep("Build client", "powershell -ExecutionPolicy Bypass -File Client/build.ps1", "Compile the current client before testing.", true));
            steps.Add(new DeadSignalOpenGlWiderTestingStep("Self-test", "DeadSignalNativeTest.exe --selftest", "Validate core content loading and profile-level constants.", true));
            steps.Add(new DeadSignalOpenGlWiderTestingStep("Renderer contract", "DeadSignalNativeTest.exe --renderer-contract-probe", "Confirm production OpenGL cannot pass with missing or placeholder data.", true));
            steps.Add(new DeadSignalOpenGlWiderTestingStep("Frame composition", "DeadSignalNativeTest.exe --opengl-frame-composition-probe", "Verify the composed staged OpenGL frame and fallback dialog.", true));
            steps.Add(new DeadSignalOpenGlWiderTestingStep("Live candidate", "DeadSignalNativeTest.exe --opengl-live-candidate-probe", "Verify guarded live candidate captures and forced fallback.", true));
            steps.Add(new DeadSignalOpenGlWiderTestingStep("Visual parity", "DeadSignalNativeTest.exe --opengl-visual-parity-probe", "Compare staged OpenGL captures against compatibility references.", true));
            steps.Add(new DeadSignalOpenGlWiderTestingStep("Multiplayer and economy overlays", "DeadSignalNativeTest.exe --opengl-multiplayer-economy-probe", "Verify lobby, deathmatch, split-screen, mining, card-shop, ledger, and transfer overlays.", true));
            steps.Add(new DeadSignalOpenGlWiderTestingStep("Rollout readiness", "DeadSignalNativeTest.exe --opengl-rollout-readiness-probe", "Confirm guarded default, fallback, docs, artifacts, and version parity.", true));
            steps.Add(new DeadSignalOpenGlWiderTestingStep("Default OpenGL gameplay test", "Launch normally", "Human test only; verify Bunker, Colditz, split-screen, menus, mining farm, and deathmatch stay readable through the production OpenGL present path.", false));
            steps.Add(new DeadSignalOpenGlWiderTestingStep("Rollback test", "Set DEAD_SIGNAL_OPENGL_PRESENT=0 or DEAD_SIGNAL_OPENGL_PRESENT_DISABLE=1 and restart", "Human test only; verify compatibility rendering returns immediately.", false));
            return steps;
        }

        private static List<DeadSignalOpenGlWiderTestingCheck> BuildChecks(string root)
        {
            List<DeadSignalOpenGlWiderTestingCheck> checks = new List<DeadSignalOpenGlWiderTestingCheck>();
            string diagnosticsRoot = Path.Combine(root, "diagnostics");
            AddReportCheck(checks, diagnosticsRoot, "Rollout readiness", "opengl_rollout_readiness", "opengl_rollout_readiness_report.md", "- Result: `PASS`", "Previous final rollout readiness gate must pass.");
            AddReportCheck(checks, diagnosticsRoot, "Visual parity", "opengl_visual_parity", "opengl_visual_parity_report.md", "- Captures: `10`", "Visual parity must have the ten-scene release set.");
            AddReportCheck(checks, diagnosticsRoot, "Live candidate", "opengl_live_candidate", "opengl_live_candidate_report.md", "fallback-used", "Live candidate must prove forced fallback.");
            AddReportCheck(checks, diagnosticsRoot, "Frame composition", "opengl_frame_composition", "opengl_frame_composition_report.md", "FallbackDialog", "Frame composition must include fallback coverage.");
            AddReportCheck(checks, diagnosticsRoot, "Renderer contract", "renderer_contract", "renderer_contract_report.md", "DEAD_SIGNAL_OPENGL_PRODUCTION=1", "Renderer contract must document the production guard.");
            AddReportCheck(checks, diagnosticsRoot, "Multiplayer/economy", "ogl_prod_multiplayer_economy", "production_multiplayer_economy_report.md", "- Result: `PASS`", "Multiplayer/economy overlay gate must pass.");

            Add(checks, "Renderer settings", "OpenGL present is default and reversible",
                DeadSignalRendererSettings.DefaultRenderer == DeadSignalRendererSettings.AutoGpu &&
                DeadSignalOpenGlProductionPresentFlags.ProductionPresentEnabled() &&
                DeadSignalRendererSettings.Normalize("broken_renderer") == DeadSignalRendererSettings.Gdi,
                "Fresh profiles use Auto GPU with production OpenGL present, and invalid values fall back to GDI.");

            Add(checks, "Runtime guards", "Deep production contract flag remains opt-in",
                ProductionFlagParserWorks(),
                "DEAD_SIGNAL_OPENGL_PRODUCTION remains off unless explicitly enabled for contract probes.");

            Add(checks, "Runtime guards", "Live failure cannot pass as success",
                DeadSignalOpenGlFrameCompositionLiveStatus.FromFailure(DeadSignalOpenGlFrameCompositionSceneKind.FallbackDialog, "wider rollout probe").FallbackUsed,
                "A live candidate failure must still go through the fallback path.");

            string clientVersion = NativeServerClient.ProtocolVersion;
            string versionTxt = ReadTrimmed(Path.Combine(root, "VERSION.txt"));
            string serverVersionTxt = ReadTrimmed(Path.Combine(root, "..", "Server", "VERSION.txt"));
            string serverText = SafeReadAllText(ServerFileFor(root));
            Add(checks, "Version discipline", "Client and server versions match",
                clientVersion == versionTxt &&
                clientVersion == serverVersionTxt &&
                SocketProtocolVersion() == clientVersion &&
                serverText.IndexOf("SERVER_VERSION = \"" + clientVersion + "\"", StringComparison.Ordinal) >= 0,
                "Wider testing should never mix mismatched clients and servers.");

            string docs = Path.GetFullPath(Path.Combine(root, "..", "..", "docs"));
            Add(checks, "Documentation", "Wider testing docs can be updated",
                File.Exists(Path.Combine(docs, "PATCH_NOTES.md")) &&
                File.Exists(Path.Combine(docs, "PROJECT_HISTORY.md")) &&
                File.Exists(Path.Combine(docs, "OPENGL_MIGRATION_CHECKLIST.md")) &&
                File.Exists(Path.Combine(docs, "FAQ.md")),
                "Patch notes, history, checklist, and FAQ must be present.");

            return checks;
        }

        private static void AddReportCheck(List<DeadSignalOpenGlWiderTestingCheck> checks, string diagnosticsRoot, string area, string subdir, string reportName, string requiredText, string detail)
        {
            string report = LatestReport(diagnosticsRoot, subdir, reportName);
            string text = SafeReadAllText(report);
            bool passed = text.IndexOf(requiredText, StringComparison.Ordinal) >= 0;
            if (requiredText != "- Result: `PASS`" && !passed)
            {
                passed = text.IndexOf("- Result: `PASS`", StringComparison.Ordinal) >= 0 && text.IndexOf(requiredText, StringComparison.Ordinal) >= 0;
            }
            Add(checks, area, "Latest report is usable", passed, DetailWithReport(detail, report));
        }

        private static bool ProductionFlagParserWorks()
        {
            string oldProduction = Environment.GetEnvironmentVariable(DeadSignalRendererContract.ProductionFlag);
            try
            {
                Environment.SetEnvironmentVariable(DeadSignalRendererContract.ProductionFlag, null);
                bool offByDefault = !DeadSignalRendererContract.ProductionOpenGlRequested();
                Environment.SetEnvironmentVariable(DeadSignalRendererContract.ProductionFlag, "1");
                bool onWhenExplicit = DeadSignalRendererContract.ProductionOpenGlRequested();
                Environment.SetEnvironmentVariable(DeadSignalRendererContract.ProductionFlag, "0");
                bool offWhenZero = !DeadSignalRendererContract.ProductionOpenGlRequested();
                return offByDefault && onWhenExplicit && offWhenZero;
            }
            finally
            {
                Environment.SetEnvironmentVariable(DeadSignalRendererContract.ProductionFlag, oldProduction);
            }
        }

        private static void WriteReport(string reportPath, string buildName, List<DeadSignalOpenGlWiderTestingStep> steps, List<DeadSignalOpenGlWiderTestingCheck> checks)
        {
            bool passed = AllChecksPassed(checks);
            using (StreamWriter writer = new StreamWriter(reportPath, false, Encoding.UTF8))
            {
                writer.WriteLine("# OpenGL Wider-Testing Rollout Gate");
                writer.WriteLine();
                writer.WriteLine("- Build: `" + buildName + "`");
                writer.WriteLine("- Version: `" + NativeServerClient.ProtocolVersion + "`");
                writer.WriteLine("- Date UTC: `" + DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture) + "`");
                writer.WriteLine("- Result: `" + (passed ? "PASS" : "FAIL") + "`");
                writer.WriteLine();
                writer.WriteLine("Prompt 17 packages the promoted production OpenGL present path. The compatibility renderer remains available as a reversible fallback.");
                writer.WriteLine();
                writer.WriteLine("## Required Gates");
                writer.WriteLine();
                writer.WriteLine("| Area | Check | Result | Detail |");
                writer.WriteLine("|---|---|---|---|");
                for (int i = 0; i < checks.Count; i++)
                {
                    DeadSignalOpenGlWiderTestingCheck check = checks[i];
                    writer.WriteLine("| " + EscapeMd(check.Area) + " | " + EscapeMd(check.Name) + " | " + (check.Passed ? "pass" : "fail") + " | " + EscapeMd(check.Detail) + " |");
                }
                writer.WriteLine();
                writer.WriteLine("## Tester Sequence");
                writer.WriteLine();
                writer.WriteLine("| Step | Required | Command | Purpose |");
                writer.WriteLine("|---|---|---|---|");
                for (int i = 0; i < steps.Count; i++)
                {
                    DeadSignalOpenGlWiderTestingStep step = steps[i];
                    writer.WriteLine("| " + EscapeMd(step.Name) + " | " + (step.Required ? "yes" : "manual") + " | `" + EscapeMd(step.Command) + "` | " + EscapeMd(step.Purpose) + " |");
                }
                writer.WriteLine();
                writer.WriteLine("## Guardrails");
                writer.WriteLine();
                writer.WriteLine("- Production OpenGL present is enabled by default.");
                writer.WriteLine("- Testers should compare default launch against `DEAD_SIGNAL_OPENGL_PRESENT=0` before reporting performance wins.");
                writer.WriteLine("- Any blank screen, unreadable menu, input loss, split-screen ownership leak, or server connection issue should roll back to `GDI` immediately.");
            }
        }

        private static void WriteManifest(string manifestPath, string buildName, List<DeadSignalOpenGlWiderTestingStep> steps, List<DeadSignalOpenGlWiderTestingCheck> checks)
        {
            using (StreamWriter writer = new StreamWriter(manifestPath, false, new UTF8Encoding(false)))
            {
                writer.WriteLine("{");
                writer.WriteLine("  \"schema\": \"dead_signal_opengl_wider_testing_rollout_v1\",");
                writer.WriteLine("  \"build\": \"" + Json(buildName) + "\",");
                writer.WriteLine("  \"version\": \"" + Json(NativeServerClient.ProtocolVersion) + "\",");
                writer.WriteLine("  \"createdUtc\": \"" + Json(DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture)) + "\",");
                writer.WriteLine("  \"unconditionalDefault\": true,");
                writer.WriteLine("  \"guardedWiderTesting\": true,");
                writer.WriteLine("  \"requiredEnvironment\": {");
                writer.WriteLine("    \"DEAD_SIGNAL_OPENGL_PRESENT\": \"0 disables production OpenGL present; default is enabled\",");
                writer.WriteLine("    \"DEAD_SIGNAL_OPENGL_PRESENT_DISABLE\": \"1 disables production OpenGL present\",");
                writer.WriteLine("    \"DEAD_SIGNAL_OPENGL_COMPOSITION_LIVE\": \"1 for live candidate testing only\",");
                writer.WriteLine("    \"DEAD_SIGNAL_OPENGL_PRODUCTION\": \"1 for production-contract experiments only\"");
                writer.WriteLine("  },");
                writer.WriteLine("  \"rollback\": [\"Set DEAD_SIGNAL_OPENGL_PRESENT=0\", \"Set DEAD_SIGNAL_OPENGL_PRESENT_DISABLE=1\", \"Set renderer to GDI\", \"Restart the client\"],");
                writer.WriteLine("  \"checks\": [");
                for (int i = 0; i < checks.Count; i++)
                {
                    DeadSignalOpenGlWiderTestingCheck check = checks[i];
                    writer.Write("    {\"area\":\"" + Json(check.Area) + "\",\"name\":\"" + Json(check.Name) + "\",\"passed\":" + (check.Passed ? "true" : "false") + ",\"detail\":\"" + Json(check.Detail) + "\"}");
                    writer.WriteLine(i == checks.Count - 1 ? "" : ",");
                }
                writer.WriteLine("  ],");
                writer.WriteLine("  \"steps\": [");
                for (int i = 0; i < steps.Count; i++)
                {
                    DeadSignalOpenGlWiderTestingStep step = steps[i];
                    writer.Write("    {\"name\":\"" + Json(step.Name) + "\",\"command\":\"" + Json(step.Command) + "\",\"purpose\":\"" + Json(step.Purpose) + "\",\"required\":" + (step.Required ? "true" : "false") + "}");
                    writer.WriteLine(i == steps.Count - 1 ? "" : ",");
                }
                writer.WriteLine("  ]");
                writer.WriteLine("}");
            }
        }

        private static void WriteTesterChecklist(string path, string buildName, List<DeadSignalOpenGlWiderTestingStep> steps)
        {
            using (StreamWriter writer = new StreamWriter(path, false, Encoding.UTF8))
            {
                writer.WriteLine("# OpenGL Wider-Testing Checklist");
                writer.WriteLine();
                writer.WriteLine("Build: `" + buildName + "`");
                writer.WriteLine("Version: `" + NativeServerClient.ProtocolVersion + "`");
                writer.WriteLine();
                writer.WriteLine("Use this checklist before asking anyone to test the production-default OpenGL present path.");
                writer.WriteLine();
                for (int i = 0; i < steps.Count; i++)
                {
                    DeadSignalOpenGlWiderTestingStep step = steps[i];
                    writer.WriteLine("- [ ] " + step.Name + " - `" + step.Command + "`");
                    writer.WriteLine("  - " + step.Purpose);
                }
            }
        }

        private static void WriteRollbackReference(string path)
        {
            using (StreamWriter writer = new StreamWriter(path, false, Encoding.UTF8))
            {
                writer.WriteLine("Dead Signal OpenGL Rollback Quick Reference");
                writer.WriteLine();
                writer.WriteLine("1. Close the client.");
                writer.WriteLine("2. Clear DEAD_SIGNAL_OPENGL_COMPOSITION_LIVE.");
                writer.WriteLine("3. Clear DEAD_SIGNAL_OPENGL_PRODUCTION.");
                writer.WriteLine("4. Relaunch the client.");
                writer.WriteLine("5. In Settings, set Renderer to GDI if the menu is reachable.");
                writer.WriteLine("6. If a profile setting is corrupt, invalid renderer values fall back to GDI by design.");
            }
        }

        private static bool AllChecksPassed(List<DeadSignalOpenGlWiderTestingCheck> checks)
        {
            for (int i = 0; i < checks.Count; i++) if (!checks[i].Passed) return false;
            return checks.Count > 0;
        }

        private static void Add(List<DeadSignalOpenGlWiderTestingCheck> checks, string area, string name, bool passed, string detail)
        {
            checks.Add(new DeadSignalOpenGlWiderTestingCheck(area, name, passed, detail));
        }

        private static string LatestReport(string diagnosticsRoot, string subdir, string reportName)
        {
            string dir = Path.Combine(diagnosticsRoot, subdir);
            if (!Directory.Exists(dir)) return "";
            FileInfo[] files = new DirectoryInfo(dir).GetFiles(reportName, SearchOption.AllDirectories);
            if (files == null || files.Length == 0) return "";
            Array.Sort(files, delegate(FileInfo a, FileInfo b) { return b.LastWriteTimeUtc.CompareTo(a.LastWriteTimeUtc); });
            return files[0].FullName;
        }

        private static string DetailWithReport(string detail, string report)
        {
            if (string.IsNullOrEmpty(report)) return detail + " No report found.";
            return detail + " Latest: " + Path.GetFileName(Path.GetDirectoryName(report)) + "/" + Path.GetFileName(report);
        }

        private static string SocketProtocolVersion()
        {
            FieldInfo field = typeof(NativeSocketIoClient).GetField("ProtocolVersion", BindingFlags.NonPublic | BindingFlags.Static);
            object value = field == null ? null : field.GetValue(null);
            return value == null ? "" : value.ToString();
        }

        private static string ServerFileFor(string root)
        {
            string serverDir = Path.GetFullPath(Path.Combine(root, "..", "Server"));
            string native = Path.Combine(serverDir, "server.js");
            if (File.Exists(native)) return native;
            string local = Path.Combine(serverDir, "local_server.js");
            if (File.Exists(local)) return local;
            return native;
        }

        private static string ReadTrimmed(string path)
        {
            return SafeReadAllText(path).Trim();
        }

        private static string SafeReadAllText(string path)
        {
            try
            {
                if (string.IsNullOrEmpty(path) || !File.Exists(path)) return "";
                return File.ReadAllText(path);
            }
            catch
            {
                return "";
            }
        }

        private static string SafeName(string value)
        {
            StringBuilder builder = new StringBuilder();
            string source = string.IsNullOrWhiteSpace(value) ? "Client" : value.Trim();
            for (int i = 0; i < source.Length; i++)
            {
                char c = source[i];
                builder.Append(char.IsLetterOrDigit(c) ? c : '_');
            }
            return builder.ToString();
        }

        private static string EscapeMd(string value)
        {
            return (value ?? "").Replace("|", "\\|").Replace("\r", " ").Replace("\n", " ");
        }

        private static string Json(string value)
        {
            if (value == null) return "";
            return value.Replace("\\", "\\\\").Replace("\"", "\\\"").Replace("\r", "\\r").Replace("\n", "\\n");
        }
    }
}
