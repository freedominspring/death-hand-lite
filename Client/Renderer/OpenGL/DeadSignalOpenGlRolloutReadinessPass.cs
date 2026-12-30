using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text;

namespace DeadSignalNative
{
    internal sealed class DeadSignalOpenGlRolloutCheck
    {
        public string Area = "";
        public string Name = "";
        public bool Passed;
        public string Detail = "";

        public DeadSignalOpenGlRolloutCheck(string area, string name, bool passed, string detail)
        {
            Area = area;
            Name = name;
            Passed = passed;
            Detail = detail;
        }
    }

    internal sealed class DeadSignalOpenGlRolloutDecision
    {
        public string Name = "";
        public string Value = "";
        public string Detail = "";

        public DeadSignalOpenGlRolloutDecision(string name, string value, string detail)
        {
            Name = name;
            Value = value;
            Detail = detail;
        }
    }

    internal static class DeadSignalOpenGlRolloutReadinessProbe
    {
        public static void Run(string buildName)
        {
            string cleanBuild = string.IsNullOrWhiteSpace(buildName) ? "Client" : buildName.Trim();
            string root = AppDomain.CurrentDomain.BaseDirectory;
            string stamp = DateTime.UtcNow.ToString("yyyyMMdd_HHmmss", CultureInfo.InvariantCulture);
            string outputDir = Path.Combine(root, "diagnostics", "opengl_rollout_readiness", "rollout_readiness_" + SafeName(cleanBuild) + "_" + stamp);
            Directory.CreateDirectory(outputDir);

            List<DeadSignalOpenGlRolloutDecision> decisions = BuildDecisions();
            List<DeadSignalOpenGlRolloutCheck> checks = BuildChecks(root);
            string reportPath = Path.Combine(outputDir, "opengl_rollout_readiness_report.md");
            WriteReport(reportPath, cleanBuild, decisions, checks);

            bool passed = true;
            for (int i = 0; i < checks.Count; i++) if (!checks[i].Passed) passed = false;

            Console.WriteLine("OpenGL rollout readiness probe complete.");
            Console.WriteLine("Folder: " + outputDir);
            Console.WriteLine("Report: " + reportPath);
            for (int i = 0; i < checks.Count; i++)
            {
                DeadSignalOpenGlRolloutCheck check = checks[i];
                Console.WriteLine(check.Area + " / " + check.Name + " passed=" + check.Passed.ToString(CultureInfo.InvariantCulture));
            }
            if (!passed) throw new InvalidOperationException("OpenGL rollout readiness failed. See report: " + reportPath);
        }

        private static List<DeadSignalOpenGlRolloutDecision> BuildDecisions()
        {
            List<DeadSignalOpenGlRolloutDecision> decisions = new List<DeadSignalOpenGlRolloutDecision>();
            decisions.Add(new DeadSignalOpenGlRolloutDecision("Playable default", "OpenGL production present", "Fresh profiles choose Auto GPU, which now presents the completed gameplay frame through the OpenGL surface by default."));
            decisions.Add(new DeadSignalOpenGlRolloutDecision("Diagnostic pieces", "Remain diagnostic", "The proof passes, visual parity captures, and low-level composition probes stay opt-in validation tools."));
            decisions.Add(new DeadSignalOpenGlRolloutDecision("Guarded runtime exposure", "Default present shell, guarded full-renderer probes", "The production present shell is default; low-level live candidate and full-renderer contract probes remain behind explicit environment flags."));
            decisions.Add(new DeadSignalOpenGlRolloutDecision("Unconditional production default", "Enabled for production present", "OpenGL now replaces the visible presentation shell while retaining the GDI-compatible completed frame as backing fallback."));
            decisions.Add(new DeadSignalOpenGlRolloutDecision("Fallback policy", "Fail closed to compatibility", "Invalid renderer values, forced live failures, missing data, or failed production contracts must leave the normal compatibility frame visible."));
            decisions.Add(new DeadSignalOpenGlRolloutDecision("Rollback", "Change profile renderer to GDI or clear OpenGL env flags", "The safest user-facing rollback is the renderer setting; developer rollback is removing the explicit OpenGL flags."));
            return decisions;
        }

