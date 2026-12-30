using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text;

namespace DeadSignalNative
{
    internal sealed class DeadSignalOpenGlTriageCheck
    {
        public string Area = "";
        public string Name = "";
        public bool Passed;
        public string Detail = "";

        public DeadSignalOpenGlTriageCheck(string area, string name, bool passed, string detail)
        {
            Area = area;
            Name = name;
            Passed = passed;
            Detail = detail;
        }
    }

    internal sealed class DeadSignalOpenGlFeedbackItem
    {
        public string FileName = "";
        public string Title = "";
        public string Severity = "";
        public string Category = "";
        public string Status = "";
        public string Map = "";
        public string Mode = "";
        public string RendererMode = "";
        public string ReproSteps = "";
        public bool Valid;
        public bool OpenBlocker;
    }

    internal static class DeadSignalOpenGlWiderTestingTriageProbe
    {
        public static void Run(string buildName)
        {
            string cleanBuild = string.IsNullOrWhiteSpace(buildName) ? "Client" : buildName.Trim();
            string root = AppDomain.CurrentDomain.BaseDirectory;
            string stamp = DateTime.UtcNow.ToString("yyyyMMdd_HHmmss", CultureInfo.InvariantCulture);
            string outputDir = Path.Combine(root, "diagnostics", "opengl_wider_testing_triage", "triage_" + SafeName(cleanBuild) + "_" + stamp);
            string feedbackDir = Path.Combine(root, "diagnostics", "opengl_wider_testing_feedback");
            Directory.CreateDirectory(outputDir);
            Directory.CreateDirectory(feedbackDir);

            List<DeadSignalOpenGlFeedbackItem> feedback = LoadFeedback(feedbackDir);
            List<DeadSignalOpenGlTriageCheck> checks = BuildChecks(root, feedbackDir, feedback);

            string reportPath = Path.Combine(outputDir, "opengl_wider_testing_triage_report.md");
            string boardPath = Path.Combine(outputDir, "triage_board.md");
            string templateJsonPath = Path.Combine(outputDir, "feedback_template.json");
            string templateMdPath = Path.Combine(outputDir, "feedback_template.md");
            string rulesPath = Path.Combine(outputDir, "triage_rules.md");
            string snapshotPath = Path.Combine(outputDir, "known_good_rollout_snapshot.md");
            string rollbackPath = Path.Combine(outputDir, "rollback_quick_reference.txt");

            WriteReport(reportPath, cleanBuild, feedback, checks);
            WriteBoard(boardPath, feedback);
            WriteFeedbackTemplateJson(templateJsonPath, cleanBuild);
            WriteFeedbackTemplateMarkdown(templateMdPath, cleanBuild);
            WriteRules(rulesPath);
            WriteSnapshot(snapshotPath, root);
            WriteRollback(rollbackPath);

            bool passed = true;
            for (int i = 0; i < checks.Count; i++) if (!checks[i].Passed) passed = false;

            Console.WriteLine("OpenGL wider-testing triage probe complete.");
            Console.WriteLine("Folder: " + outputDir);
            Console.WriteLine("Feedback inbox: " + feedbackDir);
            Console.WriteLine("Report: " + reportPath);
            Console.WriteLine("Triage board: " + boardPath);
            Console.WriteLine("Template JSON: " + templateJsonPath);
            for (int i = 0; i < checks.Count; i++)
            {
                DeadSignalOpenGlTriageCheck check = checks[i];
                Console.WriteLine(check.Area + " / " + check.Name + " passed=" + check.Passed.ToString(CultureInfo.InvariantCulture));
            }
            if (!passed) throw new InvalidOperationException("OpenGL wider-testing triage gate failed. See report: " + reportPath);
        }

