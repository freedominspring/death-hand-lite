using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;

namespace DeadSignalNative
{
    internal sealed class DeadSignalOpenGlTesterDistributionCheck
    {
        public string Area = "";
        public string Name = "";
        public bool Passed;
        public string Detail = "";

        public DeadSignalOpenGlTesterDistributionCheck(string area, string name, bool passed, string detail)
        {
            Area = area;
            Name = name;
            Passed = passed;
            Detail = detail;
        }
    }

    internal sealed class DeadSignalOpenGlTesterDistributionFile
    {
        public string Path = "";
        public long Size;
        public string Sha256 = "";
        public string Role = "";

        public DeadSignalOpenGlTesterDistributionFile(string path, long size, string sha256, string role)
        {
            Path = path;
            Size = size;
            Sha256 = sha256;
            Role = role;
        }
    }

    internal static class DeadSignalOpenGlTesterDistributionIntegrityProbe
    {
        public static void Run(string buildName)
        {
            string cleanBuild = string.IsNullOrWhiteSpace(buildName) ? "Client" : buildName.Trim();
            string root = AppDomain.CurrentDomain.BaseDirectory;
            bool isLocal = cleanBuild.IndexOf("Local", StringComparison.OrdinalIgnoreCase) >= 0;
            string exeName = isLocal ? "DeadSignalLocal.exe" : "DeadSignalNative.exe";
            string testExeName = isLocal ? "DeadSignalLocalTest.exe" : "DeadSignalNativeTest.exe";
            string stamp = DateTime.UtcNow.ToString("yyyyMMdd_HHmmss", CultureInfo.InvariantCulture);
            string outputDir = Path.Combine(root, "diagnostics", "opengl_tester_distribution_integrity", "integrity_" + SafeName(cleanBuild) + "_" + stamp);
            Directory.CreateDirectory(outputDir);

            List<DeadSignalOpenGlTesterDistributionFile> files = BuildFileManifest(root, exeName, testExeName);
            List<DeadSignalOpenGlTesterDistributionCheck> checks = BuildChecks(root, cleanBuild, exeName, testExeName, files);
            bool passed = AllChecksPassed(checks);

            string reportPath = Path.Combine(outputDir, "opengl_tester_distribution_integrity_report.md");
            string manifestPath = Path.Combine(outputDir, "opengl_tester_distribution_integrity_manifest.json");
            string checksumPath = Path.Combine(outputDir, "checksums.sha256");
            string inventoryPath = Path.Combine(outputDir, "file_inventory.txt");
            string verifyPath = Path.Combine(outputDir, "VERIFY_PACKAGE.md");
            string labelPath = Path.Combine(outputDir, "release_label.txt");

            WriteReport(reportPath, cleanBuild, files, checks, passed);
            WriteManifest(manifestPath, cleanBuild, files, checks, passed, exeName, testExeName);
            WriteChecksums(checksumPath, files);
            WriteInventory(inventoryPath, files);
            WriteVerifyGuide(verifyPath, cleanBuild);
            WriteReleaseLabel(labelPath, cleanBuild, passed);

            Console.WriteLine("OpenGL tester distribution integrity complete.");
            Console.WriteLine("Folder: " + outputDir);
            Console.WriteLine("Report: " + reportPath);
            Console.WriteLine("Manifest: " + manifestPath);
            Console.WriteLine("Checksums: " + checksumPath);
            Console.WriteLine("Verify guide: " + verifyPath);
            for (int i = 0; i < checks.Count; i++)
            {
                DeadSignalOpenGlTesterDistributionCheck check = checks[i];
                Console.WriteLine(check.Area + " / " + check.Name + " passed=" + check.Passed.ToString(CultureInfo.InvariantCulture));
            }

            if (!passed) throw new InvalidOperationException("OpenGL tester distribution integrity failed. See report: " + reportPath);
        }

