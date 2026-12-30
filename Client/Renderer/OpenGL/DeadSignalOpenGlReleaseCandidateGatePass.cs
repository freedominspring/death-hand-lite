using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text;

namespace DeadSignalNative
{
    internal sealed class DeadSignalOpenGlReleaseCandidateCheck
    {
        public string Area = "";
        public string Name = "";
        public bool Passed;
        public string Detail = "";

        public DeadSignalOpenGlReleaseCandidateCheck(string area, string name, bool passed, string detail)
        {
            Area = area;
            Name = name;
            Passed = passed;
            Detail = detail;
        }
    }

    internal sealed class DeadSignalOpenGlReleaseCandidateArtifact
    {
        public string Name = "";
        public string Path = "";
        public bool Exists;
        public bool Passed;
        public string Detail = "";

        public DeadSignalOpenGlReleaseCandidateArtifact(string name, string path, bool exists, bool passed, string detail)
        {
            Name = name;
            Path = path;
            Exists = exists;
            Passed = passed;
            Detail = detail;
        }
    }

    internal static class DeadSignalOpenGlReleaseCandidateGateProbe
    {
        public static void Run(string buildName)
        {
            string cleanBuild = string.IsNullOrWhiteSpace(buildName) ? "Client" : buildName.Trim();
            string root = AppDomain.CurrentDomain.BaseDirectory;
            string stamp = DateTime.UtcNow.ToString("yyyyMMdd_HHmmss", CultureInfo.InvariantCulture);
            string outputDir = Path.Combine(root, "diagnostics", "opengl_release_candidate_gate", "release_candidate_" + SafeName(cleanBuild) + "_" + stamp);
            Directory.CreateDirectory(outputDir);

            List<DeadSignalOpenGlReleaseCandidateArtifact> artifacts = BuildArtifacts(root);
            List<DeadSignalOpenGlReleaseCandidateCheck> checks = BuildChecks(root, artifacts);

            bool guardedGo = AllChecksPassed(checks);
            bool productionDefaultGo = guardedGo && DeadSignalOpenGlProductionPresentFlags.ProductionPresentEnabled();

            string reportPath = Path.Combine(outputDir, "opengl_release_candidate_gate_report.md");
            string manifestPath = Path.Combine(outputDir, "opengl_release_candidate_manifest.json");
            string checklistPath = Path.Combine(outputDir, "release_candidate_checklist.md");
            string testerNotesPath = Path.Combine(outputDir, "tester_release_notes.md");
            string operatorDecisionPath = Path.Combine(outputDir, "operator_go_no_go.txt");

            WriteReport(reportPath, cleanBuild, artifacts, checks, guardedGo, productionDefaultGo);
            WriteManifest(manifestPath, cleanBuild, artifacts, checks, guardedGo, productionDefaultGo);
            WriteChecklist(checklistPath, cleanBuild);
            WriteTesterNotes(testerNotesPath, cleanBuild);
            WriteOperatorDecision(operatorDecisionPath, guardedGo, productionDefaultGo);

            Console.WriteLine("OpenGL release-candidate gate complete.");
            Console.WriteLine("Folder: " + outputDir);
            Console.WriteLine("Report: " + reportPath);
            Console.WriteLine("Manifest: " + manifestPath);
            Console.WriteLine("Checklist: " + checklistPath);
            Console.WriteLine("Operator decision: " + operatorDecisionPath);
            for (int i = 0; i < checks.Count; i++)
            {
                DeadSignalOpenGlReleaseCandidateCheck check = checks[i];
                Console.WriteLine(check.Area + " / " + check.Name + " passed=" + check.Passed.ToString(CultureInfo.InvariantCulture));
            }
            if (!guardedGo) throw new InvalidOperationException("OpenGL release-candidate gate failed. See report: " + reportPath);
        }