        private static List<DeadSignalOpenGlRolloutCheck> BuildChecks(string root)
        {
            List<DeadSignalOpenGlRolloutCheck> checks = new List<DeadSignalOpenGlRolloutCheck>();
            AddRendererChecks(checks);
            AddGuardChecks(checks);
            AddContractChecks(checks);
            AddArtifactChecks(checks, root);
            AddVersionChecks(checks, root);
            AddDocumentationChecks(checks, root);
            return checks;
        }

        private static void AddRendererChecks(List<DeadSignalOpenGlRolloutCheck> checks)
        {
            Add(checks, "Renderer settings", "Default is Auto GPU",
                string.Equals(DeadSignalRendererSettings.DefaultRenderer, DeadSignalRendererSettings.AutoGpu, StringComparison.OrdinalIgnoreCase) &&
                string.Equals(new Profile().RendererMode, DeadSignalRendererSettings.AutoGpu, StringComparison.OrdinalIgnoreCase),
                "Fresh profiles should select Auto GPU, which now uses production OpenGL present unless the fallback override is set.");

            Add(checks, "Renderer settings", "Bad saved values fall back to GDI",
                string.Equals(DeadSignalRendererSettings.Normalize("broken_renderer"), DeadSignalRendererSettings.Gdi, StringComparison.OrdinalIgnoreCase),
                "Corrupt or future renderer settings must not crash or show the unfinished OpenGL path.");

            Add(checks, "Renderer settings", "User-facing labels exist",
                DeadSignalRendererSettings.Label(DeadSignalRendererSettings.AutoGpu) == "Auto GPU" &&
                DeadSignalRendererSettings.Label(DeadSignalRendererSettings.Gdi) == "GDI" &&
                DeadSignalRendererSettings.Label(DeadSignalRendererSettings.ExperimentalGpu) == "Experimental GPU",
                "Settings menu labels should stay readable and non-technical enough for players.");

            Add(checks, "Renderer settings", "Renderer toggle cycle is intact",
                DeadSignalRendererSettings.Next(DeadSignalRendererSettings.AutoGpu) == DeadSignalRendererSettings.Gdi &&
                DeadSignalRendererSettings.Next(DeadSignalRendererSettings.Gdi) == DeadSignalRendererSettings.ExperimentalGpu &&
                DeadSignalRendererSettings.Next(DeadSignalRendererSettings.ExperimentalGpu) == DeadSignalRendererSettings.AutoGpu,
                "The settings menu can still cycle Auto GPU, GDI, and Experimental GPU.");
        }

        private static void AddGuardChecks(List<DeadSignalOpenGlRolloutCheck> checks)
        {
            string oldProduction = Environment.GetEnvironmentVariable(DeadSignalRendererContract.ProductionFlag);
            try
            {
                Environment.SetEnvironmentVariable(DeadSignalRendererContract.ProductionFlag, null);
                bool productionOff = !DeadSignalRendererContract.ProductionOpenGlRequested();
                Environment.SetEnvironmentVariable(DeadSignalRendererContract.ProductionFlag, "1");
                bool productionOn = DeadSignalRendererContract.ProductionOpenGlRequested();
                Environment.SetEnvironmentVariable(DeadSignalRendererContract.ProductionFlag, "0");
                bool productionZeroOff = !DeadSignalRendererContract.ProductionOpenGlRequested();
                Add(checks, "Runtime guards", "Deep production contract flag is explicitly env-gated", productionOff && productionOn && productionZeroOff, "DEAD_SIGNAL_OPENGL_PRODUCTION must remain opt-in for full-renderer contract probes.");
            }
            finally
            {
                Environment.SetEnvironmentVariable(DeadSignalRendererContract.ProductionFlag, oldProduction);
            }

            DeadSignalOpenGlFrameCompositionLiveStatus forcedFallback = DeadSignalOpenGlFrameCompositionLiveStatus.FromFailure(DeadSignalOpenGlFrameCompositionSceneKind.FallbackDialog, "rollout readiness forced failure");
            Add(checks, "Runtime guards", "Forced live failure uses fallback", forcedFallback.FallbackUsed && !forcedFallback.Passed, "A failed OpenGL live candidate must not be treated as successful production rendering.");

            string root = AppDomain.CurrentDomain.BaseDirectory;
            string liveCandidate = SafeReadAllText(Path.Combine(root, "Renderer", "OpenGL", "DeadSignalOpenGlFrameLiveCandidate.cs"));
            Add(checks, "Runtime guards", "Live candidate flag names are documented in code",
                liveCandidate.IndexOf("DEAD_SIGNAL_OPENGL_COMPOSITION_LIVE=1", StringComparison.Ordinal) >= 0 &&
                liveCandidate.IndexOf("DEAD_SIGNAL_OPENGL_COMPOSITION_LIVE_FORCE_FAIL=1", StringComparison.Ordinal) >= 0,
                "The live OpenGL candidate should remain an explicit test path with an explicit forced-fallback switch.");
        }

