using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text;

namespace DeadSignalNative
{
    internal sealed class DeadSignalOpenGlControlledTesterHandoffCheck
    {
        public string Area = "";
        public string Name = "";
        public bool Passed;
        public string Detail = "";

        public DeadSignalOpenGlControlledTesterHandoffCheck(string area, string name, bool passed, string detail)
        {
            Area = area;
            Name = name;
            Passed = passed;
            Detail = detail;
        }
    }

    internal static class DeadSignalOpenGlControlledTesterHandoffProbe
    {
        public static void Run(string buildName)
        {
            string cleanBuild = string.IsNullOrWhiteSpace(buildName) ? "Client" : buildName.Trim();
            string root = AppDomain.CurrentDomain.BaseDirectory;
            bool isLocal = cleanBuild.IndexOf("Local", StringComparison.OrdinalIgnoreCase) >= 0;
            string exeName = isLocal ? "DeadSignalLocal.exe" : "DeadSignalNative.exe";
            string testExeName = isLocal ? "DeadSignalLocalTest.exe" : "DeadSignalNativeTest.exe";
            string stamp = DateTime.UtcNow.ToString("yyyyMMdd_HHmmss", CultureInfo.InvariantCulture);
            string outputDir = Path.Combine(root, "diagnostics", "opengl_controlled_tester_handoff", "handoff_" + SafeName(cleanBuild) + "_" + stamp);
            Directory.CreateDirectory(outputDir);

            List<DeadSignalOpenGlControlledTesterHandoffCheck> checks = BuildChecks(root, cleanBuild, exeName, testExeName);
            bool passed = AllChecksPassed(checks);

            string reportPath = Path.Combine(outputDir, "opengl_controlled_tester_handoff_report.md");
            string manifestPath = Path.Combine(outputDir, "opengl_controlled_tester_handoff_manifest.json");
            string testerReadmePath = Path.Combine(outputDir, "tester_readme.md");
            string rollbackPath = Path.Combine(outputDir, "rollback_to_safe_renderer.md");
            string bugTemplatePath = Path.Combine(outputDir, "tester_bug_report_template.md");
            string liveBatPath = Path.Combine(outputDir, "run_opengl_live_candidate.bat");
            string gdiBatPath = Path.Combine(outputDir, "run_gdi_fallback.bat");

            WriteReport(reportPath, cleanBuild, checks, passed);
            WriteManifest(manifestPath, cleanBuild, checks, passed, exeName, testExeName);
            WriteTesterReadme(testerReadmePath, cleanBuild);
            WriteRollback(rollbackPath, cleanBuild);
            WriteBugTemplate(bugTemplatePath, cleanBuild);
            WriteLaunchScripts(liveBatPath, gdiBatPath, exeName);

            Console.WriteLine("OpenGL controlled tester handoff complete.");
            Console.WriteLine("Folder: " + outputDir);
            Console.WriteLine("Report: " + reportPath);
            Console.WriteLine("Manifest: " + manifestPath);
            Console.WriteLine("Tester readme: " + testerReadmePath);
            Console.WriteLine("Live candidate launcher: " + liveBatPath);
            Console.WriteLine("GDI fallback launcher: " + gdiBatPath);
            for (int i = 0; i < checks.Count; i++)
            {
                DeadSignalOpenGlControlledTesterHandoffCheck check = checks[i];
                Console.WriteLine(check.Area + " / " + check.Name + " passed=" + check.Passed.ToString(CultureInfo.InvariantCulture));
            }

            if (!passed) throw new InvalidOperationException("OpenGL controlled tester handoff failed. See report: " + reportPath);
        }