        private static List<DeadSignalOpenGlReleaseCandidateArtifact> BuildArtifacts(string root)
        {
            string diagnosticsRoot = Path.Combine(root, "diagnostics");
            List<DeadSignalOpenGlReleaseCandidateArtifact> artifacts = new List<DeadSignalOpenGlReleaseCandidateArtifact>();
            AddArtifact(artifacts, "Wider testing rollout", LatestReport(diagnosticsRoot, "opengl_wider_testing_rollout", "opengl_wider_testing_rollout_report.md"), "- Result: `PASS`", "Guarded tester package.");
            AddArtifact(artifacts, "Wider testing manifest", LatestReport(diagnosticsRoot, "opengl_wider_testing_rollout", "opengl_wider_testing_manifest.json"), "\"guardedWiderTesting\": true", "Machine-readable guarded rollout manifest.");
            AddArtifact(artifacts, "Feedback triage", LatestReport(diagnosticsRoot, "opengl_wider_testing_triage", "opengl_wider_testing_triage_report.md"), "- Result: `PASS`", "Stop-ship feedback triage.");
            AddArtifact(artifacts, "Rollout readiness", LatestReport(diagnosticsRoot, "opengl_rollout_readiness", "opengl_rollout_readiness_report.md"), "- Result: `PASS`", "Final rollout readiness gate.");
            AddArtifact(artifacts, "Visual parity", LatestReport(diagnosticsRoot, "opengl_visual_parity", "opengl_visual_parity_report.md"), "- Captures: `10`", "Ten-scene visual parity gate.");
            AddArtifact(artifacts, "Live candidate", LatestReport(diagnosticsRoot, "opengl_live_candidate", "opengl_live_candidate_report.md"), "fallback-used", "Live candidate and forced fallback proof.");
            AddArtifact(artifacts, "Frame composition", LatestReport(diagnosticsRoot, "opengl_frame_composition", "opengl_frame_composition_report.md"), "FallbackDialog", "Composed staged OpenGL frame proof.");
            AddArtifact(artifacts, "Renderer contract", LatestReport(diagnosticsRoot, "renderer_contract", "renderer_contract_report.md"), "DEAD_SIGNAL_OPENGL_PRODUCTION=1", "No-placeholder production contract.");
            AddArtifact(artifacts, "Multiplayer/economy", LatestReport(diagnosticsRoot, "ogl_prod_multiplayer_economy", "production_multiplayer_economy_report.md"), "- Result: `PASS`", "Multiplayer, split-screen, economy, and card overlays.");
            return artifacts;
        }

        private static void AddArtifact(List<DeadSignalOpenGlReleaseCandidateArtifact> artifacts, string name, string path, string requiredText, string detail)
        {
            string text = SafeReadAllText(path);
            bool exists = !string.IsNullOrEmpty(path) && File.Exists(path);
            bool passed = exists && text.IndexOf(requiredText, StringComparison.Ordinal) >= 0;
            artifacts.Add(new DeadSignalOpenGlReleaseCandidateArtifact(name, path, exists, passed, detail));
        }