        private static void AddContractChecks(List<DeadSignalOpenGlRolloutCheck> checks)
        {
            List<RendererContractField> fields = DeadSignalRendererContract.RequiredFields();
            int ready = 0;
            int partial = 0;
            int missing = 0;
            for (int i = 0; i < fields.Count; i++)
            {
                string status = (fields[i].Status ?? "").Trim().ToLowerInvariant();
                if (status == "ready") ready++;
                else if (status == "partial") partial++;
                else missing++;
            }

            Add(checks, "Renderer contract", "Contract has no missing fields", missing == 0 && fields.Count > 0, "Production OpenGL cannot graduate with missing contract categories.");
            Add(checks, "Renderer contract", "Remaining partial fields keep full-renderer probes guarded", partial > 0, "Partial HUD/menu/multiplayer-style fields keep deeper OpenGL contract probes guarded even though the present shell is production default.");
            Add(checks, "Renderer contract", "Production flag name is stable", DeadSignalRendererContract.ProductionFlag == "DEAD_SIGNAL_OPENGL_PRODUCTION", "Docs and support scripts rely on this flag.");
        }

        private static void AddArtifactChecks(List<DeadSignalOpenGlRolloutCheck> checks, string root)
        {
            string diagnosticsRoot = Path.Combine(root, "diagnostics");
            string visualReport = LatestReport(diagnosticsRoot, "opengl_visual_parity", "opengl_visual_parity_report.md");
            string visualText = SafeReadAllText(visualReport);
            Add(checks, "Release artifacts", "Latest visual parity report passes",
                visualText.IndexOf("- Result: `PASS`", StringComparison.Ordinal) >= 0 &&
                visualText.IndexOf("- Captures: `10`", StringComparison.Ordinal) >= 0,
                ArtifactDetail(visualReport, "Expected Prompt 15 visual parity report with ten passing captures."));

            string liveReport = LatestReport(diagnosticsRoot, "opengl_live_candidate", "opengl_live_candidate_report.md");
            string liveText = SafeReadAllText(liveReport);
            Add(checks, "Release artifacts", "Latest live candidate report passes fallback gate",
                liveText.IndexOf("forced-fallback", StringComparison.Ordinal) >= 0 &&
                liveText.IndexOf("fallback-used", StringComparison.Ordinal) >= 0 &&
                liveText.IndexOf("DEAD_SIGNAL_OPENGL_COMPOSITION_LIVE=1", StringComparison.Ordinal) >= 0,
                ArtifactDetail(liveReport, "Expected live candidate proof and documented fallback behavior."));

            string frameReport = LatestReport(diagnosticsRoot, "opengl_frame_composition", "opengl_frame_composition_report.md");
            string frameText = SafeReadAllText(frameReport);
            Add(checks, "Release artifacts", "Latest frame composition report has passing captures",
                CountOccurrences(frameText, "| pass |") >= 4 &&
                frameText.IndexOf("FallbackDialog", StringComparison.Ordinal) >= 0,
                ArtifactDetail(frameReport, "Expected composed frame, split-screen, and fallback captures."));

            string contractReport = LatestReport(diagnosticsRoot, "renderer_contract", "renderer_contract_report.md");
            string contractText = SafeReadAllText(contractReport);
            Add(checks, "Release artifacts", "Latest contract report documents production guard",
                contractText.IndexOf("DEAD_SIGNAL_OPENGL_PRODUCTION=1", StringComparison.Ordinal) >= 0 &&
                contractText.IndexOf("Current Summary", StringComparison.Ordinal) >= 0,
                ArtifactDetail(contractReport, "Expected renderer contract report with runtime guard language."));

            string economyReport = LatestReport(diagnosticsRoot, "ogl_prod_multiplayer_economy", "production_multiplayer_economy_report.md");
            string economyText = SafeReadAllText(economyReport);
            Add(checks, "Release artifacts", "Latest multiplayer/economy report passes",
                economyText.IndexOf("- Result: `PASS`", StringComparison.Ordinal) >= 0 &&
                economyText.IndexOf("card-shop", StringComparison.Ordinal) >= 0 &&
                economyText.IndexOf("ledger", StringComparison.Ordinal) >= 0,
                ArtifactDetail(economyReport, "Expected multiplayer, economy, ledger, and card-shop coverage."));
        }