        private static List<DeadSignalOpenGlTesterDistributionCheck> BuildChecks(string root, string buildName, string exeName, string testExeName, List<DeadSignalOpenGlTesterDistributionFile> files)
        {
            string diagnosticsRoot = Path.Combine(root, "diagnostics");
            string docsRoot = Path.GetFullPath(Path.Combine(root, "..", "..", "docs"));
            string handoffReport = LatestReport(diagnosticsRoot, "opengl_controlled_tester_handoff", "opengl_controlled_tester_handoff_report.md");
            string handoffManifest = LatestReport(diagnosticsRoot, "opengl_controlled_tester_handoff", "opengl_controlled_tester_handoff_manifest.json");
            string handoffReadme = LatestReport(diagnosticsRoot, "opengl_controlled_tester_handoff", "tester_readme.md");
            string handoffLive = LatestReport(diagnosticsRoot, "opengl_controlled_tester_handoff", "run_opengl_live_candidate.bat");
            string handoffGdi = LatestReport(diagnosticsRoot, "opengl_controlled_tester_handoff", "run_gdi_fallback.bat");
            string handoffReportText = SafeReadAllText(handoffReport);
            string handoffManifestText = SafeReadAllText(handoffManifest);

            List<DeadSignalOpenGlTesterDistributionCheck> checks = new List<DeadSignalOpenGlTesterDistributionCheck>();
            Add(checks, "Handoff", "Prompt 20 handoff report is ready",
                handoffReportText.IndexOf("- Result: `PASS`", StringComparison.Ordinal) >= 0 &&
                handoffReportText.IndexOf("- Guarded tester handoff: `READY`", StringComparison.Ordinal) >= 0 &&
                handoffReportText.IndexOf("- Production default OpenGL: `GO`", StringComparison.Ordinal) >= 0,
                "The latest controlled handoff report must be ready and promoted.");

            Add(checks, "Handoff", "Prompt 20 manifest is ready",
                handoffManifestText.IndexOf("\"handoffReady\": true", StringComparison.Ordinal) >= 0 &&
                handoffManifestText.IndexOf("\"productionDefaultGo\": true", StringComparison.Ordinal) >= 0,
                "Machine-readable handoff manifest must mark production OpenGL present as promoted.");

            Add(checks, "Handoff", "Tester handoff scripts exist",
                File.Exists(handoffReadme) && File.Exists(handoffLive) && File.Exists(handoffGdi),
                "Tester readme, live candidate launcher, and GDI fallback launcher must be present.");

            Add(checks, "Files", "Client executables exist and are non-empty",
                FileHasBytes(Path.Combine(root, exeName)) && FileHasBytes(Path.Combine(root, testExeName)),
                "Expected executables: " + exeName + " and " + testExeName + ".");

            Add(checks, "Files", "Required content folders exist",
                Directory.Exists(Path.Combine(root, "assets")) &&
                Directory.Exists(Path.Combine(root, "content")) &&
                Directory.Exists(Path.Combine(root, "Renderer")),
                "Assets, content, and renderer folders must be present for a copied tester build.");

            Add(checks, "Integrity", "Distribution files have hashes",
                files.Count >= 12 && AllFilesHaveHashes(files),
                "Every listed distribution file must have a SHA-256 hash.");

            string clientVersion = NativeServerClient.ProtocolVersion;
            string versionTxt = ReadTrimmed(Path.Combine(root, "VERSION.txt"));
            string serverVersionTxt = ReadTrimmed(Path.Combine(root, "..", "Server", "VERSION.txt"));
            string serverText = SafeReadAllText(ServerFileFor(root));
            Add(checks, "Version discipline", "Client and server versions match",
                clientVersion == versionTxt &&
                clientVersion == serverVersionTxt &&
                SocketProtocolVersion() == clientVersion &&
                serverText.IndexOf("SERVER_VERSION = \"" + clientVersion + "\"", StringComparison.Ordinal) >= 0,
                "Tester package identity must match the server it talks to.");

            Add(checks, "Documentation", "Prompt 21 docs are available",
                SafeReadAllText(Path.Combine(docsRoot, "OPENGL_MIGRATION_CHECKLIST.md")).IndexOf("Production OpenGL Prompt 21", StringComparison.Ordinal) >= 0 &&
                SafeReadAllText(Path.Combine(docsRoot, "PATCH_NOTES.md")).IndexOf("Version " + clientVersion, StringComparison.Ordinal) >= 0 &&
                SafeReadAllText(Path.Combine(docsRoot, "FAQ.md")).IndexOf("Do prompt 21", StringComparison.OrdinalIgnoreCase) >= 0,
                "Patch notes, checklist, and FAQ must describe this integrity pass.");

            Add(checks, "Renderer policy", "Production OpenGL present is default",
                DeadSignalOpenGlProductionPresentFlags.ProductionPresentEnabled() &&
                !DeadSignalRendererContract.ProductionOpenGlRequested(),
                "The production present shell is default; the deeper full-renderer contract flag remains guarded.");

            return checks;
        }