        private static List<DeadSignalOpenGlTriageCheck> BuildChecks(string root, string feedbackDir, List<DeadSignalOpenGlFeedbackItem> feedback)
        {
            List<DeadSignalOpenGlTriageCheck> checks = new List<DeadSignalOpenGlTriageCheck>();
            string diagnosticsRoot = Path.Combine(root, "diagnostics");
            string rolloutReport = LatestReport(diagnosticsRoot, "opengl_wider_testing_rollout", "opengl_wider_testing_rollout_report.md");
            string rolloutText = SafeReadAllText(rolloutReport);
            string manifestPath = LatestReport(diagnosticsRoot, "opengl_wider_testing_rollout", "opengl_wider_testing_manifest.json");
            string manifestText = SafeReadAllText(manifestPath);

            Add(checks, "Rollout package", "Latest wider-testing rollout report passes",
                rolloutText.IndexOf("- Result: `PASS`", StringComparison.Ordinal) >= 0,
                DetailWithReport("Prompt 17 rollout package must pass before feedback triage starts.", rolloutReport));

            Add(checks, "Rollout package", "Manifest promotes OpenGL present with rollback",
                manifestText.IndexOf("\"unconditionalDefault\": true", StringComparison.Ordinal) >= 0 &&
                manifestText.IndexOf("\"guardedWiderTesting\": true", StringComparison.Ordinal) >= 0 &&
                manifestText.IndexOf("DEAD_SIGNAL_OPENGL_PRESENT", StringComparison.Ordinal) >= 0 &&
                manifestText.IndexOf("rollback", StringComparison.Ordinal) >= 0,
                DetailWithReport("The manifest must say the production present path is promoted and reversible.", manifestPath));

            Add(checks, "Feedback intake", "Feedback inbox exists",
                Directory.Exists(feedbackDir),
                "Tester issue files should be dropped into this folder: " + feedbackDir);

            int invalid = 0;
            int openBlockers = 0;
            for (int i = 0; i < feedback.Count; i++)
            {
                if (!feedback[i].Valid) invalid++;
                if (feedback[i].OpenBlocker) openBlockers++;
            }
            Add(checks, "Feedback intake", "Feedback files are parseable",
                invalid == 0,
                invalid.ToString(CultureInfo.InvariantCulture) + " invalid feedback file(s), " + feedback.Count.ToString(CultureInfo.InvariantCulture) + " total.");
            Add(checks, "Stop-ship gate", "No open blocker or critical feedback",
                openBlockers == 0,
                openBlockers.ToString(CultureInfo.InvariantCulture) + " open blocker/critical item(s).");

            string clientVersion = NativeServerClient.ProtocolVersion;
            string versionTxt = ReadTrimmed(Path.Combine(root, "VERSION.txt"));
            string serverVersionTxt = ReadTrimmed(Path.Combine(root, "..", "Server", "VERSION.txt"));
            string serverText = SafeReadAllText(ServerFileFor(root));
            Add(checks, "Version discipline", "Client and server versions match",
                clientVersion == versionTxt &&
                clientVersion == serverVersionTxt &&
                SocketProtocolVersion() == clientVersion &&
                serverText.IndexOf("SERVER_VERSION = \"" + clientVersion + "\"", StringComparison.Ordinal) >= 0,
                "Feedback must always mention the exact client/server version.");

            string docs = Path.GetFullPath(Path.Combine(root, "..", "..", "docs"));
            Add(checks, "Documentation", "Triage docs can be recorded",
                File.Exists(Path.Combine(docs, "PATCH_NOTES.md")) &&
                File.Exists(Path.Combine(docs, "PROJECT_HISTORY.md")) &&
                File.Exists(Path.Combine(docs, "OPENGL_MIGRATION_CHECKLIST.md")) &&
                File.Exists(Path.Combine(docs, "FAQ.md")),
                "Patch notes, history, checklist, and FAQ must exist before closing this prompt.");

            return checks;
        }