        private static void AddVersionChecks(List<DeadSignalOpenGlRolloutCheck> checks, string root)
        {
            string clientVersion = NativeServerClient.ProtocolVersion;
            string socketVersion = SocketProtocolVersion();
            string versionTxt = ReadTrimmed(Path.Combine(root, "VERSION.txt"));
            string serverVersionTxt = ReadTrimmed(Path.Combine(root, "..", "Server", "VERSION.txt"));
            string serverFile = ServerFileFor(root);
            string serverText = SafeReadAllText(serverFile);
            bool serverMatches = serverText.IndexOf("SERVER_VERSION = \"" + clientVersion + "\"", StringComparison.Ordinal) >= 0;
            Add(checks, "Version discipline", "Client protocol constants agree", clientVersion == socketVersion && clientVersion == versionTxt, "HTTP client, Socket.io-style client, and Client/VERSION.txt must match.");
            Add(checks, "Version discipline", "Adjacent server version matches client", serverMatches && serverVersionTxt == clientVersion, "Server VERSION.txt and SERVER_VERSION must match the client before wider testing.");
        }

        private static void AddDocumentationChecks(List<DeadSignalOpenGlRolloutCheck> checks, string root)
        {
            string docs = Path.GetFullPath(Path.Combine(root, "..", "..", "docs"));
            Add(checks, "Documentation", "OpenGL checklist exists", File.Exists(Path.Combine(docs, "OPENGL_MIGRATION_CHECKLIST.md")), "The migration checklist must carry the current rollout status.");
            Add(checks, "Documentation", "Renderer contract exists", File.Exists(Path.Combine(docs, "OPENGL_RENDERER_CONTRACT.md")), "The contract describes what production OpenGL must consume.");
            Add(checks, "Documentation", "Renderer architecture exists", File.Exists(Path.Combine(docs, "RENDERER_ARCHITECTURE.md")), "The architecture doc explains the guarded renderer split.");
            Add(checks, "Documentation", "Patch notes and history exist", File.Exists(Path.Combine(docs, "PATCH_NOTES.md")) && File.Exists(Path.Combine(docs, "PROJECT_HISTORY.md")), "The release notes and chronological history must record this version.");
        }