        private static List<DeadSignalOpenGlTesterDistributionFile> BuildFileManifest(string root, string exeName, string testExeName)
        {
            List<DeadSignalOpenGlTesterDistributionFile> files = new List<DeadSignalOpenGlTesterDistributionFile>();
            AddFile(files, root, exeName, "game-exe");
            AddFile(files, root, testExeName, "test-exe");
            AddFile(files, root, "VERSION.txt", "version");
            AddFile(files, root, "DeadSignalNative.cs", "client-source");
            AddFile(files, root, "NativeSocketIoClient.cs", "network-source");
            AddFile(files, root, Path.Combine("Renderer", "OpenGL", "DeadSignalOpenGlReleaseCandidateGatePass.cs"), "prompt19-source");
            AddFile(files, root, Path.Combine("Renderer", "OpenGL", "DeadSignalOpenGlControlledTesterHandoffPass.cs"), "prompt20-source");
            AddFile(files, root, Path.Combine("Renderer", "OpenGL", "DeadSignalOpenGlTesterDistributionIntegrityPass.cs"), "prompt21-source");
            AddFolderSample(files, root, "assets", "asset");
            AddFolderSample(files, root, "content", "content");
            AddFile(files, root, Path.Combine("..", "Server", "VERSION.txt"), "server-version");
            AddFile(files, root, ServerFileFor(root), "server-entry");
            return files;
        }

        private static void AddFolderSample(List<DeadSignalOpenGlTesterDistributionFile> files, string root, string folder, string role)
        {
            string dir = Path.Combine(root, folder);
            if (!Directory.Exists(dir)) return;
            FileInfo[] candidates = new DirectoryInfo(dir).GetFiles("*", SearchOption.AllDirectories);
            Array.Sort(candidates, delegate(FileInfo a, FileInfo b) { return string.Compare(a.FullName, b.FullName, StringComparison.OrdinalIgnoreCase); });
            int added = 0;
            for (int i = 0; i < candidates.Length && added < 24; i++)
            {
                if (candidates[i].Length <= 0) continue;
                AddFullPath(files, root, candidates[i].FullName, role);
                added++;
            }
        }

        private static void AddFile(List<DeadSignalOpenGlTesterDistributionFile> files, string root, string relativePath, string role)
        {
            string path = Path.GetFullPath(Path.Combine(root, relativePath));
            AddFullPath(files, root, path, role);
        }

        private static void AddFullPath(List<DeadSignalOpenGlTesterDistributionFile> files, string root, string path, string role)
        {
            if (string.IsNullOrEmpty(path) || !File.Exists(path)) return;
            FileInfo info = new FileInfo(path);
            files.Add(new DeadSignalOpenGlTesterDistributionFile(RelativePath(root, info.FullName), info.Length, Sha256(info.FullName), role));
        }