        private static List<DeadSignalOpenGlReleaseCandidateCheck> BuildChecks(string root, List<DeadSignalOpenGlReleaseCandidateArtifact> artifacts)
        {
            List<DeadSignalOpenGlReleaseCandidateCheck> checks = new List<DeadSignalOpenGlReleaseCandidateCheck>();
            for (int i = 0; i < artifacts.Count; i++)
            {
                DeadSignalOpenGlReleaseCandidateArtifact artifact = artifacts[i];
                Add(checks, "Artifact", artifact.Name, artifact.Exists && artifact.Passed, ArtifactDetail(artifact));
            }

            string triageReport = FindArtifact(artifacts, "Feedback triage");
            string triageText = SafeReadAllText(triageReport);
            Add(checks, "Stop-ship", "No open blocker or critical feedback",
                triageText.IndexOf("- Open blocker/critical files: `0`", StringComparison.Ordinal) >= 0 &&
                triageText.IndexOf("| Stop-ship gate | No open blocker or critical feedback | pass |", StringComparison.Ordinal) >= 0,
                "The current triage report must have zero open blocker/critical items.");

            string rolloutManifest = FindArtifact(artifacts, "Wider testing manifest");
            string manifestText = SafeReadAllText(rolloutManifest);
            Add(checks, "Default policy", "Production OpenGL present is default",
                manifestText.IndexOf("\"unconditionalDefault\": true", StringComparison.Ordinal) >= 0 &&
                manifestText.IndexOf("\"guardedWiderTesting\": true", StringComparison.Ordinal) >= 0,
                "The release candidate promotes the production OpenGL present shell by default while preserving rollback evidence.");

            Add(checks, "Renderer settings", "Fallback labels and cycle remain safe",
                DeadSignalRendererSettings.DefaultRenderer == DeadSignalRendererSettings.AutoGpu &&
                DeadSignalRendererSettings.Normalize("broken_renderer") == DeadSignalRendererSettings.Gdi &&
                DeadSignalRendererSettings.Label(DeadSignalRendererSettings.AutoGpu) == "Auto GPU" &&
                DeadSignalRendererSettings.Label(DeadSignalRendererSettings.Gdi) == "GDI" &&
                DeadSignalRendererSettings.Label(DeadSignalRendererSettings.ExperimentalGpu) == "Experimental GPU",
                "Renderer settings must remain understandable and recoverable.");

            Add(checks, "Runtime guards", "Deep production contract flag remains opt-in",
                ProductionFlagParserWorks(),
                "DEAD_SIGNAL_OPENGL_PRODUCTION still guards experimental full-renderer contract probes.");

            DeadSignalOpenGlFrameCompositionLiveStatus forcedFallback = DeadSignalOpenGlFrameCompositionLiveStatus.FromFailure(DeadSignalOpenGlFrameCompositionSceneKind.FallbackDialog, "release candidate forced failure");
            Add(checks, "Runtime guards", "Forced live failure cannot pass as success",
                forcedFallback.FallbackUsed && !forcedFallback.Passed,
                "Failed live OpenGL must leave the fallback path visible.");

            string clientVersion = NativeServerClient.ProtocolVersion;
            string versionTxt = ReadTrimmed(Path.Combine(root, "VERSION.txt"));
            string serverVersionTxt = ReadTrimmed(Path.Combine(root, "..", "Server", "VERSION.txt"));
            string serverText = SafeReadAllText(ServerFileFor(root));
            Add(checks, "Version discipline", "Client and server versions match",
                clientVersion == versionTxt &&
                clientVersion == serverVersionTxt &&
                SocketProtocolVersion() == clientVersion &&
                serverText.IndexOf("SERVER_VERSION = \"" + clientVersion + "\"", StringComparison.Ordinal) >= 0,
                "Native/Local clients and their matching servers must reject mismatched protocol versions.");

            string docs = Path.GetFullPath(Path.Combine(root, "..", "..", "docs"));
            Add(checks, "Documentation", "Release docs are present",
                File.Exists(Path.Combine(docs, "PATCH_NOTES.md")) &&
                File.Exists(Path.Combine(docs, "PROJECT_HISTORY.md")) &&
                File.Exists(Path.Combine(docs, "OPENGL_MIGRATION_CHECKLIST.md")) &&
                File.Exists(Path.Combine(docs, "OPENGL_RENDERER_CONTRACT.md")) &&
                File.Exists(Path.Combine(docs, "FAQ.md")),
                "Patch notes, history, checklist, contract, and FAQ must ship with the decision.");

            return checks;
        }

        private static void WriteReport(string reportPath, string buildName, List<DeadSignalOpenGlReleaseCandidateArtifact> artifacts, List<DeadSignalOpenGlReleaseCandidateCheck> checks, bool guardedGo, bool productionDefaultGo)
        {
            using (StreamWriter writer = new StreamWriter(reportPath, false, new UTF8Encoding(false)))
            {
                writer.WriteLine("# OpenGL Release-Candidate Go/No-Go Gate");
                writer.WriteLine();
                writer.WriteLine("- Build: `" + buildName + "`");
                writer.WriteLine("- Version: `" + NativeServerClient.ProtocolVersion + "`");
                writer.WriteLine("- Date UTC: `" + DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture) + "`");
                writer.WriteLine("- Result: `" + (guardedGo ? "PASS" : "FAIL") + "`");
                writer.WriteLine("- Guarded wider-test candidate: `" + (guardedGo ? "GO" : "NO-GO") + "`");
                writer.WriteLine("- Unconditional production default: `" + (productionDefaultGo ? "GO" : "NO-GO") + "`");
                writer.WriteLine();
                writer.WriteLine("Prompt 19 packages a go/no-go decision for the promoted OpenGL production present shell. The GDI compatibility frame remains the backing fallback.");
                writer.WriteLine();
                writer.WriteLine("## Decision");
                writer.WriteLine();
                writer.WriteLine("| Decision | Value |");
                writer.WriteLine("|---|---|");
                writer.WriteLine("| Guarded wider testing | " + (guardedGo ? "GO" : "NO-GO") + " |");
                writer.WriteLine("| Default OpenGL production renderer | " + (productionDefaultGo ? "GO" : "NO-GO") + " |");
                writer.WriteLine("| Rollback required if blocker appears | yes |");
                writer.WriteLine();
                writer.WriteLine("## Artifact Snapshot");
                writer.WriteLine();
                writer.WriteLine("| Artifact | Status | Path | Detail |");
                writer.WriteLine("|---|---|---|---|");
                for (int i = 0; i < artifacts.Count; i++)
                {
                    DeadSignalOpenGlReleaseCandidateArtifact artifact = artifacts[i];
                    writer.WriteLine("| " + EscapeMd(artifact.Name) + " | " + (artifact.Passed ? "pass" : "fail") + " | `" + EscapeMd(RelativeArtifact(artifact.Path, AppDomain.CurrentDomain.BaseDirectory)) + "` | " + EscapeMd(artifact.Detail) + " |");
                }
                writer.WriteLine();
                writer.WriteLine("## Gate Checks");
                writer.WriteLine();
                writer.WriteLine("| Area | Check | Result | Detail |");
                writer.WriteLine("|---|---|---|---|");
                for (int i = 0; i < checks.Count; i++)
                {
                    DeadSignalOpenGlReleaseCandidateCheck check = checks[i];
                    writer.WriteLine("| " + EscapeMd(check.Area) + " | " + EscapeMd(check.Name) + " | " + (check.Passed ? "pass" : "fail") + " | " + EscapeMd(check.Detail) + " |");
                }
            }
        }