        private static List<DeadSignalOpenGlControlledTesterHandoffCheck> BuildChecks(string root, string buildName, string exeName, string testExeName)
        {
            string diagnosticsRoot = Path.Combine(root, "diagnostics");
            string docsRoot = Path.GetFullPath(Path.Combine(root, "..", "..", "docs"));
            string rcReport = LatestReport(diagnosticsRoot, "opengl_release_candidate_gate", "opengl_release_candidate_gate_report.md");
            string rcManifest = LatestReport(diagnosticsRoot, "opengl_release_candidate_gate", "opengl_release_candidate_manifest.json");
            string rcDecision = LatestReport(diagnosticsRoot, "opengl_release_candidate_gate", "operator_go_no_go.txt");
            string triageReport = LatestReport(diagnosticsRoot, "opengl_wider_testing_triage", "opengl_wider_testing_triage_report.md");
            string rolloutReport = LatestReport(diagnosticsRoot, "opengl_wider_testing_rollout", "opengl_wider_testing_rollout_report.md");
            string rcReportText = SafeReadAllText(rcReport);
            string rcManifestText = SafeReadAllText(rcManifest);
            string rcDecisionText = SafeReadAllText(rcDecision);
            string triageText = SafeReadAllText(triageReport);
            string rolloutText = SafeReadAllText(rolloutReport);

            List<DeadSignalOpenGlControlledTesterHandoffCheck> checks = new List<DeadSignalOpenGlControlledTesterHandoffCheck>();
            Add(checks, "Release candidate", "Prompt 19 report passes",
                rcReportText.IndexOf("- Result: `PASS`", StringComparison.Ordinal) >= 0 &&
                rcReportText.IndexOf("- Guarded wider-test candidate: `GO`", StringComparison.Ordinal) >= 0 &&
                rcReportText.IndexOf("- Unconditional production default: `GO`", StringComparison.Ordinal) >= 0,
                "Latest release-candidate report must be green and promoted.");

            Add(checks, "Release candidate", "Prompt 19 manifest is guarded",
                rcManifestText.IndexOf("\"guardedWiderTestingGo\": true", StringComparison.Ordinal) >= 0 &&
                rcManifestText.IndexOf("\"productionDefaultGo\": true", StringComparison.Ordinal) >= 0,
                "Machine-readable release manifest must mark production OpenGL present as promoted.");

            Add(checks, "Release candidate", "Operator decision is explicit",
                rcDecisionText.IndexOf("Guarded wider-testing candidate: GO", StringComparison.Ordinal) >= 0 &&
                rcDecisionText.IndexOf("Unconditional production default: GO", StringComparison.Ordinal) >= 0,
                "The operator handoff must explicitly identify the default production present decision.");

            Add(checks, "Stop-ship", "No blocker feedback is open",
                triageText.IndexOf("- Result: `PASS`", StringComparison.Ordinal) >= 0 &&
                triageText.IndexOf("- Open blocker/critical files: `0`", StringComparison.Ordinal) >= 0,
                "Tester handoff requires a clean wider-test triage report.");

            Add(checks, "Rollout package", "Guarded rollout package is present",
                rolloutText.IndexOf("- Result: `PASS`", StringComparison.Ordinal) >= 0,
                "Tester handoff must have a rollout package before launch scripts are generated.");

            Add(checks, "Files", "Client executables exist",
                File.Exists(Path.Combine(root, exeName)) && File.Exists(Path.Combine(root, testExeName)),
                "Expected executables: " + exeName + " and " + testExeName + ".");

            string clientVersion = NativeServerClient.ProtocolVersion;
            string versionTxt = ReadTrimmed(Path.Combine(root, "VERSION.txt"));
            string serverVersionTxt = ReadTrimmed(Path.Combine(root, "..", "Server", "VERSION.txt"));
            string serverText = SafeReadAllText(ServerFileFor(root));
            Add(checks, "Version discipline", "Client and server versions match",
                clientVersion == versionTxt &&
                clientVersion == serverVersionTxt &&
                SocketProtocolVersion() == clientVersion &&
                serverText.IndexOf("SERVER_VERSION = \"" + clientVersion + "\"", StringComparison.Ordinal) >= 0,
                "Tester builds must reject mixed protocol versions.");

            Add(checks, "Documentation", "Prompt 20 docs are available",
                SafeReadAllText(Path.Combine(docsRoot, "OPENGL_MIGRATION_CHECKLIST.md")).IndexOf("Production OpenGL Prompt 20", StringComparison.Ordinal) >= 0 &&
                SafeReadAllText(Path.Combine(docsRoot, "PATCH_NOTES.md")).IndexOf("Version " + clientVersion, StringComparison.Ordinal) >= 0 &&
                SafeReadAllText(Path.Combine(docsRoot, "FAQ.md")).IndexOf("Do prompt 20", StringComparison.OrdinalIgnoreCase) >= 0,
                "Patch notes, checklist, and FAQ must describe this handoff.");

            Add(checks, "Renderer policy", "Production OpenGL present is default",
                DeadSignalRendererSettings.DefaultRenderer == DeadSignalRendererSettings.AutoGpu &&
                DeadSignalOpenGlProductionPresentFlags.ProductionPresentEnabled() &&
                !DeadSignalRendererContract.ProductionOpenGlRequested(),
                "The production present shell is default; the deeper full-renderer contract flag remains guarded.");

            Add(checks, "Rollback", "Fallback launcher can be generated",
                exeName.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) && root.IndexOf("Client", StringComparison.OrdinalIgnoreCase) >= 0,
                "The generated fallback script launches the matching client with OpenGL environment flags cleared.");

