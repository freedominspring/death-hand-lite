using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Windows.Forms;

namespace DeadSignalNative
{
    internal static class CrashReportingTests
    {
        internal static void Run()
        {
            string root = Path.Combine(Path.GetTempPath(), "death-hand-crash-tests-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(root);
            try
            {
                Check(CrashReporter.SafeEndpoint("https://user:secret@example.org:3000/private?token=hidden") == "https://example.org:3000", "endpoint redaction");
                foreach (string mode in new[] { "main", "ui", "worker", "hang", "clean" })
                {
                    string dir = Path.Combine(root, mode);
                    int exit = Child(mode, dir);
                    Check(exit == (mode == "main" || mode == "ui" || mode == "worker" ? 1 : 0), mode + " exit status");
                    string[] reports = Directory.GetFiles(dir, "*.txt");
                    Check(reports.Length == (mode == "clean" ? 0 : 1), mode + " report count");
                    if (reports.Length > 0)
                    {
                        string text = File.ReadAllText(reports[0]);
                        Check(text.Contains("Game version: " + NativeServerClient.ProtocolVersion) && text.Contains("Map: bunker") &&
                            text.Contains("SYSTEM / PROCESS") && text.Contains("LOADED ASSEMBLIES"), mode + " report details");
                        Check(!text.Contains("private-profile-token-test") && !text.Contains("ABCD-EFGH") && !text.Contains("hidden-password"), mode + " credential redaction");
                        if (mode != "hang") Check(text.Contains("SyntheticThrowSite") && text.Contains("inner failure") && text.Contains("CrashReportingTests.cs:"), mode + " exception/inner stack/source lines");
                    }
                    Check(Directory.GetFiles(dir, "*.state").Length == 0, mode + " session cleanup");
                    Console.WriteLine(mode + " crash/hang/clean-exit test PASS");
                }
                string game = Path.Combine(root, "game");
                Check(Child("game", game) == 0 && Directory.GetFiles(game, "*.txt").Length == 2, "both-map actual game/P2/settings context");
                Console.WriteLine("Both-map cached gameplay context/throttle/source-line symbols PASS");
                string abrupt = Path.Combine(root, "abrupt");
                Check(Child("abrupt", abrupt) == 23, "abrupt termination exit");
                Check(Directory.GetFiles(abrupt, "*.state").Length == 1, "unclean journal retained");
                Check(Child("clean", abrupt) == 0, "recovery launch");
                string[] recovered = Directory.GetFiles(abrupt, "*unclean_session_recovered*.txt");
                Check(recovered.Length == 1 && File.ReadAllText(recovered[0]).Contains("crash time are UNKNOWN"), "recovered journal not falsely presented as a crash stack");
                Child("clean", abrupt);
                Check(Directory.GetFiles(abrupt, "*.txt").Length == 1, "recovery idempotency");
                string lease = Path.Combine(root, "lease");
                using (Process alive = StartChild("lease", lease))
                {
                    for (int i = 0; i < 100 && !File.Exists(Path.Combine(lease, "ready.tmp")); i++) Thread.Sleep(50);
                    Check(File.Exists(Path.Combine(lease, "ready.tmp")), "lease readiness");
                    Child("clean", lease);
                    Check(Directory.GetFiles(lease, "*.txt").Length == 0, "running copy falsely recovered");
                    Check(alive.WaitForExit(10000) && alive.ExitCode == 0, "lease child exit");
                }
                string blocked = Path.Combine(root, "blocked"); File.WriteAllText(blocked, "not a directory");
                Check(Child("main", blocked) == 1 && Directory.GetFiles(blocked + "-fallback", "*.txt", SearchOption.AllDirectories).Length == 1, "unwritable path fallback");
                string portable = Path.Combine(root, "portable-symbols");
                string symbols = Path.Combine(portable, "assets", "crash_symbols");
                Directory.CreateDirectory(symbols);
                string exe = AppDomain.CurrentDomain.FriendlyName.IndexOf("Local", StringComparison.OrdinalIgnoreCase) >= 0 ? "DeadSignalLocal.exe" : "DeadSignalNative.exe";
                File.Copy(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, exe), Path.Combine(portable, exe));
                File.Copy(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, Path.ChangeExtension(exe, ".pdb")), Path.Combine(symbols, Path.ChangeExtension(exe, ".pdb")));
                string portableReports = Path.Combine(portable, "reports");
                using (Process child = StartChild("main", portableReports, Path.Combine(portable, exe)))
                    Check(child.WaitForExit(20000) && child.ExitCode == 1, "portable symbol child");
                Check(File.Exists(Path.Combine(portable, Path.ChangeExtension(exe, ".pdb"))) &&
                    File.ReadAllText(Directory.GetFiles(portableReports, "*.txt")[0]).Contains("CrashReportingTests.cs:"), "updated-client symbol deployment/source lines");
                Console.WriteLine("Portable canonical client deploys asset-packaged symbols/source-line stack PASS");
                Console.WriteLine("Crash reporter subprocess exceptions/UI/worker/hang/recovery/multi-copy/redaction/fallback PASS");
            }
            finally { Directory.Delete(root, true); }
        }