        private static void WriteManifest(string manifestPath, string buildName, List<DeadSignalOpenGlReleaseCandidateArtifact> artifacts, List<DeadSignalOpenGlReleaseCandidateCheck> checks, bool guardedGo, bool productionDefaultGo)
        {
            using (StreamWriter writer = new StreamWriter(manifestPath, false, new UTF8Encoding(false)))
            {
                writer.WriteLine("{");
                writer.WriteLine("  \"schema\": \"dead_signal_opengl_release_candidate_v1\",");
                writer.WriteLine("  \"build\": \"" + Json(buildName) + "\",");
                writer.WriteLine("  \"version\": \"" + Json(NativeServerClient.ProtocolVersion) + "\",");
                writer.WriteLine("  \"createdUtc\": \"" + Json(DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture)) + "\",");
                writer.WriteLine("  \"guardedWiderTestingGo\": " + (guardedGo ? "true" : "false") + ",");
                writer.WriteLine("  \"productionDefaultGo\": " + (productionDefaultGo ? "true" : "false") + ",");
                writer.WriteLine("  \"requiredFlags\": [\"none for default production present\", \"DEAD_SIGNAL_OPENGL_COMPOSITION_LIVE=1 for diagnostic live candidate testing only\"],");
                writer.WriteLine("  \"rollback\": [\"set DEAD_SIGNAL_OPENGL_PRESENT=0 or DEAD_SIGNAL_OPENGL_PRESENT_DISABLE=1\", \"set Renderer to GDI\", \"restart client\"],");
                writer.WriteLine("  \"artifacts\": [");
                for (int i = 0; i < artifacts.Count; i++)
                {
                    DeadSignalOpenGlReleaseCandidateArtifact artifact = artifacts[i];
                    writer.Write("    {\"name\":\"" + Json(artifact.Name) + "\",\"path\":\"" + Json(RelativeArtifact(artifact.Path, AppDomain.CurrentDomain.BaseDirectory)) + "\",\"exists\":" + (artifact.Exists ? "true" : "false") + ",\"passed\":" + (artifact.Passed ? "true" : "false") + "}");
                    writer.WriteLine(i == artifacts.Count - 1 ? "" : ",");
                }
                writer.WriteLine("  ],");
                writer.WriteLine("  \"checks\": [");
                for (int i = 0; i < checks.Count; i++)
                {
                    DeadSignalOpenGlReleaseCandidateCheck check = checks[i];
                    writer.Write("    {\"area\":\"" + Json(check.Area) + "\",\"name\":\"" + Json(check.Name) + "\",\"passed\":" + (check.Passed ? "true" : "false") + ",\"detail\":\"" + Json(check.Detail) + "\"}");
                    writer.WriteLine(i == checks.Count - 1 ? "" : ",");
                }
                writer.WriteLine("  ]");
                writer.WriteLine("}");
            }
        }

        private static void WriteChecklist(string checklistPath, string buildName)
        {
            using (StreamWriter writer = new StreamWriter(checklistPath, false, new UTF8Encoding(false)))
            {
                writer.WriteLine("# OpenGL Release-Candidate Checklist");
                writer.WriteLine();
                writer.WriteLine("Build: `" + buildName + "`");
                writer.WriteLine("Version: `" + NativeServerClient.ProtocolVersion + "`");
                writer.WriteLine();
                writer.WriteLine("- [ ] Confirm `--opengl-release-candidate-gate-probe` passes on Native.");
                writer.WriteLine("- [ ] Confirm `--opengl-release-candidate-gate-probe` passes on Local.");
                writer.WriteLine("- [ ] Confirm no open blocker or critical feedback exists.");
                writer.WriteLine("- [ ] Confirm at least one human can roll back to GDI after enabling the live candidate.");
                writer.WriteLine("- [ ] Confirm Bunker, Colditz, split-screen, deathmatch, mining farm, card shop, and menus remain readable.");
                writer.WriteLine("- [ ] Confirm production OpenGL present is enabled by default and can be rolled back with `DEAD_SIGNAL_OPENGL_PRESENT=0`.");
            }
        }

        private static void WriteTesterNotes(string testerNotesPath, string buildName)
        {
            using (StreamWriter writer = new StreamWriter(testerNotesPath, false, new UTF8Encoding(false)))
            {
                writer.WriteLine("# Guarded OpenGL Tester Notes");
                writer.WriteLine();
                writer.WriteLine("Build: `" + buildName + "`");
                writer.WriteLine("Version: `" + NativeServerClient.ProtocolVersion + "`");
                writer.WriteLine();
                writer.WriteLine("This is a promoted OpenGL present candidate. It is the default presentation path, with GDI retained as the backing fallback.");
                writer.WriteLine();
                writer.WriteLine("Launch normally for production OpenGL present. Use `DEAD_SIGNAL_OPENGL_COMPOSITION_LIVE=1` only when testing the diagnostic live candidate.");
                writer.WriteLine("If the screen goes blank, menus stop responding, split-screen feedback leaks between players, or server connection breaks, roll back to GDI immediately and file feedback JSON in `diagnostics/opengl_wider_testing_feedback`.");
            }
        }

        private static void WriteOperatorDecision(string path, bool guardedGo, bool productionDefaultGo)
        {
            using (StreamWriter writer = new StreamWriter(path, false, new UTF8Encoding(false)))
            {
                writer.WriteLine("Dead Signal OpenGL Release-Candidate Decision");
                writer.WriteLine();
                writer.WriteLine("Guarded wider-testing candidate: " + (guardedGo ? "GO" : "NO-GO"));
                writer.WriteLine("Unconditional production default: " + (productionDefaultGo ? "GO" : "NO-GO"));
                writer.WriteLine();
                writer.WriteLine("OpenGL production present is default. Set DEAD_SIGNAL_OPENGL_PRESENT=0 or DEAD_SIGNAL_OPENGL_PRESENT_DISABLE=1 to force the compatibility presentation path.");
            }
        }

        private static string FindArtifact(List<DeadSignalOpenGlReleaseCandidateArtifact> artifacts, string name)
        {
            for (int i = 0; i < artifacts.Count; i++)
            {
                if (string.Equals(artifacts[i].Name, name, StringComparison.OrdinalIgnoreCase)) return artifacts[i].Path;
            }
            return "";
        }

        private static string ArtifactDetail(DeadSignalOpenGlReleaseCandidateArtifact artifact)
        {
            if (artifact == null) return "";
            if (string.IsNullOrEmpty(artifact.Path)) return artifact.Detail + " No artifact found.";
            return artifact.Detail + " Latest: " + Path.GetFileName(Path.GetDirectoryName(artifact.Path)) + "/" + Path.GetFileName(artifact.Path);
        }

        private static bool AllChecksPassed(List<DeadSignalOpenGlReleaseCandidateCheck> checks)
        {
            for (int i = 0; i < checks.Count; i++) if (!checks[i].Passed) return false;
            return checks.Count > 0;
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

        private static void Add(List<DeadSignalOpenGlReleaseCandidateCheck> checks, string area, string name, bool passed, string detail)
        {
            checks.Add(new DeadSignalOpenGlReleaseCandidateCheck(area, name, passed, detail));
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

        private static string RelativeArtifact(string path, string root)
        {
            if (string.IsNullOrEmpty(path)) return "";
            try
            {
                Uri rootUri = new Uri(AppendSlash(root));
                Uri fileUri = new Uri(path);
                return Uri.UnescapeDataString(rootUri.MakeRelativeUri(fileUri).ToString()).Replace('/', Path.DirectorySeparatorChar);
            }
            catch
            {
                return path;
            }
        }

        private static string AppendSlash(string path)
        {
            if (path.EndsWith(Path.DirectorySeparatorChar.ToString(), StringComparison.Ordinal)) return path;
            return path + Path.DirectorySeparatorChar;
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