        private static List<DeadSignalOpenGlFeedbackItem> LoadFeedback(string feedbackDir)
        {
            List<DeadSignalOpenGlFeedbackItem> items = new List<DeadSignalOpenGlFeedbackItem>();
            if (!Directory.Exists(feedbackDir)) return items;
            string[] files = Directory.GetFiles(feedbackDir, "*.json", SearchOption.TopDirectoryOnly);
            Array.Sort(files, StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < files.Length; i++)
            {
                string text = SafeReadAllText(files[i]);
                DeadSignalOpenGlFeedbackItem item = new DeadSignalOpenGlFeedbackItem();
                item.FileName = Path.GetFileName(files[i]);
                item.Title = ExtractJsonString(text, "title");
                item.Severity = NormalizeSeverity(ExtractJsonString(text, "severity"));
                item.Category = NormalizeCategory(ExtractJsonString(text, "category"));
                item.Status = NormalizeStatus(ExtractJsonString(text, "status"));
                item.Map = ExtractJsonString(text, "map");
                item.Mode = ExtractJsonString(text, "mode");
                item.RendererMode = ExtractJsonString(text, "rendererMode");
                item.ReproSteps = ExtractJsonString(text, "reproSteps");
                item.Valid = !string.IsNullOrWhiteSpace(item.Title) && !string.IsNullOrWhiteSpace(item.Severity) && !string.IsNullOrWhiteSpace(item.Category);
                item.OpenBlocker = item.Valid && IsOpenStatus(item.Status) && (item.Severity == "blocker" || item.Severity == "critical");
                items.Add(item);
            }
            return items;
        }

        private static void WriteReport(string reportPath, string buildName, List<DeadSignalOpenGlFeedbackItem> feedback, List<DeadSignalOpenGlTriageCheck> checks)
        {
            bool passed = AllChecksPassed(checks);
            int blockers = CountSeverity(feedback, "blocker") + CountSeverity(feedback, "critical");
            int high = CountSeverity(feedback, "high");
            int medium = CountSeverity(feedback, "medium");
            int low = CountSeverity(feedback, "low");

            using (StreamWriter writer = new StreamWriter(reportPath, false, new UTF8Encoding(false)))
            {
                writer.WriteLine("# OpenGL Wider-Testing Feedback Triage Gate");
                writer.WriteLine();
                writer.WriteLine("- Build: `" + buildName + "`");
                writer.WriteLine("- Version: `" + NativeServerClient.ProtocolVersion + "`");
                writer.WriteLine("- Date UTC: `" + DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture) + "`");
                writer.WriteLine("- Result: `" + (passed ? "PASS" : "FAIL") + "`");
                writer.WriteLine("- Feedback files: `" + feedback.Count.ToString(CultureInfo.InvariantCulture) + "`");
                writer.WriteLine("- Open blocker/critical files: `" + CountOpenBlockers(feedback).ToString(CultureInfo.InvariantCulture) + "`");
                writer.WriteLine();
                writer.WriteLine("Prompt 18 creates the feedback intake and stop-ship triage process for the production-default OpenGL present path. Rollback remains available through the fallback environment switches.");
                writer.WriteLine();
                writer.WriteLine("## Summary");
                writer.WriteLine();
                writer.WriteLine("| Severity | Count |");
                writer.WriteLine("|---|---:|");
                writer.WriteLine("| blocker/critical | " + blockers.ToString(CultureInfo.InvariantCulture) + " |");
                writer.WriteLine("| high | " + high.ToString(CultureInfo.InvariantCulture) + " |");
                writer.WriteLine("| medium | " + medium.ToString(CultureInfo.InvariantCulture) + " |");
                writer.WriteLine("| low | " + low.ToString(CultureInfo.InvariantCulture) + " |");
                writer.WriteLine();
                writer.WriteLine("## Gate Checks");
                writer.WriteLine();
                writer.WriteLine("| Area | Check | Result | Detail |");
                writer.WriteLine("|---|---|---|---|");
                for (int i = 0; i < checks.Count; i++)
                {
                    DeadSignalOpenGlTriageCheck check = checks[i];
                    writer.WriteLine("| " + EscapeMd(check.Area) + " | " + EscapeMd(check.Name) + " | " + (check.Passed ? "pass" : "fail") + " | " + EscapeMd(check.Detail) + " |");
                }
                writer.WriteLine();
                writer.WriteLine("## Feedback Items");
                writer.WriteLine();
                if (feedback.Count == 0)
                {
                    writer.WriteLine("No feedback files were found yet. The intake folder and templates are ready.");
                }
                else
                {
                    writer.WriteLine("| File | Severity | Category | Status | Title | Map | Mode | Renderer |");
                    writer.WriteLine("|---|---|---|---|---|---|---|---|");
                    for (int i = 0; i < feedback.Count; i++)
                    {
                        DeadSignalOpenGlFeedbackItem item = feedback[i];
                        writer.WriteLine("| `" + EscapeMd(item.FileName) + "` | " + EscapeMd(item.Severity) + " | " + EscapeMd(item.Category) + " | " + EscapeMd(item.Status) + " | " + EscapeMd(item.Title) + " | " + EscapeMd(item.Map) + " | " + EscapeMd(item.Mode) + " | " + EscapeMd(item.RendererMode) + " |");
                    }
                }
            }
        }

