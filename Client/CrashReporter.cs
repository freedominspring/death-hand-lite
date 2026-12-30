using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace DeadSignalNative
{
    internal static class CrashReporter
    {
        private static readonly object fileGate = new object();
        private static readonly object reportGate = new object();
        private static readonly object trailGate = new object();
        private static readonly Queue<string> trail = new Queue<string>();
        private static string context = "Game context has not been captured yet (startup).";
        private static string phase = "startup";
        private static string[] secrets = new string[0];
        private static string edition, version, directory, sessionPath, lastFatalPath;
        private static FileStream session;
        private static Thread monitor;
        private static long heartbeat, lastJournal, ticks;
        private static int enabled, fatal, stopping, hangReported;
        private static DateTime started;
        private static double hangSeconds = 30;
        internal static bool Enabled { get { return VolatileRead(ref enabled) != 0; } }
        internal static string ReportDirectory { get { return directory; } }
        private static int VolatileRead(ref int value) { return Interlocked.CompareExchange(ref value, 0, 0); }

        internal static void Run(Action action, string buildEdition, string buildVersion, string testDirectory = null, bool interactive = true)
        {
            Initialize(buildEdition, buildVersion, testDirectory);
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.ThrowException);
            AppDomain.CurrentDomain.UnhandledException += OnUnhandled;
            Application.ThreadException += OnUiException;
            TaskScheduler.UnobservedTaskException += OnUnobservedTask;
            bool clean = false;
            try { action(); clean = true; }
            catch (Exception error)
            {
                string path = WriteReport("fatal_main_or_ui_exception", error, true);
                Environment.ExitCode = 1;
                Stop(!string.IsNullOrEmpty(path));
                if (interactive)
                {
                    try { MessageBox.Show("Death Hand stopped because of an unexpected error.\n\n" +
                        (string.IsNullOrEmpty(path) ? "The crash report could not be written. Check disk space and folder permissions." : "Crash report saved:\n" + path) +
                        "\n\n" + error.GetType().Name + ": " + Redact(error.Message), "Death Hand crash report", MessageBoxButtons.OK, MessageBoxIcon.Error); }
                    catch { }
                }
            }
            finally
            {
                Stop(clean || !string.IsNullOrEmpty(lastFatalPath));
                AppDomain.CurrentDomain.UnhandledException -= OnUnhandled;
                Application.ThreadException -= OnUiException;
                TaskScheduler.UnobservedTaskException -= OnUnobservedTask;
            }
        }

        private static void OnUnhandled(object sender, UnhandledExceptionEventArgs args)
        {
            WriteReport("fatal_background_exception", args.ExceptionObject as Exception, true,
                "Runtime terminating: " + args.IsTerminating);
            // Do not continue a process with an unhandled exception, or wait for a WER dialog.
            Stop(!string.IsNullOrEmpty(lastFatalPath));
            Environment.Exit(1);
        }

        private static void OnUiException(object sender, ThreadExceptionEventArgs args)
        {
            WriteReport("fatal_ui_event_exception", args.Exception, true);
            Stop(!string.IsNullOrEmpty(lastFatalPath));
            Environment.Exit(1);
        }

        private static void OnUnobservedTask(object sender, UnobservedTaskExceptionEventArgs args)
        {
            WriteReport("unobserved_task_exception", args.Exception, false,
                "Diagnostic only. Task exception policy was not changed; the task was not marked observed by the reporter.");
        }

        private static void Initialize(string buildEdition, string buildVersion, string testDirectory)
        {
            edition = buildEdition; version = buildVersion; started = DateTime.UtcNow;
            heartbeat = Stopwatch.GetTimestamp(); lastJournal = heartbeat;
            directory = ChooseDirectory(testDirectory);
            Interlocked.Exchange(ref enabled, 1);
            EnsureReleaseSymbols();
            try { RecoverSessions(); } catch { }
            try
            {
                sessionPath = Path.Combine(directory, "session-" + Process.GetCurrentProcess().Id + "-" + Guid.NewGuid().ToString("N") + ".state");
                // A running copy holds a lease: another copy cannot mistake it for a dead session.
                session = new FileStream(sessionPath, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.Read);
                WriteJournal();
            }
            catch { session = null; }
            monitor = new Thread(MonitorSession) { IsBackground = true, Name = "Death Hand crash/hang diagnostics" };
            monitor.Start();
        }

        private static void EnsureReleaseSymbols()
        {
            string exe = edition == "local" ? "DeadSignalLocal.exe" : "DeadSignalNative.exe";
            if (!string.Equals(AppDomain.CurrentDomain.FriendlyName, exe, StringComparison.OrdinalIgnoreCase)) return;
            string name = Path.ChangeExtension(exe, ".pdb");
            string source = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "assets", "crash_symbols", name);
            string target = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, name);
            if (!File.Exists(source)) return;
            try
            {
                if (File.Exists(target))
                {
                    using (var sha = SHA256.Create())
                    using (var a = File.OpenRead(source))
                    using (var b = File.OpenRead(target))
                        if (BitConverter.ToString(sha.ComputeHash(a)) == BitConverter.ToString(sha.ComputeHash(b))) return;
                }
                File.Copy(source, target, true);
            }
            catch (Exception error) { Note("Release symbols unavailable beside EXE: " + error.GetType().Name + "; stack source lines may be omitted."); }
        }

        private static string ChooseDirectory(string testDirectory)
        {
            string installId;
            using (var sha = SHA256.Create())
                installId = BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(AppDomain.CurrentDomain.BaseDirectory.ToLowerInvariant()))).Replace("-", "").Substring(0, 16);
            string[] candidates = testDirectory == null ? new[] {
                Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "diagnostics", "crashes"),
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Melodium House", "Death Hand", edition, "CrashReports", installId),
                Path.Combine(Path.GetTempPath(), "DeathHand-CrashReports", edition, installId)
            } : new[] { testDirectory, Path.Combine(testDirectory + "-fallback", edition) };
            foreach (string candidate in candidates)
            {
                try
                {
                    Directory.CreateDirectory(candidate);
                    string probe = Path.Combine(candidate, Guid.NewGuid().ToString("N") + ".tmp");
                    using (var file = new FileStream(probe, FileMode.CreateNew, FileAccess.Write, FileShare.None)) { file.WriteByte(0); file.Flush(true); }
                    File.Delete(probe);
                    return candidate;
                }
                catch { }
            }
            return null;
        }

        internal static void Heartbeat(string currentPhase = "tick")
        {
            if (!Enabled) return;
            Interlocked.Exchange(ref phase, currentPhase);
            Interlocked.Exchange(ref heartbeat, Stopwatch.GetTimestamp());
            Interlocked.Increment(ref ticks);
            Interlocked.Exchange(ref hangReported, 0);
        }

        internal static void Phase(string value) { if (Enabled) Interlocked.Exchange(ref phase, value); }
        internal static void SetContext(string value) { if (Enabled) Interlocked.Exchange(ref context, Limit(value, 40000)); }
        internal static void SetSecrets(params string[] values) { if (Enabled) Interlocked.Exchange(ref secrets, values ?? new string[0]); }
        internal static void Note(string message)
        {
            if (!Enabled) return;
            lock (trailGate)
            {
                if (trail.Count == 128) trail.Dequeue();
                trail.Enqueue(DateTime.UtcNow.ToString("O") + " " + Limit(Redact(message), 1500));
            }
        }

        private static void MonitorSession()
        {
            while (VolatileRead(ref stopping) == 0)
            {
                Thread.Sleep(1000);
                if (VolatileRead(ref stopping) != 0 || VolatileRead(ref fatal) != 0) return;
                try
                {
                    long now = Stopwatch.GetTimestamp();
                    double age = (now - Interlocked.Read(ref heartbeat)) / (double)Stopwatch.Frequency;
                    if (age >= hangSeconds && Interlocked.CompareExchange(ref hangReported, 1, 0) == 0)
                        WriteReport("possible_ui_hang", null, false, "UI heartbeat absent for " + age.ToString("F1", CultureInfo.InvariantCulture) +
                            " seconds. This is a possible stall, modal dialog, suspension or slow load, not proof of a crash. No automatic termination occurred. Other-thread call stacks are unavailable.");
                    if ((now - lastJournal) / (double)Stopwatch.Frequency >= 10) { WriteJournal(); lastJournal = now; }
                }
                catch { }
            }
        }

        private static string Snapshot()
        {
            var text = new StringBuilder();
            text.AppendLine("Edition: " + edition).AppendLine("Game version: " + version);
            text.AppendLine("Session started UTC: " + started.ToString("O"));
            text.AppendLine("Executable: " + AppDomain.CurrentDomain.FriendlyName);
            text.AppendLine("Install folder: " + AppDomain.CurrentDomain.BaseDirectory);
            text.AppendLine("Process ID: " + Process.GetCurrentProcess().Id);
            text.AppendLine("Snapshot UTC: " + DateTime.UtcNow.ToString("O"));
            text.AppendLine("Last phase: " + phase).AppendLine("Heartbeat count: " + Interlocked.Read(ref ticks));
            text.AppendLine("Heartbeat age seconds: " + ((Stopwatch.GetTimestamp() - Interlocked.Read(ref heartbeat)) / (double)Stopwatch.Frequency).ToString("F3", CultureInfo.InvariantCulture));
            text.AppendLine().AppendLine("LAST CACHED GAME CONTEXT (not a live save)").AppendLine(context);
            text.AppendLine().AppendLine("RECENT STATE BREADCRUMBS (oldest first)");
            lock (trailGate) foreach (string line in trail) text.AppendLine(line);
            return Redact(text.ToString());
        }

        private static void WriteJournal()
        {
            if (session == null || VolatileRead(ref stopping) != 0) return;
            byte[] bytes = Encoding.UTF8.GetBytes(Snapshot());
            lock (fileGate)
            {
                if (session == null) return;
                session.Position = 0; session.SetLength(0); session.Write(bytes, 0, bytes.Length); session.Flush(true);
            }
        }

        internal static string WriteReport(string kind, Exception error, bool isFatal, string details = "")
        {
            if (!Enabled) return "";
            // A diagnostic already in progress must not silently swallow a fatal exception.
            if (!Monitor.TryEnter(reportGate, isFatal ? 3000 : 0)) return "";
            try
            {
                if (isFatal && !string.IsNullOrEmpty(lastFatalPath)) return lastFatalPath;
                if (isFatal) Interlocked.Exchange(ref fatal, 1);
                var text = new StringBuilder(24000);
                text.AppendLine("DEATH HAND DIAGNOSTIC REPORT v1");
                text.AppendLine("Incident: " + kind).AppendLine("Fatal: " + isFatal);
                text.AppendLine("Created UTC: " + DateTime.UtcNow.ToString("O"));
                text.AppendLine("Created local: " + DateTimeOffset.Now.ToString("O"));
                text.AppendLine("Reporting thread: " + Thread.CurrentThread.ManagedThreadId + " " + Thread.CurrentThread.Name);
                text.AppendLine("Details: " + details).AppendLine();
                text.AppendLine(Snapshot());
                text.AppendLine("EXCEPTION AND THROWING-THREAD STACK");
                if (error == null) text.AppendLine("No managed exception was available. Do not infer an exact cause from this report.");
                else AppendException(text, error, 0);
                text.AppendLine().AppendLine("REPORTER-THREAD STACK (not necessarily the faulting thread)").AppendLine(Environment.StackTrace);
                TrySection(text, "SYSTEM / PROCESS", delegate
                {
                    using (Process p = Process.GetCurrentProcess())
                    {
                        p.Refresh();
                        return "Machine: " + Environment.MachineName + "\nOS: " + Environment.OSVersion + "\nCLR: " + Environment.Version +
                            "\n64-bit OS/process: " + Environment.Is64BitOperatingSystem + "/" + Environment.Is64BitProcess +
                            "\nLogical processors: " + Environment.ProcessorCount + "\nCPU: " + Environment.GetEnvironmentVariable("PROCESSOR_IDENTIFIER") +
                            "\nWorking set bytes: " + p.WorkingSet64 + "\nPrivate bytes: " + p.PrivateMemorySize64 + "\nVirtual bytes: " + p.VirtualMemorySize64 +
                            "\nManaged heap bytes: " + GC.GetTotalMemory(false) + "\nGC counts: " + GC.CollectionCount(0) + "/" + GC.CollectionCount(1) + "/" + GC.CollectionCount(2) +
                            "\nProcess CPU time: " + p.TotalProcessorTime + "\nHandles: " + p.HandleCount + "\nProcess threads: " + p.Threads.Count +
                            "\nDebugger attached: " + Debugger.IsAttached + "\nReports folder: " + directory;
                    }
                });
                TrySection(text, "LOADED ASSEMBLIES", delegate
                {
                    var list = new StringBuilder();
                    foreach (Assembly a in AppDomain.CurrentDomain.GetAssemblies()) list.AppendLine(a.FullName);
                    return list.ToString();
                });
                TrySection(text, "LOADED NATIVE MODULES", delegate
                {
                    var list = new StringBuilder();
                    using (Process p = Process.GetCurrentProcess()) foreach (ProcessModule m in p.Modules)
                        list.AppendLine(m.ModuleName + " | " + m.FileVersionInfo.FileVersion + " | " + m.FileName);
                    return list.ToString();
                });
                text.AppendLine("PRIVACY / LIMITS").AppendLine("No raw memory dump, environment dump, save contents, chat history, password, profile token or server code is intentionally collected. Known credentials and labeled secrets are redacted. Review reports before publishing: handles, paths and system information may be present. Nothing is automatically uploaded. Severe native corruption, stack exhaustion, power loss or forced termination may prevent a live report; a later launch can recover the last journal but not a missing fault stack.");
                string path = SaveUnique(kind, Redact(Limit(text.ToString(), 512000)));
                if (isFatal) lastFatalPath = path;
                return path;
            }
            catch { return ""; }
            finally { Monitor.Exit(reportGate); }
        }

        private static void AppendException(StringBuilder text, Exception error, int depth)
        {
            if (depth > 8) { text.AppendLine("[nested exception depth limit]"); return; }
            text.AppendLine("Type: " + error.GetType().FullName).AppendLine("HResult: 0x" + error.HResult.ToString("X8"));
            text.AppendLine("Source: " + error.Source).AppendLine(Limit(error.ToString(), 100000));
            var aggregate = error as AggregateException;
            if (aggregate != null) foreach (Exception nested in aggregate.InnerExceptions) AppendException(text, nested, depth + 1);
            else if (error.InnerException != null) AppendException(text, error.InnerException, depth + 1);
            var loader = error as ReflectionTypeLoadException;
            if (loader != null) foreach (Exception nested in loader.LoaderExceptions) if (nested != null) AppendException(text, nested, depth + 1);
        }

        private static void TrySection(StringBuilder text, string title, Func<string> read)
        {
            text.AppendLine().AppendLine(title);
            try { text.AppendLine(Limit(read(), 24000)); } catch (Exception error) { text.AppendLine("Unavailable: " + error.GetType().Name); }
        }

        private static string SaveUnique(string kind, string text)
        {
            if (directory == null) return "";
            string path = Path.Combine(directory, "DeathHand-" + edition + "-" + version + "-" + DateTime.UtcNow.ToString("yyyyMMdd-HHmmss-fff") + "-" + kind + "-" + Guid.NewGuid().ToString("N").Substring(0, 8) + ".txt");
            byte[] bytes = new UTF8Encoding(false).GetBytes(text);
            using (var file = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.Read)) { file.Write(bytes, 0, bytes.Length); file.Flush(true); }
            return path;
        }

        private static void RecoverSessions()
        {
            if (directory == null) return;
            foreach (string path in Directory.GetFiles(directory, "session-*.state"))
            {
                try
                {
                    string old;
                    using (var file = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
                    {
                        if (file.Length > 100000) continue;
                        using (var reader = new StreamReader(file, Encoding.UTF8, true, 4096, true)) old = reader.ReadToEnd();
                        string report = SaveUnique("unclean_session_recovered", Redact("DEATH HAND RECOVERED SESSION REPORT v1\nRecovered UTC: " + DateTime.UtcNow.ToString("O") +
                            "\nThe previous process did not record a clean shutdown. Possible causes include a hard crash, forced close, power loss or reboot. The cause and crash time are UNKNOWN. Snapshot time is not necessarily crash time.\n\n" + old));
                        if (string.IsNullOrEmpty(report)) continue;
                    }
                    File.Delete(path);
                }
                catch (IOException) { } // Includes a lease held by another running copy.
                catch { }
            }
        }

        private static void Stop(bool removeJournal)
        {
            Interlocked.Exchange(ref stopping, 1);
            lock (fileGate)
            {
                if (session != null) { try { session.Dispose(); } catch { } session = null; }
                if (removeJournal && sessionPath != null) try { File.Delete(sessionPath); } catch { }
            }
            Interlocked.Exchange(ref enabled, 0);
        }

        internal static string SafeEndpoint(string raw)
        {
            Uri uri;
            return Uri.TryCreate(raw, UriKind.Absolute, out uri) ? uri.Scheme + "://" + uri.Host + ":" + uri.Port : "(invalid endpoint)";
        }

        internal static string Redact(string value)
        {
            string text = value ?? "";
            foreach (string secret in secrets) if (!string.IsNullOrEmpty(secret) && secret.Length >= 4) text = text.Replace(secret, "[REDACTED]");
            text = Regex.Replace(text, @"(?i)\b(https?://)[^\s/@]+:[^\s/@]+@", "$1[REDACTED]@");
            text = Regex.Replace(text, @"(?i)(https?://[^\s?]+)\?[^\s]*", "$1?[REDACTED]");
            return Regex.Replace(text, @"(?i)(\b(?:password|passwd|pwd|token|authorization|api[_-]?key|server[_-]?code|private[_-]?key)\b[""']?\s*[:=]\s*)[""']?[^\s,""';}]+", "$1[REDACTED]");
        }
        private static string Limit(string value, int max) { return value == null ? "" : value.Length <= max ? value : value.Substring(0, max) + "\n[truncated]"; }
        internal static void SetTestHangThreshold(double seconds) { hangSeconds = seconds; }
    }
}