        private static void WriteReport(string path, string buildName, List<DeadSignalOpenGlTesterDistributionFile> files, List<DeadSignalOpenGlTesterDistributionCheck> checks, bool passed)
        {
            using (StreamWriter writer = new StreamWriter(path, false, new UTF8Encoding(false)))
            {
                writer.WriteLine("# OpenGL Tester Distribution Integrity");
                writer.WriteLine();
                writer.WriteLine("- Build: `" + buildName + "`");
                writer.WriteLine("- Version: `" + NativeServerClient.ProtocolVersion + "`");
                writer.WriteLine("- Date UTC: `" + DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture) + "`");
                writer.WriteLine("- Result: `" + (passed ? "PASS" : "FAIL") + "`");
                writer.WriteLine("- Distribution integrity: `" + (passed ? "READY" : "BLOCKED") + "`");
                writer.WriteLine("- Production default OpenGL: `GO`");
                writer.WriteLine("- Files hashed: `" + files.Count.ToString(CultureInfo.InvariantCulture) + "`");
                writer.WriteLine();
                writer.WriteLine("Prompt 21 creates a checksum-backed integrity package for the promoted production OpenGL present renderer.");
                writer.WriteLine();
                writer.WriteLine("## Gate Checks");
                writer.WriteLine();
                writer.WriteLine("| Area | Check | Result | Detail |");
                writer.WriteLine("|---|---|---|---|");
                for (int i = 0; i < checks.Count; i++)
                {
                    DeadSignalOpenGlTesterDistributionCheck check = checks[i];
                    writer.WriteLine("| " + EscapeMd(check.Area) + " | " + EscapeMd(check.Name) + " | " + (check.Passed ? "pass" : "fail") + " | " + EscapeMd(check.Detail) + " |");
                }
                writer.WriteLine();
                writer.WriteLine("## File Summary");
                writer.WriteLine();
                writer.WriteLine("| Role | Size | SHA-256 | Path |");
                writer.WriteLine("|---|---:|---|---|");
                for (int i = 0; i < files.Count; i++)
                {
                    DeadSignalOpenGlTesterDistributionFile file = files[i];
                    writer.WriteLine("| " + EscapeMd(file.Role) + " | " + file.Size.ToString(CultureInfo.InvariantCulture) + " | `" + file.Sha256 + "` | `" + EscapeMd(file.Path) + "` |");
                }
            }
        }