        private static void WriteReport(string reportPath, string buildName, List<DeadSignalOpenGlRolloutDecision> decisions, List<DeadSignalOpenGlRolloutCheck> checks)
        {
            bool passed = true;
            for (int i = 0; i < checks.Count; i++) if (!checks[i].Passed) passed = false;

            using (StreamWriter writer = new StreamWriter(reportPath, false, Encoding.UTF8))
            {
                writer.WriteLine("# OpenGL Final Rollout Readiness Probe");
                writer.WriteLine();
                writer.WriteLine("- Build: `" + buildName + "`");
                writer.WriteLine("- Version: `" + NativeServerClient.ProtocolVersion + "`");
                writer.WriteLine("- Date UTC: `" + DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture) + "`");
                writer.WriteLine("- Result: `" + (passed ? "PASS" : "FAIL") + "`");
                writer.WriteLine();
                writer.WriteLine("Prompt 16 performs rollout cleanup for the OpenGL path. Version " + NativeServerClient.ProtocolVersion + " promotes the production OpenGL present shell while preserving the GDI-compatible completed frame as fallback.");
                writer.WriteLine();
                writer.WriteLine("## Rollout Decisions");
                writer.WriteLine();
                writer.WriteLine("| Decision | Value | Detail |");
                writer.WriteLine("|---|---|---|");
                for (int i = 0; i < decisions.Count; i++)
                {
                    DeadSignalOpenGlRolloutDecision decision = decisions[i];
                    writer.WriteLine("| " + EscapeMd(decision.Name) + " | `" + EscapeMd(decision.Value) + "` | " + EscapeMd(decision.Detail) + " |");
                }
                writer.WriteLine();
                writer.WriteLine("## Release Gate Checks");
                writer.WriteLine();
                writer.WriteLine("| Area | Check | Result | Detail |");
                writer.WriteLine("|---|---|---|---|");
                for (int i = 0; i < checks.Count; i++)
                {
                    DeadSignalOpenGlRolloutCheck check = checks[i];
                    writer.WriteLine("| " + EscapeMd(check.Area) + " | " + EscapeMd(check.Name) + " | " + (check.Passed ? "pass" : "fail") + " | " + EscapeMd(check.Detail) + " |");
                }
                writer.WriteLine();
                writer.WriteLine("## Rollback");
                writer.WriteLine();
                writer.WriteLine("- Player rollback: Settings -> Renderer -> `GDI`.");
                writer.WriteLine("- Test rollback: set `DEAD_SIGNAL_OPENGL_PRESENT=0` or `DEAD_SIGNAL_OPENGL_PRESENT_DISABLE=1`, then clear diagnostic OpenGL flags.");
                writer.WriteLine("- Release rollback: ship the same client with production present disabled and renderer profiles forced back to `GDI` if needed.");
            }
        }

        private static void Add(List<DeadSignalOpenGlRolloutCheck> checks, string area, string name, bool passed, string detail)
        {
            checks.Add(new DeadSignalOpenGlRolloutCheck(area, name, passed, detail));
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

        private static string LatestReport(string diagnosticsRoot, string subdir, string reportName)
        {
            string dir = Path.Combine(diagnosticsRoot, subdir);
            if (!Directory.Exists(dir)) return "";
            FileInfo[] files = new DirectoryInfo(dir).GetFiles(reportName, SearchOption.AllDirectories);
            if (files == null || files.Length == 0) return "";
            Array.Sort(files, delegate(FileInfo a, FileInfo b) { return b.LastWriteTimeUtc.CompareTo(a.LastWriteTimeUtc); });
            return files[0].FullName;
        }

        private static string ArtifactDetail(string path, string fallback)
        {
            if (string.IsNullOrEmpty(path)) return fallback + " No report found.";
            return fallback + " Latest: " + Path.GetFileName(Path.GetDirectoryName(path)) + "/" + Path.GetFileName(path);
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

        private static int CountOccurrences(string text, string needle)
        {
            if (string.IsNullOrEmpty(text) || string.IsNullOrEmpty(needle)) return 0;
            int count = 0;
            int index = 0;
            while (true)
            {
                index = text.IndexOf(needle, index, StringComparison.Ordinal);
                if (index < 0) return count;
                count++;
                index += needle.Length;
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
    }
}