        private static Process StartChild(string mode, string dir, string exe = null)
        {
            var start = new ProcessStartInfo(exe ?? Process.GetCurrentProcess().MainModule.FileName,
                "--crash-report-test-child " + mode + " \"" + dir + "\"") { UseShellExecute = false, CreateNoWindow = true };
            return Process.Start(start);
        }
        private static int Child(string mode, string dir)
        {
            using (Process child = StartChild(mode, dir))
            {
                if (!child.WaitForExit(20000)) { child.Kill(); child.WaitForExit(); throw new Exception("Crash test child timed out: " + mode); }
                return child.ExitCode;
            }
        }
        internal static void Child(string[] args)
        {
            string mode = args[1], dir = args[2];
            if (mode == "game") Profile.TestDataDirectory = Path.Combine(dir, "profiles");
            CrashReporter.SetTestHangThreshold(mode == "hang" ? 1 : 30);
            CrashReporter.Run(delegate
            {
                CrashReporter.SetSecrets("private-profile-token-test", "ABCD-EFGH");
                CrashReporter.SetContext("Map: bunker\nMode: deathmatch\nprofileToken=private-profile-token-test\nserverCode=ABCD-EFGH\npassword=hidden-password");
                CrashReporter.Note("Fixture startup");
                CrashReporter.Heartbeat();
                if (mode == "game") GameForm.TestCrashContextFixture();
                if (mode == "main") SyntheticThrowSite();
                if (mode == "worker") { new Thread(SyntheticThrowSite).Start(); Thread.Sleep(10000); }
                if (mode == "abrupt") Environment.Exit(23);
                if (mode == "hang") Thread.Sleep(2700);
                if (mode == "lease") { File.WriteAllText(Path.Combine(dir, "ready.tmp"), "ready"); Thread.Sleep(4000); }
                if (mode == "ui")
                {
                    using (var window = new Form())
                    using (var timer = new System.Windows.Forms.Timer { Interval = 20 })
                    {
                        window.Shown += delegate { timer.Start(); };
                        timer.Tick += delegate { timer.Stop(); SyntheticThrowSite(); };
                        Application.Run(window);
                    }
                }
            }, AppDomain.CurrentDomain.FriendlyName.IndexOf("Local", StringComparison.OrdinalIgnoreCase) >= 0 ? "local" : "native", NativeServerClient.ProtocolVersion, dir, false);
        }
        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void SyntheticThrowSite() { throw new InvalidOperationException("synthetic fatal token=private-profile-token-test", new IOException("inner failure password=hidden-password")); }
        private static void Check(bool ok, string label) { if (!ok) throw new InvalidOperationException("Crash reporter: " + label); }
    }
}