        private static void WriteBoard(string boardPath, List<DeadSignalOpenGlFeedbackItem> feedback)
        {
            using (StreamWriter writer = new StreamWriter(boardPath, false, new UTF8Encoding(false)))
            {
                writer.WriteLine("# OpenGL Wider-Testing Triage Board");
                writer.WriteLine();
                writer.WriteLine("Drop tester JSON files into `diagnostics/opengl_wider_testing_feedback`, then rerun `--opengl-wider-testing-triage-probe`.");
                writer.WriteLine();
                WriteBoardSection(writer, "Stop Ship", feedback, "blocker", "critical");
                WriteBoardSection(writer, "High Priority", feedback, "high", "");
                WriteBoardSection(writer, "Medium Priority", feedback, "medium", "");
                WriteBoardSection(writer, "Low Priority", feedback, "low", "");
            }
        }

        private static void WriteBoardSection(StreamWriter writer, string title, List<DeadSignalOpenGlFeedbackItem> feedback, string severityA, string severityB)
        {
            writer.WriteLine("## " + title);
            writer.WriteLine();
            bool any = false;
            for (int i = 0; i < feedback.Count; i++)
            {
                DeadSignalOpenGlFeedbackItem item = feedback[i];
                if (item.Severity == severityA || (!string.IsNullOrEmpty(severityB) && item.Severity == severityB))
                {
                    any = true;
                    writer.WriteLine("- `" + item.FileName + "` - " + item.Title + " (" + item.Category + ", " + item.Status + ")");
                }
            }
            if (!any) writer.WriteLine("- None");
            writer.WriteLine();
        }

        private static void WriteFeedbackTemplateJson(string path, string buildName)
        {
            using (StreamWriter writer = new StreamWriter(path, false, new UTF8Encoding(false)))
            {
                writer.WriteLine("{");
                writer.WriteLine("  \"schema\": \"dead_signal_opengl_feedback_v1\",");
                writer.WriteLine("  \"title\": \"Short issue title\",");
                writer.WriteLine("  \"severity\": \"medium\",");
                writer.WriteLine("  \"category\": \"visual\",");
                writer.WriteLine("  \"status\": \"open\",");
                writer.WriteLine("  \"build\": \"" + Json(buildName) + "\",");
                writer.WriteLine("  \"version\": \"" + Json(NativeServerClient.ProtocolVersion) + "\",");
                writer.WriteLine("  \"rendererMode\": \"Experimental GPU\",");
                writer.WriteLine("  \"flags\": [\"DEAD_SIGNAL_OPENGL_COMPOSITION_LIVE=1\"],");
                writer.WriteLine("  \"map\": \"bunker\",");
                writer.WriteLine("  \"mode\": \"single-player\",");
                writer.WriteLine("  \"scenario\": \"Describe where you were and what you were doing\",");
                writer.WriteLine("  \"reproSteps\": \"1. Start game. 2. Open map. 3. Observe issue.\",");
                writer.WriteLine("  \"expected\": \"What should have happened\",");
                writer.WriteLine("  \"actual\": \"What happened instead\",");
                writer.WriteLine("  \"rollbackWorked\": true,");
                writer.WriteLine("  \"attachments\": [\"screenshot path or diagnostics folder\"]");
                writer.WriteLine("}");
            }
        }