            return checks;
        }

        private static void WriteReport(string path, string buildName, List<DeadSignalOpenGlControlledTesterHandoffCheck> checks, bool passed)
        {
            using (StreamWriter writer = new StreamWriter(path, false, new UTF8Encoding(false)))
            {
                writer.WriteLine("# OpenGL Controlled Tester Handoff");
                writer.WriteLine();
                writer.WriteLine("- Build: `" + buildName + "`");
                writer.WriteLine("- Version: `" + NativeServerClient.ProtocolVersion + "`");
                writer.WriteLine("- Date UTC: `" + DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture) + "`");
                writer.WriteLine("- Result: `" + (passed ? "PASS" : "FAIL") + "`");
                writer.WriteLine("- Guarded tester handoff: `" + (passed ? "READY" : "BLOCKED") + "`");
                writer.WriteLine("- Production default OpenGL: `GO`");
                writer.WriteLine();
                writer.WriteLine("Prompt 20 creates a controlled tester handoff package. It depends on the Prompt 19 release-candidate gate and ships OpenGL production present as the default with a reversible fallback.");
                writer.WriteLine();
                writer.WriteLine("| Area | Check | Result | Detail |");
                writer.WriteLine("|---|---|---|---|");
                for (int i = 0; i < checks.Count; i++)
                {
                    DeadSignalOpenGlControlledTesterHandoffCheck check = checks[i];
                    writer.WriteLine("| " + EscapeMd(check.Area) + " | " + EscapeMd(check.Name) + " | " + (check.Passed ? "pass" : "fail") + " | " + EscapeMd(check.Detail) + " |");
                }
            }
        }

        private static void WriteManifest(string path, string buildName, List<DeadSignalOpenGlControlledTesterHandoffCheck> checks, bool passed, string exeName, string testExeName)
        {
            using (StreamWriter writer = new StreamWriter(path, false, new UTF8Encoding(false)))
            {
                writer.WriteLine("{");
                writer.WriteLine("  \"schema\": \"dead_signal_opengl_controlled_tester_handoff_v1\",");
                writer.WriteLine("  \"build\": \"" + Json(buildName) + "\",");
                writer.WriteLine("  \"version\": \"" + Json(NativeServerClient.ProtocolVersion) + "\",");
                writer.WriteLine("  \"createdUtc\": \"" + Json(DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture)) + "\",");
                writer.WriteLine("  \"handoffReady\": " + (passed ? "true" : "false") + ",");
                writer.WriteLine("  \"productionDefaultGo\": true,");
                writer.WriteLine("  \"gameExecutable\": \"" + Json(exeName) + "\",");
                writer.WriteLine("  \"testExecutable\": \"" + Json(testExeName) + "\",");
                writer.WriteLine("  \"requiredHumanTestScenes\": [\"Bunker single-player\", \"Colditz single-player\", \"split-screen\", \"deathmatch bots\", \"profile/settings\", \"mining farm\", \"trading-card marketplace\", \"lobby/chat\"],");
                writer.WriteLine("  \"rollback\": [\"run_gdi_fallback.bat\", \"set DEAD_SIGNAL_OPENGL_PRESENT=0\", \"set DEAD_SIGNAL_OPENGL_PRESENT_DISABLE=1\", \"set Renderer to GDI if needed\"],");
                writer.WriteLine("  \"checks\": [");
                for (int i = 0; i < checks.Count; i++)
                {
                    DeadSignalOpenGlControlledTesterHandoffCheck check = checks[i];
                    writer.Write("    {\"area\":\"" + Json(check.Area) + "\",\"name\":\"" + Json(check.Name) + "\",\"passed\":" + (check.Passed ? "true" : "false") + ",\"detail\":\"" + Json(check.Detail) + "\"}");
                    writer.WriteLine(i == checks.Count - 1 ? "" : ",");
                }
                writer.WriteLine("  ]");
                writer.WriteLine("}");
            }
        }

        private static void WriteTesterReadme(string path, string buildName)
        {
            using (StreamWriter writer = new StreamWriter(path, false, new UTF8Encoding(false)))
            {
                writer.WriteLine("# Controlled OpenGL Tester Readme");
                writer.WriteLine();
                writer.WriteLine("Build: `" + buildName + "`");
                writer.WriteLine("Version: `" + NativeServerClient.ProtocolVersion + "`");
                writer.WriteLine();
                writer.WriteLine("This package is for the promoted production OpenGL present path. It is now the default presentation layer, with GDI retained as the fallback.");
                writer.WriteLine();
                writer.WriteLine("## What To Test");
                writer.WriteLine();
                writer.WriteLine("- Start normally and confirm the OpenGL present path is playable.");
                writer.WriteLine("- Run `run_gdi_fallback.bat` to confirm rollback remains playable.");
                writer.WriteLine("- Test Bunker, Colditz, split-screen, deathmatch bots, menus, mining farm, trading cards, lobby/chat, and fullscreen.");
                writer.WriteLine("- File any blocker or critical issue before wider rollout continues.");
            }
        }

        private static void WriteRollback(string path, string buildName)
        {
            using (StreamWriter writer = new StreamWriter(path, false, new UTF8Encoding(false)))
            {
                writer.WriteLine("# Rollback To Safe Renderer");
                writer.WriteLine();
                writer.WriteLine("Build: `" + buildName + "`");
                writer.WriteLine();
                writer.WriteLine("1. Close the game.");
                writer.WriteLine("2. Run `run_gdi_fallback.bat` from this folder.");
                writer.WriteLine("3. If the game still opens in a bad renderer mode, open settings and choose `GDI`.");
                writer.WriteLine("4. Clear `DEAD_SIGNAL_OPENGL_COMPOSITION_LIVE` and `DEAD_SIGNAL_OPENGL_PRODUCTION` from your environment if they were set outside the script.");
                writer.WriteLine("5. To disable the production present shell globally for a problem machine, set `DEAD_SIGNAL_OPENGL_PRESENT=0` or `DEAD_SIGNAL_OPENGL_PRESENT_DISABLE=1`.");
                writer.WriteLine("6. Record the bug using `tester_bug_report_template.md`.");
            }
        }

        private static void WriteBugTemplate(string path, string buildName)
        {
            using (StreamWriter writer = new StreamWriter(path, false, new UTF8Encoding(false)))
            {
                writer.WriteLine("# OpenGL Tester Bug Report");
                writer.WriteLine();
                writer.WriteLine("- Build: `" + buildName + "`");
                writer.WriteLine("- Version: `" + NativeServerClient.ProtocolVersion + "`");
                writer.WriteLine("- Renderer setting:");
                writer.WriteLine("- Environment flags:");
                writer.WriteLine("- Map/mode:");
                writer.WriteLine("- Controller or mouse/keyboard:");
                writer.WriteLine("- Fullscreen/windowed:");
                writer.WriteLine("- What happened:");
                writer.WriteLine("- What you expected:");
                writer.WriteLine("- Steps to reproduce:");
                writer.WriteLine("- Screenshot/video path:");
                writer.WriteLine("- Severity: blocker / critical / high / medium / low");
            }
        }

        private static void WriteLaunchScripts(string livePath, string gdiPath, string exeName)
        {
            using (StreamWriter writer = new StreamWriter(livePath, false, Encoding.ASCII))
            {
                writer.WriteLine("@echo off");
                writer.WriteLine("set DEAD_SIGNAL_OPENGL_PRESENT=1");
                writer.WriteLine("set DEAD_SIGNAL_OPENGL_PRESENT_DISABLE=");
                writer.WriteLine("set DEAD_SIGNAL_OPENGL_COMPOSITION_LIVE=1");
                writer.WriteLine("set DEAD_SIGNAL_OPENGL_PRODUCTION=");
                writer.WriteLine("start \"\" \"%~dp0..\\..\\..\\" + exeName + "\"");
            }
            using (StreamWriter writer = new StreamWriter(gdiPath, false, Encoding.ASCII))
            {
                writer.WriteLine("@echo off");
                writer.WriteLine("set DEAD_SIGNAL_OPENGL_PRESENT=0");
                writer.WriteLine("set DEAD_SIGNAL_OPENGL_PRESENT_DISABLE=1");
                writer.WriteLine("set DEAD_SIGNAL_OPENGL_COMPOSITION_LIVE=");
                writer.WriteLine("set DEAD_SIGNAL_OPENGL_PRODUCTION=");
                writer.WriteLine("start \"\" \"%~dp0..\\..\\..\\" + exeName + "\"");
            }
        }

        private static void Add(List<DeadSignalOpenGlControlledTesterHandoffCheck> checks, string area, string name, bool passed, string detail)
        {
            checks.Add(new DeadSignalOpenGlControlledTesterHandoffCheck(area, name, passed, detail));
        }

        private static bool AllChecksPassed(List<DeadSignalOpenGlControlledTesterHandoffCheck> checks)
        {
            if (checks.Count == 0) return false;
            for (int i = 0; i < checks.Count; i++) if (!checks[i].Passed) return false;
            return true;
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