        private static void WriteManifest(string path, string buildName, List<DeadSignalOpenGlTesterDistributionFile> files, List<DeadSignalOpenGlTesterDistributionCheck> checks, bool passed, string exeName, string testExeName)
        {
            using (StreamWriter writer = new StreamWriter(path, false, new UTF8Encoding(false)))
            {
                writer.WriteLine("{");
                writer.WriteLine("  \"schema\": \"dead_signal_opengl_tester_distribution_integrity_v1\",");
                writer.WriteLine("  \"build\": \"" + Json(buildName) + "\",");
                writer.WriteLine("  \"version\": \"" + Json(NativeServerClient.ProtocolVersion) + "\",");
                writer.WriteLine("  \"createdUtc\": \"" + Json(DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture)) + "\",");
                writer.WriteLine("  \"integrityReady\": " + (passed ? "true" : "false") + ",");
                writer.WriteLine("  \"productionDefaultGo\": true,");
                writer.WriteLine("  \"gameExecutable\": \"" + Json(exeName) + "\",");
                writer.WriteLine("  \"testExecutable\": \"" + Json(testExeName) + "\",");
                writer.WriteLine("  \"files\": [");
                for (int i = 0; i < files.Count; i++)
                {
                    DeadSignalOpenGlTesterDistributionFile file = files[i];
                    writer.Write("    {\"role\":\"" + Json(file.Role) + "\",\"path\":\"" + Json(file.Path) + "\",\"size\":" + file.Size.ToString(CultureInfo.InvariantCulture) + ",\"sha256\":\"" + file.Sha256 + "\"}");
                    writer.WriteLine(i == files.Count - 1 ? "" : ",");
                }
                writer.WriteLine("  ],");
                writer.WriteLine("  \"checks\": [");
                for (int i = 0; i < checks.Count; i++)
                {
                    DeadSignalOpenGlTesterDistributionCheck check = checks[i];
                    writer.Write("    {\"area\":\"" + Json(check.Area) + "\",\"name\":\"" + Json(check.Name) + "\",\"passed\":" + (check.Passed ? "true" : "false") + ",\"detail\":\"" + Json(check.Detail) + "\"}");
                    writer.WriteLine(i == checks.Count - 1 ? "" : ",");
                }
                writer.WriteLine("  ]");
                writer.WriteLine("}");
            }
        }

        private static void WriteChecksums(string path, List<DeadSignalOpenGlTesterDistributionFile> files)
        {
            using (StreamWriter writer = new StreamWriter(path, false, Encoding.ASCII))
            {
                for (int i = 0; i < files.Count; i++)
                {
                    writer.WriteLine(files[i].Sha256 + "  " + files[i].Path.Replace('\\', '/'));
                }
            }
        }

        private static void WriteInventory(string path, List<DeadSignalOpenGlTesterDistributionFile> files)
        {
            using (StreamWriter writer = new StreamWriter(path, false, new UTF8Encoding(false)))
            {
                for (int i = 0; i < files.Count; i++)
                {
                    DeadSignalOpenGlTesterDistributionFile file = files[i];
                    writer.WriteLine(file.Role + "\t" + file.Size.ToString(CultureInfo.InvariantCulture) + "\t" + file.Sha256 + "\t" + file.Path);
                }
            }
        }

        private static void WriteVerifyGuide(string path, string buildName)
        {
            using (StreamWriter writer = new StreamWriter(path, false, new UTF8Encoding(false)))
            {
                writer.WriteLine("# Verify Tester Package");
                writer.WriteLine();
                writer.WriteLine("Build: `" + buildName + "`");
                writer.WriteLine("Version: `" + NativeServerClient.ProtocolVersion + "`");
                writer.WriteLine();
                writer.WriteLine("This integrity package is a tester safety check for the production-default OpenGL present renderer.");
                writer.WriteLine();
                writer.WriteLine("## What To Compare");
                writer.WriteLine();
                writer.WriteLine("- `checksums.sha256` contains the expected file hashes.");
                writer.WriteLine("- `file_inventory.txt` lists role, size, hash, and path.");
                writer.WriteLine("- `opengl_tester_distribution_integrity_manifest.json` is the machine-readable package identity.");
                writer.WriteLine();
                writer.WriteLine("If a tester reports a broken copy, compare their file hashes against this folder before debugging renderer behavior.");
            }
        }

        private static void WriteReleaseLabel(string path, string buildName, bool passed)
        {
            using (StreamWriter writer = new StreamWriter(path, false, Encoding.ASCII))
            {
                writer.WriteLine("Dead Signal " + buildName);
                writer.WriteLine("Version " + NativeServerClient.ProtocolVersion);
                writer.WriteLine("OpenGL tester distribution integrity: " + (passed ? "READY" : "BLOCKED"));
                writer.WriteLine("Production default OpenGL: GO");
            }
        }

        private static void Add(List<DeadSignalOpenGlTesterDistributionCheck> checks, string area, string name, bool passed, string detail)
        {
            checks.Add(new DeadSignalOpenGlTesterDistributionCheck(area, name, passed, detail));
        }

        private static bool AllChecksPassed(List<DeadSignalOpenGlTesterDistributionCheck> checks)
        {
            if (checks.Count == 0) return false;
            for (int i = 0; i < checks.Count; i++) if (!checks[i].Passed) return false;
            return true;
        }

        private static bool AllFilesHaveHashes(List<DeadSignalOpenGlTesterDistributionFile> files)
        {
            for (int i = 0; i < files.Count; i++)
            {
                if (files[i].Size <= 0 || files[i].Sha256.Length != 64) return false;
            }
            return true;
        }

        private static bool FileHasBytes(string path)
        {
            return File.Exists(path) && new FileInfo(path).Length > 0;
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

        private static string Sha256(string path)
        {
            using (FileStream stream = File.OpenRead(path))
            using (SHA256 sha = SHA256.Create())
            {
                byte[] hash = sha.ComputeHash(stream);
                StringBuilder builder = new StringBuilder(hash.Length * 2);
                for (int i = 0; i < hash.Length; i++) builder.Append(hash[i].ToString("x2", CultureInfo.InvariantCulture));
                return builder.ToString();
            }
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

        private static string RelativePath(string root, string path)
        {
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