        private static void WriteFeedbackTemplateMarkdown(string path, string buildName)
        {
            using (StreamWriter writer = new StreamWriter(path, false, new UTF8Encoding(false)))
            {
                writer.WriteLine("# OpenGL Feedback Template");
                writer.WriteLine();
                writer.WriteLine("Build: `" + buildName + "`");
                writer.WriteLine("Version: `" + NativeServerClient.ProtocolVersion + "`");
                writer.WriteLine();
                writer.WriteLine("Copy `feedback_template.json` into `diagnostics/opengl_wider_testing_feedback`, rename it, fill it out, then rerun `--opengl-wider-testing-triage-probe`.");
                writer.WriteLine();
                writer.WriteLine("Severity values: `blocker`, `critical`, `high`, `medium`, `low`.");
                writer.WriteLine("Category values: `crash`, `blank_screen`, `input`, `menu`, `split_screen`, `multiplayer`, `visual`, `performance`, `audio`, `server`, `other`.");
                writer.WriteLine();
                writer.WriteLine("Blocker examples: black screen, crash on launch, unable to navigate menus, unable to roll back to GDI, server connection broken, split-screen player ownership leak.");
            }
        }

        private static void WriteRules(string path)
        {
            using (StreamWriter writer = new StreamWriter(path, false, new UTF8Encoding(false)))
            {
                writer.WriteLine("# OpenGL Triage Rules");
                writer.WriteLine();
                writer.WriteLine("## Stop Ship");
                writer.WriteLine();
                writer.WriteLine("- `blocker` or `critical` issue with status `open`, `new`, `repro`, `confirmed`, or blank.");
                writer.WriteLine("- Blank screen, crash, data loss, server connection failure, menu input lock, unreadable profile/menu flow, or split-screen ownership leak.");
                writer.WriteLine();
                writer.WriteLine("## High Priority");
                writer.WriteLine();
                writer.WriteLine("- Severe frame-rate regression, broken weapon alignment, missing HUD, broken ADS, repeated visual corruption, or unreliable rollback.");
                writer.WriteLine();
                writer.WriteLine("## Medium And Low");
                writer.WriteLine();
                writer.WriteLine("- Visual polish, isolated artifacting, text clipping with workaround, small performance concerns, or cosmetic differences from GDI.");
            }
        }

        private static void WriteSnapshot(string path, string root)
        {
            string diagnosticsRoot = Path.Combine(root, "diagnostics");
            using (StreamWriter writer = new StreamWriter(path, false, new UTF8Encoding(false)))
            {
                writer.WriteLine("# Known Good OpenGL Rollout Snapshot");
                writer.WriteLine();
                writer.WriteLine("Version: `" + NativeServerClient.ProtocolVersion + "`");
                writer.WriteLine();
                writer.WriteLine("| Artifact | Latest |");
                writer.WriteLine("|---|---|");
                writer.WriteLine("| wider rollout | `" + RelativeArtifact(LatestReport(diagnosticsRoot, "opengl_wider_testing_rollout", "opengl_wider_testing_rollout_report.md"), root) + "` |");
                writer.WriteLine("| readiness | `" + RelativeArtifact(LatestReport(diagnosticsRoot, "opengl_rollout_readiness", "opengl_rollout_readiness_report.md"), root) + "` |");
                writer.WriteLine("| visual parity | `" + RelativeArtifact(LatestReport(diagnosticsRoot, "opengl_visual_parity", "opengl_visual_parity_report.md"), root) + "` |");
                writer.WriteLine("| live candidate | `" + RelativeArtifact(LatestReport(diagnosticsRoot, "opengl_live_candidate", "opengl_live_candidate_report.md"), root) + "` |");
                writer.WriteLine("| frame composition | `" + RelativeArtifact(LatestReport(diagnosticsRoot, "opengl_frame_composition", "opengl_frame_composition_report.md"), root) + "` |");
                writer.WriteLine("| renderer contract | `" + RelativeArtifact(LatestReport(diagnosticsRoot, "renderer_contract", "renderer_contract_report.md"), root) + "` |");
                writer.WriteLine("| multiplayer/economy | `" + RelativeArtifact(LatestReport(diagnosticsRoot, "ogl_prod_multiplayer_economy", "production_multiplayer_economy_report.md"), root) + "` |");
            }
        }

        private static void WriteRollback(string path)
        {
            using (StreamWriter writer = new StreamWriter(path, false, new UTF8Encoding(false)))
            {
                writer.WriteLine("Dead Signal OpenGL Triage Rollback");
                writer.WriteLine();
                writer.WriteLine("1. Treat any open blocker/critical issue as stop-ship.");
                writer.WriteLine("2. Clear DEAD_SIGNAL_OPENGL_COMPOSITION_LIVE.");
                writer.WriteLine("3. Clear DEAD_SIGNAL_OPENGL_PRODUCTION.");
                writer.WriteLine("4. Restart the client.");
                writer.WriteLine("5. Set Renderer to GDI.");
                writer.WriteLine("6. Attach the latest diagnostics folder and feedback JSON to the bug.");
            }
        }

        private static int CountSeverity(List<DeadSignalOpenGlFeedbackItem> feedback, string severity)
        {
            int count = 0;
            for (int i = 0; i < feedback.Count; i++) if (feedback[i].Severity == severity) count++;
            return count;
        }

        private static int CountOpenBlockers(List<DeadSignalOpenGlFeedbackItem> feedback)
        {
            int count = 0;
            for (int i = 0; i < feedback.Count; i++) if (feedback[i].OpenBlocker) count++;
            return count;
        }

        private static bool AllChecksPassed(List<DeadSignalOpenGlTriageCheck> checks)
        {
            for (int i = 0; i < checks.Count; i++) if (!checks[i].Passed) return false;
            return checks.Count > 0;
        }

        private static void Add(List<DeadSignalOpenGlTriageCheck> checks, string area, string name, bool passed, string detail)
        {
            checks.Add(new DeadSignalOpenGlTriageCheck(area, name, passed, detail));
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

        private static string ExtractJsonString(string text, string key)
        {
            if (string.IsNullOrEmpty(text) || string.IsNullOrEmpty(key)) return "";
            string pattern = "\"" + key + "\"";
            int index = text.IndexOf(pattern, StringComparison.OrdinalIgnoreCase);
            if (index < 0) return "";
            int colon = text.IndexOf(':', index + pattern.Length);
            if (colon < 0) return "";
            int quote = text.IndexOf('"', colon + 1);
            if (quote < 0) return "";
            StringBuilder builder = new StringBuilder();
            bool escape = false;
            for (int i = quote + 1; i < text.Length; i++)
            {
                char c = text[i];
                if (escape)
                {
                    builder.Append(c);
                    escape = false;
                    continue;
                }
                if (c == '\\')
                {
                    escape = true;
                    continue;
                }
                if (c == '"') break;
                builder.Append(c);
            }
            return builder.ToString().Trim();
        }

        private static string NormalizeSeverity(string value)
        {
            string key = (value ?? "").Trim().ToLowerInvariant();
            if (key == "critical" || key == "crit") return "critical";
            if (key == "blocker" || key == "stopship" || key == "stop_ship") return "blocker";
            if (key == "high" || key == "major") return "high";
            if (key == "low" || key == "minor") return "low";
            return string.IsNullOrEmpty(key) ? "" : "medium";
        }

        private static string NormalizeCategory(string value)
        {
            string key = (value ?? "").Trim().ToLowerInvariant().Replace("-", "_").Replace(" ", "_");
            if (string.IsNullOrEmpty(key)) return "";
            if (key == "blank" || key == "black_screen") return "blank_screen";
            if (key == "fps" || key == "lag") return "performance";
            if (key == "controller" || key == "keyboard" || key == "mouse") return "input";
            return key;
        }

        private static string NormalizeStatus(string value)
        {
            string key = (value ?? "").Trim().ToLowerInvariant().Replace("-", "_").Replace(" ", "_");
            if (string.IsNullOrEmpty(key)) return "open";
            if (key == "fixed" || key == "closed" || key == "resolved" || key == "wontfix") return key;
            if (key == "reproduced") return "repro";
            return key;
        }

        private static bool IsOpenStatus(string status)
        {
            string key = NormalizeStatus(status);
            return key == "open" || key == "new" || key == "repro" || key == "confirmed" || key == "investigating";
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
